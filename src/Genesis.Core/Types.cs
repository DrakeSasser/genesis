using System.Text.Json;
using System.Text.Json.Nodes;

namespace Genesis.Core;

/// <param name="Used">How many articles have it, counting those that only one group has.</param>
/// <param name="BuiltIn">True for a type that every world has.</param>
public sealed record ArticleType(string Name, int Used, bool BuiltIn);

/// <summary>
/// The types an article can have. Every world has the built-in ones under the same names, so code can go by them. The DM can add others,
/// which are kept in world.json and only sort their notes.
/// An article's file stays where it is when its type changes: its folder is part of its id, which reveals, versions and comments go by.
/// </summary>
public sealed partial class WorldStore
{
    public static readonly string[] BuiltInTypes =
        ["place", "person", "faction", "species", "term", "plot", "scene", "event", "deity", "item", "monster", "homebrew", "session", "overview"];
    /// <summary>The book always writes a term with its name in the same line, however long it is.</summary>
    public const string Term = "term";
    // Folders and changes with these names mean something else to Genesis, and Windows can't make a folder with the second set.
    private static readonly HashSet<string> TakenTypes = ["map", "pin", "beat", "chapter", "chapters", "order", "con", "prn", "aux", "nul", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"com{n}", $"lpt{n}" })];

    private string WorldPath => Path.Combine(root, "world.json");

    public IReadOnlyList<ArticleType> Types()
    {
        lock (_lock)
        {
            var used = TypedFiles().GroupBy(f => f.Article.Type).ToDictionary(g => g.Key, g => g.Select(f => f.Article.Id).Distinct().Count());
            // One typed by hand in a file counts too, or that article couldn't be saved.
            return [.. BuiltInTypes.Union(AddedTypes()).Union(used.Keys.Order(StringComparer.OrdinalIgnoreCase)).Select(t => new ArticleType(t, used.GetValueOrDefault(t), BuiltInTypes.Contains(t)))];
        }
    }

    public void AddType(string name)
    {
        lock (_lock) { name = CheckTypeName(name, null); WriteTypes([.. Types().Select(t => t.Name), name]); }
    }

    public void RenameType(string name, string to)
    {
        lock (_lock)
        {
            var types = Types();
            Added(types, name);
            to = CheckTypeName(to, name);
            if (to == name) return;
            WriteTypes(types.Select(t => t.Name == name ? to : t.Name));
            Retype(name, to);
        }
    }

    /// <param name="to">What its articles become. Only needed when there are some.</param>
    public void RemoveType(string name, string? to)
    {
        lock (_lock)
        {
            var types = Types();
            var type = Added(types, name);
            if (type.Used > 0 && (to == name || types.All(t => t.Name != to))) throw new InvalidEditException($"Choose what the articles with the type \"{name}\" should be instead.");
            WriteTypes(types.Where(t => t.Name != name).Select(t => t.Name));
            if (type.Used > 0) Retype(name, to!);
        }
    }

    private static ArticleType Added(IReadOnlyList<ArticleType> types, string name)
    {
        var type = types.FirstOrDefault(t => t.Name == name) ?? throw new InvalidEditException($"There is no type called \"{name}\" any more.");
        return type.BuiltIn ? throw new InvalidEditException($"\"{name}\" is built in, so it can't be renamed or removed.") : type;
    }

    private string CheckTypeName(string name, string? self)
    {
        name = name.Trim();
        var slug = World.Slug(name);
        if (name.Length > 40 || slug.Length == 0 || name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '\''))) throw new InvalidEditException("Give the type a name of up to 40 letters and numbers. Spaces and dashes are fine.");
        if (TakenTypes.Contains(slug)) throw new InvalidEditException($"Genesis uses \"{name}\" for something else. Choose another name.");
        if (Types().FirstOrDefault(t => t.Name != self && World.Slug(t.Name) == slug) is { } same) throw new InvalidEditException($"There is already a type called \"{same.Name}\".");
        return name;
    }

    private void CheckType(string type)
    {
        if (!BuiltInTypes.Contains(type) && Types().All(t => t.Name != type)) throw new InvalidEditException($"There is no type called \"{type}\" any more. Choose another.");
    }

    private string[] AddedTypes() => (File.Exists(WorldPath) ? JsonSerializer.Deserialize<WorldFile>(File.ReadAllText(WorldPath), Json)?.Types : null) ?? [];

    private void WriteTypes(IEnumerable<string> types)
    {
        var file = File.Exists(WorldPath) ? JsonNode.Parse(File.ReadAllText(WorldPath))!.AsObject() : new JsonObject { ["title"] = ReadTitle() };
        var added = types.Except(BuiltInTypes).ToList();
        if (added.Count > 0) file["types"] = new JsonArray([.. added.Select(t => (JsonNode)JsonValue.Create(t))]); else file.Remove("types");
        Write(WorldPath, file.ToJsonString(Json) + "\n");
    }

    /// <summary>Every article file with a type in it, in the base and in groups' versions, along with the base text those started from.</summary>
    private IEnumerable<(string Path, Article Article)> TypedFiles()
    {
        var folders = new List<string> { ArticlesDir };
        if (Directory.Exists(VersionsDir)) folders.AddRange(Directory.EnumerateDirectories(VersionsDir).SelectMany(d => new[] { Path.Combine(d, "articles"), Path.Combine(d, "start") }));
        foreach (var folder in folders.Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories))
            {
                var id = Path.ChangeExtension(Path.GetRelativePath(folder, f), null).Replace('\\', '/');
                if (folder == ArticlesDir || !Things.Is(id)) yield return (f, Article.Parse(id, File.ReadAllText(f)));
            }
    }

    // All of a group's files change with the base, so a new name for a type is never something to decide about.
    private void Retype(string from, string to)
    {
        foreach (var (path, article) in TypedFiles().Where(f => f.Article.Type == from).ToList())
        {
            article.Type = to;
            Write(path, article.Serialize());
        }
        // A group whose version only differed in its type may have nothing of its own left.
        var world = Load();
        foreach (var (group, version) in world.Versions)
            foreach (var own in version.Articles.Values.Where(o => o.Start is not null && world.ById(o.Id) is { } now && SameText(o.Theirs, now))) DropVersion(group, own.Id);
    }
}
