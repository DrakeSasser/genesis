using System.Text.RegularExpressions;

namespace Genesis.Core;

public enum BlockKind { Text, Dm, Hook, ReadAloud, Stats }

/// <summary>A run of text in an article. PartId is what a group's reveals point at.</summary>
public sealed record Block(BlockKind Kind, string Text, string? PartId = null);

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
        (BlockKind Kind, string? Part)? open = null;

        void Flush(BlockKind kind, string? part)
        {
            var t = string.Join('\n', text).Trim();
            if (t.Length > 0) blocks.Add(new(kind, t, part));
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
                Flush(open.Value.Kind, open.Value.Part);
                open = null;
                continue;
            }
            if (open is not null) { problems?.Add($"A :::{name} block starts before the previous one is closed"); Flush(open.Value.Kind, open.Value.Part); }
            else Flush(BlockKind.Text, null);
            var part = m.Groups[2].Success ? m.Groups[2].Value : null;
            open = name switch
            {
                "dm" => (BlockKind.Dm, part),
                "hook" => (BlockKind.Hook, part),
                "read-aloud" => (BlockKind.ReadAloud, part),
                _ => (BlockKind.Dm, null),
            };
            if (name is not ("dm" or "hook" or "read-aloud")) problems?.Add($"Unknown block type :::{name}, treated as DM-only");
        }
        if (open is not null) problems?.Add("A ::: block is never closed, so everything after it is hidden");
        Flush(open?.Kind ?? BlockKind.Text, open?.Part);
        return blocks;
    }

    /// <summary>Gives every DM-only block an id, so it can be revealed on its own.</summary>
    public static string AddMissingIds(string body) =>
        BareDmPattern().Replace(body.ReplaceLineEndings("\n"), _ => $":::dm #{Guid.NewGuid().ToString("n")[..6]}");

    [GeneratedRegex(@"^\s*:::\s*([\w-]*)(?:\s+#([\w-]+))?\s*$")] private static partial Regex FencePattern();
    [GeneratedRegex(@"^[ \t]*:::[ \t]*dm[ \t]*$", RegexOptions.Multiline)] private static partial Regex BareDmPattern();
}
