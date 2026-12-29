using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>A place on a map, as a part of its width and height from 0 to 1, so it survives a new picture of a different size.</summary>
public sealed record Spot(double X, double Y);

/// <param name="File">What the DM uploaded.</param>
/// <param name="Copy">What players get: a flattened picture for a still one, so nothing hidden in the file goes with it.</param>
/// <param name="Still">One frame of a moving picture, for people who don't want movement.</param>
public sealed record MapPicture(string File, string Copy, string? Still, int Width, int Height);

/// <param name="Article">The article it is about.</param>
/// <param name="Group">Set when the pin is about one group only. No other group ever gets it.</param>
/// <param name="KnownToAll">Every group that has the map sees it.</param>
public sealed record MapPin(string Id, string Name, string Note, double X, double Y, string Size, string Color, string? Article, string? Group, bool KnownToAll)
{
    /// <summary>What a group's knowledge of it is kept under, beside the articles it knows.</summary>
    public string Key => "pin/" + Id;
}

public sealed record WorldMap(string Id, string Name, MapPicture Picture, bool KnownToAll, IReadOnlyList<MapPin> Pins)
{
    public string Key => "map/" + Id;
}

/// <summary>What the DM fills in for a pin.</summary>
public sealed record PinEdit(string Name, string Note, double X, double Y, string Size, string Color, string? Article, string? Group, bool KnownToAll);

/// <param name="Anchor">The heading of the article it is about, if this reader has it.</param>
/// <param name="KnownBy">For the DM: ids of the groups that can see it. Waiting is the ones that get it at the next publish.</param>
/// <param name="Version">For the DM, in a group's version: "changed" or "own", if it isn't the base's. VersionsOf is the groups that changed it, in the base.</param>
public sealed record BookPin(string Id, string Name, double X, double Y, string Size, string Color, IReadOnlyList<BookBlock> Note, string? Anchor, string? AnchorName,
    PinEdit? Edit = null, IReadOnlyList<string>? KnownBy = null, IReadOnlyList<string>? Waiting = null, string? Version = null, int? Conflicts = null, IReadOnlyList<string>? VersionsOf = null);

public sealed record BookMarker(string Group, string Name, double X, double Y);

public sealed record BookMap(string Id, string Name, string File, string? Still, int Width, int Height, IReadOnlyList<BookPin> Pins, IReadOnlyList<BookMarker> Markers,
    bool KnownToAll = false, IReadOnlyList<string>? KnownBy = null, IReadOnlyList<string>? Waiting = null, MapPicture? Picture = null, string? Version = null, int? Conflicts = null, IReadOnlyList<string>? VersionsOf = null);

public static partial class Maps
{
    /// <summary>What a group may see. A pin needs its map, and one that belongs to another group is never shown.</summary>
    public static bool Sees(Reader r, WorldMap m) => r.IsDm || m.KnownToAll || r.Articles.Contains(m.Key);
    public static bool Sees(Reader r, WorldMap m, MapPin p) =>
        r.IsDm || Sees(r, m) && (p.Group is null ? p.KnownToAll || r.Articles.Contains(p.Key) : p.Group == r.Id && r.Articles.Contains(p.Key));

    internal static bool IsFile(string name) => FilePattern().IsMatch(name);
    [GeneratedRegex(@"^[0-9a-f]{20}\.(png|jpg|gif|webp|avif|bmp|svg|mp4|webm)$")] private static partial Regex FilePattern();

    /// <summary>The kind of picture or video, from its first bytes. A file's own name proves nothing.</summary>
    public static string? Kind(ReadOnlySpan<byte> b)
    {
        static bool At(ReadOnlySpan<byte> b, int at, string s) => b.Length >= at + s.Length && b.Slice(at, s.Length).SequenceEqual(Encoding.Latin1.GetBytes(s));
        if (At(b, 0, "\x89PNG")) return "png";
        if (b.Length > 2 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpg";
        if (At(b, 0, "GIF8")) return "gif";
        if (At(b, 0, "RIFF") && At(b, 8, "WEBP")) return "webp";
        if (At(b, 0, "BM")) return "bmp";
        if (At(b, 4, "ftyp")) return At(b, 8, "avif") || At(b, 8, "avis") ? "avif" : At(b, 8, "heic") || At(b, 8, "heix") || At(b, 8, "mif1") ? null : "mp4";
        if (b.Length > 3 && b[0] == 0x1A && b[1] == 0x45 && b[2] == 0xDF && b[3] == 0xA3) return "webm";
        var text = Encoding.UTF8.GetString(b).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return text.StartsWith('<') && text.Contains("<svg", StringComparison.OrdinalIgnoreCase) ? "svg" : null;
    }

    public static string ContentType(string file) => Path.GetExtension(file) switch
    {
        ".jpg" => "image/jpeg", ".svg" => "image/svg+xml", ".mp4" => "video/mp4", ".webm" => "video/webm", var e => "image/" + e.TrimStart('.'),
    };
}

/// <summary>Maps and their pins, kept in maps.json. The pictures are in maps/, named by what is in them, so one is never changed in place.</summary>
public sealed partial class WorldStore
{
    /// <summary>GitHub refuses larger files, and the world folder is meant to be kept there.</summary>
    public const long LargestMapFile = 95 * 1024 * 1024;

    private string MapsPath => Path.Combine(root, "maps.json");
    public string MapsDir => Path.Combine(root, "maps");

    internal IReadOnlyList<WorldMap> ReadMaps() => File.Exists(MapsPath) ? JsonSerializer.Deserialize<List<WorldMap>>(File.ReadAllText(MapsPath), BeatJson)! : [];
    private void WriteMaps(IReadOnlyList<WorldMap> maps) => Write(MapsPath, JsonSerializer.Serialize(maps, BeatJson) + "\n");

    /// <summary>Keeps an uploaded picture or video, and gives back its name.</summary>
    public async Task<string> KeepMapFile(Stream from, CancellationToken stop)
    {
        Directory.CreateDirectory(MapsDir);
        var temp = Path.Combine(MapsDir, Guid.NewGuid().ToString("n") + ".tmp");
        try
        {
            string? kind;
            byte[] hash;
            using (var to = File.Create(temp))
            {
                using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[128 * 1024];
                var start = new MemoryStream();
                long size = 0;
                for (int n; (n = await from.ReadAsync(buffer, stop)) > 0;)
                {
                    if ((size += n) > LargestMapFile) throw new InvalidEditException("That file is over 95 MB. Export a smaller one.");
                    if (start.Length < 4096) start.Write(buffer, 0, (int)Math.Min(n, 4096 - start.Length));
                    sum.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n), stop);
                }
                kind = Maps.Kind(start.ToArray());
                hash = sum.GetHashAndReset();
            }
            if (kind is null) throw new InvalidEditException("That isn't a picture or video Genesis can use.");
            var name = $"{Convert.ToHexStringLower(hash)[..20]}.{kind}";
            File.Move(temp, Path.Combine(MapsDir, name), true);
            return name;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public string AddMap(string name, MapPicture picture, bool knownToAll) => EditMaps(maps =>
    {
        var id = NewId("m-", maps.Select(m => m.Id));
        maps.Add(new(id, CheckMapName(name), CheckPicture(picture), knownToAll, []));
        return id;
    });

    /// <summary>Pins keep their places when the picture is replaced.</summary>
    public void UpdateMap(string id, string name, MapPicture picture, bool knownToAll) =>
        EditMaps(maps => Change(maps, id, m => m with { Name = CheckMapName(name), Picture = CheckPicture(picture), KnownToAll = knownToAll }));

    public void DeleteMap(string id)
    {
        DeleteItem("map/" + id);
    }

    public string AddPin(string mapId, PinEdit pin) => EditMaps(maps =>
    {
        var id = NewId("p-", maps.SelectMany(m => m.Pins).Select(p => p.Id));
        Change(maps, mapId, m => m with { Pins = [.. m.Pins, CheckPin(id, pin)] });
        return id;
    });

    public void UpdatePin(string mapId, string id, PinEdit pin)
    {
        lock (_lock)
        {
            var before = EditMaps(maps =>
            {
                var old = maps.FirstOrDefault(m => m.Id == mapId)?.Pins.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException(id);
                Change(maps, mapId, m => m with { Pins = [.. m.Pins.Select(p => p.Id == id ? CheckPin(id, pin) : p)] });
                return old;
            });
            // Given to another group, it starts again as the DM's alone.
            if (before.Group != pin.Group && pin.Group is not null) ForgetEverywhere([before.Key]);
        }
    }

    public void DeletePin(string mapId, string id)
    {
        if (ReadMaps().FirstOrDefault(m => m.Id == mapId)?.Pins.Any(p => p.Id == id) != true) throw new KeyNotFoundException(id);
        DeleteItem("pin/" + id);
    }

    /// <summary>Moves a group's marker, or takes it off the map. This is where the group is now, so it doesn't wait for a publish.</summary>
    public void SetMarker(string mapId, string groupId, Spot? at)
    {
        if (Theirs(groupId).Maps.All(m => m.Id != mapId)) throw new KeyNotFoundException(mapId);
        EditGroups(groups =>
        {
            var g = Group(groups, groupId);
            var markers = g["markers"] as JsonObject;
            if (markers is null) g["markers"] = markers = [];
            markers.Remove(mapId);
            if (at is not null) markers[mapId] = new JsonObject { ["x"] = Inside(at.X), ["y"] = Inside(at.Y) };
            return mapId;
        });
    }

    /// <summary>In a copy of the published world: brings one pin up to date, or adds a map it doesn't have yet. The rest of a map stays as published.</summary>
    internal void BringMap(World world, WorldMap live, MapPin? pin)
    {
        var maps = ReadMaps().ToList();
        var at = maps.FindIndex(m => m.Id == live.Id);
        if (at < 0) maps.Add(live);
        else if (pin is not null) maps[at] = maps[at] with { Pins = [.. maps[at].Pins.Where(p => p.Id != pin.Id), pin] };
        WriteMaps(maps);
        AddSources(world, (pin is null ? live.Pins : [pin]).SelectMany(p => Links.Shown(p.Note)));
    }

    private void ForgetEverywhere(IReadOnlyList<string> keys)
    {
        if (File.Exists(GroupsPath)) EditGroups(groups =>
        {
            foreach (var g in groups.OfType<JsonObject>()) foreach (var k in keys) Forget(g, new(k));
            return true;
        });
    }

    private T EditMaps<T>(Func<List<WorldMap>, T> edit)
    {
        lock (_lock)
        {
            var maps = ReadMaps().ToList();
            var result = edit(maps);
            WriteMaps(maps);
            Tidy(maps);
            return result;
        }
    }

    /// <summary>Deletes pictures nothing uses. Recent ones are kept, because a map is only saved after its picture is.</summary>
    private void Tidy(IReadOnlyList<WorldMap> maps)
    {
        if (!Directory.Exists(MapsDir)) return;
        var own = ReadVersions().Values.Concat(Snapshot.ReadVersions().Values).SelectMany(v => v.Extras.Values).SelectMany(o => new[] { o.Theirs, o.Start }).OfType<Article>().Select(a => Things.Kind(a.Id) == "map" ? Things.ToMap(a, []) : null).OfType<WorldMap>();
        var used = maps.Concat(Snapshot.ReadMaps()).Concat(own).SelectMany(m => new[] { m.Picture.File, m.Picture.Copy, m.Picture.Still }).ToHashSet();
        foreach (var f in Directory.EnumerateFiles(MapsDir))
            if (!used.Contains(Path.GetFileName(f)) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1) && (Maps.IsFile(Path.GetFileName(f)) || f.EndsWith(".tmp"))) File.Delete(f);
    }

    private static bool Change(List<WorldMap> maps, string id, Func<WorldMap, WorldMap> change)
    {
        var at = maps.FindIndex(m => m.Id == id);
        if (at < 0) throw new KeyNotFoundException(id);
        maps[at] = change(maps[at]);
        return true;
    }

    private static string NewId(string start, IEnumerable<string> taken)
    {
        var all = taken.ToHashSet();
        string id;
        do id = start + Guid.NewGuid().ToString("n")[..8]; while (all.Contains(id));
        return id;
    }

    private static double Inside(double v) => Math.Round(double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0.5, 5);

    private static string CheckMapName(string name) =>
        name.Trim() is { Length: > 0 and <= 120 } n ? n : throw new InvalidEditException("Give the map a name of up to 120 characters.");

    private MapPicture CheckPicture(MapPicture p)
    {
        foreach (var f in new[] { p.File, p.Copy, p.Still }.OfType<string>())
            if (!Maps.IsFile(f) || !File.Exists(Path.Combine(MapsDir, f))) throw new InvalidEditException("The picture didn't finish uploading. Choose it again.");
        if (p.Width is < 1 or > 100_000 || p.Height is < 1 or > 100_000) throw new InvalidEditException("Genesis couldn't tell how big that picture is.");
        if (Path.GetExtension(p.Copy) == ".svg") throw new InvalidEditException("Players need a flattened copy of that picture. Choose it again."); // a drawing's source can hold hidden layers
        return p;
    }

    private MapPin CheckPin(string id, PinEdit p, World? theirs = null)
    {
        var world = theirs ?? Load();
        var article = string.IsNullOrWhiteSpace(p.Article) ? null : world.ById(p.Article) ?? throw new InvalidEditException("The article it links to no longer exists.");
        var name = p.Name.Trim() is { Length: > 0 } n ? n : article?.Name ?? "";
        if (name.Length is 0 or > 120) throw new InvalidEditException("Give the pin a name of up to 120 characters.");
        var group = string.IsNullOrWhiteSpace(p.Group) ? null : p.Group;
        if (group is not null && world.Groups.All(g => g.Id != group)) throw new InvalidEditException("That group no longer exists.");
        if (p.Size is not ("small" or "medium" or "large")) throw new InvalidEditException("Pick a size for the pin.");
        if (!ColorPattern().IsMatch(p.Color)) throw new InvalidEditException("Pick a color for the pin.");
        return new(id, name, Blocks.AddMissingIds(p.Note.ReplaceLineEndings("\n").Trim()), Inside(p.X), Inside(p.Y), p.Size, p.Color.ToLowerInvariant(), article?.Id, group, group is null && p.KnownToAll);
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex ColorPattern();
}
