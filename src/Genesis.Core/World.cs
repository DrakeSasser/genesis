using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>The optional intro and outro of one chapter, kept together in one small file.</summary>
public sealed record ChapterEdges(Article Article, string Intro, string Outro);

/// <summary>Everything in the world folder at one moment.</summary>
public sealed partial class World
{
    private readonly Dictionary<string, Article> _byId;
    private readonly Dictionary<string, Article> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ChapterEdges> _chapters;
    private readonly Dictionary<string, World> _versions = [];
    private readonly HashSet<string> _images;

    internal World(IReadOnlyList<Article> articles, IReadOnlyList<OutlineChapter> outline, Dictionary<string, ChapterEdges> chapters,
        IReadOnlyList<Reader> groups, HashSet<string> images, string title)
    {
        Title = title;
        Articles = articles;
        Outline = outline;
        Groups = groups;
        _chapters = chapters;
        _images = images;
        _byId = articles.ToDictionary(a => a.Id);
        foreach (var a in articles) _byName.TryAdd(Straight(a.Name), a);
        foreach (var a in articles) foreach (var alias in a.Aliases) _byName.TryAdd(Straight(alias), a);
    }

    /// <summary>Story beats, in order.</summary>
    public IReadOnlyList<Beat> Beats { get; internal set; } = [];

    public IReadOnlyList<WorldMap> Maps { get; internal set; } = [];

    /// <summary>Where linked things come from, by plain name. Only has names whose source players may see.</summary>
    internal IReadOnlyDictionary<string, Source> Sources { get; set; } = new Dictionary<string, Source>();
    internal Func<string, SharedEntry?> Shared { get; set; } = _ => null;
    internal RuleBook? Rules { get; set; }
    internal RuleSharing RuleSharing { get; set; } = new();

    /// <summary>What each group's version changes, by the group's id. Only for groups that have changes.</summary>
    public IReadOnlyDictionary<string, GroupVersion> Versions { get; internal set; } = new Dictionary<string, GroupVersion>();

    /// <summary>Set when this is one group's version of the world. Base is the world it is a version of.</summary>
    public Reader? VersionOf { get; private init; }
    public World Base { get => field ?? this; private init; }

    /// <summary>How each changed article was put together, in a group's version.</summary>
    public IReadOnlyDictionary<string, Merged> Merges { get; private init; } = new Dictionary<string, Merged>();
    private HashSet<string> Gone { get; init; } = [];

    /// <summary>An article, or a map, pin, story beat or chapter written as one. See <see cref="Things"/>.</summary>
    public Article? Item(string id)
    {
        var bare = Things.Bare(id);
        return Things.Kind(id) switch
        {
            "map" => Maps.FirstOrDefault(m => m.Id == bare) is { } m ? Things.From(m) : null,
            "pin" => Maps.SelectMany(m => m.Pins.Where(p => p.Id == bare).Select(p => Things.From(p, m.Id))).FirstOrDefault(),
            "beat" => Beats.FirstOrDefault(b => b.Id == bare) is { } b ? Things.From(b) : null,
            "chapters" => Outline.FirstOrDefault(c => c.Slug == bare) is { } c ? Things.From(bare, c.Title, Chapter(bare)) : null,
            _ => ById(id),
        };
    }

    /// <summary>The groups whose version of something is their own.</summary>
    public IReadOnlyList<string>? ChangedBy(string id) => VersionOf is null && Groups.Where(g => Versions.GetValueOrDefault(g.Id)?.Own(id) is not null).Select(g => g.Name).ToList() is { Count: > 0 } names ? names : null;

    /// <summary>"changed" or "own" for something in a group's version that differs from the base.</summary>
    public string? Changed(string id) => Merges.ContainsKey(id) ? Base.Item(id) is null ? "own" : "changed" : null;
    public int? Clashes(string id) => Merges.GetValueOrDefault(id)?.Conflicts is > 0 and var n ? n : null;

    /// <summary>True for a name that this group's version leaves out, so a link to it isn't a mistake.</summary>
    public bool IsGone(string name) => Gone.Contains(Straight(name));

    /// <summary>
    /// The world as it is for one group: the base, with that group's changes. Everything made for a group goes through here, because
    /// <see cref="BookBuilder.Build"/> does. Articles, chapters and notes are changed here only in memory.
    /// </summary>
    public World For(Reader group)
    {
        if (group.IsDm || VersionOf?.Id == group.Id) return this;
        if (VersionOf is not null) return Base.For(group);
        if (_versions.TryGetValue(group.Id, out var made)) return made;
        return _versions[group.Id] = Apply(group, Versions.GetValueOrDefault(group.Id) ?? GroupVersion.None);
    }

    private World Apply(Reader group, GroupVersion v)
    {
        var merges = new Dictionary<string, Merged>();
        // A group's version of something, combined with the base's. Null for what it leaves out.
        Article? Theirs(Article a)
        {
            if (v.Dropped.Contains(a.Id)) return null;
            if (v.Own(a.Id) is not { } own) return a;
            return (merges[a.Id] = own.Start is null ? new(own.Theirs.Copy(), [], []) : Merge.Combine(own.Start, own.Theirs, a)).Article;
        }
        Article Only(OwnArticle o) => (merges[o.Id] = new(o.Theirs.Copy(), [], [])).Article;
        IEnumerable<OwnArticle> Extra(string kind) => v.Extras.Values.Where(o => Things.Kind(o.Id) == kind && Item(o.Id) is null && !v.Dropped.Contains(o.Id));

        var articles = Articles.Select(Theirs).OfType<Article>().Concat(v.Articles.Values.Where(o => ById(o.Id) is null && !v.Dropped.Contains(o.Id)).Select(Only)).Select(a => a.Copy()).ToList();

        // Files use the base's names everywhere, so renaming something in the base reaches every group. Here they get the group's.
        var names = articles.Where(a => ById(a.Id) is { } b && b.Name != a.Name).Select(a => (From: ById(a.Id)!.Name, To: a.Name)).ToList();
        string Named(string text) { foreach (var (from, to) in names) text = WorldStore.RenameLinks(text, from, to); return text; }
        foreach (var a in articles) a.Body = Named(a.Body);

        var outline = OutlineFor(v, articles);
        var chapters = _chapters.ToDictionary();
        foreach (var c in v.Extras.Values.Where(o => Things.Kind(o.Id) == "chapters" && !v.Dropped.Contains(o.Id)))
            chapters[Things.Bare(c.Id)] = Edges(Item(c.Id) is { } now ? Theirs(now)! : Only(c));
        if (names.Count > 0) chapters = chapters.ToDictionary(c => c.Key, c => c.Value with { Intro = Named(c.Value.Intro), Outro = Named(c.Value.Outro) });

        bool Same(string id) => v.Own(id) is null && !v.Dropped.Contains(id); // follows the base
        MapPin? Pin(MapPin? was, Func<Article?> now) => (was is not null && Same(was.Key) ? was : now() is { } a ? Things.ToPin(a, was) : null) is { } p ? p with { Note = Named(p.Note) } : null;
        var pins = Extra("pin").ToLookup(o => Things.MapOf(o.Theirs) ?? "");
        List<MapPin> PinsOn(string map, IEnumerable<MapPin> known) =>
            [.. known.Where(p => p.Group is null || p.Group == group.Id).Select(p => Pin(p, () => Theirs(Things.From(p, map)))).Concat(pins[map].Select(o => Pin(null, () => Only(o)))).OfType<MapPin>()];
        List<WorldMap> maps = [.. Maps.Select(m => PinsOn(m.Id, m.Pins) is var on && Same(m.Key) ? m with { Pins = on } : Theirs(Things.From(m)) is { } now ? Things.ToMap(now, on) ?? m with { Pins = on } : null).OfType<WorldMap>(),
            .. Extra("map").Select(o => Things.ToMap(Only(o), PinsOn(Things.Bare(o.Id), []))).OfType<WorldMap>()];
        foreach (var o in pins.Where(m => maps.All(x => x.Id != m.Key)).SelectMany(m => m)) Only(o); // its map is gone, but it is still theirs

        var beats = Beats.Select(b => Same(Things.BeatKey(b.Id)) ? b : Theirs(Things.From(b)) is { } now ? Things.ToBeat(now) : null).OfType<Beat>().Concat(Extra("beat").Select(o => Things.ToBeat(Only(o)))).ToDictionary(b => Things.BeatKey(b.Id));
        var inOrder = Order.Moved([.. beats.Keys.Where(k => Beats.Any(b => Things.BeatKey(b.Id) == k))], v.Places.Where(p => Things.Kind(p.Key) == "beat"), beats.ContainsKey);

        return new([.. articles.OrderBy(a => a.Id, StringComparer.Ordinal)], outline, chapters, Groups, _images, Title)
        {
            Beats = [.. inOrder.Concat(beats.Keys.Except(inOrder)).Select(k => beats[k])], Maps = maps,
            Sources = Sources, Shared = Shared, Rules = Rules, RuleSharing = RuleSharing, Versions = Versions, VersionOf = group, Base = this, Merges = merges,
            Gone = [.. v.Dropped.Select(ById).OfType<Article>().SelectMany(a => a.Aliases.Prepend(a.Name)).Select(Straight)],
        };
    }

    /// <summary>A chapter's intro and outro, from the one text they are kept in.</summary>
    internal static ChapterEdges Edges(Article a)
    {
        var parts = OutroPattern().Split(IntroPattern().Replace(a.Body, ""), 2);
        return new(a, parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : "");
    }

    /// <summary>The base's order without what a group leaves out, to compare the group's own order with.</summary>
    internal OutlineTree Tree(GroupVersion v)
    {
        var tree = OutlineTree.Read(Outline, n => Find(n)?.Id);
        tree.Drop(v.Dropped);
        return tree;
    }

    private List<OutlineChapter> OutlineFor(GroupVersion v, List<Article> articles)
    {
        var byId = articles.ToDictionary(a => a.Id);
        var tree = Tree(v);
        tree.Move(v.Places.Where(p => Things.Kind(p.Key) != "beat").ToDictionary(), k => k[0] is '#' or '=' or '?' ? OutlineTree.TitleIn(k) : byId.GetValueOrDefault(k)?.Name);
        return tree.Chapters((key, title) => v.Titles.GetValueOrDefault(key) ?? byId.GetValueOrDefault(key)?.Name ?? title);
    }

    /// <summary>An article from the base, or from any group's version if the base doesn't have it.</summary>
    public Article? Anywhere(string id) => ById(id) ?? Versions.Values.Select(v => v.Articles.GetValueOrDefault(id)?.Theirs).FirstOrDefault(a => a is not null);

    /// <summary>Everything linked to in the DM's books whose source players may see, in the whole world or in some of it.</summary>
    public IEnumerable<string> SourceNames(IReadOnlySet<string>? articles = null) =>
        Articles.Concat(Versions.Values.SelectMany(v => v.All).Select(o => o.Theirs)).Where(a => articles is null || articles.Contains(a.Id))
            .SelectMany(a => a.ShowReference && a.Reference is { } r ? Links.Shown(a.Body).Append(r) : Links.Shown(a.Body))
            .Concat(articles is null ? _chapters.Values.SelectMany(c => Links.Shown(c.Article.Body)).Concat(Maps.SelectMany(m => m.Pins).SelectMany(p => Links.Shown(p.Note))) : [])
            .Distinct();

    /// <summary>Beats made from the "reveals" lists that scenes used to have: article names, or "Name#part" for one DM-only part.</summary>
    internal IReadOnlyList<Beat> BeatsFromScenes() =>
        [.. Outline.SelectMany(c => c.Nodes).Where(n => !n.IsGroup).Select(n => Find(n.Title)).OfType<Article>().Distinct().Where(a => a.List("reveals").Count > 0)
            .Select(a => new Beat("b-" + Slug(a.Id), a.Name, a.Id, null, [.. a.List("reveals").Select(n => n.Split('#', 2)).Select(p => (Article: Find(p[0]), Part: p.Length > 1 ? p[1] : null))
                .Where(p => p.Article is not null).Select(p => new RevealItem(p.Article!.Id, p.Part))]))];

    /// <summary>The same world, with one group's changes swapped for others.</summary>
    internal World WithVersion(string group, GroupVersion v) { var w = With(Groups); w.Versions = Versions.Where(x => x.Key != group).Append(new(group, v)).ToDictionary(); return w; }

    /// <summary>The same articles, read by different groups.</summary>
    public World With(IReadOnlyList<Reader> groups) => new(Articles, Outline, _chapters, groups, _images, Title) { Beats = Beats, Maps = Maps, Sources = Sources, Shared = Shared, Rules = Rules, RuleSharing = RuleSharing, Versions = Versions };

    public string Title { get; }
    public IReadOnlyList<Article> Articles { get; }
    public IReadOnlyList<OutlineChapter> Outline { get; }
    public IReadOnlyList<Reader> Groups { get; }
    public IEnumerable<Reader> Readers => Groups.Prepend(Reader.Dm);

    public Article? Find(string nameOrAlias) => _byName.GetValueOrDefault(Straight(nameOrAlias));
    public Article? ById(string id) => _byId.GetValueOrDefault(id);
    public bool HasImage(string file) => _images.Contains(file);

    /// <summary>cover-dm.svg can show things players should not see yet; cover.svg is for everyone.</summary>
    public string? Cover(Reader r) => r.IsDm && HasImage("cover-dm.svg") ? "cover-dm.svg" : HasImage("cover.svg") ? "cover.svg" : null;

    public ChapterEdges Chapter(string slug) =>
        _chapters.GetValueOrDefault(slug) ?? new(Article.Create("chapters/" + slug, slug, "chapter"), "", "");

    public static string Slug(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c);
        return NotWordPattern().Replace(plain.ToString().ToLowerInvariant(), "-").Trim('-');
    }

    // Curly and straight apostrophes are the same name.
    private static string Straight(string s) => s.Trim().Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"');

    [GeneratedRegex(@"\A\s*# Intro[ \t]*(?:\n|\z)")] private static partial Regex IntroPattern();
    [GeneratedRegex(@"^# Outro[ \t]*$", RegexOptions.Multiline)] private static partial Regex OutroPattern();
    [GeneratedRegex("[^a-z0-9]+")] private static partial Regex NotWordPattern();
}
