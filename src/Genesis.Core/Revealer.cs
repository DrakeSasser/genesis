using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>Text a group would newly see in one article.</summary>
public sealed record Shown(string Name, bool IsNew, IReadOnlyList<Fact> Facts, IReadOnlyList<BookBlock> Blocks);

/// <summary>Something named in that text which the group has not learned.</summary>
public sealed record Mention(string Id, string Name, bool Secret);

public sealed record OtherChange(string Group, IReadOnlyList<string> Articles);

/// <param name="Items">What was asked for, with every part named.</param>
/// <param name="Known">Which of those the group already knows, and can have taken back.</param>
/// <param name="Undo">What to take back to undo this: the whole article if it would be new to the group.</param>
/// <param name="Others">Other groups whose pages would change too, because the article was edited since the last publish.</param>
public sealed record RevealPreview(IReadOnlyList<RevealItem> Items, IReadOnlyList<RevealItem> Known, IReadOnlyList<RevealItem> Undo, IReadOnlyList<Shown> Shown,
    IReadOnlyList<Mention> Mentions, IReadOnlyList<OtherChange> Others, IReadOnlyList<string> Notes, IReadOnlyList<string> Blocked);

/// <summary>Shows a group something new, after showing the DM exactly what that means.</summary>
public sealed partial class Revealer(WorldStore store, Publisher publisher)
{
    private readonly Lock _lock = new();

    public RevealPreview Preview(string groupId, IReadOnlyList<RevealItem> asked)
    {
        lock (_lock)
        {
            var (preview, draft) = Work(groupId, asked);
            if (draft is not null) Directory.Delete(draft, true);
            return preview;
        }
    }

    /// <summary>True when the player site was rebuilt. False means nothing has been published yet, so it waits for that.</summary>
    public bool Reveal(string groupId, IReadOnlyList<RevealItem> asked)
    {
        lock (_lock)
        {
            var (preview, draft) = Work(groupId, asked);
            if (preview.Blocked.Count > 0)
            {
                if (draft is not null) Directory.Delete(draft, true);
                throw new InvalidEditException(string.Join(" ", preview.Blocked));
            }
            store.Learn(groupId, preview.Items, DateTimeOffset.UtcNow);
            if (draft is null) return false;
            store.UseSnapshot(draft);
            publisher.WriteSite();
            return true;
        }
    }

    public bool TakeBack(string groupId, RevealItem item)
    {
        lock (_lock)
        {
            store.Forget(groupId, item);
            if (!store.HasSnapshot) return false;
            publisher.WriteSite();
            return true;
        }
    }

    private (RevealPreview Preview, string? Draft) Work(string groupId, IReadOnlyList<RevealItem> asked)
    {
        if (asked.Count == 0) throw new InvalidEditException("Pick at least one thing to reveal.");
        var items = store.WithPartIds(asked);
        var live = store.Load();
        live = live.With([.. live.Groups.Select(g => g.Live)]); // what is waiting for a publish isn't known yet
        var group = live.Groups.FirstOrDefault(g => g.Id == groupId) ?? throw new InvalidEditException("That group no longer exists.");
        var ids = items.Select(i => i.Article).Distinct().ToList();
        var draft = store.HasSnapshot ? store.DraftSnapshot(ids) : null;

        var before = draft is null ? live : store.Snapshot.Load().With(live.Groups);
        var later = group with
        {
            Articles = group.Articles.Concat(ids).ToHashSet(),
            Parts = group.Parts.Concat(items.Where(i => i.Part is not null).Select(i => $"{i.Article}#{i.Part}")).ToHashSet(),
        };
        var after = (draft is null ? live : new WorldStore(draft).Load()).With([.. live.Groups.Select(g => g.Id == groupId ? later : g)]);

        var book = BookBuilder.Build(after, later);
        var shown = Changes(BookBuilder.Build(before, group), book);
        var others = live.Groups.Where(g => g.Id != groupId)
            .Select(g => new OtherChange(g.Name, [.. Changes(BookBuilder.Build(before, g), BookBuilder.Build(after, g)).Select(s => s.Name)])).Where(o => o.Articles.Count > 0).ToList();

        var text = string.Join("\n", shown.SelectMany(s => s.Blocks.SelectMany(b => (b.Rows ?? []).Select(r => r.Value).Prepend(b.Text)).Concat(s.Facts.Select(f => f.Value))));
        var mentions = after.Articles.Where(a => !later.Knows(a) && a.Aliases.Prepend(a.Name).Any(n => Names(text, n, a.SecretName)))
            .Select(a => new Mention(a.Id, a.Name, a.SecretName)).ToList();

        var placed = after.Outline.SelectMany(c => c.Nodes).Where(n => !n.IsGroup).Select(n => after.Find(n.Title)?.Id).ToHashSet();
        var notes = ids.Where(id => !placed.Contains(id)).Select(id => $"{live.ById(id)!.Name} isn't in the outline, so players won't see it until you add it there.").ToList();
        notes.AddRange(ids.Select(id => after.ById(id)!).Where(a => ReadingFilter.HasGap(later, a)).Select(a => $"A to-do will be cut out of {a.Name}. Check that the sentence still reads well."));

        var known = items.Where(i => i.Part is null ? group.Articles.Contains(i.Article) : group.Parts.Contains($"{i.Article}#{i.Part}")).ToList();
        var undo = items.Except(known).Select(i => group.Knows(live.ById(i.Article)!) ? i : new(i.Article)).Distinct().ToList();
        return (new(items, known, undo, shown, mentions, others, notes, book.Problems), draft);
    }

    /// <summary>What is in the second book and not the first. A name turning into a link doesn't count.</summary>
    private static List<Shown> Changes(Book before, Book after)
    {
        var old = before.Chapters.SelectMany(c => c.Items).Where(i => i.Id is not null).ToDictionary(i => i.Id!);
        var result = new List<Shown>();
        foreach (var i in after.Chapters.SelectMany(c => c.Items).Where(i => i.Id is not null))
        {
            if (!old.TryGetValue(i.Id!, out var was)) { result.Add(new(i.Name, true, i.Facts, i.Blocks)); continue; }
            var seen = was.Blocks.Select(Plain).ToHashSet();
            var fresh = i.Blocks.Where(b => !seen.Contains(Plain(b))).ToList();
            var facts = i.Facts.Where(f => !was.Facts.Any(w => w.Label == f.Label && Unlink(w.Value) == Unlink(f.Value))).ToList();
            if (fresh.Count > 0 || facts.Count > 0) result.Add(new(i.Name, false, facts, fresh));
        }
        return result;
    }

    private static string Plain(BookBlock b) => $"{b.Kind}|{Unlink(b.Text)}|{string.Join('|', (b.Rows ?? []).Select(r => r.Label + "=" + Unlink(r.Value)))}";
    private static string Unlink(string t) => LinkPattern().Replace(t, "$1");

    private static bool Names(string text, string name, bool anyCase) =>
        Regex.IsMatch(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", anyCase ? RegexOptions.IgnoreCase : RegexOptions.None);

    [GeneratedRegex(@"\[([^\]]*)\]\(#[^)]*\)")] private static partial Regex LinkPattern();
}
