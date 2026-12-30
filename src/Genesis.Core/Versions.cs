using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Genesis.Core;

/// <summary>One article as a group has it. Start is the base text it was made from, and null for an article only this group has.</summary>
public sealed record OwnArticle(string Id, Article Theirs, Article? Start);

/// <summary>
/// Where a group has a line of the book, or a story beat, that isn't where the base has it. After is the line above it at the same level,
/// Parent the one it is under, and Chapter where to put it if those are gone. Out is for a line that isn't in their book at all.
/// </summary>
public sealed record Place(string? After, string? Chapter, bool First = false, string? Parent = null, bool Out = false);

/// <summary>Everything that is different for one group. Whatever isn't here follows the base.</summary>
public sealed record GroupVersion(IReadOnlyDictionary<string, OwnArticle> Articles, IReadOnlySet<string> Dropped, IReadOnlyDictionary<string, Place> Places)
{
    public static readonly GroupVersion None = new(new Dictionary<string, OwnArticle>(), new HashSet<string>(), new Dictionary<string, Place>());

    /// <summary>Maps, pins, story beats and chapters, kept the way articles are. See <see cref="Things"/>.</summary>
    public IReadOnlyDictionary<string, OwnArticle> Extras { get; init; } = new Dictionary<string, OwnArticle>();

    /// <summary>What this group's book calls a chapter ("#Title") or heading ("=Title").</summary>
    public IReadOnlyDictionary<string, string> Titles { get; init; } = new Dictionary<string, string>();

    public IEnumerable<OwnArticle> All => Articles.Values.Concat(Extras.Values);
    public OwnArticle? Own(string id) => Articles.GetValueOrDefault(id) ?? Extras.GetValueOrDefault(id);
}

/// <param name="Id">What to ask for when deciding about this part. Null when there's nothing to decide.</param>
/// <param name="Base">What the base says, as blocks. Theirs is what the group has.</param>
/// <param name="Held">Theirs is hidden from players until this is decided, because the base now hides it.</param>
public sealed record ChangedPart(string? Id, string? Label, IReadOnlyList<Unit> Base, IReadOnlyList<Unit> Theirs, bool Held);

/// <param name="Kind">"changed", "own", "dropped", or "orphan" for a version whose base article was deleted outside Genesis.</param>
/// <param name="Same">How many paragraphs are the same as the base.</param>
/// <param name="Where">For a pin, the map it is on.</param>
public sealed record VersionChange(string Id, string Name, string BaseName, string Kind, string Type, bool Known, int Conflicts, int Same, IReadOnlyList<ChangedPart> Parts, string Version, string? Where = null);

/// <summary>What deleting an article from the base would mean for one group.</summary>
/// <param name="Has">"changed" for its own version, "learned", or for a story beat "reached".</param>
public sealed record DeleteEffect(string Id, string Name, string Has);

/// <summary>
/// What each group has that differs from the base, in versions/ under the world. A group's folder has "articles" (its text), "start" (the
/// base text each was made from, for combining it with later edits) and changes.json. A group with no folder has the base as it is.
/// </summary>
public sealed partial class WorldStore
{
    private sealed record ChangesFile(string[]? Dropped = null, Dictionary<string, Place>? Places = null, Dictionary<string, string>? Titles = null);
    private static readonly JsonSerializerOptions VersionJson = new(BeatJson) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    private string VersionsDir => Path.Combine(root, "versions");
    private string VersionDir(string group) => Path.Combine(VersionsDir, World.Slug(group) == group ? group : throw new InvalidEditException("That group's id can't be used for a folder."));
    private static string FileIn(string folder, string id) => Path.Combine(folder, id.Replace('/', Path.DirectorySeparatorChar) + ".md");
    private string TheirsPath(string group, string id) => FileIn(Path.Combine(VersionDir(group), "articles"), id);
    private string StartPath(string group, string id) => FileIn(Path.Combine(VersionDir(group), "start"), id);

    // By folder, not by group, because the published copy has versions but no list of groups.
    private Dictionary<string, GroupVersion> ReadVersions()
    {
        var result = new Dictionary<string, GroupVersion>();
        if (!Directory.Exists(VersionsDir)) return result;
        foreach (var group in Directory.EnumerateDirectories(VersionsDir).Select(d => Path.GetFileName(d)!).Where(d => World.Slug(d) == d))
        {
            var folder = Path.Combine(VersionDir(group), "articles");
            var articles = new Dictionary<string, OwnArticle>();
            if (Directory.Exists(folder))
                foreach (var f in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    var id = Path.ChangeExtension(Path.GetRelativePath(folder, f), null).Replace('\\', '/');
                    var start = StartPath(group, id);
                    articles[id] = new(id, Article.Parse(id, File.ReadAllText(f)), File.Exists(start) ? Article.Parse(id, File.ReadAllText(start)) : null);
                }
            var changes = ReadChanges(group);
            if (articles.Count + (changes.Dropped?.Length ?? 0) + (changes.Places?.Count ?? 0) + (changes.Titles?.Count ?? 0) > 0)
                result[group] = new(articles.Where(a => !Things.Is(a.Key)).ToDictionary(), (changes.Dropped ?? []).ToHashSet(), changes.Places ?? []) { Extras = articles.Where(a => Things.Is(a.Key)).ToDictionary(), Titles = changes.Titles ?? [] };
        }
        return result;
    }

    private ChangesFile ReadChanges(string group) => Path.Combine(VersionDir(group), "changes.json") is var f && File.Exists(f) ? JsonSerializer.Deserialize<ChangesFile>(File.ReadAllText(f), VersionJson) ?? new() : new();

    private void EditChanges(string group, Action<HashSet<string>, Dictionary<string, Place>> edit) => EditChanges(group, (dropped, places, _) => edit(dropped, places));
    private void EditChanges(string group, Action<HashSet<string>, Dictionary<string, Place>, Dictionary<string, string>> edit)
    {
        var now = ReadChanges(group);
        var (dropped, places, titles) = ((now.Dropped ?? []).ToHashSet(), now.Places ?? [], now.Titles ?? []);
        edit(dropped, places, titles);
        var path = Path.Combine(VersionDir(group), "changes.json");
        if (dropped.Count + places.Count + titles.Count > 0)
            Write(path, JsonSerializer.Serialize(new ChangesFile(dropped.Count > 0 ? [.. dropped.Order(StringComparer.Ordinal)] : null, places.Count > 0 ? places.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary() : null, titles.Count > 0 ? titles : null), VersionJson) + "\n");
        else if (File.Exists(path)) { File.Delete(path); TidyFolder(Path.GetDirectoryName(path)!); }
    }

    /// <summary>Changes whenever the group's version, or the base under it, does.</summary>
    public static string VersionOf(World world, string group, string id) =>
        world.Versions.GetValueOrDefault(group)?.Own(id) is { } own ? Article.Hash($"{own.Theirs.Version} {own.Start?.Version} {world.Item(id)?.Version}") : world.Item(id)?.Version ?? "";

    private static Reader GroupIn(World world, string group) => world.Groups.FirstOrDefault(g => g.Id == group) ?? throw new InvalidEditException("That group no longer exists.");

    private static string NewArticleId(World world, string type, string slug)
    {
        var id = $"{World.Slug(type)}/{slug}";
        for (var n = 2; world.Anywhere(id) is not null; n++) id = $"{World.Slug(type)}/{slug}-{n}";
        return id;
    }

    // An article only one group has must not share its name with one in the base, or links would lead to the wrong one.
    private static void CheckAgainstVersions(string name, World world, Article? self)
    {
        foreach (var g in world.Groups)
            if (world.Versions.GetValueOrDefault(g.Id)?.Articles.Values.FirstOrDefault(o => o.Id != self?.Id && string.Equals(o.Theirs.Name, name, StringComparison.OrdinalIgnoreCase) && world.ById(o.Id)?.Name != o.Theirs.Name) is not null)
                throw new InvalidEditException($"{g.Name} already has something called \"{name}\" in their own version.");
    }

    /// <summary>The files always use the base's names. Someone editing a group's version sees that group's.</summary>
    private static string WithBaseNames(World theirs, string body)
    {
        foreach (var a in theirs.Merges.Values.Select(m => m.Article))
            if (theirs.Base.ById(a.Id) is { } b && b.Name != a.Name) body = RenameLinks(body, a.Name, b.Name);
        return body;
    }

    /// <summary>Saves an article for one group only. If it ends up the same as the base, the group simply follows the base again.</summary>
    /// <param name="visible">Whether this group may see it.</param>
    public void SaveVersion(string group, string id, string name, string type, bool visible, string body, string version, string? reference = null, bool? showReference = null)
    {
        lock (_lock)
        {
            var world = Load();
            var reader = GroupIn(world, group);
            var theirs = world.For(reader);
            var before = theirs.ById(id) ?? throw new KeyNotFoundException(id);
            CheckVersion(VersionOf(world, group, id), version);
            name = CheckName(name, theirs, before);
            CheckType(type);
            // The base's DM-only blocks get their ids before there is a second copy. With an id each, the same block would look like two.
            if (world.ById(id) is { } bare && Blocks.AddMissingIds(bare.Body) is var numbered && numbered != bare.Body.ReplaceLineEndings("\n"))
            {
                bare.Body = numbered;
                Write(PathOf(id), bare.Serialize());
                (world, reader) = (Load(), GroupIn(Load(), group));
                (theirs, before) = (world.For(reader), world.For(reader).ById(id)!);
            }
            var now = world.ById(id);
            if (now is null || name != now.Name) CheckAgainstVersions(name, With(world, w => w.Id == group), now ?? before);

            var merged = theirs.Merges.GetValueOrDefault(id);
            var article = (merged?.Article ?? before).Copy();
            var old = article.Name;
            (article.Name, article.Type) = (name, type);
            body = Blocks.AddMissingIds(now is null ? body : Blocks.TakeIds(body, now.Body));
            if (now is not null && name != old) body = RenameLinks(body, old, now.Name);
            article.Body = WithBaseNames(theirs, now is null ? RenameLinks(body, old, name) : RenameLinks(body, name, now.Name));
            if (reference is not null) article.Reference = reference;
            if (showReference is { } shown) article.ShowReference = shown;
            if (visible != reader.Knows(before))
            {
                if (visible) { article.KnownToAll = now?.KnownToAll ?? false; SetAccess(id, [group], []); }
                else { article.KnownToAll = false; SetAccess(id, [], [group]); }
            }
            if (now is null)
            {
                Write(TheirsPath(group, id), article.Serialize());
                if (name != old) foreach (var o in world.Versions[group].Articles.Values.Where(o => o.Id != id)) RewriteLinks(o.Theirs, TheirsPath(group, o.Id), old, name);
                return;
            }
            // What is still undecided keeps the base text it started from, so it is still asked about.
            KeepVersion(group, article, merged is null ? now : StartNow(world.Versions[group].Articles[id].Start, merged, now), now);
        }
    }

    // Only that group's own names can clash with a name in its version. What other groups call things doesn't matter to it.
    private static World With(World world, Func<Reader, bool> which) => world.With([.. world.Groups.Where(which)]);

    private void KeepVersion(string group, Article theirs, Article start, Article now)
    {
        if (SameText(theirs, now) && SameText(start, now)) { DropVersion(group, theirs.Id); return; }
        Write(TheirsPath(group, theirs.Id), theirs.Serialize());
        Write(StartPath(group, theirs.Id), start.Serialize());
    }

    private static bool SameText(Article a, Article b) =>
        Merge.Same(Merge.Split(a.Body), Merge.Split(b.Body)) && a.Fields.Select(f => (f.Key, f.Value?.ToJsonString())).Order().SequenceEqual(b.Fields.Select(f => (f.Key, f.Value?.ToJsonString())).Order());

    /// <summary>The base text a version now starts from: the current one, except where something is still undecided.</summary>
    private static Article StartNow(Article? start, Merged merged, Article now, Func<MergePart, bool>? settled = null, string? field = null)
    {
        if (start is null) return now;
        var fields = now.Fields.Where(f => !merged.Fields.Any(c => c.Key == f.Key && c.Key != field)).Concat(start.Fields.Where(f => merged.Fields.Any(c => c.Key == f.Key && c.Key != field)));
        var body = merged.Parts.Any(p => p.Conflict) ? Merge.Join(merged.Parts.SelectMany(p => p.Conflict && settled?.Invoke(p) != true ? p.Start : p.Base)) : now.Body;
        return Article.From(now.Id, fields, body);
    }

    private void DropVersion(string group, string id)
    {
        foreach (var (path, top) in new[] { (TheirsPath(group, id), "articles"), (StartPath(group, id), "start") })
        {
            if (!File.Exists(path)) continue;
            File.Delete(path);
            // Empty folders are tidied away, so a group that follows the base completely has nothing here.
            TidyFolder(Path.GetDirectoryName(path)!);
        }
    }

    private void TidyFolder(string folder)
    {
        for (var d = folder; d.Length > VersionsDir.Length && Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)!) Directory.Delete(d);
    }

    /// <summary>Makes an article that only one group has.</summary>
    public string CreateOwn(string group, string name, string type, string? after, string? chapter, bool visible)
    {
        lock (_lock)
        {
            var world = Load();
            var theirs = world.For(GroupIn(world, group));
            name = CheckName(name, theirs, null);
            if (world.Find(name) is { } other) throw new InvalidEditException($"\"{other.Name}\" is in the base, and this group's story leaves it out. Bring it back, or use another name.");
            CheckType(type);
            var slug = World.Slug(name);
            if (slug.Length == 0) throw new InvalidEditException("The name needs at least one letter or number.");
            var id = NewArticleId(world, type, slug);
            Write(TheirsPath(group, id), Article.Create(id, name, type).Serialize());
            var place = after is not null && theirs.Find(after)?.Id is { } above && KeyedTree(theirs).PlaceOf(above, _ => true) is { } next ? next with { After = above, First = false }
                : theirs.Outline.FirstOrDefault(c => c.Title == chapter)?.Key is { } key ? new Place(null, key[1..], false, key) : new(null, chapter);
            EditChanges(group, (_, places) => places[id] = place);
            if (visible) SetAccess(id, [group], []);
            return id;
        }
    }

    /// <summary>Settles one conflict: the group keeps its own words, or takes the base's.</summary>
    /// <param name="part">The id from <see cref="ChangedPart"/>, or null for everything in the article.</param>
    public void Settle(string group, string id, string? part, bool useBase, string version)
    {
        lock (_lock)
        {
            var world = Load();
            CheckVersion(VersionOf(world, group, id), version);
            var theirs = world.For(GroupIn(world, group));
            if (!theirs.Merges.TryGetValue(id, out var merged) || world.Item(id) is not { } now) throw new KeyNotFoundException(id);
            var own = world.Versions[group].Own(id)!;
            var field = part?.StartsWith("f:") == true ? part[2..] : null;
            bool Settled(MergePart p) => part is null || part == PartId(merged, p);
            var article = merged.Article.Copy();
            if (merged.Parts.Count > 0) article.Body = Merge.Join(merged.Parts.SelectMany(p => !p.Conflict ? p.Result : Settled(p) && useBase ? p.Base : p.Theirs));
            foreach (var f in merged.Fields.Where(f => useBase && (part is null || f.Key == field)))
                article = Article.From(id, article.Fields.Where(x => x.Key != f.Key).Concat(now.Fields.Where(x => x.Key == f.Key)), article.Body);
            var start = StartNow(own.Start, merged with { Fields = part is null ? [] : merged.Fields }, now, Settled, field);
            KeepVersion(group, article, start, now);
        }
    }

    private static string PartId(Merged m, MergePart part) => "p" + m.Parts.Where(p => p.Conflict).TakeWhile(p => !ReferenceEquals(p, part)).Count();

    /// <summary>Drops the group's changes to something, or brings back what was left out of its story.</summary>
    public void BackToBase(string group, string id, string version)
    {
        lock (_lock)
        {
            var world = Load();
            GroupIn(world, group);
            if (id is OrderId or BeatOrderId)
            {
                CheckVersion(OrderVersion(world, group, id), version);
                EditChanges(group, (_, places, titles) =>
                {
                    if (id == OrderId) titles.Clear();
                    // What only this group has still needs a place.
                    foreach (var key in places.Keys.Where(k => Things.Kind(k) == "beat" == (id == BeatOrderId) && !(k[0] is not ('#' or '=' or '?') && world.Item(k) is null)).ToList()) places.Remove(key);
                });
                return;
            }
            CheckVersion(VersionOf(world, group, id), version);
            if (world.Versions.GetValueOrDefault(group)?.Dropped.Contains(id) == true) { EditChanges(group, (dropped, _) => dropped.Remove(id)); return; }
            if (world.Item(id) is null) throw new InvalidEditException("The base doesn't have this, so there is nothing to go back to.");
            DropVersion(group, id);
        }
    }

    /// <summary>Takes something out of one group's story. If only that group has it, it is deleted.</summary>
    public void LeaveOut(string group, string id, string version)
    {
        lock (_lock)
        {
            var world = Load();
            GroupIn(world, group);
            CheckVersion(VersionOf(world, group, id), version);
            var v = world.Versions.GetValueOrDefault(group) ?? GroupVersion.None;
            if (world.Item(id) is not null)
            {
                if (Things.Kind(id) == "chapters") throw new InvalidEditException("Take the chapter out of their outline instead.");
                EditChanges(group, (dropped, _) => dropped.Add(id));
                return;
            }
            if (v.Own(id) is null) throw new KeyNotFoundException(id);
            var gone = v.Extras.Values.Where(o => id == "map/" + Things.MapOf(o.Theirs) && world.Item(o.Id) is null).Select(o => o.Id).Prepend(id).ToList();
            foreach (var g in gone) { DropVersion(group, g); SetAccess(g, [], [group]); }
            EditChanges(group, (dropped, places) => { foreach (var g in gone) { dropped.Remove(g); places.Remove(g); } });
            if (Things.Kind(id) == "beat") Unreach(group, Things.Bare(id));
            if (Things.Kind(id) == "map") ClearMarker(group, Things.Bare(id));
        }
    }

    /// <summary>Makes a group's version the base, for every group that hasn't changed the same thing. Who may see it stays as it was.</summary>
    public void MoveToBase(string group, string id, string version)
    {
        lock (_lock)
        {
            var world = Load();
            var theirs = world.For(GroupIn(world, group));
            if (id is OrderId or BeatOrderId) { CheckVersion(OrderVersion(world, group, id), version); if (id == OrderId) OrderToBase(group); else BeatOrderToBase(group); return; }
            CheckVersion(VersionOf(world, group, id), version);
            if (!theirs.Merges.TryGetValue(id, out var merged)) throw new KeyNotFoundException(id);
            var article = merged.Article.Copy();
            // In their version it could be known to them because everyone who has it does.
            void StillKnown() { if (world.Item(id) is null && merged.Article.KnownToAll && Things.Kind(id) is not ("beat" or "chapters")) SetAccess(id, [group], []); }
            if (world.Item(id) is not null && merged.Conflicts > 0) throw new InvalidEditException("The base changed in the same place. Decide about that first.");
            if (Things.Is(id))
            {
                article.KnownToAll = Things.Kind(id) == "chapters" ? article.KnownToAll : world.Item(id)?.KnownToAll ?? false;
                WriteItem(world, theirs, article);
                StillKnown();
                var beats = theirs.Beats.Select(b => Things.BeatKey(b.Id)).ToList();
                DropVersion(group, id);
                if (Things.Kind(id) == "beat") KeepBeatOrder(group, beats);
                return;
            }
            if (world.ById(id) is { } now)
            {
                DropVersion(group, id);
                var name = article.Name;
                (article.Name, article.KnownToAll) = (now.Name, now.KnownToAll);
                Write(PathOf(id), article.Serialize());
                if (name != now.Name) SaveArticle(id, name, article.Type, article.KnownToAll, article.Body, Load().ById(id)!.Version);
                return;
            }
            CheckAgainstVersions(article.Name, With(world, g => g.Id != group), null);
            if (world.Find(article.Name) is { } other) throw new InvalidEditException($"\"{other.Name}\" already uses that name.");
            article.KnownToAll = false; // the groups that know it are listed by id, and no others should start to
            var order = Outline.Write(theirs.Outline);
            var tree = world.Tree(GroupVersion.None);
            if (KeyedTree(theirs).PlaceOf(id, tree.Has) is { } place)
            {
                if (!tree.Has("#" + place.Chapter)) place = place with { Chapter = world.Outline.LastOrDefault()?.Title };
                tree.Move(new Dictionary<string, Place> { [id] = place }, _ => article.Name);
                Write(OutlinePath, Outline.Write(tree.Chapters((_, title) => title)));
            }
            Write(PathOf(id), article.Serialize());
            StillKnown();
            DropVersion(group, id);
            EditChanges(group, (_, places) => places.Remove(id));
            KeepOrder(group, order);
        }
    }

    /// <summary>The groups that deleting this from the base matters to.</summary>
    public IReadOnlyList<DeleteEffect> DeleteEffects(string id)
    {
        var world = Load();
        return Effects(world, id, world.Item(id) ?? throw new KeyNotFoundException(id));
    }

    private static IReadOnlyList<DeleteEffect> Effects(World world, string id, Article a) =>
        [.. world.Groups.Where(g => world.Versions.GetValueOrDefault(g.Id)?.Dropped.Contains(id) != true).Select(g => new DeleteEffect(g.Id, g.Name,
            world.Versions.GetValueOrDefault(g.Id) is { } v && (v.Own(id) is not null || Things.Kind(id) == "map" && (OnMap(world, v, Things.Bare(id)).Any())) ? "changed"
            : Things.Kind(id) == "beat" ? g.Reached.Any(r => r.Beat == Things.Bare(id)) ? "reached" : "" : g.Knows(a) ? "learned" : "")).Where(e => e.Has.Length > 0)];

    /// <summary>What a group has changed, added or left out on a map.</summary>
    private static IEnumerable<string> OnMap(World world, GroupVersion v, string map) =>
        v.Extras.Values.Where(o => Things.MapOf(o.Theirs) == map).Select(o => o.Id).Concat(v.Dropped.Where(d => Things.Kind(d) == "pin" && world.Maps.Any(m => m.Id == map && m.Pins.Any(p => p.Key == d))));

    /// <summary>Deletes something from the base. Groups in keep go on with it as their own, in the same place.</summary>
    public void Delete(string id, IReadOnlyCollection<string> keep, string version)
    {
        lock (_lock)
        {
            var world = Load();
            var item = world.Item(id) ?? throw new KeyNotFoundException(id);
            CheckVersion(item.Version, version);
            if (Things.Kind(id) == "chapters") throw new InvalidEditException("Take the chapter out of the outline instead.");
            var orders = keep.ToDictionary(g => g, g => world.For(GroupIn(world, g)) is var t ? (Book: Outline.Write(t.Outline), Beats: t.Beats.Select(b => Things.BeatKey(b.Id)).ToList()) : default);
            foreach (var g in world.Groups)
            {
                var v = world.Versions.GetValueOrDefault(g.Id);
                var pins = Things.Kind(id) == "map" ? world.Maps.First(m => m.Key == id).Pins.Select(p => p.Key).Concat(v is null ? [] : OnMap(world, v, Things.Bare(id))).Distinct().ToList() : [];
                var keeps = keep.Contains(g.Id) && v?.Dropped.Contains(id) != true;
                var theirs = world.For(g);
                foreach (var each in pins.Prepend(id))
                {
                    var notTheirs = !keeps || v?.Dropped.Contains(each) == true || world.Maps.Any(m => m.Pins.Any(p => p.Key == each && p.Group is not null && p.Group != g.Id));
                    var own = notTheirs ? null : theirs.Merges.GetValueOrDefault(each)?.Article ?? world.Item(each);
                    if (v?.Own(each) is not null) DropVersion(g.Id, each);
                    if (v is not null) EditChanges(g.Id, (dropped, places) => { dropped.Remove(each); if (own is null) places.Remove(each); });
                    if (own is not null) Write(TheirsPath(g.Id, each), own.Serialize());
                    else SetAccess(each, [], [g.Id]);
                }
                if (keeps) continue;
                if (Things.Kind(id) == "beat") Unreach(g.Id, Things.Bare(id));
                if (Things.Kind(id) == "map") ClearMarker(g.Id, Things.Bare(id));
            }
            switch (Things.Kind(id))
            {
                case "beat": EditBeats(beats => beats.RemoveAll(b => Things.BeatKey(b.Id) == id)); break;
                case "map": EditMaps(maps => maps.RemoveAll(m => m.Key == id)); break;
                case "pin": EditMaps(maps => { for (var i = 0; i < maps.Count; i++) maps[i] = maps[i] with { Pins = [.. maps[i].Pins.Where(p => p.Key != id)] }; return true; }); break;
                default:
                    File.Delete(PathOf(id));
                    Write(OutlinePath, Outline.Remove(ReadOutline().Text, line => world.Find(line)?.Id == id));
                    // A group that keeps the article keeps its pins linked to it.
                    if (keep.Count == 0 && world.Maps.Any(m => m.Pins.Any(p => p.Article == id))) WriteMaps([.. world.Maps.Select(m => m with { Pins = [.. m.Pins.Select(p => p.Article == id ? p with { Article = null } : p)] })]);
                    break;
            }
            foreach (var (g, was) in orders) { if (!Things.Is(id)) KeepOrder(g, was.Book); else if (Things.Kind(id) == "beat") KeepBeatOrder(g, was.Beats); }
        }
    }

    public void DeleteArticle(string id, IReadOnlyCollection<string> keep, string version) => Delete(id, keep, version);

    /// <summary>Deletes from the base what the caller doesn't ask about. Groups that changed it keep it.</summary>
    private void DeleteItem(string id)
    {
        lock (_lock)
        {
            var world = Load();
            var item = world.Item(id) ?? throw new KeyNotFoundException(id);
            Delete(id, [.. Effects(world, id, item).Where(e => e.Has == "changed").Select(e => e.Id)], item.Version);
        }
    }

    /// <summary>Everything that is different for one group, conflicts first.</summary>
    public static IReadOnlyList<VersionChange> Changes(World world, string group)
    {
        var reader = GroupIn(world, group);
        var theirs = world.For(reader);
        var v = world.Versions.GetValueOrDefault(group) ?? GroupVersion.None;
        var result = new List<VersionChange>();
        foreach (var own in v.All.Where(a => !v.Dropped.Contains(a.Id)))
        {
            var id = own.Id;
            var kind = Things.Kind(id);
            if (theirs.Merges.GetValueOrDefault(id) is not { } merged) continue; // on a map this group leaves out
            var a = merged.Article;
            var now = world.Item(id);
            var parts = new List<ChangedPart>();
            var same = 0;
            if (now is not null)
            {
                foreach (var key in now.Fields.Concat(a.Fields).Select(f => f.Key).Where(k => k != "visibility").Distinct())
                {
                    if (kind == "chapters" && key == "name") continue; // the outline has their titles
                    var (b, t) = (now.Fields.FirstOrDefault(f => f.Key == key).Value, a.Fields.FirstOrDefault(f => f.Key == key).Value);
                    if ((b?.ToString() ?? "") == (t?.ToString() ?? "") && !merged.Fields.Any(f => f.Key == key)) continue;
                    IReadOnlyList<Unit> Said(World w, JsonNode? x) => [.. (Things.Is(id) ? Things.Say(w, key, x) : x?.ToString() is { Length: > 0 } text ? [text] : []).Select(text => new Unit(BlockKind.Text, null, null, text))];
                    parts.Add(new(merged.Fields.Any(f => f.Key == key) ? "f:" + key : null, Things.Label(kind, key), Said(world, b), Said(theirs, t), false));
                }
                var pieces = merged.Parts.Any(p => p.Conflict)
                    ? merged.Parts.SelectMany(p => p.Conflict ? [(Id: (string?)PartId(merged, p), p.Base, p.Theirs, p.Held)] : Merge.Differences(Merge.Join(p.Base), Merge.Join(p.Result)).Select(d => (Id: (string?)null, Base: (IReadOnlyList<Unit>)d.Before, Theirs: (IReadOnlyList<Unit>)d.After, Held: false)))
                    : Merge.Differences(now.Body, a.Body).Select(d => (Id: (string?)null, Base: (IReadOnlyList<Unit>)d.Before, Theirs: (IReadOnlyList<Unit>)d.After, Held: false));
                foreach (var p in pieces)
                    if (p.Id is null && Merge.Same(p.Base, p.Theirs)) same += p.Base.Count; else parts.Add(new(p.Id, null, p.Base, p.Theirs, p.Held));
            }
            result.Add(new(id, a.Name, now?.Name ?? a.Name, now is not null ? "changed" : own.Start is null ? "own" : "orphan", a.Type, kind switch { "beat" => true, "chapters" => a.KnownToAll, _ => reader.Knows(a) }, merged.Conflicts, Math.Max(0, same - (kind == "chapters" ? 2 : 0)), parts, VersionOf(world, group, id), WhereIs(theirs, own.Theirs)));
        }
        foreach (var id in v.Dropped)
            if (world.Item(id) is { } a) result.Add(new(id, a.Name, a.Name, "dropped", a.Type, false, 0, 0, [], VersionOf(world, group, id), WhereIs(world, a)));
        if (Orders(world, theirs, v) is { Count: > 0 } moved) result.Add(new(OrderId, "The order of the book", "The order of the book", "changed", "order", true, 0, 0, moved, OrderVersion(world, group, OrderId)));
        if (BeatOrders(world, theirs, v) is { Count: > 0 } beats) result.Add(new(BeatOrderId, "The order of the story beats", "The order of the story beats", "changed", "order", true, 0, 0, beats, OrderVersion(world, group, BeatOrderId)));
        return [.. result.OrderByDescending(c => c.Conflicts + (c.Kind == "orphan" ? 1 : 0)).ThenBy(c => c.Kind).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The group keeps an article whose base was deleted outside Genesis, as its own.</summary>
    public void KeepOrphan(string group, string id)
    {
        lock (_lock)
        {
            var world = Load();
            GroupIn(world, group);
            if (world.Item(id) is not null || world.Versions.GetValueOrDefault(group)?.Own(id) is null) throw new KeyNotFoundException(id);
            if (File.Exists(StartPath(group, id))) File.Delete(StartPath(group, id));
        }
    }

    private void RenameInVersions(string from, string to)
    {
        if (!Directory.Exists(VersionsDir)) return;
        foreach (var f in Directory.EnumerateFiles(VersionsDir, "*.md", SearchOption.AllDirectories)) RewriteLinks(Article.Parse(f, File.ReadAllText(f)), f, from, to);
    }

    /// <summary>In a copy of the published world: brings one group's version of one article up to date, and nothing of any other group's.</summary>
    internal void BringVersion(WorldStore from, string group, string id)
    {
        lock (_lock)
        {
            DropVersion(group, id);
            foreach (var (source, to) in new[] { (from.TheirsPath(group, id), TheirsPath(group, id)), (from.StartPath(group, id), StartPath(group, id)) })
                if (File.Exists(source)) Write(to, File.ReadAllText(source));
            var now = from.ReadChanges(group);
            if (now.Dropped is null && now.Places is null && ReadChanges(group) is { Dropped: null, Places: null }) return;
            Place? place = null;
            EditChanges(group, (dropped, places, titles) =>
            {
                if (now.Dropped?.Contains(id) == true) dropped.Add(id); else dropped.Remove(id);
                if (now.Places?.TryGetValue(id, out place) == true) places[id] = place; else places.Remove(id);
                // A chapter or heading that only this group has comes along, or there would be nowhere to put it.
                foreach (var above in new[] { place?.Parent, place?.Chapter is { } c ? "#" + c : null }.OfType<string>().Where(k => k[0] is '#' or '=' && !places.ContainsKey(k)))
                    if (now.Places!.TryGetValue(above, out var p) && !p.Out) { places[above] = p; if (now.Titles?.TryGetValue(above, out var t) == true) titles[above] = t; }
            });
            if (place?.Chapter is { } chapter && from.Load().Outline.Any(c => c.Title == chapter) && Load().Outline.All(c => c.Title != chapter)) Write(OutlinePath, ReadOutline().Text.TrimEnd() + $"\n# {chapter}\n"); // an empty one isn't shown to anyone
        }
    }

    private void DeleteVersions(string group)
    {
        foreach (var top in new[] { VersionsDir, Path.Combine(SnapshotDir, "versions") })
            if (World.Slug(group) == group && Directory.Exists(Path.Combine(top, group))) Directory.Delete(Path.Combine(top, group), true);
    }
}
