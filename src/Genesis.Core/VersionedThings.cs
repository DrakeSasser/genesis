namespace Genesis.Core;

/// <summary>A group's own version of everything that isn't an article: the order of its book, chapter intros, maps, pins and story beats.</summary>
public sealed partial class WorldStore
{
    internal const string OrderId = "order", BeatOrderId = "beat-order";

    /// <summary>Saves something for one group only. If it ends up the same as the base, the group simply follows the base again.</summary>
    /// <param name="visible">Whether this group may see it. Null for something players never see, or that says so itself.</param>
    private void SaveItem(string group, Article theirs, bool? visible)
    {
        var world = Load();
        var reader = GroupIn(world, group);
        var (id, now) = (theirs.Id, world.Item(theirs.Id));
        var merged = world.For(reader).Merges.GetValueOrDefault(id);
        if (visible is { } show)
        {
            var before = merged?.Article ?? now;
            if (before is null || show != reader.Knows(before))
            {
                theirs.KnownToAll = show && now?.KnownToAll == true;
                SetAccess(id, show ? [group] : [], show ? [] : [group]);
            }
            else theirs.KnownToAll = before.KnownToAll;
        }
        theirs = Things.Normal(theirs);
        if (now is null) Write(TheirsPath(group, id), theirs.Serialize());
        else KeepVersion(group, theirs, merged is null ? now : StartNow(world.Versions[group].Own(id)!.Start, merged, now), now);
    }

    private World Theirs(string group) => Load() is var world ? world.For(GroupIn(world, group)) : null!;

    public string SavePinFor(string group, string map, string? id, PinEdit pin, bool visible)
    {
        lock (_lock)
        {
            var theirs = Theirs(group);
            var on = theirs.Maps.FirstOrDefault(m => m.Id == map) ?? throw new KeyNotFoundException(map);
            if (id is not null && on.Pins.All(p => p.Id != id)) throw new KeyNotFoundException(id);
            id ??= NewId("p-", theirs.Maps.SelectMany(m => m.Pins).Select(p => p.Id));
            var made = CheckPin(id, pin with { Group = null, KnownToAll = false }, theirs);
            SaveItem(group, Things.From(made with { Note = WithBaseNames(theirs, made.Note) }, map), visible);
            return id;
        }
    }

    public string SaveMapFor(string group, string? id, string name, MapPicture picture, bool visible)
    {
        lock (_lock)
        {
            var theirs = Theirs(group);
            if (id is not null && theirs.Maps.All(m => m.Id != id)) throw new KeyNotFoundException(id);
            id ??= NewId("m-", theirs.Maps.Select(m => m.Id));
            SaveItem(group, Things.From(new WorldMap(id, CheckMapName(name), CheckPicture(picture), false, [])), visible);
            return id;
        }
    }

    public string SaveBeatFor(string group, string? id, string name, string? place, string? note, IReadOnlyList<RevealItem> reveals)
    {
        lock (_lock)
        {
            var theirs = Theirs(group);
            var isNew = id is null;
            if (!isNew && theirs.Beats.All(b => b.Id != id)) throw new KeyNotFoundException(id);
            id ??= NewId("b-", theirs.Beats.Select(b => b.Id));
            var beat = Checked(id, name, place, note, reveals, group);
            SaveItem(group, Things.From(beat), null);
            if (isNew) KeepBeatOrder(group, [.. theirs.Beats.Select(b => Things.BeatKey(b.Id)), Things.BeatKey(id)]);
            return id;
        }
    }

    public void MoveBeatFor(string group, string id, int to)
    {
        lock (_lock)
        {
            var order = Theirs(group).Beats.Select(b => Things.BeatKey(b.Id)).ToList();
            if (!order.Remove(Things.BeatKey(id))) throw new KeyNotFoundException(id);
            order.Insert(Math.Clamp(to, 0, order.Count), Things.BeatKey(id));
            KeepBeatOrder(group, order);
        }
    }

    public void SaveChapterFor(string group, string slug, string intro, string outro, bool knownToAll, string version)
    {
        lock (_lock)
        {
            var world = Load();
            var theirs = world.For(GroupIn(world, group));
            var id = "chapters/" + slug;
            var chapter = theirs.Outline.FirstOrDefault(c => c.Slug == slug) ?? throw new KeyNotFoundException(slug);
            CheckVersion(VersionOf(world, group, id), version);
            // As with articles, the base's DM-only blocks get their ids before there is a second copy.
            if (world.Item(id) is { } now && Blocks.AddMissingIds(now.Body) is var numbered && numbered != now.Body)
            {
                var c = World.Edges(Article.From(id, now.Fields, numbered));
                SaveChapter(slug, c.Intro, c.Outro, now.KnownToAll, world.Chapter(slug).Article.Version);
                (world, theirs) = (Load(), Theirs(group));
            }
            var body = Things.Body(intro.ReplaceLineEndings("\n"), outro.ReplaceLineEndings("\n"));
            if (world.Item(id) is { } b) body = Blocks.TakeIds(body, b.Body);
            var article = Article.Create(id, world.Item(id)?.Name ?? chapter.Title, "chapter");
            (article.KnownToAll, article.Body) = (knownToAll, WithBaseNames(theirs, Blocks.AddMissingIds(body)));
            SaveItem(group, article, null);
        }
    }

    public (string Text, string Version) ReadOutlineFor(string group) => Outline.Write(Theirs(group).Outline) is var text ? (text, Article.Hash(text)) : default;

    /// <summary>Changes the order of one group's book. Only what differs from the base's order is kept.</summary>
    public (string Text, string Version) SaveOutlineFor(string group, string text, string version)
    {
        lock (_lock)
        {
            CheckVersion(ReadOutlineFor(group).Version, version);
            var now = Outline.Parse(text);
            foreach (var g in now.GroupBy(c => World.Slug(c.Title)).Where(g => g.Count() > 1 || g.Key.Length == 0))
                throw new InvalidEditException($"Chapter titles must be different from each other: {g.First().Title}");
            KeepOrder(group, text);
            return ReadOutlineFor(group);
        }
    }

    private void KeepOrder(string group, string text)
    {
        var world = Load();
        var v = world.Versions.GetValueOrDefault(group) ?? GroupVersion.None;
        var theirs = world.For(GroupIn(world, group));
        var (old, now) = (theirs.Outline, Outline.Parse(text));

        // Lines go by the base's titles, so a chapter or heading this group calls something else is still the same one.
        var known = new Dictionary<string, string>();
        var titles = new Dictionary<string, string>();
        void Match(char kind, List<(string Key, string Title)> before, List<string> after)
        {
            var same = before.Count == after.Count && before.DistinctBy(b => b.Title).Count() == before.Count && after.Distinct().Count() == after.Count;
            for (var i = 0; i < after.Count; i++)
            {
                var title = after[i];
                var key = before.FirstOrDefault(b => b.Title == title).Key ?? (same && !after.Contains(before[i].Title) ? before[i].Key : null); // the only one missing here is this one, with a new title
                if (key is null || known.ContainsValue(key)) continue;
                known[kind + title] = key;
                if (title != OutlineTree.TitleIn(key)) titles[key] = title;
            }
        }
        Match('#', [.. old.Select(c => (c.Key!, c.Title))], [.. now.Select(c => c.Title)]);
        Match('=', [.. old.SelectMany(c => c.Nodes).Where(n => n.IsGroup).Select(n => (n.Key!, n.Title))], [.. now.SelectMany(c => c.Nodes).Where(n => n.IsGroup).Select(n => n.Title)]);

        var tree = world.Tree(v);
        var places = tree.To(OutlineTree.Read(now, n => theirs.Find(n)?.Id, k => known.GetValueOrDefault(k, k)));
        EditChanges(group, (_, all, called) =>
        {
            foreach (var key in all.Keys.Where(k => Things.Kind(k) != "beat" || k[0] is '#' or '=' or '?').ToList()) all.Remove(key);
            foreach (var (key, place) in places) all[key] = place;
            called.Clear();
            foreach (var (key, title) in titles) called[key] = title;
        });
    }

    private void KeepBeatOrder(string group, IReadOnlyList<string> order)
    {
        var world = Load();
        var v = world.Versions.GetValueOrDefault(group) ?? GroupVersion.None;
        var moves = Order.Moves([.. world.Beats.Select(b => Things.BeatKey(b.Id)).Where(k => !v.Dropped.Contains(k))], order);
        EditChanges(group, (_, places) =>
        {
            foreach (var key in places.Keys.Where(k => Things.Kind(k) == "beat").ToList()) places.Remove(key);
            foreach (var (key, place) in moves) places[key] = place;
        });
    }

    /// <summary>The base takes on a group's order. Articles only that group has stay out of it, and no article the group left out is lost.</summary>
    private void OrderToBase(string group)
    {
        var world = Load();
        var v = world.Versions.GetValueOrDefault(group) ?? GroupVersion.None;
        var text = Outline.Write(world.For(GroupIn(world, group)).Outline);
        foreach (var (key, title) in v.Titles.Where(t => t.Key[0] == '#'))
        {
            if (world.Outline.All(c => "#" + c.Title != key)) continue;
            if (world.Outline.Any(c => World.Slug(c.Title) == World.Slug(title) && "#" + c.Title != key)) throw new InvalidEditException($"The base already has a chapter called {title}.");
            var now = ReadOutline();
            SaveOutline(string.Join('\n', now.Text.Split('\n').Select(l => l.TrimEnd() == "# " + key[1..] ? "# " + title : l)), now.Version);
        }
        (world, v) = (Load(), Load().Versions.GetValueOrDefault(group) ?? GroupVersion.None);
        var tree = OutlineTree.Read(world.Outline, n => world.Find(n)?.Id);
        tree.Move(v.Places.Where(p => !p.Value.Out && (p.Key[0] is '#' or '=' or '?' || world.ById(p.Key) is not null)).ToDictionary(), k => k[0] is '#' or '=' or '?' ? OutlineTree.TitleIn(k) : world.ById(k)?.Name);
        // A chapter or heading they took out goes too, if they moved everything out of it and nothing was written about it.
        tree.DropEmpty(v.Places.Where(p => p.Value.Out && (p.Key[0] == '=' || p.Key[0] == '#' && world.Chapter(World.Slug(p.Key[1..])) is { Intro: "", Outro: "" })).Select(p => p.Key));
        Write(OutlinePath, Outline.Write(tree.Chapters((key, title) => key[0] == '=' ? v.Titles.GetValueOrDefault(key, title) : world.ById(key)?.Name ?? title)));
        KeepOrder(group, text);
    }

    private void BeatOrderToBase(string group)
    {
        var world = Load();
        var order = world.For(GroupIn(world, group)).Beats.Select(b => Things.BeatKey(b.Id)).ToList();
        var moved = Order.Moved([.. world.Beats.Select(b => Things.BeatKey(b.Id))], world.Versions[group].Places.Where(p => Things.Kind(p.Key) == "beat"), k => world.Item(k) is not null);
        EditBeats(beats => { var all = beats.ToDictionary(b => Things.BeatKey(b.Id)); beats.Clear(); beats.AddRange(moved.Select(k => all[k])); return true; });
        KeepBeatOrder(group, order);
    }

    /// <summary>A group's order, with every line known by what the base calls it.</summary>
    private static OutlineTree KeyedTree(World theirs)
    {
        var keys = theirs.Outline.SelectMany(c => c.Nodes.Where(n => n.IsGroup).Select(n => (n.Key, Title: "=" + n.Title)).Append((c.Key, Title: "#" + c.Title))).DistinctBy(k => k.Title).ToDictionary(k => k.Title, k => k.Key);
        return OutlineTree.Read(theirs.Outline, n => theirs.Find(n)?.Id, k => keys.GetValueOrDefault(k) ?? k);
    }

    private static string OrderVersion(World world, string group, string id) =>
        Article.Hash(id == OrderId ? Outline.Write(world.For(GroupIn(world, group)).Outline) : string.Join('\n', world.For(GroupIn(world, group)).Beats.Select(b => b.Id)));

    /// <summary>What moved, what it is called, and what is missing, in one group's book.</summary>
    private static List<ChangedPart> Orders(World world, World theirs, GroupVersion v)
    {
        var (was, now) = (world.Tree(v), KeyedTree(theirs));
        string Plain(string key) => key[0] is '#' or '=' or '?' ? OutlineTree.TitleIn(key) : world.ById(key)?.Name ?? theirs.ById(key)?.Name ?? key;
        string Called(string key) => v.Titles.GetValueOrDefault(key) ?? (key[0] is '#' or '=' or '?' ? Plain(key) : theirs.ById(key)?.Name ?? Plain(key));
        static IReadOnlyList<Unit> Say(string? text) => text is null ? [] : [new(BlockKind.Text, null, null, text)];
        var result = v.Titles.Where(t => was.Has(t.Key)).Select(t => new ChangedPart(null, t.Key[0] == '#' ? "Chapter title" : "Heading", Say(Plain(t.Key)), Say(t.Value), false)).ToList();
        foreach (var (key, place) in v.Places.Where(p => Things.Kind(p.Key) != "beat"))
        {
            if (key[0] is not ('#' or '=' or '?') && world.ById(key) is null) continue; // an article only they have, which is listed by itself
            if (place.Parent is { } p && p[0] is not ('#' or '=' or '?') && world.ById(p) is null) continue; // and what they have under one
            var (before, after) = (was.Where(key, Plain), now.Where(key, Called));
            if (before != after) result.Add(new(null, Called(key), Say(before), Say(after ?? "Not in their book"), false));
        }
        return result;
    }

    private static List<ChangedPart> BeatOrders(World world, World theirs, GroupVersion v)
    {
        var (was, now) = (world.Beats.Where(b => !v.Dropped.Contains(Things.BeatKey(b.Id))).ToList(), theirs.Beats);
        static IReadOnlyList<Unit> Say(IReadOnlyList<Beat> all, int at) => [new(BlockKind.Text, null, null, at == 0 ? "First" : $"After {all[at - 1].Name}")];
        return [.. v.Places.Keys.Where(k => Things.Kind(k) == "beat").Select(k => (Was: was.FindIndex(b => Things.BeatKey(b.Id) == k), Now: now.ToList().FindIndex(b => Things.BeatKey(b.Id) == k))).Where(x => x.Was >= 0 && x.Now >= 0)
            .Select(x => new ChangedPart(null, now[x.Now].Name, Say(was, x.Was), Say(now, x.Now), false))];
    }

    private static string? WhereIs(World world, Article a) => Things.MapOf(a) is { } id && a.Type == "pin" ? world.Maps.FirstOrDefault(m => m.Id == id)?.Name ?? "A deleted map" : null;

    /// <summary>Puts a group's map, pin, beat or chapter in the base.</summary>
    private void WriteItem(World world, World theirs, Article a)
    {
        var bare = Things.Bare(a.Id);
        void Known(string? id, string what) { if (id is not null && world.ById(id) is null && theirs.ById(id) is { } only) throw new InvalidEditException($"{what} {only.Name}, which only this group has. Move that to the base first."); }
        switch (Things.Kind(a.Id))
        {
            case "map":
                EditMaps(maps =>
                {
                    var at = maps.FindIndex(m => m.Id == bare);
                    var map = Things.ToMap(a, at < 0 ? [] : maps[at].Pins) ?? throw new InvalidEditException("That map's picture is missing.");
                    if (at < 0) maps.Add(map); else maps[at] = map;
                    return true;
                });
                break;
            case "pin":
                Known(a.Text("article"), "It links to");
                if (world.Maps.All(m => m.Id != Things.MapOf(a))) throw new InvalidEditException("The base doesn't have the map it is on. Move that to the base first.");
                EditMaps(maps => Change(maps, Things.MapOf(a)!, m => m with { Pins = m.Pins.Any(p => p.Id == bare) ? [.. m.Pins.Select(p => p.Id == bare ? Things.ToPin(a, p) : p)] : [.. m.Pins, Things.ToPin(a, null)] }));
                break;
            case "beat":
                var beat = Things.ToBeat(a);
                Known(beat.Place, "It happens in");
                foreach (var r in beat.Reveals)
                {
                    Known(r.Article, "It reveals");
                    if (r.Part is not null && !HasPart(world, r)) throw new InvalidEditException($"It reveals a DM-only part of {theirs.ById(r.Article)?.Name} that only this group has. Move that to the base first.");
                }
                var order = theirs.Beats.Select(b => b.Id).ToList();
                EditBeats(beats =>
                {
                    var at = beats.FindIndex(b => b.Id == bare);
                    if (at >= 0) { beats[at] = beat; return true; }
                    var before = order.Take(order.IndexOf(bare)).Reverse().Select(b => beats.FindIndex(x => x.Id == b)).FirstOrDefault(i => i >= 0, -1);
                    beats.Insert(before + 1, beat);
                    return true;
                });
                break;
            case "chapters":
                if (world.Item(a.Id) is null) throw new InvalidEditException("The base doesn't have this chapter. Move the order of the book to the base first.");
                var edges = World.Edges(a);
                SaveChapter(bare, edges.Intro, edges.Outro, a.KnownToAll, world.Chapter(bare).Article.Version);
                break;
        }
    }

    internal IEnumerable<string> OnMapFor(World world, string group, string map) => world.Versions.GetValueOrDefault(group) is { } v ? OnMap(world, v, map).ToList() : [];

    private void ClearMarker(string group, string map) => EditGroups(groups => (Group(groups, group)["markers"] as System.Text.Json.Nodes.JsonObject)?.Remove(map));

    /// <summary>The base calls a chapter something else. Every group's version follows.</summary>
    private void RetitleInVersions(string from, string to)
    {
        string? Key(string? k) => k == "#" + from ? "#" + to : k;
        var (a, b) = ("chapters/" + World.Slug(from), "chapters/" + World.Slug(to));
        foreach (var group in ReadVersions().Keys)
        {
            EditChanges(group, (_, places, titles) =>
            {
                var moved = places.ToDictionary(p => Key(p.Key)!, p => p.Value with { After = Key(p.Value.After), Parent = Key(p.Value.Parent), Chapter = p.Value.Chapter == from ? to : p.Value.Chapter });
                places.Clear();
                foreach (var (k, p) in moved) places[k] = p;
                if (titles.Remove("#" + from, out var called) && called != to) titles["#" + to] = called;
            });
            foreach (var path in new[] { TheirsPath, (Func<string, string, string>)StartPath })
                if (a != b && File.Exists(path(group, a)) && !File.Exists(path(group, b))) File.Move(path(group, a), path(group, b));
        }
    }
}
