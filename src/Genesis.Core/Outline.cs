namespace Genesis.Core;

/// <summary>A line in a chapter: an article name, or a heading that only groups what is indented below it.</summary>
public sealed record OutlineNode(int Depth, string Title, bool IsGroup);

public sealed record OutlineChapter(string Title, List<OutlineNode> Nodes);

/// <summary>
/// The order of the book. "# Title" starts a chapter, "= Title" is a group heading,
/// anything else is an article name. Two spaces of indent nest a line under the one above.
/// </summary>
public static class Outline
{
    public static List<OutlineChapter> Parse(string text)
    {
        var chapters = new List<OutlineChapter>();
        foreach (var raw in text.ReplaceLineEndings("\n").Replace("\t", "  ").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) continue;
            if (line.StartsWith("# ")) { chapters.Add(new(line[2..].Trim(), [])); continue; }
            if (chapters.Count == 0) chapters.Add(new("Untitled", []));
            var title = line.TrimStart();
            var depth = (line.Length - title.Length) / 2;
            var group = title.StartsWith("= ");
            chapters[^1].Nodes.Add(new(depth, group ? title[2..].Trim() : title, group));
        }
        return chapters;
    }

    public static string Rename(string text, string from, string to) =>
        string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim() == from ? l.Replace(from, to) : l));

    /// <summary>Adds an article below another one, or at the end of a chapter.</summary>
    public static string Insert(string text, string name, string? after, string? chapter)
    {
        var lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').ToList();
        var at = after is null ? -1 : lines.FindIndex(l => l.Trim() == after);
        if (at >= 0)
        {
            var indent = Indent(lines[at]);
            var end = at + 1;
            while (end < lines.Count && lines[end].Trim().Length > 0 && Indent(lines[end]) > indent) end++;
            lines.Insert(end, new string(' ', indent) + name);
        }
        else
        {
            var start = lines.FindIndex(l => l.StartsWith("# ") && l[2..].Trim() == chapter);
            if (start < 0) return string.Join('\n', lines) + '\n';
            var end = start + 1;
            while (end < lines.Count && !lines[end].StartsWith("# ")) end++;
            while (lines[end - 1].Trim().Length == 0) end--;
            lines.Insert(end, name);
        }
        return string.Join('\n', lines) + '\n';
    }

    private static int Indent(string line) => line.Length - line.TrimStart().Length;
}
