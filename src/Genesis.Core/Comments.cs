using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>A comment and its replies, on some text or on a whole article (an empty quote).</summary>
/// <param name="Group">The key of the group it came from. Null for the DM's.</param>
/// <param name="Nth">Which appearance of the quote in the article, counting from 0.</param>
/// <param name="Audience">"everyone" or "dm".</param>
/// <param name="Private">The DM's own note. It is only ever on this computer.</param>
public sealed record CommentThread(string Id, string? Group, string Article, string Quote, int Nth, string Audience, long? Resolved, long Created, bool Private = false);
public sealed record CommentNote(string Id, string Thread, string? Group, bool Dm, string Name, string Text, long Created);

/// <summary>Everything in comments.json: the DM's private notes, and a copy of what players and the DM wrote on the site.</summary>
public sealed record CommentFile(IReadOnlyList<CommentThread> Threads, IReadOnlyList<CommentNote> Notes)
{
    public static readonly CommentFile Empty = new([], []);
}

public sealed record NoteView(string Id, string Name, bool Dm, bool Mine, string Text, long When, string? Group);

/// <param name="SeenBy">For the DM's comments to everyone: the groups that can see it now.</param>
public sealed record ThreadView(string Id, string Article, string Name, string Quote, int Nth, bool Changed, string Audience, string? Group, bool Resolved, bool CanResolve,
    IReadOnlyList<string>? SeenBy, IReadOnlyList<NoteView> Notes);

public static partial class Comments
{
    /// <summary>Letters and numbers only. The same rule as quote.ts, so both sides agree on whether some text is there.</summary>
    public static string Letters(string s)
    {
        var sb = new StringBuilder();
        foreach (var r in s.Normalize(NormalizationForm.FormKD).ToLowerInvariant().EnumerateRunes())
            if (Rune.IsLetter(r) || Rune.GetUnicodeCategory(r) is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber) sb.Append(r);
        return sb.ToString();
    }

    /// <summary>The groups whose page has this text on it.</summary>
    public static IReadOnlyList<Reader> SeenBy(World world, string article, string quote)
    {
        var wanted = Letters(quote);
        return [.. world.Groups.Where(g => BookBuilder.Build(world, g).Chapters.SelectMany(c => c.Items).FirstOrDefault(i => i.Id == article) is { } i && LettersOf(i).Contains(wanted, StringComparison.Ordinal))];
    }

    /// <summary>Names marked as secret that this text would give away to a group.</summary>
    public static IReadOnlyList<string> Leaks(World world, IEnumerable<Reader> groups, string text) =>
        [.. groups.SelectMany(g => world.For(g).Articles.Where(a => a.SecretName && !g.Knows(a))).SelectMany(a => a.Aliases.Prepend(a.Name))
            .Where(n => Regex.IsMatch(text, $@"(?<!\w){Regex.Escape(n)}(?!\w)", RegexOptions.IgnoreCase)).Distinct()];

    /// <summary>For the DM's page. The page itself finds the words, and says if they have changed.</summary>
    public static IReadOnlyList<ThreadView> Views(World world, CommentFile file)
    {
        var groups = world.Groups.Select(g => g.Live).ToDictionary(g => g.Key);
        var live = world.With([.. groups.Values]);
        string? NameOf(string? key) => key is null ? null : groups.TryGetValue(key, out var g) ? g.Name : "A deleted group";
        return [.. file.Threads.Select(t =>
        {
            var article = world.Anywhere(t.Article);
            return new ThreadView(t.Id, BookBuilder.Anchor(t.Article), article?.Name ?? "A deleted article", t.Quote, t.Nth, article is null, t.Audience, NameOf(t.Group), t.Resolved is not null, true,
                t.Group is null && t.Audience == "everyone" ? [.. SeenBy(live, t.Article, t.Quote).Select(g => g.Name)] : null,
                [.. file.Notes.Where(n => n.Thread == t.Id).OrderBy(n => n.Created).Select(n => new NoteView(n.Id, n.Dm ? "You" : n.Name, n.Dm, n.Dm, n.Text, n.Created, NameOf(n.Group)))]);
        })];
    }

    private static string LettersOf(BookItem i)
    {
        static string Rows(IReadOnlyList<Fact>? f) => string.Join(' ', (f ?? []).Select(x => $"{x.Label} {Plain(x.Value)}"));
        return Letters(string.Join(' ', i.Blocks.Select(b => $"{Plain(b.Text)} {Rows(b.Rows)}").Prepend(Rows(i.Facts)).Prepend(i.Name)));
    }

    private static string Plain(string markdown) => ListPattern().Replace(LinkPattern().Replace(ImagePattern().Replace(Marks.Unsized(markdown), ""), "$1"), "");

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")] private static partial Regex ImagePattern();
    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")] private static partial Regex LinkPattern();
    [GeneratedRegex(@"^\s*(?:\d+\.|[-*+])\s+", RegexOptions.Multiline)] private static partial Regex ListPattern();
}

public sealed partial class WorldStore
{
    private static readonly JsonSerializerOptions CommentJson = new(JsonSerializerDefaults.Web)
        { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };
    private string CommentsPath => Path.Combine(root, "comments.json");

    public CommentFile ReadComments()
    {
        lock (_lock) return File.Exists(CommentsPath) ? JsonSerializer.Deserialize<CommentFile>(File.ReadAllText(CommentsPath), CommentJson)! : CommentFile.Empty;
    }

    /// <summary>Replaces the copy of what is on the site, and leaves the DM's private notes alone.</summary>
    public void KeepSiteComments(IReadOnlyList<CommentThread> threads, IReadOnlyList<CommentNote> notes) => EditComments(f =>
    {
        var mine = f.Threads.Where(t => t.Private).ToList();
        var ids = mine.Select(t => t.Id).ToHashSet();
        return new([.. mine, .. threads.Where(t => !t.Private && !ids.Contains(t.Id))], [.. f.Notes.Where(n => ids.Contains(n.Thread)), .. notes.Where(n => !ids.Contains(n.Thread))]);
    });

    public string AddPrivateComment(string article, string quote, int nth, string text)
    {
        var id = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (Load().Anywhere(article) is null) throw new KeyNotFoundException(article);
        EditComments(f => new([.. f.Threads, new(id, null, article, quote, nth, "dm", null, now, true)], [.. f.Notes, new(Guid.NewGuid().ToString(), id, null, true, "DM", CheckComment(text), now)]));
        return id;
    }

    public bool IsPrivateComment(string thread) => ReadComments().Threads.Any(t => t.Id == thread && t.Private);

    public void ReplyPrivately(string thread, string text) => EditComments(f => f with
        { Notes = [.. f.Notes, new(Guid.NewGuid().ToString(), thread, null, true, "DM", CheckComment(text), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())] });

    public void ResolvePrivately(string thread, bool resolved) => EditComments(f => f with
        { Threads = [.. f.Threads.Select(t => t.Id == thread ? t with { Resolved = resolved ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : null } : t)] });

    /// <summary>Deletes one note, or the whole thread if it was the last one.</summary>
    public void DeletePrivately(string thread, string? note) => EditComments(f =>
    {
        var notes = f.Notes.Where(n => n.Thread != thread || note is not null && n.Id != note).ToList();
        return new(notes.Any(n => n.Thread == thread) ? f.Threads : [.. f.Threads.Where(t => t.Id != thread)], notes);
    });

    public static string CheckComment(string text)
    {
        text = text.Trim();
        if (text.Length is 0 or > 2000) throw new InvalidEditException("Write a comment of up to 2000 characters.");
        return text;
    }

    private void EditComments(Func<CommentFile, CommentFile> edit)
    {
        lock (_lock)
        {
            var before = File.Exists(CommentsPath) ? File.ReadAllText(CommentsPath) : "";
            var after = JsonSerializer.Serialize(edit(ReadComments()), CommentJson) + "\n";
            if (after != before && !(before.Length == 0 && edit(CommentFile.Empty) is { Threads.Count: 0 })) Write(CommentsPath, after);
        }
    }
}
