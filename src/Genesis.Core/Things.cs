using System.Text.Json;
using System.Text.Json.Nodes;

namespace Genesis.Core;

/// <summary>
/// Maps, pins, story beats and chapters written as small articles, so a group's version of one is kept, combined and compared
/// exactly like an article. Their ids start with "map/", "pin/", "beat/" and "chapters/".
/// </summary>
public static class Things
{
    public static bool Is(string id) => Kind(id) is "map" or "pin" or "beat" or "chapters";
    public static string Kind(string id) => id[..Math.Max(0, id.IndexOf('/'))];
    public static string Bare(string id) => id[(id.IndexOf('/') + 1)..];
    public static string BeatKey(string id) => "beat/" + id;

    public static Article From(WorldMap m) => Make(m.Key, m.Name, m.KnownToAll, "", ("picture", JsonSerializer.SerializeToNode(m.Picture, WorldStore.BeatJson)));

    public static Article From(MapPin p, string map) => Make(p.Key, p.Name, p.KnownToAll, p.Note, ("map", map), ("place", new JsonArray(p.X, p.Y)), ("size", p.Size), ("color", p.Color), ("article", p.Article));

    public static Article From(Beat b) => Make(BeatKey(b.Id), b.Name, false, b.Note ?? "", ("place", b.Place), ("reveals", new JsonArray([.. b.Reveals.Select(r => JsonValue.Create(r.Part is null ? r.Article : $"{r.Article}#{r.Part}"))])));

    public static Article From(string slug, string title, ChapterEdges c) => Make("chapters/" + slug, title, c.Article.KnownToAll, Body(c.Intro, c.Outro));

    public static string Body(string intro, string outro) => $"# Intro\n\n{intro.Trim()}\n\n# Outro\n\n{outro.Trim()}";

    /// <param name="was">The same map in the base, if it has it.</param>
    public static WorldMap? ToMap(Article a, IReadOnlyList<MapPin> pins) =>
        Field(a, "picture") is { } p && p.Deserialize<MapPicture>(WorldStore.BeatJson) is { File: not null, Copy: not null } picture ? new(Bare(a.Id), a.Name, picture, a.KnownToAll, pins) : null;

    public static MapPin ToPin(Article a, MapPin? was)
    {
        var place = Field(a, "place") as JsonArray;
        double At(int i) => place is { Count: 2 } && double.TryParse(place[i]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0.5;
        return new(Bare(a.Id), a.Name, a.Body, At(0), At(1), a.Text("size") ?? "medium", a.Text("color") ?? "#c0392b", a.Text("article"), was?.Group, a.KnownToAll);
    }

    public static Beat ToBeat(Article a) => new(Bare(a.Id), a.Name, a.Text("place"), a.Body.Length > 0 ? a.Body : null,
        [.. a.List("reveals").Select(r => r.Split('#', 2)).Select(r => new RevealItem(r[0], r.Length > 1 ? r[1] : null))]);

    public static string? MapOf(Article pin) => pin.Text("map");

    /// <summary>A field as the DM would say it, one line for each thing in it.</summary>
    internal static IReadOnlyList<string> Say(World world, string key, JsonNode? value)
    {
        string Name(string id) => id.Split('#') is var p && world.ById(p[0]) is { } a ? p.Length > 1 ? $"One DM-only part of {a.Name}" : a.Name : "Something deleted";
        if (value is null || value.ToString().Length == 0) return [];
        return key switch
        {
            "place" when value is JsonArray { Count: 2 } at => [$"{Percent(at[0])} across, {Percent(at[1])} down"],
            "place" or "article" => [Name(value.ToString())],
            "reveals" when value is JsonArray all => [.. all.Select(x => Name(x?.ToString() ?? ""))],
            "picture" => [$"{value["width"]} by {value["height"]} pixels ({value["file"]?.ToString()[..6]})"],
            "map" => [world.Maps.FirstOrDefault(m => m.Id == value.ToString())?.Name ?? "A deleted map"],
            "color" => [Colors.GetValueOrDefault(value.ToString(), value.ToString())],
            _ => [value.ToString()],
        };
        static string Percent(JsonNode? n) => double.TryParse(n?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var v) ? $"{Math.Round(v * 100)}%" : "?";
    }

    internal static string Label(string kind, string key) => (kind, key) switch
    {
        ("beat", "place") => "Happens in", ("beat", "reveals") => "Reveals", ("pin", "article") => "Linked article", ("pin", "place") => "Where it is",
        _ => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' '),
    };

    // The names on the pin form.
    private static readonly Dictionary<string, string> Colors = new()
        { ["#c0392b"] = "Red", ["#d9822b"] = "Orange", ["#e3b505"] = "Yellow", ["#2e8b57"] = "Green", ["#2471a3"] = "Blue", ["#7d3c98"] = "Purple", ["#f4f1ea"] = "White", ["#2b2838"] = "Black" };

    private static JsonNode? Field(Article a, string key) => a.Fields.FirstOrDefault(f => f.Key == key).Value;

    // Read back from its own text, so the same thing always looks the same however it was made.
    private static Article Make(string id, string name, bool all, string body, params (string Key, JsonNode? Value)[] fields)
    {
        var a = Article.Create(id, name, Kind(id) == "chapters" ? "chapter" : Kind(id));
        a.KnownToAll = all;
        return Normal(Article.From(id, a.Fields.Concat(fields.Where(f => f.Value is not null).Select(f => KeyValuePair.Create(f.Key, f.Value))), body));
    }

    internal static Article Normal(Article a) => Article.Parse(a.Id, a.Serialize());
}
