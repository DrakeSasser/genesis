using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>Where something comes from: a book's name, and a page of its file.</summary>
/// <param name="Page">Counted from 1.</param>
/// <param name="Key">Set when the book was shareable. What players can open is looked up again each time, so it stops when the sharing does.</param>
public sealed record Source(string Book, int Page, string? Key = null);

/// <summary>One entry that players may open. Only ever made for a book the DM has marked as shareable.</summary>
/// <param name="Files">Pictures of the entry, in order.</param>
/// <param name="Wide">How much of the page's width it takes up, from 0 to 1, so the page can keep it big enough to read.</param>
public sealed record SharedEntry(string Key, string Name, string Kind, string Book, int Page, string Text, IReadOnlyList<string> Files, double Wide);

/// <summary>All that the player site can ask about the DM's books. It can't list them, search them or open one.</summary>
public interface ISources
{
    /// <summary>Which book each of these names is in, by <see cref="Links.Plain"/> name. Names that aren't found are left out.</summary>
    IReadOnlyDictionary<string, Source> Find(IEnumerable<string> names);

    /// <summary>Null unless the book is shareable now, and its pictures are ready.</summary>
    SharedEntry? Shared(string key);

    /// <summary>Where a picture of a shared entry is. Null for anything else.</summary>
    string? Picture(string file);
}

/// <summary>Links to the DM's books in the text of the world: [[ref:Name]], [[ref:Name|words]] and [[ref:Name|words|show]].</summary>
public static partial class Links
{
    /// <summary>
    /// A link with its own words may be hiding what it is about, so players only get the source of one that says so.
    /// A plain link already gives the name away.
    /// </summary>
    public static (string Name, string Words, bool Show) Read(string name, string? rest)
    {
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(rest)) return (name, name, true);
        var show = ShowPattern().Match(rest);
        return show.Success ? (name, show.Groups[1].Value.Trim(), true) : (name, rest.Trim(), false);
    }

    /// <summary>The names in a text whose source players may see.</summary>
    public static IEnumerable<string> Shown(string text) =>
        LinkPattern().Matches(text).Select(m => Read(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : null)).Where(l => l.Show).Select(l => l.Name);

    /// <summary>The same name however it is typed: "Rook's Drum" and "rooks drum".</summary>
    public static string Plain(string name) => World.Slug(ApostrophePattern().Replace(name, ""));

    /// <summary>What goes in a player's text. The page turns it into words, followed by the source or a way to open it.</summary>
    internal static string Mark(string words, Source source, bool open) => $"{{source: {MarkPattern().Replace(words, "")}|{MarkPattern().Replace(source.Book, " ")}|{source.Page}|{(open ? source.Key : "")}}}";

    /// <summary>Every source in a player's text.</summary>
    internal static IEnumerable<(string Book, string Page, string Key)> Marks(string text) => SourcePattern().Matches(text).Select(m => (m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value));

    [GeneratedRegex(@"\[\[ref:([^\]|]+)(?:\|([^\]]+))?\]\]")] private static partial Regex LinkPattern();
    [GeneratedRegex(@"^(.*\S.*)\|\s*show\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex ShowPattern();
    [GeneratedRegex("['’‘]")] private static partial Regex ApostrophePattern();
    [GeneratedRegex(@"[{}|\[\]]")] private static partial Regex MarkPattern();
    [GeneratedRegex(@"\{source: ([^|{}]*)\|([^|{}]*)\|(\d+)\|([0-9a-f]*)\}")] private static partial Regex SourcePattern();
}
