using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>What publishing would change for one group. Gaps are articles with a to-do
/// cut out of text players can see. Blocked lists reasons it can't go out yet. Sources are book pages they'd newly be
/// pointed to, and Opens are entries they'd newly be able to open. For a group with its own version, FromBase is what only the base
/// changed, and Conflicts is how many places are waiting for a decision.</summary>
public sealed record GroupPreview(string Id, string Name, string Link, int Articles, bool Published,
    IReadOnlyList<string> Added, IReadOnlyList<string> Changed, IReadOnlyList<string> Removed, IReadOnlyList<string> Gaps, IReadOnlyList<string> Blocked, IReadOnlyList<string> Sources, IReadOnlyList<string> Opens,
    IReadOnlyList<string> FromBase, int Conflicts);

/// <summary>
/// Writes the player site: plain files, one folder per group, holding only what that group may read.
/// The whole folder goes to a web host. Nothing on the site can reach the world folder.
/// </summary>
public sealed partial class Publisher(WorldStore store, string playerApp, string output, ISources? sources = null)
{
    private const string Marker = ".genesis-site";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly Lock _lock = new();

    public string Output => output;
    public bool HasPublished => store.HasSnapshot;

    public List<GroupPreview> Preview()
    {
        store.EnsureLinks();
        var world = store.Load();
        return [.. world.Groups.Select(g => Compare(world, g, PlayerBook(world, g)))];
    }

    /// <summary>Publishes the world as it is now. Reveals after this build on what was published here.</summary>
    public List<GroupPreview> Publish()
    {
        CheckFolder();
        store.EnsureLinks();
        var world = store.Load();
        CheckLeaks(world.Groups.Select(g => (g, PlayerBook(world, g))));
        store.TakeSnapshot();
        store.ReleasePending();
        WriteSite();
        return Preview();
    }

    /// <summary>
    /// The book one group's players have now, or would have after publishing. Null if there isn't one.
    /// Built by the same code as the real files, so what the DM checks is what players get.
    /// </summary>
    public (Book Book, string Images)? PreviewBook(string groupId, bool afterPublish)
    {
        if (!afterPublish && !store.HasSnapshot) return null;
        var now = store.Load();
        var source = afterPublish ? store : store.Snapshot;
        var world = afterPublish ? now : source.Load().With([.. now.Groups.Select(g => g.Live)]);
        return world.Groups.FirstOrDefault(g => g.Id == groupId) is { } group ? (PlayerBook(world, group), source.ImagesDir) : null;
    }

    /// <summary>The player page, for a page with its assets at the given address.</summary>
    public string PlayerPage(string assets) => File.ReadAllText(Path.Combine(playerApp, "player.html")).Replace("./assets/", assets);

    /// <summary>The pictures a player's page needs for its maps.</summary>
    public static IEnumerable<string> MapFiles(Book book) => book.Maps.SelectMany(m => new[] { m.File, m.Still }).OfType<string>().Distinct();

    public string MapsDir => store.MapsDir;

    /// <summary>Where a picture of an entry in this book is. Null if it isn't one of them.</summary>
    public string? SharedPicture(Book book, string file) => book.Shared?.Any(s => s.Files.Contains(file)) == true ? sources?.Picture(file) : null;

    public static string ToJson(Book book) => JsonSerializer.Serialize(book, Json);

    private void CheckFolder()
    {
        if (!File.Exists(Path.Combine(playerApp, "player.html"))) throw new InvalidEditException("The player page isn't built yet. Run build-web.cmd first.");
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any() && !File.Exists(Path.Combine(output, Marker)))
            throw new InvalidEditException($"{output} has other files in it, so nothing was written.");
    }

    // One group with a leak stops everything, so a problem is never half published.
    private static void CheckLeaks(IEnumerable<(Reader Group, Book Book)> groups)
    {
        foreach (var (group, book) in groups)
            if (book.Problems.Count > 0) throw new InvalidEditException($"Nothing was sent. {group.Name}: {string.Join("; ", book.Problems)}");
    }

    /// <summary>Rebuilds the site folder from the last published text and what each group knows now.</summary>
    public void WriteSite()
    {
        lock (_lock) WriteSiteLocked();
    }

    /// <summary>Copies the finished site, so it can be uploaded while the next one is being written.</summary>
    public void CopySite(string to)
    {
        lock (_lock)
        {
            if (Directory.Exists(to)) Directory.Delete(to, true);
            foreach (var f in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != Marker))
            {
                var target = Path.Combine(to, Path.GetRelativePath(output, f));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(f, target);
            }
        }
    }

    /// <summary>
    /// For the comment service: each group's link, and which article each heading on its page is. Not part of the site, because the ids aren't for players.
    /// </summary>
    public Dictionary<string, (string Key, Dictionary<string, string> Articles)> Map()
    {
        lock (_lock)
        {
            var world = store.Snapshot.Load().With([.. store.Load().Groups.Select(g => g.Live)]);
            return world.Groups.ToDictionary(g => g.Link, g =>
            {
                var book = BookBuilder.Build(world, g);
                var anchors = Anchors(book);
                return (g.Key, book.Chapters.SelectMany(c => c.Items).Where(i => i.Id is not null).ToDictionary(i => anchors[i.Anchor], i => i.Id!));
            });
        }
    }

    private void WriteSiteLocked()
    {
        CheckFolder();
        store.EnsureLinks();
        var source = store.Snapshot;
        var world = source.Load().With([.. store.Load().Groups.Select(g => g.Live)]);
        var groups = world.Groups.Select(g => (Group: g, Book: PlayerBook(world, g))).ToList();
        CheckLeaks(groups);

        if (Directory.Exists(output)) foreach (var d in Directory.EnumerateDirectories(output)) Directory.Delete(d, true);
        Directory.CreateDirectory(output);
        Write(Marker, "Made by Genesis. Everything here is replaced each time you publish.\n");
        Write("index.html", Page("Nothing to see here."));
        Write("404.html", Page("This page doesn't exist. Ask your DM for the right link."));
        Write("robots.txt", "User-agent: *\nDisallow: /\n");
        Write("_headers", "/*\n  X-Robots-Tag: noindex, nofollow\n  Referrer-Policy: no-referrer\n  X-Content-Type-Options: nosniff\n" +
            "  Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'\n");
        foreach (var f in Directory.EnumerateFiles(Path.Combine(playerApp, "assets"))) Copy(f, Path.Combine("assets", Path.GetFileName(f)));

        foreach (var (name, text) in store.Rules?.Files(store.RuleSharing) ?? new Dictionary<string, string>()) Write(Path.Combine("rules", name), text);

        var html = PlayerPage("../assets/");
        foreach (var (group, book) in groups)
        {
            Write(Path.Combine(group.Link, "index.html"), html);
            Write(Path.Combine(group.Link, "book.json"), ToJson(book));
            if (book.Cover is not null) Copy(Path.Combine(source.ImagesDir, book.Cover), Path.Combine(group.Link, book.Cover));
            foreach (var f in MapFiles(book)) Copy(Path.Combine(store.MapsDir, f), Path.Combine(group.Link, f)); // never changed in place, so there's one copy for the live and published worlds
            foreach (var f in (book.Shared ?? []).SelectMany(s => s.Files)) if (SharedPicture(book, f) is { } from) Copy(from, Path.Combine(group.Link, f));
        }
    }

    /// <summary>What each heading is called on the player's page, made from visible names only.</summary>
    private static Dictionary<string, string> Anchors(Book book)
    {
        var anchors = new Dictionary<string, string>();
        var used = new HashSet<string>();
        foreach (var i in book.Chapters.SelectMany(c => c.Items))
        {
            var name = World.Slug(i.Name) is { Length: > 0 } s ? s : "entry";
            var anchor = "a-" + name;
            for (var n = 2; !used.Add(anchor); n++) anchor = $"a-{name}-{n}";
            anchors[i.Anchor] = anchor;
        }
        return anchors;
    }

    /// <summary>
    /// A group's book with everything that only matters to the DM taken off: other groups' names, word counts
    /// (which include hidden text) and file ids (which can keep an article's old name).
    /// </summary>
    private static Book PlayerBook(World world, Reader group)
    {
        var book = BookBuilder.Build(world, group);
        var anchors = Anchors(book);
        string Links(string t) => AnchorPattern().Replace(t, m => $"](#{anchors.GetValueOrDefault(m.Groups[1].Value, "top")})");
        List<BookBlock> Fix(IReadOnlyList<BookBlock> blocks) => [.. blocks.Select(b => b with { Text = Links(b.Text), Rows = b.Rows?.Select(r => r with { Value = Links(r.Value) }).ToList() })];
        // A chapter goes by what this group calls it, because the base's title could be a spoiler.
        var chapters = book.Chapters.Select(c => c with
        {
            Slug = World.Slug(c.Title),
            Intro = Fix(c.Intro),
            Outro = Fix(c.Outro),
            Items = [.. c.Items.Select(i => i with
            {
                Id = null, Anchor = anchors[i.Anchor], Words = 0, KnownBy = [], Blocks = Fix(i.Blocks),
                Facts = [.. i.Facts.Select(f => f with { Value = Links(f.Value) })],
            })],
        }).ToList();
        var recent = book.Recent.Select(x => x with { Anchor = anchors.GetValueOrDefault(x.Anchor, x.Anchor), Blocks = Fix(x.Blocks) }).ToList();
        var maps = book.Maps.Select(m => m with
        {
            Pins = [.. m.Pins.Select(p => p with { Note = Fix(p.Note), Anchor = p.Anchor is null ? null : anchors.GetValueOrDefault(p.Anchor) })],
            Markers = [.. m.Markers.Select(k => k with { Group = "" })],
        }).ToList();
        return book with { Reader = "player", Readers = [], Chapters = chapters, Unplaced = [], Recent = recent, Maps = maps }; // Problems stay, and stop the publish
    }

    private GroupPreview Compare(World world, Reader group, Book book)
    {
        var before = Before(Path.Combine(output, group.Link, "book.json"));
        var (old, now) = (Texts(before), Texts(book));
        return new(group.Id, group.Name, group.Link, book.Chapters.Sum(c => c.Items.Count(i => !i.IsGroup)), before is not null,
            [.. now.Keys.Where(k => !old.ContainsKey(k))], [.. now.Keys.Where(k => old.TryGetValue(k, out var t) && t != now[k]), .. before is not null && Moved(before, book) ? ["The order of the book"] : (string[])[]],
            [.. old.Keys.Where(k => !now.ContainsKey(k))],
            [.. world.For(group).Articles.Where(a => group.Knows(a) && ReadingFilter.HasGap(group, a)).Select(a => a.Name)], book.Problems,
            [.. Cited(book).Except(Cited(before))], [.. Opened(book).Except(Opened(before))], FromBase(world, group), world.For(group).Merges.Values.Sum(m => m.Conflicts));
    }

    /// <summary>True when what is in both books is in another order, or under another title.</summary>
    private static bool Moved(Book before, Book now)
    {
        static List<(string Chapter, string Name)> Lines(Book b) => [.. b.Chapters.SelectMany(c => c.Items.Select(i => (c.Title, i.Name)))];
        var (a, b) = (Lines(before), Lines(now));
        var both = a.Select(x => x.Name).Intersect(b.Select(x => x.Name)).ToHashSet();
        return !a.Where(x => both.Contains(x.Name)).SequenceEqual(b.Where(x => both.Contains(x.Name)));
    }

    private IReadOnlyList<string> FromBase(World world, Reader group)
    {
        if (!store.HasSnapshot || !world.Versions.TryGetValue(group.Id, out var now)) return [];
        var sent = store.Snapshot.Load();
        var then = sent.Versions.GetValueOrDefault(group.Id) ?? GroupVersion.None;
        var text = Texts(PlayerBook(world, group));
        // It would look the same without their latest changes, and different without the base's.
        var (oldTheirs, oldBase) = (Texts(PlayerBook(world.WithVersion(group.Id, then), group)), Texts(PlayerBook(sent.With(world.Groups).WithVersion(group.Id, now), group)));
        return [.. text.Where(t => oldTheirs.GetValueOrDefault(t.Key) == t.Value && oldBase.GetValueOrDefault(t.Key) != t.Value).Select(t => t.Key)];
    }

    /// <summary>
    /// What a group has now. It may have been written by an older Genesis, so anything added since is missing from it.
    /// If it can't be read at all, everything counts as new. It is only for comparing, so it must never stop the app.
    /// </summary>
    private static Book? Before(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var book = JsonSerializer.Deserialize<Book>(File.ReadAllText(path), Json);
            return book is null ? null : book with
            {
                Maps = [.. (book.Maps ?? []).Select(m => m with { Pins = [.. (m.Pins ?? []).Select(p => p with { Note = p.Note ?? [] })], Markers = m.Markers ?? [] })],
                Recent = book.Recent ?? [],
                Chapters = [.. (book.Chapters ?? []).Select(c => c with { Intro = c.Intro ?? [], Outro = c.Outro ?? [], Items = [.. (c.Items ?? []).Select(i => i with { Facts = i.Facts ?? [], Blocks = i.Blocks ?? [] })] })],
            };
        }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<string> Cited(Book? book) =>
        book is null ? [] : BookBuilder.PlayerTexts(book.Chapters, book.Maps, []).SelectMany(Links.Marks).Select(m => $"{m.Book}, PDF p. {m.Page}").Distinct();
    private static IEnumerable<string> Opened(Book? book) => (book?.Shared ?? []).Select(s => $"{s.Name} ({s.Book})").Concat((book?.Rules ?? []).Select(r => $"{r.Name} ({r.Edition} rules)")).Distinct();

    private static Dictionary<string, string> Texts(Book? book)
    {
        var result = new Dictionary<string, string>();
        foreach (var c in book?.Chapters ?? [])
        {
            if (c.Intro.Count > 0) result[$"{c.Title} (intro)"] = JsonSerializer.Serialize(c.Intro);
            if (c.Outro.Count > 0) result[$"{c.Title} (outro)"] = JsonSerializer.Serialize(c.Outro);
            foreach (var i in c.Items.Where(i => !i.IsGroup)) result[i.Name] = JsonSerializer.Serialize((object[])[i.Facts, i.Blocks]);
        }
        foreach (var m in book?.Maps ?? [])
        {
            var name = result.ContainsKey($"{m.Name} (map)") ? $"{m.Name} (map {m.Id})" : $"{m.Name} (map)";
            result[name] = JsonSerializer.Serialize(m with { Markers = [] }); // where a group is goes out by itself
        }
        return result;
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(output, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text, Utf8);
    }

    private void Copy(string from, string to)
    {
        var full = Path.Combine(output, to);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.Copy(from, full, true);
    }

    private static string Page(string text) =>
        $"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>Not here</title><body style=\"font:18px system-ui;margin:20vh auto;max-width:30ch;text-align:center\">{text}</body></html>\n";

    /// <summary>A link nobody can guess: 100 random bits, in letters and digits that can't be mistaken for each other.</summary>
    public static string NewLink() => string.Concat(RandomNumberGenerator.GetItems<char>("abcdefghjkmnpqrstuvwxyz23456789", 20));

    [GeneratedRegex(@"\]\(#([^)]+)\)")] private static partial Regex AnchorPattern();
}
