using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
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

    private sealed record Settings(string Project, string? Address, string? Database = null, string? CommentKey = null, bool? CommentsOff = null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly TimeSpan[] Retries = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3)];
    private readonly Channel<bool> _asked = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly string _settingsPath = Path.Combine(Path.GetFullPath(config["Genesis:WorldPath"] ?? "../../world", env.ContentRootPath), "site.json");
    private volatile SiteStatus _status = new("idle", null, null, null);

    public SiteStatus Status => Read() is { } s ? _status with { Address = s.Address ?? $"https://{s.Project}.pages.dev" } : new("off", null, null, null);

    /// <summary>Where the comment service is and the key to it, or null if comments aren't turned on.</summary>
    public (string Address, string Key)? Comments => Read() is { Database: not null, CommentKey: { } key, CommentsOff: not true } s ? (s.Address ?? $"https://{s.Project}.pages.dev", key) : null;

    private static string DatabaseName(string project) => project + "-comments";

    /// <summary>Makes the comment database, once, and sends the site with the comment service in it.</summary>
    public async Task TurnOnComments(CancellationToken stop)
    {
        var settings = Read() ?? throw new InvalidEditException("Connect to Cloudflare first, by running connect-cloudflare.cmd.");
        if (!publisher.HasPublished) throw new InvalidEditException("Publish once first, then turn on comments.");
        if (settings.Database is null)
        {
            var name = DatabaseName(settings.Project);
            var folder = Directory.CreateTempSubdirectory("genesis-").FullName; // somewhere empty, so the tool finds no settings to change
            string? id;
            try
            {
                var (_, output) = await Run(folder, ["d1", "create", name], stop);
                id = DatabaseIdPattern().Match(output) is { Success: true } made ? made.Value : null;
                if (id is null) // it may be left over from an earlier try
                {
                    var (_, list) = await Run(folder, ["d1", "info", name, "--json"], stop);
                    id = DatabaseIdPattern().Match(list) is { Success: true } found ? found.Value : null;
                    if (id is null)
                    {
                        log.LogWarning("Making the comment database failed:\n{Output}\n{List}", output, list);
                        throw new InvalidEditException(NeedsSignIn(output) ? "Cloudflare needs you to sign in again. Run connect-cloudflare.cmd." : "Cloudflare didn't make the comment database. The Genesis window has the details.");
                    }
                }
            }
            catch (Win32Exception) { throw new InvalidEditException("Node.js wasn't found, and this needs it."); }
            finally { Directory.Delete(folder, true); }
            Save(settings with { Database = id, CommentKey = settings.CommentKey ?? Publisher.NewLink() + Publisher.NewLink() });
        }
        if (Read() is { CommentsOff: true } off) Save(off with { CommentsOff = null });
        publisher.WriteSite(); // the page players have may be from before comments existed
        Send();
    }

    /// <summary>Sends the site without the comment service. The database stays, so turning comments on again brings them back.</summary>
    public void TurnOffComments()
    {
        if (Read() is not { Database: not null } settings) return;
        Save(settings with { CommentsOff = true });
        Send();
    }

    private static bool NeedsSignIn(string output) =>
        output.Contains("CLOUDFLARE_API_TOKEN") || output.Contains("wrangler login") || output.Contains("Authentication error") || output.Contains("[code: 10000]");

    private void Save(Settings s) => File.WriteAllText(_settingsPath, JsonSerializer.Serialize(s, Json) + "\n");

    /// <summary>
    /// Adds the comment service beside the pages. The tool sends _worker.js as a program and never as a file anyone can open.
    /// It is only added to this temporary copy, so a publish folder uploaded by hand can't include it.
    /// </summary>
    private void AddCommentService(string work, Settings s)
    {
        var program = File.ReadAllText(Path.Combine(env.ContentRootPath, "worker", "worker.js"));
        var data = JsonSerializer.Serialize(new
        {
            dm = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s.CommentKey!))),
            groups = publisher.Map().ToDictionary(g => g.Key, g => new { key = g.Value.Key, articles = g.Value.Articles }),
        });
        File.WriteAllText(Path.Combine(work, "site", "_worker.js"), program.Replace("__GENESIS_SITE__", data));
        File.WriteAllText(Path.Combine(work, "site", "_routes.json"), """{"version":1,"include":["/api/*"],"exclude":[]}""");
        File.WriteAllText(Path.Combine(work, "wrangler.json"), JsonSerializer.Serialize(new
        {
            name = s.Project, pages_build_output_dir = "site", compatibility_date = "2026-01-01",
            d1_databases = new[] { new { binding = "DB", database_name = DatabaseName(s.Project), database_id = s.Database } },
        }));
    }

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
            File.Delete(Path.Combine(work, "wrangler.json"));
            if (settings is { Database: not null, CommentKey: not null, CommentsOff: not true }) AddCommentService(work, settings);
            var (code, output) = await Run(work, ["pages", "deploy", "site", "--project-name", settings.Project, "--branch", "main", "--commit-dirty=true"], stop);
            if (code == 0)
            {
                // The address can differ from the project's name if someone else already had it.
                if (AddressPattern().Match(output) is { Success: true } m && $"https://{m.Groups[1].Value}" is var address && address != settings.Address)
                    Save((Read() ?? settings) with { Address = address });
                return (null, false);
            }
            log.LogWarning("Sending the player site failed:\n{Output}", output);
            if (NeedsSignIn(output))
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

    [GeneratedRegex("[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}")] private static partial Regex DatabaseIdPattern();
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,57}$")] private static partial Regex ProjectPattern();
    [GeneratedRegex(@"https://[0-9a-f]{6,}\.([a-z0-9-]+\.pages\.dev)")] private static partial Regex AddressPattern();
    [GeneratedRegex(@"\x1b\[[0-9;]*m")] private static partial Regex ColorPattern();
}
