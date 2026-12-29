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

/// <summary>What showing a map or a pin would do.</summary>
/// <param name="Pins">What the group will newly see on the map.</param>
/// <param name="Names">Things those notes name that the group hasn't learned.</param>
/// <param name="Others">Other groups whose map would change too.</param>
public sealed record MapPreview(string Name, bool NewMap, IReadOnlyList<BookPin> Pins, IReadOnlyList<string> Names, IReadOnlyList<string> Others, IReadOnlyList<string> Blocked);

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

    /// <summary>Sends one group its own version of one article now, instead of at the next publish. Nothing changes for anyone else.</summary>
    public bool SendVersion(string groupId, string article)
    {
        lock (_lock)
        {
            if (!store.HasSnapshot) return false;
            var draft = store.DraftSnapshot([article], groupId, onlyTheirs: true);
            // If they were just given it, sending it now includes that.
            var groups = store.Load().Groups.Select(g => g.Id == groupId && g.Pending.Contains(article) ? g.Live with { Articles = g.Live.Articles.Append(article).ToHashSet() } : g.Live).ToList();
            var world = store.Copy(draft).Load().With(groups);
            var group = groups.FirstOrDefault(g => g.Id == groupId) ?? throw new InvalidEditException("That group no longer exists.");
            if (BookBuilder.Build(world, group).Problems is { Count: > 0 } problems)
            {
                Directory.Delete(draft, true);
                throw new InvalidEditException($"It was saved, but not sent. {string.Join(" ", problems)}");
            }
            store.ReleasePending(groupId, article);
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

    public MapPreview PreviewMap(string groupId, string mapId, string? pinId)
    {
        lock (_lock)
        {
            var (preview, draft) = WorkMap(groupId, mapId, pinId);
            if (draft is not null) Directory.Delete(draft, true);
            return preview;
        }
    }

    /// <summary>Shows a group a map, or one pin on a map it has.</summary>
    public bool RevealMap(string groupId, string mapId, string? pinId)
    {
        lock (_lock)
        {
            var (preview, draft) = WorkMap(groupId, mapId, pinId);
            if (preview.Blocked.Count > 0)
            {
                if (draft is not null) Directory.Delete(draft, true);
                throw new InvalidEditException(string.Join(" ", preview.Blocked));
            }
            store.Learn(groupId, [new(pinId is null ? "map/" + mapId : "pin/" + pinId)], DateTimeOffset.UtcNow);
            if (draft is null) return false;
            store.UseSnapshot(draft);
            publisher.WriteSite();
            return true;
        }
    }

    private (MapPreview Preview, string? Draft) WorkMap(string groupId, string mapId, string? pinId)
    {
        var live = store.Load();
        live = live.With([.. live.Groups.Select(g => g.Live)]);
        var group = live.Groups.FirstOrDefault(g => g.Id == groupId) ?? throw new InvalidEditException("That group no longer exists.");
        var theirs = live.For(group);
        var map = theirs.Maps.FirstOrDefault(m => m.Id == mapId) ?? throw new KeyNotFoundException(mapId);
        var pin = pinId is null ? null : map.Pins.FirstOrDefault(p => p.Id == pinId) ?? throw new KeyNotFoundException(pinId);
        if (pin?.Group is not null && pin.Group != groupId) throw new InvalidEditException("That pin belongs to another group.");

        var before = store.HasSnapshot ? store.Snapshot.Load().With(live.Groups) : live;
        var sent = before.For(group).Maps.FirstOrDefault(m => m.Id == mapId);
        if (pin is not null && !(sent is not null && Maps.Sees(group, sent)))
            return (new(pin.Name, false, [], [], [], [$"{group.Name} can't see this map yet. Show them the map first."]), null);

        var draft = store.HasSnapshot ? store.DraftSnapshot([]) : null;
        if (draft is not null)
        {
            var copy = store.Copy(draft);
            if (live.Maps.FirstOrDefault(m => m.Id == mapId) is { } shared) copy.BringMap(live, shared, pin is null ? null : shared.Pins.FirstOrDefault(p => p.Id == pin.Id));
            // Their own changes to it. The first time they get the map, that is everything they have on it.
            foreach (var key in pin is not null ? [pin.Key] : sent is not null ? [map.Key] : store.OnMapFor(live, groupId, mapId).Prepend(map.Key)) copy.BringVersion(store, groupId, key);
            copy.AddSources(live, map.Pins.SelectMany(p => Links.Shown(p.Note)));
        }
        var later = group with { Articles = group.Articles.Append(pin?.Key ?? map.Key).ToHashSet() };
        var after = (draft is null ? live : store.Copy(draft).Load()).With([.. live.Groups.Select(g => g.Id == groupId ? later : g)]);

        BookMap? Theirs(World w, Reader r) => BookBuilder.Build(w, r).Maps.FirstOrDefault(m => m.Id == mapId);
        static string Text(BookPin p) => $"{p.Name}|{p.X}|{p.Y}|{p.Size}|{p.Color}|{string.Join('|', p.Note.Select(b => b.Text))}";
        static string Whole(BookMap? m) => m is null ? "" : m.Name + m.File + string.Join('\n', m.Pins.Select(Text));
        var was = Theirs(before, group);
        var book = BookBuilder.Build(after, later);
        var now = book.Maps.First(m => m.Id == mapId);
        var seen = (was?.Pins ?? []).Select(Text).ToHashSet();
        var pins = now.Pins.Where(p => !seen.Contains(Text(p))).ToList();
        var words = string.Join('\n', pins.SelectMany(p => p.Note.Select(b => b.Text).Prepend(p.Name)));
        var names = after.For(later).Articles.Where(a => !later.Knows(a) && a.Aliases.Prepend(a.Name).Any(n => Names(words, n, a.SecretName))).Select(a => a.Name).ToList();
        var others = live.Groups.Where(g => g.Id != groupId && Whole(Theirs(before, g)) != Whole(Theirs(after, g))).Select(g => g.Name).ToList();
        return (new(pin?.Name ?? now.Name, was is null, pins, names, others, book.Problems), draft);
    }

    private (RevealPreview Preview, string? Draft) Work(string groupId, IReadOnlyList<RevealItem> asked)
    {
        if (asked.Count == 0) throw new InvalidEditException("Pick at least one thing to reveal.");
        var items = store.WithPartIds(asked, groupId);
        var live = store.Load();
        live = live.With([.. live.Groups.Select(g => g.Live)]); // what is waiting for a publish isn't known yet
        var group = live.Groups.FirstOrDefault(g => g.Id == groupId) ?? throw new InvalidEditException("That group no longer exists.");
        var ids = items.Select(i => i.Article).Distinct().ToList();
        var draft = store.HasSnapshot ? store.DraftSnapshot(ids, groupId) : null;

        var before = draft is null ? live : store.Snapshot.Load().With(live.Groups);
        var later = group with
        {
            Articles = group.Articles.Concat(ids).ToHashSet(),
            Parts = group.Parts.Concat(items.Where(i => i.Part is not null).Select(i => $"{i.Article}#{i.Part}")).ToHashSet(),
        };
        var after = (draft is null ? live : store.Copy(draft).Load()).With([.. live.Groups.Select(g => g.Id == groupId ? later : g)]);

        var book = BookBuilder.Build(after, later);
        var shown = Changes(BookBuilder.Build(before, group), book);
        var others = live.Groups.Where(g => g.Id != groupId)
            .Select(g => new OtherChange(g.Name, [.. Changes(BookBuilder.Build(before, g), BookBuilder.Build(after, g)).Select(s => s.Name)])).Where(o => o.Articles.Count > 0).ToList();

        (live, after) = (live.For(group), after.For(later)); // from here on, only what this group has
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
