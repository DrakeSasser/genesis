using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <param name="Id">Its folder's name.</param>
/// <param name="Folder">Where it is, from the app's folder.</param>
/// <param name="PlayerPage">Whether players have a page of their own to read. If not, it is run from the DM's screen.</param>
/// <param name="Site">True once its page has been published or connected to Cloudflare, so it can't simply be put away again.</param>
public sealed record WorldInfo(string Id, string Title, string Folder, int Articles, bool PlayerPage, bool Site);

/// <summary>
/// The worlds on this computer: the main one in `world`, and any others in `worlds`. One is open at a time.
/// The DM's books and the rules aren't in any of them, so they all share those.
/// </summary>
/// <param name="main">The main world's folder.</param>
/// <param name="others">The folder the other worlds are in. It may not exist yet.</param>
public sealed partial class Worlds(string main, string others)
{
    /// <summary>The main world's id. No other world can have it.</summary>
    public const string Main = "world";
    // connect-cloudflare.cmd reads this too, to connect the world that's open.
    private string OpenPath => Path.Combine(others, "open.txt");

    /// <summary>The world to open. The main one, if the last one that was open has gone.</summary>
    public string Open
    {
        get
        {
            var id = File.Exists(OpenPath) ? File.ReadAllText(OpenPath).Trim() : "";
            return Exists(id) ? id : Main;
        }
    }

    public string FolderOf(string id) => id == Main ? main : Path.Combine(others, id);
    /// <summary>Where a world's player pages are made. Each has its own place, so publishing one can't replace another's.</summary>
    public string PublishFolderOf(string id, string mains) => id == Main ? mains : Path.Combine(others, ".publish", id);

    public IReadOnlyList<WorldInfo> List()
    {
        var ids = Directory.Exists(others) ? Directory.EnumerateDirectories(others).Select(d => Path.GetFileName(d)!).Where(Exists).Order(StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();
        return [.. ids.Prepend(Main).Select(id =>
        {
            var store = new WorldStore(FolderOf(id));
            var articles = Path.Combine(FolderOf(id), "articles");
            return new WorldInfo(id, store.Title(), id == Main ? "world" : "worlds/" + id,
                Directory.Exists(articles) ? Directory.EnumerateFiles(articles, "*.md", SearchOption.AllDirectories).Count() : 0, store.PlayerPage, store.HasSite);
        })];
    }

    public void Use(string id)
    {
        if (id != Main && !Exists(id)) throw new InvalidEditException("That world isn't here any more.");
        if (id == Main) { File.Delete(OpenPath); return; }
        File.WriteAllText(OpenPath, id + "\r\n"); // Windows line ends, because a .cmd reads it
    }

    /// <summary>Makes an empty world with one chapter to write in, and no player page. Returns its id.</summary>
    public string Create(string title)
    {
        title = WorldStore.CheckTitle(title);
        if (List().Any(w => string.Equals(w.Title, title, StringComparison.OrdinalIgnoreCase))) throw new InvalidEditException($"There is already a world called \"{title}\".");
        var slug = World.Slug(title);
        if (slug.Length > 40) slug = slug[..40].TrimEnd('-');
        if (slug.Length == 0 || slug == Main || WorldStore.IsTaken(slug)) slug = (slug + "-book").TrimStart('-');
        var id = slug;
        for (var n = 2; Directory.Exists(FolderOf(id)); n++) id = $"{slug}-{n}";
        var folder = Directory.CreateDirectory(FolderOf(id)).FullName;
        File.WriteAllText(Path.Combine(folder, "outline.txt"), "# The Adventure\n");
        new WorldStore(folder).SetUp(title);
        return id;
    }

    // A folder that came from somewhere else, such as a clone of a world's own repo, may have capitals or spaces.
    private bool Exists(string id) => IdPattern().IsMatch(id) && !string.Equals(id, Main, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(others, id, "world.json"));

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 _-]*$")]
    private static partial Regex IdPattern();
}

public sealed partial class WorldStore
{
    /// <summary>Whether players have a page of their own. A world has one unless it says otherwise, and the ones made in Settings do.</summary>
    public bool PlayerPage => HasSite || (Settings()?.PlayerPage ?? true);
    /// <summary>True if anything was ever published from here, or it is connected to Cloudflare.</summary>
    public bool HasSite => HasSnapshot || File.Exists(Path.Combine(root, "site.json"));
    public string Folder => root;

    /// <summary>The title, or the folder's name if the file can't be read.</summary>
    public string Title() { try { return ReadTitle(); } catch (JsonException) { return Path.GetFileName(root); } }

    internal static string CheckTitle(string title)
    {
        title = title.Trim();
        return title.Length is > 0 and <= 80 && !title.Any(char.IsControl) ? title : throw new InvalidEditException("Give the world a name of up to 80 letters.");
    }

    internal static bool IsTaken(string slug) => TakenTypes.Contains(slug);

    internal void SetUp(string title)
    {
        Directory.CreateDirectory(ArticlesDir);
        Change(f => { f["title"] = title; f["playerPage"] = false; });
    }

    /// <summary>Changes what the book is called. Its folder keeps its name, because other things go by it.</summary>
    public void Rename(string title) { title = CheckTitle(title); Change(f => f["title"] = title); }

    public void UsePlayerPage(bool on)
    {
        if (!on && HasSite) throw new InvalidEditException("Players already have this world's page, so it can't be put away here.");
        Change(f => f["playerPage"] = on);
    }

    private WorldFile? Settings() { try { return File.Exists(WorldPath) ? JsonSerializer.Deserialize<WorldFile>(File.ReadAllText(WorldPath), Json) : null; } catch (JsonException) { return null; } }

    private void Change(Action<JsonObject> change)
    {
        lock (_lock)
        {
            var file = File.Exists(WorldPath) ? JsonNode.Parse(File.ReadAllText(WorldPath))!.AsObject() : new JsonObject { ["title"] = ReadTitle() };
            change(file);
            Write(WorldPath, file.ToJsonString(Json) + "\n");
        }
    }
}
