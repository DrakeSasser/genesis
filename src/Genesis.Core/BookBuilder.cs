using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <param name="Index">For the DM: which DM-only block of the article this is, so it can be revealed.</param>
public sealed record BookBlock(string Kind, string Text, IReadOnlyList<Fact>? Rows = null, int? Index = null, IReadOnlyList<string>? KnownBy = null);
public sealed record Fact(string Label, string Value);
/// <param name="Beats">For the DM: the story beats that happen in this article.</param>
/// <param name="Reference">For the DM: the entry in their own books that this is.</param>
/// <param name="ShowReference">For the DM: players can see which book that is.</param>
/// <param name="Waiting">For the DM: which of the groups in KnownBy only get it at the next publish.</param>
/// <param name="Version">For the DM, in a group's version: "changed" from the base, or the group's "own". Conflicts is how many places need a decision.</param>
/// <param name="VersionsOf">For the DM, in the base: the groups that have changed it.</param>
public sealed record BookItem(string? Id, string Anchor, string Name, int Depth, bool IsGroup, bool RunIn, bool Lead, int Words,
    IReadOnlyList<string> KnownBy, IReadOnlyList<Fact> Facts, IReadOnlyList<BookBlock> Blocks, IReadOnlyList<NamedId>? Beats = null, IReadOnlyList<string>? Waiting = null, string? Reference = null, bool? ShowReference = null,
    string? Version = null, int? Conflicts = null, IReadOnlyList<string>? VersionsOf = null);

/// <summary>One reveal, newest first on the player's page.</summary>
public sealed record RecentItem(string Anchor, string Name, DateTimeOffset When, IReadOnlyList<BookBlock> Blocks);
public sealed record BookChapter(string Slug, int Number, string Title, IReadOnlyList<BookBlock> Intro, IReadOnlyList<BookBlock> Outro, IReadOnlyList<BookItem> Items,
    string? Version = null, int? Conflicts = null, IReadOnlyList<string>? VersionsOf = null);
public sealed record NamedId(string Id, string Name);
/// <param name="Shared">For players: entries from shareable books that something here links to.</param>
/// <param name="Rules">For players: rules that something here opens, of a kind they can't look up themselves.</param>
public sealed record Book(string Title, string? Cover, string Reader, IReadOnlyList<NamedId> Readers, IReadOnlyList<BookChapter> Chapters,
    IReadOnlyList<NamedId> Unplaced, IReadOnlyList<string> Problems, IReadOnlyList<RecentItem> Recent, IReadOnlyList<BookMap> Maps, IReadOnlyList<SharedEntry>? Shared = null, IReadOnlyList<OpenRule>? Rules = null);

/// <summary>Assembles small articles into one book for one reader, smoothing the joins on the way.</summary>
public static partial class BookBuilder
{
    private const int RunInWords = 45;

    /// <summary>A group always gets its own version of the world. For the DM it is the one given, so theirs is "world.For(group)".</summary>
    public static Book Build(World world, Reader reader)
    {
        world = world.For(reader);
        var readable = world.Articles.Select(a => ReadingFilter.For(reader, a)).OfType<ReadableArticle>().ToDictionary(a => a.Id);
        var problems = new List<string>();
        var placed = new HashSet<string>();
        var chapters = new List<BookChapter>();

        foreach (var chapter in world.Outline)
        {
            var listed = chapter.Nodes.Select(n => (Node: n, Article: n.IsGroup ? null : world.Find(n.Title))).ToList();
            var nodes = new List<(OutlineNode Node, Article? Article)>();
            foreach (var (node, article) in listed)
            {
                if (node.IsGroup) { nodes.Add((node, null)); continue; }
                if (article is null) { if (reader.IsDm) problems.Add($"The outline lists \"{node.Title}\", but there is no article with that name"); }
                else if (placed.Add(article.Id)) nodes.Add((node, article));
                else if (reader.IsDm) problems.Add($"\"{node.Title}\" is in the outline twice, so only the first is used");
            }

            var keep = nodes.Where((n, i) => n.Node.IsGroup
                ? nodes.Skip(i + 1).TakeWhile(x => x.Node.Depth > n.Node.Depth).Any(x => x.Article is not null && readable.ContainsKey(x.Article.Id))
                : n.Article is not null && readable.ContainsKey(n.Article.Id)).ToList();
            var slug = chapter.Slug;
            var edges = world.Chapter(slug);
            if (keep.Count == 0 && !reader.IsDm) continue;

            var items = keep.Select((n, i) =>
            {
                if (n.Article is null) return new BookItem(null, $"group-{slug}-{World.Slug(n.Node.Title)}", n.Node.Title, n.Node.Depth, true, false, false, 0, [], [], []);
                var a = readable[n.Article.Id];
                var leaf = i + 1 == keep.Count || keep[i + 1].Node.Depth <= n.Node.Depth;
                var blocks = Smooth(a.Blocks, world, readable, reader, a.Id);
                var lead = a.Id == "overview/introduction";
                var runIn = leaf && !lead && a.Facts.Count == 0 && (a.Type == WorldStore.Term || a.WordCount < RunInWords)
                    && (blocks.Count == 0 || blocks[0].Kind == "text" && !ListOrHeadingPattern().IsMatch(blocks[0].Text));
                if (!reader.IsDm && n.Article is { ShowReference: true, Reference: { } from } && Sourced(world, from, "") is { } mark) blocks.Add(new("source", mark));
                return new BookItem(a.Id, Anchor(a.Id), a.Name, n.Node.Depth, false, runIn, lead, a.WordCount,
                    reader.IsDm ? [.. world.Groups.Where(g => g.Knows(n.Article)).Select(g => g.Name)] : [],
                    [.. a.Facts.Select(f => new Fact(f.Label, SmoothText(f.Value, world, readable, reader)))], blocks, reader.IsDm && world.Beats.Where(b => b.Place == n.Article.Id).Select(b => new NamedId(b.Id, b.Name)).ToList() is { Count: > 0 } beats ? beats : null,
                    reader.IsDm && world.Groups.Where(g => g.Knows(n.Article) && !g.Live.Knows(n.Article)).Select(g => g.Name).ToList() is { Count: > 0 } waiting ? waiting : null, reader.IsDm ? n.Article.Reference : null, reader.IsDm && n.Article.ShowReference ? true : null,
                    !reader.IsDm || !world.Merges.ContainsKey(a.Id) ? null : world.Base.ById(a.Id) is null ? "own" : "changed",
                    reader.IsDm && world.Merges.GetValueOrDefault(a.Id)?.Conflicts is > 0 and var clashes ? clashes : null,
                    reader.IsDm && world.VersionOf is null && world.Groups.Where(g => world.Versions.GetValueOrDefault(g.Id)?.Articles.ContainsKey(a.Id) == true).Select(g => g.Name).ToList() is { Count: > 0 } own ? own : null);
            }).ToList();

            var showEdges = reader.IsDm || edges.Article.KnownToAll;
            IReadOnlyList<BookBlock> Edge(string text) => showEdges ? Smooth(ReadingFilter.Text(reader, edges.Article.Id, text), world, readable, reader) : [];
            chapters.Add(new(slug, chapters.Count + 1, chapter.Title, Edge(edges.Intro), Edge(edges.Outro), items,
                reader.IsDm ? world.Changed("chapters/" + slug) : null, reader.IsDm ? world.Clashes("chapters/" + slug) : null, reader.IsDm ? world.ChangedBy("chapters/" + slug) : null));
        }

        var maps = MapsFor(world, reader, readable);
        if (reader.IsDm)
            foreach (var a in world.Articles)
            {
                var found = new List<string>();
                Blocks.Split(a.Body, found);
                problems.AddRange(found.Select(p => $"{a.Name}: {p}"));
            }
        var recent = Recent(world, reader, readable, placed);
        List<SharedEntry>? shared = null;
        List<OpenRule>? rules = null;
        if (!reader.IsDm)
        {
            shared = [.. PlayerTexts(chapters, maps, recent).SelectMany(Links.Marks).Select(m => m.Key).Where(k => k.Length > 0).Distinct().Select(world.Shared).OfType<SharedEntry>()];
            rules = [.. PlayerTexts(chapters, maps, recent).SelectMany(RuleBook.Marks).Distinct().Select(m => (m.Edition, Entry: world.Rules?.ById(m.Edition, m.Id))).Where(r => r.Entry is not null && !world.RuleSharing.Opens(r.Entry.Kind))
                .Select(r => new OpenRule(r.Edition, r.Entry!.Id, r.Entry.Kind, r.Entry.Name, r.Entry.About, r.Entry.Text))];
            problems.AddRange(Leaks(world, readable, chapters, maps, shared));
        }

        var unplaced = reader.IsDm ? world.Articles.Where(a => !placed.Contains(a.Id)).Select(a => new NamedId(a.Id, a.Name)).ToList() : [];
        return new(world.Title, world.Cover(reader), reader.Id, [.. world.Readers.Select(r => new NamedId(r.Id, r.Name))], chapters, unplaced, problems, recent, maps, shared is { Count: > 0 } ? shared : null, rules is { Count: > 0 } ? rules : null);
    }

    private const int RecentReveals = 5;

    /// <summary>What a group learned in its last few reveals. An article learned together with one of its secrets is listed once, as the secret.</summary>
    private static List<RecentItem> Recent(World world, Reader reader, Dictionary<string, ReadableArticle> readable, HashSet<string> placed)
    {
        var result = new List<RecentItem>();
        foreach (var reveal in reader.Learned.GroupBy(l => l.When).OrderByDescending(g => g.Key).Take(RecentReveals))
            foreach (var l in reveal.Where(l => l.Part is not null || !reveal.Any(o => o.Article == l.Article && o.Part is not null)))
            {
                if (world.Maps.FirstOrDefault(m => l.Article == m.Key || m.Pins.Any(p => l.Article == p.Key)) is { } map)
                {
                    var pin = map.Pins.FirstOrDefault(p => l.Article == p.Key);
                    if (pin is null ? !Maps.Sees(reader, map) : !Maps.Sees(reader, map, pin)) continue;
                    result.Add(new(pin is null ? "map-" + map.Id : "pin-" + pin.Id, pin?.Name ?? map.Name, l.When, pin is null ? [] : Note(pin, world, readable, reader)));
                    continue;
                }
                if (!readable.TryGetValue(l.Article, out var a) || !placed.Contains(a.Id)) continue;
                var blocks = l.Part is null ? a.Blocks.Where(b => b.Kind == BlockKind.Text).Take(1).Select(FirstParagraph)
                    : reader.Parts.Contains($"{l.Article}#{l.Part}") ? ReadingFilter.Part(reader, world.ById(l.Article)!, l.Part) : [];
                result.Add(new(Anchor(a.Id), a.Name, l.When, Smooth([.. blocks], world, readable, reader)));
            }
        return result;
    }

    /// <summary>The maps this reader has, with only the pins they may see. A pin's note is filtered like an article.</summary>
    private static List<BookMap> MapsFor(World world, Reader reader, Dictionary<string, ReadableArticle> readable) =>
        [.. world.Maps.Where(m => Maps.Sees(reader, m)).Select(m =>
        {
            var pins = m.Pins.Where(p => Maps.Sees(reader, m, p)).Select(p =>
            {
                var article = p.Article is not null && readable.TryGetValue(p.Article, out var a) ? a : null;
                var pin = new BookPin(p.Id, p.Name, p.X, p.Y, p.Size, p.Color, Note(p, world, readable, reader), article is null ? null : Anchor(article.Id), article?.Name);
                return !reader.IsDm ? pin : pin with
                {
                    Edit = new(p.Name, p.Note, p.X, p.Y, p.Size, p.Color, p.Article, p.Group, p.KnownToAll),
                    KnownBy = Who(world, g => p.Group is null ? p.KnownToAll || g.Articles.Contains(p.Key) : p.Group == g.Id && g.Articles.Contains(p.Key)),
                    Waiting = Who(world, g => g.Pending.Contains(p.Key)), Version = world.Changed(p.Key), Conflicts = world.Clashes(p.Key), VersionsOf = world.ChangedBy(p.Key),
                };
            }).ToList();
            var markers = (reader.IsDm ? world.Groups : [reader]).Where(g => g.Markers.ContainsKey(m.Id)).Select(g => new BookMarker(g.Id, g.Name, g.Markers[m.Id].X, g.Markers[m.Id].Y)).ToList();
            var map = new BookMap(m.Id, m.Name, reader.IsDm && (m.Picture.Still is not null || Math.Max(m.Picture.Width, m.Picture.Height) <= 8192) ? m.Picture.File : m.Picture.Copy, m.Picture.Still, m.Picture.Width, m.Picture.Height, pins, markers);
            return !reader.IsDm ? map : map with { KnownToAll = m.KnownToAll, KnownBy = Who(world, g => Maps.Sees(g, m)), Waiting = Who(world, g => g.Pending.Contains(m.Key)), Picture = m.Picture, Version = world.Changed(m.Key), Conflicts = world.Clashes(m.Key), VersionsOf = world.ChangedBy(m.Key) };
        })];

    private static List<string> Who(World world, Func<Reader, bool> which) => [.. world.Groups.Where(which).Select(g => g.Id)];
    private static List<BookBlock> Note(MapPin p, World world, Dictionary<string, ReadableArticle> readable, Reader reader) => Smooth(ReadingFilter.Text(reader, p.Key, p.Note), world, readable, reader);

    /// <summary>Some text of the DM's that isn't in the book, with its links working.</summary>
    public static IReadOnlyList<BookBlock> Passage(World world, string text) =>
        Smooth(ReadingFilter.Text(Reader.Dm, "", text), world, world.Articles.Select(a => ReadingFilter.For(Reader.Dm, a)).OfType<ReadableArticle>().ToDictionary(a => a.Id), Reader.Dm);

    private static Block FirstParagraph(Block b) =>
        b with { Text = b.Text.Split("\n\n").FirstOrDefault(p => p.Trim().Length > 0 && !ListOrHeadingPattern().IsMatch(p.TrimStart())) ?? "" };

    public static string Anchor(string id) => id.Replace('/', '-');

    /// <summary>Names that are spoilers in themselves, found in text this group can read.</summary>
    private static IEnumerable<string> Leaks(World world, Dictionary<string, ReadableArticle> readable, List<BookChapter> chapters, List<BookMap> maps, List<SharedEntry> shared)
    {
        var all = string.Join('\n', PlayerTexts(chapters, maps, []).Concat(maps.SelectMany(m => m.Pins.Select(p => p.Name).Prepend(m.Name))).Concat(shared.SelectMany(s => new[] { s.Name, s.Text })));
        foreach (var a in world.Articles.Where(a => a.SecretName && !readable.ContainsKey(a.Id)))
            foreach (var name in a.Aliases.Prepend(a.Name))
                if (Regex.IsMatch(all, $@"(?<!\w){Regex.Escape(name)}(?!\w)", RegexOptions.IgnoreCase))
                    yield return $"This group can see the secret name \"{name}\"";
    }

    /// <summary>All the text in a player's book.</summary>
    internal static IEnumerable<string> PlayerTexts(IEnumerable<BookChapter> chapters, IEnumerable<BookMap> maps, IEnumerable<RecentItem> recent) =>
        chapters.SelectMany(c => c.Intro.Concat(c.Outro).Concat(c.Items.SelectMany(i => i.Blocks))).Concat(maps.SelectMany(m => m.Pins).SelectMany(p => p.Note)).Concat(recent.SelectMany(r => r.Blocks))
            .SelectMany(b => (b.Rows ?? []).Select(r => $"{r.Label} {r.Value}").Prepend(b.Text)).Concat(chapters.SelectMany(c => c.Items).SelectMany(i => i.Facts).Select(f => f.Value));

    /// <summary>Words with the book they come from. Null if there's nothing to say about it.</summary>
    private static string? Sourced(World world, string name, string words) =>
        world.Sources.GetValueOrDefault(Links.Plain(name)) is { } s ? Links.Mark(words, s, s.Key is not null && world.Shared(s.Key) is not null) : null;

    /// <summary>
    /// A link to the free rules. Players can open it, unless it has its own words, which may be hiding what it is, or it is a kind
    /// they can't look up. Then the DM decides for each link, by adding "|show".
    /// </summary>
    private static string Ruled(World world, Reader reader, Match rule, string? rest)
    {
        var link = Links.Read(rule.Groups[2].Value, rest);
        var words = rest is null ? link.Words.Replace('-', ' ') : link.Words;
        if (world.Rules?.Find(rule.Groups[1].Value, link.Name, rule.Groups[3].Success ? rule.Groups[3].Value : null) is not var (edition, entry)) return reader.IsDm ? RuleBook.Mark(words, "", "") : words;
        if (rest is null && words == entry.Id.Replace('-', ' ')) words = entry.Name;
        var open = rest is null ? world.RuleSharing.Opens(entry.Kind) : link.Show;
        return reader.IsDm ? RuleBook.Mark(words, edition, entry.Id, open ? "open" : "words") : open ? RuleBook.Mark(words, edition, entry.Id) : words;
    }

    private static List<BookBlock> Smooth(IReadOnlyList<Block> blocks, World world, Dictionary<string, ReadableArticle> readable, Reader reader, string? id = null)
    {
        var result = new List<BookBlock>();
        var secrets = 0;
        foreach (var b in blocks)
        {
            var text = SmoothText(b.Text, world, readable, reader);
            if (b.Kind is BlockKind.Dm or BlockKind.Hook) { text = LabelPattern().Replace(text, ""); if (text.Length > 0) text = char.ToUpperInvariant(text[0]) + text[1..]; }
            var kind = b.Kind switch { BlockKind.Dm => "dm", BlockKind.Hook => "hook", BlockKind.ReadAloud => "read-aloud", _ => "text" };
            if (kind == "dm" && id is not null)
            {
                var known = b.PartId is null ? [] : world.Groups.Where(g => g.Parts.Contains($"{id}#{b.PartId}")).Select(g => g.Name).ToList();
                result.Add(new(kind, text, null, secrets++, known));
                continue;
            }
            if (kind != "text") { result.Add(new(kind, text)); continue; }
            var at = 0;
            foreach (Match m in StatsPattern().Matches(text))
            {
                Add(text[at..m.Index]);
                result.Add(new("stats", "", [.. m.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(l => l.Split(": ", 2)).Select(p => new Fact(p[0], p[1]))]));
                at = m.Index + m.Length;
            }
            Add(text[at..]);
        }
        return result;

        void Add(string t) { t = t.Trim(); if (t.Length > 0) result.Add(new("text", t)); }
    }

    private static string SmoothText(string text, World world, Dictionary<string, ReadableArticle> readable, Reader reader)
    {
        text = ImagePattern().Replace(text, m => world.HasImage(m.Groups[1].Value)
            ? $"![](/api/images/{Uri.EscapeDataString(m.Groups[1].Value)})" : "{gap: Image missing}");
        text = LinkPattern().Replace(text, m =>
        {
            var the = m.Groups[1].Value;
            var target = m.Groups[2].Value.Trim();
            var shown = m.Groups[3].Success ? m.Groups[3].Value.Trim() : target;
            var rule = RulePattern().Match(target);
            if (target.StartsWith("ref:")) // a place in the DM's own books. Players get the words, and the source if the DM lets them see it
            {
                var link = Links.Read(target[4..], m.Groups[3].Success ? m.Groups[3].Value : null);
                var from = link.Show ? Sourced(world, link.Name, link.Words) : null;
                if (!reader.IsDm) return the + (from ?? link.Words);
                return the + $"{{ref: {link.Name}|{link.Words}|{(from is null ? "" : from.EndsWith("|}") ? "source" : "open")}}}";
            }
            if (rule.Success) return the + Ruled(world, reader, rule, m.Groups[3].Success ? m.Groups[3].Value : null);
            if (the.Length > 0 && shown.StartsWith("The ")) shown = shown[4..]; // "the The Gull and Anchor"
            var article = world.Find(target);
            if (article is null) return the + (reader.IsDm && !world.IsGone(target) ? $"{{missing: {shown}}}" : shown);
            return the + (readable.ContainsKey(article.Id) ? $"[{shown}](#{Anchor(article.Id)})" : shown);
        });
        text = SpaceBeforePunctuationPattern().Replace(text, "");
        text = DoubleSpacePattern().Replace(text, " ");
        text = StrayDotPattern().Replace(text, "$1");
        return RunOnHeadingPattern().Replace(text, "**$1** "); // a title line its own sentence continues
    }

    [GeneratedRegex(@"!\[\[(.*?)\]\]")] private static partial Regex ImagePattern();
    [GeneratedRegex(@"(\b[Tt]he )?\[\[([^\]|]+)(?:\|([^\]]+))?\]\]")] private static partial Regex LinkPattern();
    [GeneratedRegex(@"^(rule|condition|spell|class|species|feat|background|gear|item|monster|feature):([^@]+?)\s*(?:@(\d+))?$")] private static partial Regex RulePattern();
    [GeneratedRegex(@"(?<=\S)[ \t]+(?=[,.;)])")] private static partial Regex SpaceBeforePunctuationPattern();
    [GeneratedRegex(@"(?<=\S) {2,}(?=\S)")] private static partial Regex DoubleSpacePattern();
    [GeneratedRegex(@"^(\d+\. )\.", RegexOptions.Multiline)] private static partial Regex StrayDotPattern();
    [GeneratedRegex(@"^# (.+)\n\n(?=[a-z])", RegexOptions.Multiline)] private static partial Regex RunOnHeadingPattern();
    [GeneratedRegex(@"^\*\*(?:Secret|Potential plot)\s*:?\*\*\s*:?\s*")] private static partial Regex LabelPattern();
    [GeneratedRegex(@"^(?:[A-Z][\w ]{2,18}: [^\n]{1,40}(?:\n+|\z)){3,}", RegexOptions.Multiline)] private static partial Regex StatsPattern();
    [GeneratedRegex(@"^(?:#|[-*] |\d+\. |!)")] private static partial Regex ListOrHeadingPattern();
}
