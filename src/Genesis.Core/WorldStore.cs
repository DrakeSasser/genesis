using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Genesis.Core;

public sealed class ConflictException(string message) : Exception(message);
public sealed class InvalidEditException(string message) : Exception(message);

/// <summary>
/// Reads and writes the world folder. The files are the only copy, so they are read fresh for every
/// request: an edit made in another editor, or by git, shows up on the next load.
/// </summary>
/// <param name="sources">What the DM's books can say about where things come from.</param>
/// <param name="published">True for a published copy, which keeps the sources it was published with.</param>
/// <param name="live">For a published copy: the world it is of, whose settings it follows.</param>
public sealed partial class WorldStore(string root, ISources? sources = null, bool published = false, RuleBook? rules = null, string? live = null)
{
    public static readonly string[] Types =
        ["place", "person", "faction", "species", "term", "plot", "scene", "event", "deity", "item", "monster", "homebrew", "session", "overview"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly Lock _lock = new();

    private string ArticlesDir => Path.Combine(root, "articles");
    private string ChaptersDir => Path.Combine(root, "chapters");
    private string RulesPath => Path.Combine(live ?? root, "rules.json");
    private string OutlinePath => Path.Combine(root, "outline.txt");
    public string ImagesDir => Path.Combine(root, "images");

    private sealed record WorldFile(string Title);
    private sealed record GroupFile(string Id, string Name, string[] Articles, string[] Parts, string? Link = null, Learned[]? Learned = null, string[]? Pending = null, Reached[]? Reached = null, string? Key = null, Dictionary<string, Spot>? Markers = null);

    public World Load()
    {
        lock (_lock)
        {
            if (!Directory.Exists(ArticlesDir)) throw new DirectoryNotFoundException($"No articles folder in {Path.GetFullPath(root)}");
            var articles = Directory.EnumerateFiles(ArticlesDir, "*.md", SearchOption.AllDirectories)
                .Select(f => Article.Parse(IdOf(f), File.ReadAllText(f))).OrderBy(a => a.Id, StringComparer.Ordinal).ToList();
            var chapters = Directory.Exists(ChaptersDir)
                ? Directory.EnumerateFiles(ChaptersDir, "*.md").ToDictionary(f => Path.GetFileNameWithoutExtension(f), ReadChapter) : [];
            var groups = File.Exists(GroupsPath) ? JsonSerializer.Deserialize<GroupFile[]>(File.ReadAllText(GroupsPath), Json)! : [];
            var images = Directory.Exists(ImagesDir) ? Directory.EnumerateFiles(ImagesDir).Select(f => Path.GetFileName(f)!).ToHashSet() : [];
            var world = new World(articles, Outline.Parse(ReadOutline().Text), chapters,
                [.. groups.Select(g => new Reader(g.Id, g.Name, false, g.Articles.Concat(g.Pending ?? []).ToHashSet(), g.Parts.ToHashSet(), g.Link ?? "")
                    { Key = g.Key ?? g.Id, Learned = g.Learned ?? [], Reached = g.Reached ?? [], Markers = g.Markers ?? [], Pending = (g.Pending ?? []).Except(g.Articles).ToHashSet() })], images, ReadTitle());
            world.Beats = ReadBeats(world);
            world.Maps = ReadMaps();
            world.Versions = ReadVersions();
            (world.Rules, world.RuleSharing) = (rules, RuleSharing);
            if (sources is not null) world.Shared = sources.Shared;
            world.Sources = published ? ReadSources() : sources?.Find(world.SourceNames()) ?? world.Sources;
            return world;
        }
    }

    public RuleBook? Rules => rules;

    /// <summary>Which of the free rules players can look up. It applies at once, without publishing.</summary>
    public RuleSharing RuleSharing
    {
        get => File.Exists(RulesPath) ? JsonSerializer.Deserialize<RuleSharing>(File.ReadAllText(RulesPath), Json) ?? new() : new();
        set { lock (_lock) Write(RulesPath, JsonSerializer.Serialize(value, Json) + "\n"); }
    }

    /// <summary>Gives every group its own unguessable link and its key, once.</summary>
    public void EnsureLinks()
    {
        lock (_lock)
        {
            if (!File.Exists(GroupsPath)) return;
            var groups = JsonNode.Parse(File.ReadAllText(GroupsPath))!.AsArray();
            var changed = false;
            foreach (var g in groups.OfType<JsonObject>())
                if (g["link"]?.ToString() is not { } link || !LinkPattern().IsMatch(link)) { g["link"] = Publisher.NewLink(); changed = true; }
            foreach (var g in groups.OfType<JsonObject>().Where(g => g["key"] is null)) { g["key"] = Publisher.NewLink(); changed = true; }
            if (changed) Write(GroupsPath, groups.ToJsonString(Json) + "\n");
        }
    }

    private string ReadTitle()
    {
        var path = Path.Combine(root, "world.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<WorldFile>(File.ReadAllText(path), Json)!.Title : "Untitled world";
    }

    /// <param name="reference">Null leaves it as it is. Empty removes it.</param>
    public Article SaveArticle(string id, string name, string type, bool knownToAll, string body, string version, string? reference = null, bool? showReference = null)
    {
        lock (_lock)
        {
            var world = Load();
            var article = world.ById(id) ?? throw new KeyNotFoundException(id);
            CheckVersion(article.Version, version);
            name = CheckName(name, world, article);
            if (name != article.Name) CheckAgainstVersions(name, world, article);
            CheckType(type);
            var old = article.Name;
            (article.Type, article.KnownToAll, article.Body) = (type, knownToAll, Blocks.AddMissingIds(body));
            if (reference is not null) article.Reference = reference;
            if (showReference is { } shown) article.ShowReference = shown;
            if (name != old)
            {
                article.Name = name;
                article.Body = RenameLinks(article.Body, old, name);
            }
            Write(PathOf(id), article.Serialize());
            if (name != old)
            {
                foreach (var a in world.Articles.Where(a => a.Id != id)) RewriteLinks(a, PathOf(a.Id), old, name);
                if (Directory.Exists(ChaptersDir))
                    foreach (var f in Directory.EnumerateFiles(ChaptersDir, "*.md")) RewriteLinks(Article.Parse(f, File.ReadAllText(f)), f, old, name);
                Write(OutlinePath, Outline.Rename(ReadOutline().Text, old, name));
                RenameInVersions(old, name);
                if (world.Maps.Count > 0) WriteMaps([.. world.Maps.Select(m => m with { Pins = [.. m.Pins.Select(p => p with { Note = RenameLinks(p.Note, old, name) })] })]);
            }
            return Article.Parse(id, File.ReadAllText(PathOf(id)));
        }
    }

    public Article CreateArticle(string name, string type, string? after, string? chapter, bool knownToAll = false)
    {
        lock (_lock)
        {
            var world = Load();
            name = CheckName(name, world, null);
            CheckAgainstVersions(name, world, null);
            CheckType(type);
            var slug = World.Slug(name);
            if (slug.Length == 0) throw new InvalidEditException("The name needs at least one letter or number.");
            var id = NewArticleId(world, type, slug);
            var article = Article.Create(id, name, type);
            article.KnownToAll = knownToAll;
            Write(PathOf(id), article.Serialize());
            Write(OutlinePath, Outline.Insert(ReadOutline().Text, name, after, chapter));
            return Article.Parse(id, File.ReadAllText(PathOf(id)));
        }
    }

    /// <summary>Saves a chapter's intro and outro. The file is created the first time one is written.</summary>
    public ChapterEdges SaveChapter(string slug, string intro, string outro, bool knownToAll, string version)
    {
        lock (_lock)
        {
            var world = Load();
            var title = world.Outline.FirstOrDefault(c => World.Slug(c.Title) == slug)?.Title ?? throw new KeyNotFoundException(slug);
            var article = world.Chapter(slug).Article;
            CheckVersion(article.Version, version);
            (article.Name, article.KnownToAll) = (title, knownToAll);
            article.Body = Things.Body(Blocks.AddMissingIds(intro), Blocks.AddMissingIds(outro));
            var path = Path.Combine(ChaptersDir, slug + ".md");
            Write(path, article.Serialize());
            return ReadChapter(path);
        }
    }

    public (string Text, string Version) ReadOutline()
    {
        var text = File.Exists(OutlinePath) ? File.ReadAllText(OutlinePath) : "";
        return (text.ReplaceLineEndings("\n"), Article.Hash(text));
    }

    public (string Text, string Version) SaveOutline(string text, string version)
    {
        lock (_lock)
        {
            var before = ReadOutline();
            CheckVersion(before.Version, version);
            var (old, now) = (Outline.Parse(before.Text), Outline.Parse(text));
            foreach (var g in now.GroupBy(c => World.Slug(c.Title)).Where(g => g.Count() > 1 || g.Key.Length == 0))
                throw new InvalidEditException($"Chapter titles must be different from each other: {g.First().Title}");
            Write(OutlinePath, text.ReplaceLineEndings("\n").TrimEnd() + "\n");
            // A retitled chapter keeps its intro and outro.
            if (old.Count == now.Count)
                foreach (var (a, b) in old.Zip(now).Select(p => (World.Slug(p.First.Title), World.Slug(p.Second.Title))).Where(p => p.Item1 != p.Item2))
                {
                    var (from, to) = (Path.Combine(ChaptersDir, a + ".md"), Path.Combine(ChaptersDir, b + ".md"));
                    if (File.Exists(from) && !File.Exists(to) && now.All(c => World.Slug(c.Title) != a)) File.Move(from, to);
                }
            if (old.Count == now.Count)
                foreach (var (a, b) in old.Zip(now).Where(p => p.First.Title != p.Second.Title && now.All(c => c.Title != p.First.Title))) RetitleInVersions(a.Title, b.Title);
            return ReadOutline();
        }
    }

    private static ChapterEdges ReadChapter(string path) => World.Edges(Article.Parse("chapters/" + Path.GetFileNameWithoutExtension(path), File.ReadAllText(path)));

    private static void RewriteLinks(Article a, string path, string from, string to)
    {
        var body = RenameLinks(a.Body, from, to);
        if (body == a.Body) return;
        a.Body = body;
        Write(path, a.Serialize());
    }

    internal static string RenameLinks(string body, string from, string to) =>
        Regex.Replace(body, $@"\[\[{Regex.Escape(from)}(?=\]\]|\|)", _ => "[[" + to);

    private static string CheckName(string name, World world, Article? self)
    {
        name = name.Trim();
        if (name.Length is 0 or > 120) throw new InvalidEditException("Give the article a name of up to 120 characters.");
        if (name.IndexOfAny(['[', ']', '|', '\n', '\r', '{', '}']) >= 0 || name.StartsWith("# ") || name.StartsWith("= "))
            throw new InvalidEditException("Names can't contain [ ] { } or |, or start with # or =.");
        if (world.Find(name) is { } other && other.Id != self?.Id) throw new InvalidEditException($"\"{other.Name}\" already uses that name.");
        return name;
    }

    private static void CheckType(string type)
    {
        if (!Types.Contains(type)) throw new InvalidEditException($"Unknown article type: {type}");
    }

    private static void CheckVersion(string current, string given)
    {
        if (current != given) throw new ConflictException("This was changed somewhere else since you opened it.");
    }

    private string IdOf(string path) => Path.ChangeExtension(Path.GetRelativePath(ArticlesDir, path), null).Replace('\\', '/');
    private string PathOf(string id) => Path.Combine(ArticlesDir, id.Replace('/', Path.DirectorySeparatorChar) + ".md");

    // Written beside the target and then swapped in, so a crash never leaves half a file.
    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, Utf8);
        File.Move(temp, path, true);
    }

    [GeneratedRegex("^[a-z0-9]{16,40}$")] private static partial Regex LinkPattern();
}
