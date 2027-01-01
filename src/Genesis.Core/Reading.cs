using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>Who is reading: the DM, or one group and what it has learned. Articles also holds the maps and pins it knows, as "map/…" and "pin/…".</summary>
public sealed record Reader(string Id, string Name, bool IsDm, IReadOnlySet<string> Articles, IReadOnlySet<string> Parts, string Link = "")
{
    /// <summary>What was revealed and when, oldest first.</summary>
    public IReadOnlyList<Learned> Learned { get; init; } = [];

    /// <summary>Random, and never reused. Comments are kept under this, so a new group with an old name doesn't inherit them.</summary>
    public string Key { get; init; } = "";

    /// <summary>The story beats this group has reached.</summary>
    public IReadOnlyList<Reached> Reached { get; init; } = [];

    /// <summary>Where this group is on each map, by the map's id.</summary>
    public IReadOnlyDictionary<string, Spot> Markers { get; init; } = new Dictionary<string, Spot>();

    /// <summary>Articles this group was given while writing, which players get at the next publish. Also in <see cref="Articles"/>.</summary>
    public IReadOnlySet<string> Pending { get; init; } = new HashSet<string>();

    /// <summary>What the group knows on the player site now, without anything still waiting to be published.</summary>
    public Reader Live => Pending.Count == 0 ? this : this with { Articles = Articles.Except(Pending).ToHashSet(), Pending = new HashSet<string>() };

    public static readonly Reader Dm = new("dm", "DM", true, new HashSet<string>(), new HashSet<string>());

    public bool Knows(Article a) => IsDm || a.KnownToAll || Articles.Contains(a.Id);
}

/// <summary>
/// An article after filtering for one reader. The book is assembled only from these, so text a reader
/// may not see is gone before any link, count or heading is made. Only <see cref="ReadingFilter"/> creates them.
/// </summary>
public sealed class ReadableArticle
{
    internal ReadableArticle(Article source, IReadOnlyList<Block> blocks)
    {
        (Id, Name, Type, WordCount, Blocks) = (source.Id, source.Name, source.Type, source.WordCount, blocks);
        Facts = [.. FactKeys.Select(k => (Label: Label(k), Value: source.Text(k) ?? "")).Where(f => f.Value.Length > 0)];
    }

    private static readonly string[] FactKeys =
        ["level", "school", "casting_time", "range", "components", "duration", "species", "gender", "height", "weight", "eyes", "hair", "skin"];

    public string Id { get; }
    public string Name { get; }
    public string Type { get; }
    public int WordCount { get; }
    public IReadOnlyList<Block> Blocks { get; }
    public IReadOnlyList<(string Label, string Value)> Facts { get; }

    private static string Label(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' ');
}

public static partial class ReadingFilter
{
    public static ReadableArticle? For(Reader reader, Article article) =>
        reader.Knows(article) ? new ReadableArticle(article, Text(reader, article.Id, article.Body)) : null;

    /// <summary>True when a {todo} sits in text this reader can see, so removing it leaves a hole.</summary>
    public static bool HasGap(Reader reader, Article a) => Blocks.Split(a.Body).Any(b => b.Text.Contains("{todo")
        && (b.Kind is BlockKind.Text or BlockKind.ReadAloud || b.Kind == BlockKind.Dm && b.PartId is not null && reader.Parts.Contains($"{a.Id}#{b.PartId}")));

    /// <summary>The parts of a text this reader may see.</summary>
    public static List<Block> Text(Reader reader, string id, string body)
    {
        var blocks = Blocks.Split(body);
        if (reader.IsDm) return blocks;
        var result = new List<Block>();
        foreach (var b in blocks)
        {
            var kind = b.Kind;
            if (kind == BlockKind.Hook) continue;
            if (kind == BlockKind.Dm)
            {
                if (b.PartId is null || !reader.Parts.Contains($"{id}#{b.PartId}")) continue;
                kind = BlockKind.Text; // learned, so it reads as ordinary text
            }
            var text = CheckPattern().Replace(ImagePattern().Replace(InlinePattern().Replace(b.Text, ""), ""), m => (m.Groups[1].Success ? m.Groups[1].Value + char.ToUpperInvariant(m.Groups[2].Value[0]) + m.Groups[2].Value[1..] : m.Groups[2].Value) + " check"); // players never get the DC
            text = EmptySizePattern().Replace(text, "").Trim(); // all it held was a DM note
            if (text.Length > 0) result.Add(new(kind, text));
        }
        return result;
    }

    /// <summary>One DM-only part, as a reader who has learned it sees it.</summary>
    public static List<Block> Part(Reader reader, Article a, string part) =>
        Blocks.Split(a.Body).FirstOrDefault(b => b.Kind == BlockKind.Dm && b.PartId == part) is { } b ? Text(reader, a.Id, $":::dm #{part}\n{b.Text}\n:::") : [];

    // An inline {dm: ...} can hold other markers, so it ends at its own closing brace. If it is never closed, it hides the rest of its block.
    private const string ToItsEnd = @"\b(?>[^{}]+|(?<open>\{)|(?<-open>\}))*(?:\}|\z)";
    internal const string InlineDm = @"\{dm" + ToItsEnd;
    [GeneratedRegex(@"\{(?:dm|todo)" + ToItsEnd)] private static partial Regex InlinePattern();
    [GeneratedRegex(@"!\[\[.*?\]\]")] private static partial Regex ImagePattern();
    [GeneratedRegex(@"==(?:S|L|XL):\s*==")] private static partial Regex EmptySizePattern();
    [GeneratedRegex(@"(\A|[.!?]\s+|\n)?\{check ([a-zA-Z ]+?)\s*\d*\}")] private static partial Regex CheckPattern();
}
