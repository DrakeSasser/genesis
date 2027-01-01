using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>A moment in the story when the party learns something. How far each group has got is kept with the group.</summary>
/// <param name="Place">The article it happens in, such as a scene. Null for one that can happen anywhere.</param>
/// <param name="Note">For the DM only, such as what has to happen first.</param>
public sealed record Beat(string Id, string Name, string? Place, string? Note, IReadOnlyList<RevealItem> Reveals);

/// <summary>A beat one group has reached, and when.</summary>
public sealed record Reached(string Beat, DateTimeOffset When);

/// <param name="Text">The start of the text, for one DM-only part. Null for a whole article.</param>
/// <param name="Missing">True when the article or part has since been deleted.</param>
public sealed record BeatReveal(string Article, string? Part, string Name, string? Text, bool Missing);

/// <param name="Left">How many of the beat's reveals this group doesn't know yet.</param>
/// <param name="Here">True on the last beat this group reached.</param>
public sealed record BeatProgress(string Group, DateTimeOffset? When, int Left, bool Here);

/// <param name="Version">In a group's version: "changed" or "own", if it isn't the base's. VersionsOf is the groups that changed it, in the base.</param>
public sealed record BeatView(string Id, string Name, NamedId? Place, string? Note, IReadOnlyList<BeatReveal> Reveals, IReadOnlyList<BeatProgress> Progress, string? Version = null, int? Conflicts = null, IReadOnlyList<string>? VersionsOf = null);

/// <summary>A DM-only part of an article, to choose from.</summary>
public sealed record PartInfo(string? Part, int Index, string Text);

public static partial class Beats
{
    public static IReadOnlyList<BeatView> Views(World world)
    {
        var groups = world.Groups.Select(g => (Group: g.Live, Here: Latest(world, g))).ToList();
        return [.. world.Beats.Select(b =>
        {
            var reveals = b.Reveals.Select(r => Describe(world, r)).ToList();
            var place = b.Place is not null && world.ById(b.Place) is { } a ? new NamedId(a.Id, a.Name) : null;
            return new BeatView(b.Id, b.Name, place, b.Note, reveals, [.. groups.Select(g => new BeatProgress(g.Group.Id,
                g.Group.Reached.FirstOrDefault(r => r.Beat == b.Id)?.When, reveals.Count(r => !r.Missing && !Describe(world.For(g.Group), new(r.Article, r.Part)).Missing && !Knows(world.For(g.Group), g.Group, r)), g.Here == b.Id))], world.Changed(Things.BeatKey(b.Id)), world.Clashes(Things.BeatKey(b.Id)), world.ChangedBy(Things.BeatKey(b.Id)));
        })];
    }

    public static IReadOnlyList<PartInfo> Parts(Article a) =>
        [.. Blocks.Split(a.Body).Where(b => b.Kind == BlockKind.Dm).Select((b, i) => new PartInfo(b.PartId, i, Start(b.Text)))];

    // The last one reached. Several at the same moment count as the furthest along.
    private static string? Latest(World world, Reader g)
    {
        var order = world.Beats.Select((b, i) => (b.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return g.Reached.Where(r => order.ContainsKey(r.Beat)).OrderBy(r => r.When).ThenBy(r => order[r.Beat]).LastOrDefault()?.Beat;
    }

    private static bool Knows(World world, Reader g, BeatReveal r) =>
        g.Knows(world.ById(r.Article)!) && (r.Part is null || g.Parts.Contains($"{r.Article}#{r.Part}"));

    private static BeatReveal Describe(World world, RevealItem r)
    {
        if (world.ById(r.Article) is not { } a) return new(r.Article, r.Part, r.Article, null, true);
        if (r.Part is null) return new(a.Id, null, a.Name, null, false);
        var part = Blocks.Split(a.Body).FirstOrDefault(b => b.Kind == BlockKind.Dm && b.PartId == r.Part);
        return new(a.Id, r.Part, a.Name, part is null ? null : Start(part.Text), part is null);
    }

    private static string Start(string text)
    {
        text = SpacePattern().Replace(MarkupPattern().Replace(Marks.Plain(LinkPattern().Replace(text, "$1")), ""), " ").Trim();
        return text.Length <= 110 ? text : text[..(text.LastIndexOf(' ', 110) is var at && at > 0 ? at : 110)] + "…";
    }

    [GeneratedRegex(@"!?\[\[(?:[^\]|]*\|)?([^\]]*)\]\]")] private static partial Regex LinkPattern();
    [GeneratedRegex(@"\*\*|\{\w+:?\s*|\}|^#+\s+", RegexOptions.Multiline)] private static partial Regex MarkupPattern();
    [GeneratedRegex(@"\s+")] private static partial Regex SpacePattern();
}

/// <summary>Story beats, kept in order in beats.json.</summary>
public sealed partial class WorldStore
{
    internal static readonly JsonSerializerOptions BeatJson = new(JsonSerializerDefaults.Web)
        { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private string BeatsPath => Path.Combine(root, "beats.json");

    // Until the first change is made here, the beats are the lists that used to be typed into scenes. Those files are left alone.
    private IReadOnlyList<Beat> ReadBeats(World world) => File.Exists(BeatsPath)
        ? JsonSerializer.Deserialize<List<Beat>>(File.ReadAllText(BeatsPath), BeatJson)! : world.BeatsFromScenes();

    public string AddBeat(string name, string? place, string? note, IReadOnlyList<RevealItem> reveals) => EditBeats(beats =>
    {
        string id;
        do id = "b-" + Guid.NewGuid().ToString("n")[..6]; while (beats.Any(b => b.Id == id));
        beats.Add(Checked(id, name, place, note, reveals));
        return id;
    });

    public void UpdateBeat(string id, string name, string? place, string? note, IReadOnlyList<RevealItem> reveals) =>
        EditBeats(beats => beats[At(beats, id)] = Checked(id, name, place, note, reveals));

    /// <summary>Moves a beat to a new position, counting from 0.</summary>
    public void MoveBeat(string id, int to) => EditBeats(beats =>
    {
        var beat = beats[At(beats, id)];
        beats.Remove(beat);
        beats.Insert(Math.Clamp(to, 0, beats.Count), beat);
        return id;
    });

    /// <summary>Deletes a beat, and the record of who reached it, except for groups that changed it. What groups learned from it stays learned.</summary>
    public void DeleteBeat(string id) => DeleteItem(Things.BeatKey(id));

    /// <summary>Marks a beat as reached. Reaching it again keeps the first date, so filling in a missed reveal doesn't move the group back.</summary>
    public void Reach(string groupId, string beat, DateTimeOffset now) => EditGroups(groups =>
    {
        var list = List(Group(groups, groupId), "reached");
        if (list.All(r => r?["beat"]?.ToString() != beat)) list.Add(new JsonObject { ["beat"] = beat, ["when"] = now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") });
        return beat;
    });

    public void Unreach(string groupId, string beat) => EditGroups(groups => { DropReached(Group(groups, groupId), beat); return beat; });

    public void CheckBeat(string group, string id)
    {
        if (Theirs(group).Beats.All(b => b.Id != id)) throw new KeyNotFoundException(id);
    }

    private static void DropReached(JsonObject g, string beat)
    {
        if (g["reached"] is not JsonArray list) return;
        for (var n = list.Count - 1; n >= 0; n--) if (list[n]?["beat"]?.ToString() == beat) list.RemoveAt(n);
    }

    private Beat Checked(string id, string name, string? place, string? note, IReadOnlyList<RevealItem> reveals, string? group = null)
    {
        name = name.Trim();
        if (name.Length is 0 or > 120) throw new InvalidEditException("Give the beat a name of up to 120 characters.");
        place = string.IsNullOrWhiteSpace(place) ? null : place;
        if (place is not null && (group is null ? Load() : Theirs(group)).ById(place) is null) throw new InvalidEditException("The article it happens in no longer exists.");
        return new(id, name, place, string.IsNullOrWhiteSpace(note) ? null : note.ReplaceLineEndings("\n").Trim(), WithPartIds(reveals, group));
    }

    private static int At(List<Beat> beats, string id) => beats.FindIndex(b => b.Id == id) is var i && i >= 0 ? i : throw new KeyNotFoundException(id);

    private T EditBeats<T>(Func<List<Beat>, T> edit)
    {
        lock (_lock)
        {
            var beats = Load().Beats.ToList();
            var result = edit(beats);
            Write(BeatsPath, JsonSerializer.Serialize(beats, BeatJson) + "\n");
            return result;
        }
    }
}
