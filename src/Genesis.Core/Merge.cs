using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>
/// One paragraph, and the block it is in. Carrying the block with it means no mix of two texts can ever lose the ":::dm" above
/// a paragraph. First is true where a block starts, and doesn't count when comparing.
/// </summary>
public sealed record Unit(BlockKind Kind, string? PartId, string? Unknown, string Text)
{
    public bool First { get; init; }
    public bool Hidden => Kind is BlockKind.Dm or BlockKind.Hook;
    public bool Same(Unit o) => (Kind, PartId, Unknown, Text) == (o.Kind, o.PartId, o.Unknown, o.Text);
}

/// <param name="Conflict">Both sides changed this. Result is the group's, hidden if the base now hides it.</param>
/// <param name="Held">Result is hidden from players only because of that.</param>
public sealed record MergePart(IReadOnlyList<Unit> Start, IReadOnlyList<Unit> Theirs, IReadOnlyList<Unit> Base, IReadOnlyList<Unit> Result, bool Conflict, bool Held);

/// <summary>A field at the top of an article that both sides changed.</summary>
public sealed record FieldConflict(string Key, string Theirs, string Base);

public sealed record Merged(Article Article, IReadOnlyList<MergePart> Parts, IReadOnlyList<FieldConflict> Fields)
{
    public int Conflicts => Parts.Count(p => p.Conflict) + Fields.Count;
}

/// <summary>
/// Combines a group's version of an article with later changes to the base, from the base text the group's version started from.
/// Paragraphs that only one side changed are taken from that side. Where both changed one, the group's stays.
/// </summary>
public static partial class Merge
{
    public static Merged Combine(Article start, Article theirs, Article now)
    {
        var fields = new List<KeyValuePair<string, JsonNode?>>();
        var clashes = new List<FieldConflict>();
        foreach (var key in theirs.Fields.Select(f => f.Key).Concat(now.Fields.Select(f => f.Key)).Distinct())
        {
            var (s, t, b) = (Value(start, key), Value(theirs, key), Value(now, key));
            var use = t == s ? b : t;
            if (t != s && b != s && t != b && key is not ("name" or "visibility")) clashes.Add(new(key, t ?? "", b ?? "")); // a group's own name for something is theirs to keep
            if (key == "visibility" && t != s && b != s && t != b) use = "\"dm\""; // when they disagree, hidden is the safe one
            if (use is not null) fields.Add(KeyValuePair.Create(key, JsonNode.Parse(use)));
        }
        if (now.Body == start.Body) return new(Article.From(theirs.Id, fields, theirs.Body), [], clashes);
        if (theirs.Body == start.Body) return new(Article.From(theirs.Id, fields, now.Body), [], clashes);
        var parts = Parts(Split(start.Body), Split(theirs.Body), Split(now.Body));
        return new(Article.From(theirs.Id, fields, Join(parts.SelectMany(p => p.Result))), parts, clashes);
    }

    private static string? Value(Article a, string key) => a.Fields.Where(f => f.Key == key).Select(f => f.Value?.ToJsonString() ?? "null").FirstOrDefault();

    public static List<Unit> Split(string body) => [.. Blocks.Split(body).SelectMany(b =>
        GapPattern().Split(b.Text).Where(t => t.Trim().Length > 0).Select((t, i) => new Unit(b.Kind, b.PartId, b.Unknown, t.Trim('\n').TrimEnd()) { First = i == 0 }))];

    public static string Join(IEnumerable<Unit> units)
    {
        var sb = new StringBuilder();
        Unit? last = null;
        static string Fence(Unit u) => u.Unknown ?? u.Kind switch { BlockKind.Dm => "dm", BlockKind.Hook => "hook", BlockKind.ReadAloud => "read-aloud", _ => "" };
        foreach (var u in units)
        {
            var opens = u.Kind != BlockKind.Text && (last is null || u.First || (last.Kind, last.PartId, last.Unknown) != (u.Kind, u.PartId, u.Unknown));
            if (last is not null) sb.Append(last.Kind != BlockKind.Text && (opens || u.Kind == BlockKind.Text) ? "\n:::\n\n" : "\n\n");
            if (opens) sb.Append(":::").Append(Fence(u)).Append(u.PartId is null ? "" : " #" + u.PartId).Append('\n');
            sb.Append(u.Text);
            last = u;
        }
        if (last is not null && last.Kind != BlockKind.Text) sb.Append("\n:::");
        return sb.ToString();
    }

    /// <summary>A change: these paragraphs, from From up to To, become New.</summary>
    private sealed record Hunk(int From, int To, List<Unit> New);

    /// <summary>What changed between two texts, as the pieces in order. Where the two are the same, both lists are.</summary>
    public static List<(List<Unit> Before, List<Unit> After)> Differences(string before, string after)
    {
        var (a, b) = (Split(before), Split(after));
        var result = new List<(List<Unit>, List<Unit>)>();
        var at = 0;
        foreach (var h in Hunks(a, b))
        {
            foreach (var u in a[at..h.From]) result.Add(([u], [u]));
            result.Add((a[h.From..h.To], h.New));
            at = h.To;
        }
        foreach (var u in a[at..]) result.Add(([u], [u]));
        return result;
    }

    private static List<MergePart> Parts(List<Unit> start, List<Unit> theirs, List<Unit> now)
    {
        var (mine, other) = (Hunks(start, theirs), Hunks(start, now));
        var result = new List<MergePart>();
        var (m, o, at) = (0, 0, 0);
        void Keep(int to) { if (to > at) { var u = start[at..to]; result.Add(new(u, u, u, u, false, false)); at = to; } }
        while (m < mine.Count || o < other.Count)
        {
            var takeMine = o >= other.Count || m < mine.Count && Before(mine[m], other[o]);
            var first = takeMine ? mine[m] : other[o];
            var (from, to) = (first.From, first.To);
            var (ms, os) = (new List<Hunk>(), new List<Hunk>());
            if (takeMine) ms.Add(mine[m++]); else os.Add(other[o++]);
            // Take in everything that reaches into this one, from either side.
            for (var more = true; more;)
            {
                more = false;
                if (m < mine.Count && (Overlaps(from, to, mine[m]) || Twin(first, mine[m]) && ms.Count == 0)) { to = Math.Max(to, mine[m].To); ms.Add(mine[m++]); more = true; }
                if (o < other.Count && (Overlaps(from, to, other[o]) || Twin(first, other[o]) && os.Count == 0)) { to = Math.Max(to, other[o].To); os.Add(other[o++]); more = true; }
            }
            Keep(from);
            var (s, t, b) = (start[from..to], Apply(start, from, to, ms), Apply(start, from, to, os));
            at = to;
            if (os.Count == 0) result.Add(new(s, t, s, t, false, false));
            else if (ms.Count == 0) result.Add(new(s, s, b, b, false, false));
            else if (Same(t, b)) result.Add(new(s, t, b, b, false, false));
            else { var (shown, held) = Hold(s, t, b); result.Add(new(s, t, b, shown, true, held)); }
        }
        Keep(start.Count);
        HoldInside(result);
        HoldMoved(result, start, now);
        HoldMoved(result, start, theirs);
        return result;
    }

    // Two changes that only touch don't clash. New text that both sides add in the same place is kept from both, unless it is the same.
    private static bool Overlaps(int from, int to, Hunk h) =>
        from == to && h.From == h.To ? false : from == to ? h.From < from && from < h.To : h.From == h.To ? from < h.From && h.From < to : h.From < to && from < h.To;

    /// <summary>The same new text in the same place, from both sides.</summary>
    private static bool Twin(Hunk a, Hunk b) => a.From == a.To && b.From == b.To && a.From == b.From && Same(a.New, b.New);

    private static bool Before(Hunk a, Hunk b) => a.From != b.From ? a.From < b.From : a.To == a.From && b.To > b.From || (a.To == a.From) == (b.To == b.From) && a.To < b.To;

    private static List<Unit> Apply(List<Unit> start, int from, int to, List<Hunk> hunks)
    {
        var result = new List<Unit>();
        foreach (var h in hunks) { result.AddRange(start[from..h.From]); result.AddRange(h.New); from = h.To; }
        result.AddRange(start[from..to]);
        return result;
    }

    /// <summary>
    /// The base now hides something here that it used to show. The group's own wording may say the same thing, so it is hidden too until the DM decides.
    /// A group that has learned that DM-only part still sees it.
    /// </summary>
    private static (IReadOnlyList<Unit> Shown, bool Held) Hold(List<Unit> start, List<Unit> theirs, List<Unit> now)
    {
        if (theirs.All(u => u.Hidden)) return (theirs, false);
        var fresh = now.Where(u => u.Hidden && !start.Any(s => s.Hidden && s.PartId == u.PartId && s.Kind == u.Kind)).ToList();
        var old = start.SelectMany(Notes).ToHashSet();
        var hidden = fresh.Select(u => u.Text).Concat(now.SelectMany(Notes).Where(n => !old.Contains(n)));
        var open = start.Concat(theirs).Where(u => !u.Hidden).Select(u => InlinePattern().Replace(u.Text, "")).ToList();
        var hides = fresh.Count > 0 && now.Count(u => !u.Hidden) < start.Count(u => !u.Hidden) || hidden.Any(h => open.Any(o => Shares(h, o)));
        return hides ? (Hide(theirs, fresh.FirstOrDefault(u => u.Kind == BlockKind.Dm)?.PartId), true) : (theirs, false);
    }

    private static List<Unit> Hide(IReadOnlyList<Unit> units, string? part, bool inside = false) =>
        [.. units.Select((u, i) => u.Hidden ? u : new Unit(BlockKind.Dm, part, null, u.Text) { First = i == 0 ? !inside : units[i - 1].Hidden })];

    /// <summary>What the group added in the middle of a passage that the base has now hidden is hidden with it.</summary>
    private static void HoldInside(List<MergePart> parts)
    {
        for (var i = 1; i + 1 < parts.Count; i++)
        {
            if (parts[i] is not { Conflict: false, Start.Count: 0, Base.Count: 0 } p || p.Theirs.All(u => u.Hidden)) continue;
            if (parts[i - 1].Result.LastOrDefault() is { Hidden: true } a && parts[i + 1].Result.FirstOrDefault() is { Hidden: true } b && (a.Kind, a.PartId) == (b.Kind, b.PartId)
                && parts[i - 1].Start.LastOrDefault() is not { Hidden: true })
                parts[i] = p with { Result = Hide(p.Theirs, a.PartId, inside: true), Conflict = true, Held = true };
        }
    }

    /// <summary>A paragraph that one side moved somewhere else looks like new text there. If the other side has hidden the original, it is hidden as well.</summary>
    private static void HoldMoved(List<MergePart> parts, List<Unit> start, List<Unit> side)
    {
        var shown = side.Where(u => !u.Hidden).Select(u => u.Text).ToHashSet();
        var hid = side.Where(u => u.Hidden && !shown.Contains(u.Text) && start.Any(s => !s.Hidden && s.Text == u.Text)).ToList();
        if (hid.Count == 0) return;
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            if (!p.Result.Any(u => !u.Hidden && !shown.Contains(u.Text) && hid.Any(h => Alike(h.Text, u.Text)))) continue;
            var part = hid.First(h => p.Result.Any(u => !u.Hidden && Alike(h.Text, u.Text)));
            parts[i] = p with { Result = Hide(p.Result, part.Kind == BlockKind.Dm ? part.PartId : null), Conflict = true, Held = true };
        }
    }

    /// <summary>True when at least half of the first text is still in the second, going by runs of three words.</summary>
    internal static bool Alike(string was, string text)
    {
        string[] Runs(string t) { var w = WordPattern().Matches(t.ToLowerInvariant()).Select(m => m.Value).ToArray(); return w.Length < 3 ? [string.Join(' ', w)] : [.. Enumerable.Range(0, w.Length - 2).Select(i => string.Join(' ', w[i..(i + 3)]))]; }
        var (a, b) = (Runs(was), Runs(text).ToHashSet());
        return a.Count(b.Contains) * 2 >= a.Length;
    }

    private static IEnumerable<string> Notes(Unit u) => InlinePattern().Matches(u.Text).Select(m => m.Value);

    /// <summary>True when the texts have three words in a row in common, or all of a shorter one.</summary>
    private static bool Shares(string hidden, string shown)
    {
        string[] Words(string t) => [.. WordPattern().Matches(t.ToLowerInvariant()).Select(m => m.Value).Where(w => w != "dm")];
        var (h, s) = (Words(hidden), " " + string.Join(' ', Words(shown)) + " ");
        var n = Math.Min(3, h.Length);
        return n > 0 && Enumerable.Range(0, h.Length - n + 1).Any(i => s.Contains(" " + string.Join(' ', h[i..(i + n)]) + " "));
    }

    public static bool Same(IReadOnlyList<Unit> a, IReadOnlyList<Unit> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.Same(p.Second));

    /// <summary>The changes from one list to the other, by the longest run of paragraphs they share.</summary>
    private static List<Hunk> Hunks(List<Unit> a, List<Unit> b)
    {
        var length = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
            for (var j = b.Count - 1; j >= 0; j--)
                length[i, j] = a[i].Same(b[j]) ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
        var result = new List<Hunk>();
        var (x, y) = (0, 0);
        while (x < a.Count || y < b.Count)
        {
            if (x < a.Count && y < b.Count && a[x].Same(b[y])) { x++; y++; continue; }
            var (from, added) = (x, new List<Unit>());
            while ((x < a.Count || y < b.Count) && !(x < a.Count && y < b.Count && a[x].Same(b[y])))
                if (y >= b.Count || x < a.Count && length[x + 1, y] >= length[x, y + 1]) x++; else added.Add(b[y++]);
            // Paragraphs that were each reworded are separate changes, so an edit to one of them doesn't clash with the others.
            if (x - from == added.Count) for (var i = 0; i < added.Count; i++) result.Add(new(from + i, from + i + 1, [added[i]]));
            else result.Add(new(from, x, added));
        }
        return result;
    }

    [GeneratedRegex(@"\n[ \t]*\n")] private static partial Regex GapPattern();
    [GeneratedRegex(@"[\w'’]+")] private static partial Regex WordPattern();
    [GeneratedRegex(ReadingFilter.InlineDm)] private static partial Regex InlinePattern();
}
