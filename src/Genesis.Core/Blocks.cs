using System.Text.RegularExpressions;

namespace Genesis.Core;

public enum BlockKind { Text, Dm, Hook, ReadAloud, Stats }

/// <summary>A run of text in an article. PartId is what a group's reveals point at. Unknown is the name of a block type that doesn't exist.</summary>
public sealed record Block(BlockKind Kind, string Text, string? PartId = null, string? Unknown = null);

public static partial class Blocks
{
    /// <summary>
    /// Splits a body on its ::: fences. Mistakes fail towards hiding: an unclosed block runs to the end
    /// of the article, and an unknown block type counts as DM-only.
    /// </summary>
    public static List<Block> Split(string body, List<string>? problems = null)
    {
        var blocks = new List<Block>();
        var text = new List<string>();
        (BlockKind Kind, string? Part, string? Unknown)? open = null;

        void Flush(BlockKind kind, string? part, string? unknown = null)
        {
            var t = string.Join('\n', text).Trim();
            if (t.Length > 0) blocks.Add(new(kind, t, part, unknown));
            text.Clear();
        }

        foreach (var line in body.ReplaceLineEndings("\n").Split('\n'))
        {
            var m = FencePattern().Match(line);
            if (!m.Success) { text.Add(line); continue; }
            var name = m.Groups[1].Value;
            if (name.Length == 0)
            {
                if (open is null) { problems?.Add("A ::: closes a block that was never opened"); continue; }
                Flush(open.Value.Kind, open.Value.Part, open.Value.Unknown);
                open = null;
                continue;
            }
            if (open is not null) { problems?.Add($"A :::{name} block starts before the previous one is closed"); Flush(open.Value.Kind, open.Value.Part, open.Value.Unknown); }
            else Flush(BlockKind.Text, null);
            var part = m.Groups[2].Success ? m.Groups[2].Value : null;
            open = name switch
            {
                "dm" => (BlockKind.Dm, part, null),
                "hook" => (BlockKind.Hook, part, null),
                "read-aloud" => (BlockKind.ReadAloud, part, null),
                _ => (BlockKind.Dm, null, name),
            };
            if (name is not ("dm" or "hook" or "read-aloud")) problems?.Add($"Unknown block type :::{name}, treated as DM-only");
        }
        if (open is not null) problems?.Add("A ::: block is never closed, so everything after it is hidden");
        Flush(open?.Kind ?? BlockKind.Text, open?.Part, open?.Unknown);
        return blocks;
    }

    /// <summary>Gives every DM-only block an id, so it can be revealed on its own.</summary>
    public static string AddMissingIds(string body) =>
        BareDmPattern().Replace(body.ReplaceLineEndings("\n"), _ => $":::dm #{Guid.NewGuid().ToString("n")[..6]}");

    /// <summary>Gives DM-only blocks without an id the one that the same block has in another copy of the text: the same words, or else mostly the same.</summary>
    public static string TakeIds(string body, string other)
    {
        body = body.ReplaceLineEndings("\n");
        var mine = Split(body).Where(b => b.Kind == BlockKind.Dm).ToList();
        var free = Split(other).Where(b => b is { Kind: BlockKind.Dm, PartId: not null } && !mine.Any(m => m.PartId == b.PartId)).ToList();
        var bare = mine.Where(b => b.PartId is null).ToList();
        var ids = new string?[bare.Count];
        foreach (var alike in new Func<string, string, bool>[] { (a, b) => a.Trim() == b.Trim(), Merge.Alike })
            for (var i = 0; i < bare.Count; i++)
                if (ids[i] is null && free.FirstOrDefault(f => alike(f.Text, bare[i].Text)) is { } match) { ids[i] = match.PartId; free.Remove(match); }
        var at = 0;
        return BareDmPattern().Count(body) != bare.Count ? body : BareDmPattern().Replace(body, m => ids[at++] is { } id ? $":::dm #{id}" : m.Value);
    }

    [GeneratedRegex(@"^\s*:::\s*([\w-]*)(?:\s+#([\w-]+))?\s*$")] private static partial Regex FencePattern();
    [GeneratedRegex(@"^[ \t]*:::[ \t]*dm[ \t]*$", RegexOptions.Multiline)] private static partial Regex BareDmPattern();
}
