using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>One small article: a few fields at the top of a markdown file, then the text.</summary>
public sealed partial class Article
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly List<KeyValuePair<string, JsonNode?>> _fields;

    private Article(string id, List<KeyValuePair<string, JsonNode?>> fields, string body, string version)
    {
        Id = id;
        _fields = fields;
        Body = body;
        Version = version;
    }

    /// <summary>Path below the articles folder without the extension, such as "person/captain-vey".</summary>
    public string Id { get; }

    /// <summary>Hash of the file as it was read. Used to notice edits made elsewhere.</summary>
    public string Version { get; }

    public string Body { get; set; }

    public string Name { get => Text("name") ?? Id; set => Set("name", value); }
    public string Type { get => Text("type") ?? "note"; set => Set("type", value); }

    /// <summary>True only when every group knows this from the start. Anything unclear counts as hidden.</summary>
    public bool KnownToAll { get => Text("visibility") == "players"; set => Set("visibility", value ? "players" : "dm"); }

    /// <summary>The entry in the DM's own books that this is, by name. Players never get the name.</summary>
    public string? Reference
    {
        get => Text("reference") is { Length: > 0 } r ? r : null;
        set { if (string.IsNullOrWhiteSpace(value)) _fields.RemoveAll(f => f.Key is "reference" or "show_reference"); else Set("reference", value.Trim()); }
    }

    /// <summary>True when players may see which book the reference is in.</summary>
    public bool ShowReference
    {
        get => Field("show_reference")?.ToString() == "true";
        set { _fields.RemoveAll(f => f.Key == "show_reference"); if (value && Reference is not null) _fields.Add(new("show_reference", JsonValue.Create(true))); }
    }

    /// <summary>True when the name alone is a spoiler.</summary>
    public bool SecretName => Field("secret_name")?.ToString() == "true";

    public IReadOnlyList<string> Aliases => List("aliases");

    public IReadOnlyList<string> List(string key) =>
        Field(key) is JsonArray a ? [.. a.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0)] : [];

    public int WordCount => WordPattern().Count(FencePattern().Replace(Body, ""));

    public string? Text(string key) => Field(key) is JsonValue v ? v.ToString() : null;

    private JsonNode? Field(string key) => _fields.FirstOrDefault(f => f.Key == key).Value;

    private void Set(string key, string value)
    {
        var i = _fields.FindIndex(f => f.Key == key);
        var field = KeyValuePair.Create(key, (JsonNode?)JsonValue.Create(value));
        if (i >= 0) _fields[i] = field; else _fields.Add(field);
    }

    internal IReadOnlyList<KeyValuePair<string, JsonNode?>> Fields => _fields;
    internal static Article From(string id, IEnumerable<KeyValuePair<string, JsonNode?>> fields, string body, string version = "") => new(id, [.. fields], body, version);
    internal Article Copy() => new(Id, [.. _fields], Body, Version);

    public static Article Create(string id, string name, string type) =>
        new(id, [], "", "") { Name = name, Type = type, KnownToAll = false };

    public static Article Parse(string id, string text)
    {
        var version = Hash(text);
        text = text.ReplaceLineEndings("\n");
        var fields = new List<KeyValuePair<string, JsonNode?>>();
        var m = FrontMatterPattern().Match(text);
        if (!m.Success) return new Article(id, fields, text.Trim(), version);
        foreach (Match f in FieldPattern().Matches(m.Groups[1].Value))
            fields.Add(KeyValuePair.Create(f.Groups[1].Value, ParseValue(f.Groups[2].Value.Trim())));
        return new Article(id, fields, text[m.Length..].Trim(), version);
    }

    public string Serialize()
    {
        var sb = new StringBuilder("---\n");
        foreach (var (key, value) in _fields) sb.Append(key).Append(": ").Append(value?.ToJsonString(Json).Replace("\",\"", "\", \"") ?? "null").Append('\n');
        return sb.Append("---\n\n").Append(Body.ReplaceLineEndings("\n").Trim()).Append('\n').ToString();
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    // Values are JSON, but plain text typed by hand (name: Captain Vey) is accepted too.
    private static JsonNode? ParseValue(string raw)
    {
        try { return JsonNode.Parse(raw); }
        catch (JsonException) { return JsonValue.Create(raw); }
    }

    [GeneratedRegex(@"\A\uFEFF?---\n(.*?)^---[ \t]*(?:\n|\z)", RegexOptions.Singleline | RegexOptions.Multiline)] private static partial Regex FrontMatterPattern();
    [GeneratedRegex(@"^(\w+):(.*)$", RegexOptions.Multiline)] private static partial Regex FieldPattern();
    [GeneratedRegex(@"[\w'’]+")] private static partial Regex WordPattern();
    [GeneratedRegex(@"^:::.*$|!\[\[.*?\]\]", RegexOptions.Multiline)] private static partial Regex FencePattern();
}
