using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// The built pages are not in git, so after a pull they can be older than their source. This notices and
/// rebuilds them. If that fails, Genesis still opens with the pages it has.
/// </summary>
static class FrontEnd
{
    public static void Refresh(string apiFolder)
    {
        var root = Path.GetFullPath("../..", apiFolder);
        var web = Path.Combine(root, "src", "Genesis.Web");
        if (!Directory.Exists(web)) return;
        try
        {
            if (Stamp(web) == Built(apiFolder)) return;
            Console.WriteLine("The Genesis pages changed since they were last built. Building them, which can take a minute...");
            var build = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("cmd.exe", ["/c", "build-web.cmd"]) { WorkingDirectory = root }
                : new ProcessStartInfo("sh", ["-c", "npm install --no-audit --no-fund && npm run build"]) { WorkingDirectory = web };
            using (var p = Process.Start(build)!) p.WaitForExit();
            Console.WriteLine(Stamp(web) == Built(apiFolder)
                ? "Built."
                : "The pages could not be rebuilt, so this may be an older Genesis page. Run build-web.cmd to try again.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.WriteLine($"Could not check whether the pages are up to date: {e.Message}");
        }
    }

    static string? Built(string apiFolder)
    {
        var file = Path.Combine(apiFolder, "wwwroot", "built.txt");
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    /// <summary>The same value as stamp.js in Genesis.Web: every source file's name and content, without line ending differences.</summary>
    static string Stamp(string web)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var name in Files(web, "").Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(name + "\n"));
            hash.AppendData(File.ReadAllBytes(Path.Combine(web, name)).Where(b => b != '\r').ToArray());
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    static IEnumerable<string> Files(string web, string folder)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(Path.Combine(web, folder)))
        {
            var name = Path.GetFileName(path);
            if (name == "node_modules" || name.StartsWith('.')) continue;
            if (!Directory.Exists(path)) yield return folder + name;
            else foreach (var f in Files(web, folder + name + "/")) yield return f;
        }
    }
}
