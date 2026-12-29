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

    /// <summary>Everything linked to in the DM's books whose source players may see, in the whole world or in some of it.</summary>
    public IEnumerable<string> SourceNames(IReadOnlySet<string>? articles = null) =>
        (articles is null ? Articles : Articles.Where(a => articles.Contains(a.Id)))
            .SelectMany(a => a.ShowReference && a.Reference is { } r ? Links.Shown(a.Body).Append(r) : Links.Shown(a.Body))
            .Concat(articles is null ? _chapters.Values.SelectMany(c => Links.Shown(c.Article.Body)).Concat(Maps.SelectMany(m => m.Pins).SelectMany(p => Links.Shown(p.Note))) : [])
            .Distinct();

    /// <summary>Beats made from the "reveals" lists that scenes used to have: article names, or "Name#part" for one DM-only part.</summary>
    internal IReadOnlyList<Beat> BeatsFromScenes() =>
        [.. Outline.SelectMany(c => c.Nodes).Where(n => !n.IsGroup).Select(n => Find(n.Title)).OfType<Article>().Distinct().Where(a => a.List("reveals").Count > 0)
            .Select(a => new Beat("b-" + Slug(a.Id), a.Name, a.Id, null, [.. a.List("reveals").Select(n => n.Split('#', 2)).Select(p => (Article: Find(p[0]), Part: p.Length > 1 ? p[1] : null))
                .Where(p => p.Article is not null).Select(p => new RevealItem(p.Article!.Id, p.Part))]))];

    /// <summary>The same articles, read by different groups.</summary>
    public World With(IReadOnlyList<Reader> groups) => new(Articles, Outline, _chapters, groups, _images, Title) { Beats = Beats, Maps = Maps, Sources = Sources, Shared = Shared };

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

    [GeneratedRegex("[^a-z0-9]+")] private static partial Regex NotWordPattern();
}
