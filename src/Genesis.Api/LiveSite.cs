using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Genesis.Core;

/// <param name="State">off (not set up), idle, sending or failed.</param>
internal sealed record SiteStatus(string State, string? Address, string? Message, DateTimeOffset? Sent);

/// <summary>
/// Sends the finished player site to Cloudflare Pages in the background, using Cloudflare's own tool.
/// Changes made while one upload is running are sent together in the next.
/// </summary>
internal sealed partial class LiveSite(Publisher publisher, IConfiguration config, IWebHostEnvironment env, ILogger<LiveSite> log) : BackgroundService
{
    /// <summary>Keep in step with connect-cloudflare.cmd. A fixed version means it is only downloaded once.</summary>
    public const string Tool = "wrangler@4.177.0";

    private sealed record Settings(string Project, string? Address);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly TimeSpan[] Retries = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3)];
    private readonly Channel<bool> _asked = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly string _settingsPath = Path.Combine(Path.GetFullPath(config["Genesis:WorldPath"] ?? "../../world", env.ContentRootPath), "site.json");
    private volatile SiteStatus _status = new("idle", null, null, null);

    public SiteStatus Status => Read() is { } s ? _status with { Address = s.Address ?? $"https://{s.Project}.pages.dev" } : new("off", null, null, null);

    /// <summary>Sends the site as soon as possible. Does nothing if Cloudflare isn't set up.</summary>
    public void Send()
    {
        if (Read() is null) return;
        _status = _status with { State = "sending", Message = null };
        _asked.Writer.TryWrite(true);
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await foreach (var _ in _asked.Reader.ReadAllAsync(stop))
        {
            for (var attempt = 0; ; attempt++)
            {
                var (error, final) = await Upload(stop);
                // Something newer is waiting, so send that and report on it instead.
                if (_asked.Reader.TryPeek(out var _)) break;
                if (error is null) { _status = new("idle", null, null, DateTimeOffset.Now); break; }
                var again = !final && attempt < Retries.Length;
                _status = _status with { State = again ? "sending" : "failed", Message = again ? error + " Trying again." : error };
                if (!again) break;
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
                await Task.WhenAny(Task.Delay(Retries[attempt], wait.Token), _asked.Reader.WaitToReadAsync(wait.Token).AsTask());
                await wait.CancelAsync();
                if (_asked.Reader.TryPeek(out var _)) break;
            }
        }
    }

    /// <summary>Null when it worked. Final means trying again won't help.</summary>
    private async Task<(string? Error, bool Final)> Upload(CancellationToken stop)
    {
        var work = Path.Combine(Path.GetTempPath(), "genesis-upload");
        try
        {
            if (Read() is not { } settings) return ("Cloudflare isn't set up.", true);
            publisher.CopySite(Path.Combine(work, "site"));
            var (code, output) = await Run(work, ["pages", "deploy", "site", "--project-name", settings.Project, "--branch", "main", "--commit-dirty=true"], stop);
            if (code == 0)
            {
                // The address can differ from the project's name if someone else already had it.
                if (AddressPattern().Match(output) is { Success: true } m && $"https://{m.Groups[1].Value}" is var address && address != settings.Address)
                    await File.WriteAllTextAsync(_settingsPath, JsonSerializer.Serialize(settings with { Address = address }, Json), stop);
                return (null, false);
            }
            log.LogWarning("Sending the player site failed:\n{Output}", output);
            if (output.Contains("CLOUDFLARE_API_TOKEN") || output.Contains("wrangler login") || output.Contains("Authentication error") || output.Contains("[code: 10000]"))
                return ("Cloudflare needs you to sign in again. Run connect-cloudflare.cmd.", true);
            if (output.Contains("does not exist") || output.Contains("Project not found")) return ($"Cloudflare has no project called {settings.Project}. Run connect-cloudflare.cmd.", true);
            return ("Couldn't reach Cloudflare.", false);
        }
        catch (Win32Exception) { return ("Node.js wasn't found, and sending the site needs it.", true); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogError(e, "Sending the player site failed");
            return ("The site couldn't be sent. The Genesis window has the details.", false);
        }
    }

    private async Task<(int Code, string Output)> Run(string folder, string[] args, CancellationToken stop)
    {
        // npx is a script on Windows, so it has to be started through cmd. The project name is checked in Read.
        var command = config["Genesis:Wrangler"] is { Length: > 0 } custom ? custom.Split(' ') : ["npx", "--yes", Tool];
        if (OperatingSystem.IsWindows()) command = ["cmd.exe", "/d", "/c", .. command];
        var start = new ProcessStartInfo(command[0])
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in command.Skip(1).Concat(args)) start.ArgumentList.Add(a);
        start.Environment["WRANGLER_HIDE_BANNER"] = "true";
        start.Environment["WRANGLER_SEND_METRICS"] = "false";
        start.Environment["NO_COLOR"] = "1";

        using var p = Process.Start(start)!;
        p.StandardInput.Close();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromMinutes(4)); // the first run also downloads the tool
        try
        {
            var (o, e) = (p.StandardOutput.ReadToEndAsync(limit.Token), p.StandardError.ReadToEndAsync(limit.Token));
            await p.WaitForExitAsync(limit.Token);
            return (p.ExitCode, ColorPattern().Replace(await o + await e, ""));
        }
        catch (OperationCanceledException)
        {
            p.Kill(true);
            stop.ThrowIfCancellationRequested();
            return (-1, "Timed out");
        }
    }

    private Settings? Read()
    {
        try
        {
            var s = File.Exists(_settingsPath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(_settingsPath), Json) : null;
            return s?.Project is { } p && ProjectPattern().IsMatch(p) ? s : null;
        }
        catch (JsonException) { return null; }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,57}$")] private static partial Regex ProjectPattern();
    [GeneratedRegex(@"https://[0-9a-f]{6,}\.([a-z0-9-]+\.pages\.dev)")] private static partial Regex AddressPattern();
    [GeneratedRegex(@"\x1b\[[0-9;]*m")] private static partial Regex ColorPattern();
}
