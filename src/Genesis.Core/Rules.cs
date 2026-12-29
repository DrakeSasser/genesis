using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>One thing in the free rules. Text is markdown, and Was is its name in 2014 if that was different.</summary>
public sealed record RuleEntry(string Id, string Kind, string Name, string About, string Text, string? Was = null);
/// <summary>An entry with the edition it is from, for a player's book.</summary>
public sealed record OpenRule(string Edition, string Id, string Kind, string Name, string About, string Text);

/// <summary>What players can look up besides the rest. Both are off until the DM turns them on.</summary>
public sealed record RuleSharing(bool Monsters = false, bool Items = false)
{
    public bool Opens(string kind) => kind switch { "monster" => Monsters, "item" => Items, _ => true };
}

/// <summary>
/// The free 2014 and 2024 rules (SRD 5.1 and 5.2.1), from the rules folder. They are the same for everyone and may be published,
/// as long as the credit is shown with them. Made by tools/rules_import.py and never edited here.
/// </summary>
public sealed partial class RuleBook(string folder)
{
    public const string Standard = "2024";
    private static readonly string[] Editions = [Standard, "2014"];
    /// <summary>For a name that several things have, which one is meant. Keep in step with rules.svelte.ts.</summary>
    private static readonly string[] Order = ["condition", "rule", "spell", "class", "species", "feat", "background", "gear", "item", "monster", "feature"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record File(string Edition, string Credit, RuleEntry[] Entries);
    private sealed record Loaded(File Book, Dictionary<string, RuleEntry> Ids, ILookup<string, RuleEntry> Names, ILookup<string, RuleEntry> Was);

    private readonly Lazy<Dictionary<string, Loaded>> _books = new(() => Editions.Select(e => Path.Combine(folder, e + ".json")).Where(System.IO.File.Exists)
        .Select(f => JsonSerializer.Deserialize<File>(System.IO.File.ReadAllText(f), Json)!)
        .ToDictionary(b => b.Edition, b => new Loaded(b, b.Entries.ToDictionary(e => e.Id), b.Entries.ToLookup(e => Links.Plain(e.Name)), b.Entries.Where(e => e.Was is not null).ToLookup(e => Links.Plain(e.Was!)))));
    private readonly Dictionary<RuleSharing, Dictionary<string, string>> _files = [];

    public RuleEntry? ById(string edition, string id) => _books.Value.GetValueOrDefault(edition)?.Ids.GetValueOrDefault(id);

    /// <param name="kind">"rule" finds any kind. So does another kind, if neither edition has one by this name.</param>
    /// <param name="edition">Null looks in 2024 first, under its 2014 name as well, and then in 2014.</param>
    public (string Edition, RuleEntry Entry)? Find(string kind, string name, string? edition = null)
    {
        if (kind != "rule") return Look(e => e.Kind == kind, name, edition) ?? Look(_ => true, name, edition);
        return Look(_ => true, name, edition);
    }

    private (string Edition, RuleEntry Entry)? Look(Func<RuleEntry, bool> wanted, string name, string? edition)
    {
        var plain = Links.Plain(name);
        foreach (var e in edition is null ? Editions : [edition])
        {
            if (!_books.Value.TryGetValue(e, out var book)) continue;
            if (book.Ids.TryGetValue(name, out var exact) && wanted(exact)) return (e, exact);
            foreach (var found in new[] { book.Names[plain], book.Was[plain] })
                if (found.Where(wanted).OrderBy(x => Array.IndexOf(Order, x.Kind)).FirstOrDefault() is { } entry) return (e, entry);
        }
        return null;
    }

    /// <summary>Everything a page fetches: a list of all names, and the text in one file for each edition and kind.</summary>
    public IReadOnlyDictionary<string, string> Files(RuleSharing sharing)
    {
        lock (_files)
        {
            if (_files.TryGetValue(sharing, out var made)) return made;
            var files = new Dictionary<string, string>
            {
                ["index.json"] = JsonSerializer.Serialize(_books.Value.ToDictionary(b => b.Key, b => new
                {
                    b.Value.Book.Credit,
                    Entries = b.Value.Book.Entries.Where(e => sharing.Opens(e.Kind)).Select(e => e.Was is null ? new[] { e.Id, e.Kind, e.Name, e.About } : [e.Id, e.Kind, e.Name, e.About, e.Was]),
                }), Json),
            };
            foreach (var (edition, book) in _books.Value)
                foreach (var kind in book.Book.Entries.Where(e => sharing.Opens(e.Kind)).GroupBy(e => e.Kind))
                    files[$"{edition}-{kind.Key}.json"] = JsonSerializer.Serialize(kind.ToDictionary(e => e.Id, e => e.Text), Json);
            return _files[sharing] = files;
        }
    }

    /// <summary>What goes in a text for a link to the rules. State is only for the DM: "open" if players can open it too.</summary>
    internal static string Mark(string words, string edition, string id, string state = "") => $"{{rule: {CleanPattern().Replace(words, "")}|{edition}|{id}|{state}}}";

    /// <summary>Every rule that a player's text opens.</summary>
    internal static IEnumerable<(string Edition, string Id)> Marks(string text) => MarkPattern().Matches(text).Select(m => (m.Groups[1].Value, m.Groups[2].Value));

    [GeneratedRegex(@"[{}|\[\]]")] private static partial Regex CleanPattern();
    [GeneratedRegex(@"\{rule: [^|{}]*\|(\d{4})\|([a-z0-9-]+)\|\}")] private static partial Regex MarkPattern();
}
