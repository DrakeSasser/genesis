using System.Text.Json.Nodes;

namespace Genesis.Core;

/// <summary>Something a group learned: an article, or one DM-only part of it.</summary>
public sealed record Learned(string Article, string? Part, DateTimeOffset When);

/// <summary>What to reveal. Index is used for a DM-only block that has no id yet: its place among the article's DM-only blocks.</summary>
public sealed record RevealItem(string Article, string? Part = null, int? Index = null);

/// <summary>Player groups and what each has learned, kept in groups.json.</summary>
public sealed partial class WorldStore
{
    private string GroupsPath => Path.Combine(root, "groups.json");

    public string AddGroup(string name) => EditGroups(groups =>
    {
        name = CheckGroupName(groups, name, null);
        var slug = World.Slug(name) is { Length: > 0 } s ? s : "group";
        var id = slug;
        for (var n = 2; id == Reader.Dm.Id || groups.Any(g => Id(g) == id); n++) id = $"{slug}-{n}";
        groups.Add(new JsonObject { ["id"] = id, ["name"] = name, ["articles"] = new JsonArray(), ["parts"] = new JsonArray(), ["link"] = Publisher.NewLink(), ["key"] = Publisher.NewLink() });
        return id;
    });

    public void RenameGroup(string id, string name) => EditGroups(groups => { Group(groups, id)["name"] = CheckGroupName(groups, name, id); return id; });
    /// <summary>Deletes a group with everything that was only its own, so a later group with the same name starts from the base.</summary>
    public void DeleteGroup(string id)
    {
        lock (_lock)
        {
            EditGroups(groups => { groups.Remove(Group(groups, id)); return id; });
            DeleteVersions(id);
        }
    }

    /// <summary>Replaces a group's link. The old one stops working the next time the site is sent.</summary>
    public void ReplaceLink(string id) => EditGroups(groups => { Group(groups, id)["link"] = Publisher.NewLink(); return id; });

    /// <summary>Records what a group has learned. Learning a part means learning its article too.</summary>
    public void Learn(string groupId, IEnumerable<RevealItem> items, DateTimeOffset now) => EditGroups(groups =>
    {
        var g = Group(groups, groupId);
        var log = List(g, "learned");
        foreach (var i in items)
        {
            var isNew = AddTo(g, "articles", i.Article);
            Drop(g, "pending", v => v == i.Article);
            if (i.Part is not null) isNew = AddTo(g, "parts", $"{i.Article}#{i.Part}") || isNew;
            if (!isNew) continue;
            var entry = new JsonObject { ["article"] = i.Article };
            if (i.Part is not null) entry["part"] = i.Part;
            entry["when"] = now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
            log.Add(entry);
        }
        return groupId;
    });

    /// <summary>
    /// Changes which groups may see an article, while writing it. Players notice nothing until the next publish, and it isn't
    /// listed as something they learned. Taking it away takes back its DM-only parts too.
    /// </summary>
    public void SetAccess(string article, IEnumerable<string> show, IEnumerable<string> hide) => EditGroups(groups =>
    {
        foreach (var id in show)
            if (Group(groups, id) is var g && !List(g, "articles").Any(v => v?.ToString() == article)) AddTo(g, "pending", article);
        foreach (var id in hide) Forget(Group(groups, id), new(article));
        return article;
    });

    /// <summary>Everything that was waiting for a publish is now part of what each group knows.</summary>
    internal void ReleasePending() => EditGroups(groups =>
    {
        foreach (var g in groups.OfType<JsonObject>())
        {
            foreach (var id in List(g, "pending")) AddTo(g, "articles", id!.ToString());
            g.Remove("pending");
        }
        return true;
    });

    /// <summary>The same for one article and one group.</summary>
    internal void ReleasePending(string group, string article) => EditGroups(groups =>
    {
        var g = Group(groups, group);
        if (List(g, "pending").Any(v => v?.ToString() == article)) AddTo(g, "articles", article);
        Drop(g, "pending", v => v == article);
        return true;
    });

    /// <summary>Takes a reveal back. Taking back an article takes back its parts as well.</summary>
    public void Forget(string groupId, RevealItem item) => EditGroups(groups => { Forget(Group(groups, groupId), item); return groupId; });

    private static void Forget(JsonObject g, RevealItem item)
    {
        if (item.Part is null) foreach (var key in new[] { "articles", "pending" }) Drop(g, key, v => v == item.Article);
        Drop(g, "parts", v => item.Part is null ? v.StartsWith(item.Article + "#") : v == $"{item.Article}#{item.Part}");
        var log = List(g, "learned");
        for (var n = log.Count - 1; n >= 0; n--)
            if (log[n]?["article"]?.ToString() == item.Article && (item.Part is null || log[n]?["part"]?.ToString() == item.Part)) log.RemoveAt(n);
    }

    /// <summary>The same items with every part named, giving ids to DM-only blocks that have none.</summary>
    /// <param name="group">Whose version of the articles to look in. Null for the base.</param>
    public List<RevealItem> WithPartIds(IEnumerable<RevealItem> items, string? group = null)
    {
        lock (_lock)
        {
            var result = new List<RevealItem>();
            var all = items.ToList();
            foreach (var i in all)
            {
                var world = Load();
                var theirs = group is null ? world : world.For(GroupIn(world, group));
                // A story beat is shared, so it can name something this group's story doesn't have. The rest of it still counts.
                if (theirs != world && all.Count > 1 && !HasPart(theirs, i) && HasPart(world, i)) continue;
                var a = theirs.ById(i.Article) ?? throw (theirs == world || world.ById(i.Article) is null ? new KeyNotFoundException(i.Article) : new InvalidEditException($"{world.ById(i.Article)!.Name} isn't in this group's story. Bring it back first."));
                if (i.Part is null && i.Index is null) { result.Add(new(i.Article)); continue; }
                if (i.Part is null)
                {
                    var body = Blocks.AddMissingIds(a.Body);
                    if (body != a.Body && theirs.Merges.ContainsKey(a.Id)) SaveVersion(group!, a.Id, a.Name, a.Type, GroupIn(world, group!).Knows(a), body, VersionOf(world, group!, a.Id));
                    else if (body != a.Body) { a = world.ById(a.Id)!; a.Body = Blocks.AddMissingIds(a.Body); Write(PathOf(a.Id), a.Serialize()); }
                    a = Load() is var fresh && group is not null ? fresh.For(GroupIn(fresh, group)).ById(a.Id)! : fresh.ById(a.Id)!;
                }
                var parts = Blocks.Split(a.Body).Where(b => b.Kind == BlockKind.Dm).ToList();
                var part = i.Part is null ? parts.ElementAtOrDefault(i.Index!.Value)?.PartId : parts.FirstOrDefault(b => b.PartId == i.Part)?.PartId;
                result.Add(new(i.Article, part ?? throw new ConflictException("That block has changed since the page loaded. Close this and try again.")));
            }
            return [.. result.Distinct()];
        }
    }

    private static bool HasPart(World world, RevealItem i) => world.ById(i.Article) is { } a && (i.Part is null || Blocks.Split(a.Body).Any(b => b.Kind == BlockKind.Dm && b.PartId == i.Part));

    private T EditGroups<T>(Func<JsonArray, T> edit)
    {
        lock (_lock)
        {
            var groups = File.Exists(GroupsPath) ? JsonNode.Parse(File.ReadAllText(GroupsPath))!.AsArray() : [];
            var result = edit(groups);
            Write(GroupsPath, groups.ToJsonString(Json) + "\n");
            return result;
        }
    }

    private static string? Id(JsonNode? g) => g?["id"]?.ToString();
    private static JsonObject Group(JsonArray groups, string id) =>
        groups.FirstOrDefault(g => Id(g) == id)?.AsObject() ?? throw new InvalidEditException("That group no longer exists.");

    private static JsonArray List(JsonObject g, string key)
    {
        if (g[key] is JsonArray a) return a;
        var made = new JsonArray();
        g[key] = made;
        return made;
    }

    private static bool AddTo(JsonObject g, string key, string value)
    {
        var list = List(g, key);
        if (list.Any(v => v?.ToString() == value)) return false;
        list.Add(value);
        return true;
    }

    private static void Drop(JsonObject g, string key, Func<string, bool> match)
    {
        if (g[key] is null) return;
        var list = List(g, key);
        for (var n = list.Count - 1; n >= 0; n--) if (match(list[n]?.ToString() ?? "")) list.RemoveAt(n);
    }

    private static string CheckGroupName(JsonArray groups, string name, string? self)
    {
        name = name.Trim();
        if (name.Length is 0 or > 60) throw new InvalidEditException("Give the group a name of up to 60 characters.");
        if (name.Equals("DM", StringComparison.OrdinalIgnoreCase) || groups.Any(g => Id(g) != self && string.Equals(g?["name"]?.ToString(), name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidEditException($"There is already a group called {name}.");
        return name;
    }
}
