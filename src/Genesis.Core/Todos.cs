using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>One {todo} in the text.</summary>
/// <param name="Where">An article id, or "chapters/slug" for a chapter's intro and outro.</param>
/// <param name="Index">Which {todo} it is in that file, counting from 0.</param>
/// <param name="Anchor">Where it is in the book, or null if its article isn't in the outline.</param>
/// <param name="Nth">Which {todo} it is at that anchor.</param>
/// <param name="Before">The words leading up to it on the same line, for showing in a list. After is the same.</param>
public sealed record TodoPlace(string Where, int Index, string? Anchor, int Nth, string Name, string? Chapter, BlockKind Kind, string Before, string After, string Version);

/// <summary>Every place with exactly the same {todo}.</summary>
public sealed record Todo(string Text, IReadOnlyList<TodoPlace> Places);

public sealed record TodoRef(string Where, int Index, string Version);

/// <summary>A file as it was before a {todo} was filled in, so that can be undone.</summary>
public sealed record FilledFile(string Where, string Before, string Version);

/// <summary>A {todo} that an edit replaced. With is null when the edit is too different to tell what replaced it.</summary>
public sealed record Replaced(string Text, string? With);

public static partial class Todos
{
    private const int Shown = 70; // characters of the sentence to show on each side

    public static IReadOnlyList<Todo> All(World world)
    {
        var found = new List<(string Text, TodoPlace Place)>();
        var seen = new HashSet<string>();
        foreach (var chapter in world.Outline)
        {
            var slug = chapter.Slug;
            var edges = world.Chapter(slug).Article;
            var split = OutroPattern().Match(edges.Body) is { Success: true } o ? o.Index : edges.Body.Length;
            var all = Find(edges, chapter.Title, t => t < split ? ($"intro-{slug}", $"{chapter.Title}, intro") : ($"outro-{slug}", $"{chapter.Title}, outro"));
            found.AddRange(all.Where(t => t.Place.Anchor!.StartsWith("intro")));
            foreach (var n in chapter.Nodes)
                if (!n.IsGroup && world.Find(n.Title) is { } a && seen.Add(a.Id)) found.AddRange(Find(a, chapter.Title, _ => (BookBuilder.Anchor(a.Id), a.Name)));
            found.AddRange(all.Where(t => t.Place.Anchor!.StartsWith("outro")));
        }
        foreach (var a in world.Articles.Where(a => !seen.Contains(a.Id))) found.AddRange(Find(a, null, _ => (null, a.Name)));
        return [.. found.GroupBy(f => f.Text).Select(g => new Todo(g.Key, [.. g.Select(f => f.Place)]))]; // keeps the book's order
    }

    private static List<(string Text, TodoPlace Place)> Find(Article a, string? chapter, Func<int, (string? Anchor, string Name)> at)
    {
        var result = new List<(string, TodoPlace)>();
        var nth = new Dictionary<string, int>();
        foreach (var (m, i) in Marker().Matches(a.Body).Select((m, i) => (m, i)))
        {
            var (anchor, name) = at(m.Index);
            var n = nth[anchor ?? ""] = nth.GetValueOrDefault(anchor ?? "", -1) + 1;
            var start = a.Body.LastIndexOf('\n', m.Index) + 1;
            var end = a.Body.IndexOf('\n', m.Index + m.Length) is var e && e < 0 ? a.Body.Length : e;
            var (before, after) = (Plain(a.Body[start..m.Index]), Plain(a.Body[(m.Index + m.Length)..end]));
            if (before.Length > Shown) before = "…" + before[(before.IndexOf(' ', before.Length - Shown) is var s && s < 0 ? ^Shown : s)..];
            if (after.Length > Shown) after = after[..(after.LastIndexOf(' ', Shown) is var t && t <= 0 ? Shown : t)] + "…";
            result.Add((TextOf(m), new(a.Id, i, anchor, n, name, chapter, KindAt(a.Body, m.Index), before, after, a.Version)));
        }
        return result;
    }

    /// <summary>Swaps the chosen {todo}s for other words. Empty words remove them.</summary>
    internal static string Fill(string body, string text, string with, IReadOnlySet<int> which)
    {
        var all = Marker().Matches(body);
        if (which.Any(i => i < 0 || i >= all.Count || TextOf(all[i]) != text)) throw new ConflictException("That to-do has already changed. Close this and try again.");
        var i = 0;
        body = Marker().Replace(body, m => which.Contains(i++) ? with.Length > 0 ? with : Gone : m.Value);
        // Taking one out shouldn't leave a double space, a space before a full stop, or an empty line where it was.
        return GonePattern().Replace(GoneLinePattern().Replace(body, ""), m => m.Groups[1].Length > 0 && m.Groups[2].Length > 0 ? " " : "");
    }

    /// <summary>Works out which {todo}s an edit replaced, and with what, from the words around them.</summary>
    public static IReadOnlyList<Replaced> Between(string before, string after)
    {
        (before, after) = (before.ReplaceLineEndings("\n").Trim(), after.ReplaceLineEndings("\n").Trim());
        var old = Marker().Matches(before);
        var left = Marker().Matches(after).CountBy(TextOf).ToDictionary();
        var result = new List<Replaced>();
        foreach (var same in old.Select((m, i) => (Match: m, Index: i)).GroupBy(x => TextOf(x.Match)))
        {
            if (left.GetValueOrDefault(same.Key) >= same.Count()) continue;
            var with = same.Select(x => Locate(x.Index)).FirstOrDefault(w => w is not null && !Marker().Matches(w).Any(m => TextOf(m) == same.Key));
            result.Add(new(same.Key, with));
        }
        return result;

        string? Locate(int i)
        {
            var m = old[i];
            var from = i > 0 ? old[i - 1].Index + old[i - 1].Length : 0;
            var to = i + 1 < old.Count ? old[i + 1].Index : before.Length;
            foreach (var n in new[] { 40, 16, 6 })
            {
                var lead = before[Math.Max(from, m.Index - n)..m.Index];
                var tail = before[(m.Index + m.Length)..Math.Min(to, m.Index + m.Length + n)];
                if (lead.Length == 0 && m.Index > 0 || tail.Length == 0 && m.Index + m.Length < before.Length) return null; // two {todo}s touch
                var at = after.IndexOf(lead, StringComparison.Ordinal);
                if (at < 0 || lead.Length > 0 && after.IndexOf(lead, at + 1, StringComparison.Ordinal) >= 0) continue; // gone, or not the only one
                at += lead.Length;
                var end = tail.Length == 0 ? after.Length : after.IndexOf(tail, at, StringComparison.Ordinal);
                if (end >= 0) return after[at..end].Trim();
            }
            return null;
        }
    }

    private static string TextOf(Match m) => SpacePattern().Replace(m.Groups[1].Value, " ").Trim();

    /// <summary>What kind of block a position is in, read the same way as <see cref="Blocks.Split"/>.</summary>
    private static BlockKind KindAt(string body, int index)
    {
        var note = InlineDmPattern().Matches(body).Any(m => m.Index < index && index < m.Index + m.Length);
        return note ? BlockKind.Dm : Blocks.Split(body[..index] + "\u0001").Last().Kind;
    }

    private static string Plain(string s)
    {
        s = Marks.Plain(LinkPattern().Replace(s, "$1"));
        s = Marker().Replace(s, m => $"[{TextOf(m)}]");
        s = OtherMarkerPattern().Replace(s, "");
        return MarkupPattern().Replace(Marks.Halves(s), "").Replace("}", "");
    }

    private const string Gone = "\u0001";
    [GeneratedRegex(@"\{todo\b:?([^{}]*)\}")] private static partial Regex Marker();
    [GeneratedRegex(@"( ?)\u0001( ?)")] private static partial Regex GonePattern();
    [GeneratedRegex(@"(?:\n[ \t]*){1,2}\u0001[ \t]*(?=\n|\z)|\A\u0001\s*(?:\n|\z)")] private static partial Regex GoneLinePattern();
    [GeneratedRegex(@"\s+")] private static partial Regex SpacePattern();
    [GeneratedRegex(@"!?\[\[(?:[^\]|]*\|)?([^\]]*)\]\]")] private static partial Regex LinkPattern();
    [GeneratedRegex(@"\{(?:dm|check|missing)\b:?\s*")] private static partial Regex OtherMarkerPattern();
    [GeneratedRegex(@"\*\*|(?<!\w)[*_]|[*_](?!\w)|^\s*(?:#+|[-*]|\d+\.)\s+")] private static partial Regex MarkupPattern();
    [GeneratedRegex(ReadingFilter.InlineDm)] private static partial Regex InlineDmPattern();
    [GeneratedRegex(@"^# Outro[ \t]*$", RegexOptions.Multiline)] private static partial Regex OutroPattern();
}

public sealed partial class WorldStore
{
    /// <summary>Fills in the chosen {todo}s everywhere at once. If any file has changed since it was read, none are touched.</summary>
    public IReadOnlyList<FilledFile> FillTodos(string text, string with, IReadOnlyList<TodoRef> places)
    {
        with = with.ReplaceLineEndings("\n").Trim();
        if (with.Split('\n').Any(l => l.TrimStart().StartsWith(":::"))) throw new InvalidEditException("Blocks can't be added here. Edit the article instead.");
        lock (_lock)
        {
            var world = Load();
            var edits = places.GroupBy(p => p.Where).Select(g =>
            {
                var (article, path) = FileFor(world, g.Key);
                foreach (var p in g) CheckVersion(article.Version, p.Version);
                var before = article.Body;
                article.Body = Todos.Fill(before, text, with, g.Select(p => p.Index).ToHashSet());
                return (Id: g.Key, Before: before, Path: path, Text: article.Serialize());
            }).ToList();
            foreach (var e in edits) Write(e.Path, e.Text);
            return [.. edits.Select(e => new FilledFile(e.Id, e.Before, Article.Hash(e.Text)))];
        }
    }

    public void UndoFill(IReadOnlyList<FilledFile> files)
    {
        lock (_lock)
        {
            var world = Load();
            var edits = files.Select(f =>
            {
                var (article, path) = FileFor(world, f.Where);
                CheckVersion(article.Version, f.Version);
                article.Body = f.Before;
                return (Path: path, Text: article.Serialize());
            }).ToList();
            foreach (var e in edits) Write(e.Path, e.Text);
        }
    }

    // Only ever a file that was just read, so an id can't point anywhere else.
    private (Article Article, string Path) FileFor(World world, string where)
    {
        if (world.ById(where) is { } a) return (a, PathOf(where));
        var slug = world.Outline.Select(c => World.Slug(c.Title)).FirstOrDefault(s => "chapters/" + s == where) ?? throw new KeyNotFoundException(where);
        return (world.Chapter(slug).Article, Path.Combine(ChaptersDir, slug + ".md"));
    }
}
