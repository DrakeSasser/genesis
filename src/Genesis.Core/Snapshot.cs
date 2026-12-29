using System.Text.Json;

namespace Genesis.Core;

/// <summary>
/// The world as it was last published, kept in world/.published. The player site is always built from this,
/// so a reveal in the middle of a session never sends out unfinished edits made elsewhere.
/// </summary>
public sealed partial class WorldStore
{
    private string SnapshotDir => Path.Combine(root, ".published");

    public bool HasSnapshot => Directory.Exists(Path.Combine(SnapshotDir, "articles"));
    public WorldStore Snapshot => Copy(SnapshotDir);

    /// <summary>A published copy, or a draft of the next one.</summary>
    internal WorldStore Copy(string at) => new(at, sources, true, rules, live ?? root);

    private string SourcesPath => Path.Combine(root, "sources.json");
    private Dictionary<string, Source> ReadSources() => File.Exists(SourcesPath) ? JsonSerializer.Deserialize<Dictionary<string, Source>>(File.ReadAllText(SourcesPath), Json)! : [];
    /// <summary>Saves which book things are in, and never anything out of the book itself.</summary>
    internal void AddSources(World live, IEnumerable<string> names)
    {
        var kept = ReadSources();
        foreach (var n in names.Select(Links.Plain)) if (live.Sources.TryGetValue(n, out var s)) kept[n] = s; else kept.Remove(n);
        if (kept.Count > 0 || File.Exists(SourcesPath)) Write(SourcesPath, JsonSerializer.Serialize(kept.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(), Json) + "\n");
    }

    /// <summary>Remembers the world as it is now.</summary>
    public void TakeSnapshot()
    {
        lock (_lock)
        {
            var temp = NewTemp();
            CopyFolder(ArticlesDir, Path.Combine(temp, "articles"));
            if (Directory.Exists(ChaptersDir)) CopyFolder(ChaptersDir, Path.Combine(temp, "chapters"));
            foreach (var f in new[] { "outline.txt", "world.json", "maps.json", Path.Combine("images", "cover.svg") })
                if (File.Exists(Path.Combine(root, f)))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(temp, f))!);
                    File.Copy(Path.Combine(root, f), Path.Combine(temp, f));
                }
            if (Directory.Exists(VersionsDir)) CopyFolder(VersionsDir, Path.Combine(temp, "versions"));
            var live = Load();
            Copy(temp).AddSources(live, live.SourceNames());
            UseSnapshot(temp);
        }
    }

    /// <summary>A copy of the snapshot with these articles brought up to date. Nothing changes until <see cref="UseSnapshot"/>.</summary>
    /// <param name="group">Brings this group's own changes to them as well. Other groups' stay as published.</param>
    /// <param name="onlyTheirs">Leaves the base as published, so nothing changes for any other group.</param>
    public string DraftSnapshot(IEnumerable<string> articles, string? group = null, bool onlyTheirs = false)
    {
        lock (_lock)
        {
            var temp = NewTemp();
            CopyFolder(SnapshotDir, temp);
            var draft = Copy(temp);
            var live = Load();
            foreach (var id in articles.Distinct())
            {
                if (live.ById(id) is null && (group is null || live.Versions.GetValueOrDefault(group)?.Articles.ContainsKey(id) != true)) throw new KeyNotFoundException(id);
                if (group is not null) draft.BringVersion(this, group, id);
                if (onlyTheirs || live.ById(id) is not { } now) continue;
                var before = draft.Load().ById(id);
                if (before is not null && before.Name != now.Name) draft.SaveArticle(id, now.Name, before.Type, before.KnownToAll, before.Body, before.Version); // renames the links to it as well
                Write(draft.PathOf(id), File.ReadAllText(PathOf(id)));
                draft.PlaceLike(live, now);
            }
            draft.AddSources(live, live.SourceNames(articles.ToHashSet()));
            return temp;
        }
    }

    public void UseSnapshot(string draft)
    {
        lock (_lock)
        {
            var old = SnapshotDir + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(SnapshotDir)) Directory.Move(SnapshotDir, old);
            Directory.Move(draft, SnapshotDir);
            if (Directory.Exists(old)) Directory.Delete(old, true);
        }
    }

    // Beside the snapshot, so moving it into place is a rename and not a copy between drives.
    private string NewTemp()
    {
        foreach (var left in Directory.EnumerateDirectories(root, ".published.draft-*")) Directory.Delete(left, true);
        var temp = SnapshotDir + ".draft-" + Guid.NewGuid().ToString("n")[..8];
        Directory.CreateDirectory(temp);
        return temp;
    }

    /// <summary>Puts an article new to the snapshot's outline as close as possible to where it sits in the live one.</summary>
    private void PlaceLike(World live, Article article)
    {
        var mine = Load();
        bool Listed(string title) => mine.Outline.Any(c => c.Nodes.Any(n => !n.IsGroup && mine.Find(n.Title)?.Id == live.Find(title)?.Id));
        if (Listed(article.Name)) return;
        foreach (var chapter in live.Outline)
        {
            var at = chapter.Nodes.FindIndex(n => !n.IsGroup && live.Find(n.Title)?.Id == article.Id);
            if (at < 0) continue;
            var text = ReadOutline().Text;
            var after = chapter.Nodes.Take(at).Reverse().FirstOrDefault(n => !n.IsGroup && Listed(n.Title));
            if (after is null && mine.Outline.All(c => c.Title != chapter.Title)) text = text.TrimEnd() + $"\n# {chapter.Title}\n";
            Write(OutlinePath, Outline.Insert(text, article.Name, after?.Title, chapter.Title));
            return;
        }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target);
        }
    }
}
