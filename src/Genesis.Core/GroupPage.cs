namespace Genesis.Core;

/// <param name="What">"beat", "article", "part", "map" or "pin".</param>
/// <param name="Text">For one DM-only part: how it starts.</param>
public sealed record GroupEvent(DateTimeOffset When, string What, string Name, string? Id, string? Text);

/// <summary>One group at a glance. For the DM only.</summary>
/// <param name="Knows">How many of the articles in its version it knows.</param>
/// <param name="Here">The last story beat it reached. Next is the first one after that it hasn't.</param>
/// <param name="History">Newest first.</param>
/// <param name="Notes">What the DM wrote about it, as typed. NoteBlocks is the same with its links working.</param>
public sealed record GroupView(string Id, string Name, int Knows, int Articles, NamedId? Here, NamedId? Next, IReadOnlyList<GroupEvent> History, string Notes, IReadOnlyList<BookBlock> NoteBlocks, string NotesVersion);

/// <summary>The DM's notes about each group, in versions/&lt;group&gt;/notes.md. They are never sent to anyone.</summary>
public sealed partial class WorldStore
{
    private string NotesPath(string group) => Path.Combine(VersionDir(group), "notes.md");
    private Article ReadNotes(string group) => File.Exists(NotesPath(group)) ? Article.Parse("notes", File.ReadAllText(NotesPath(group))) : Article.Create("notes", "Notes", "notes");

    public GroupView ViewGroup(string group)
    {
        lock (_lock)
        {
            var world = Theirs(group);
            var reader = world.VersionOf!;
            var beats = world.Beats;
            var reached = reader.Reached.Where(r => beats.Any(b => b.Id == r.Beat)).ToDictionary(r => r.Beat, r => r.When);
            var here = beats.Select((b, i) => (Beat: b, i)).Where(x => reached.ContainsKey(x.Beat.Id)).OrderBy(x => reached[x.Beat.Id]).ThenBy(x => x.i).Select(x => x.Beat).LastOrDefault();
            var next = beats.Skip(here is null ? 0 : beats.ToList().IndexOf(here) + 1).FirstOrDefault(b => !reached.ContainsKey(b.Id));
            var history = reached.Select(r => new GroupEvent(r.Value, "beat", beats.First(b => b.Id == r.Key).Name, r.Key, null)).Concat(reader.Learned.Select(l => Event(world, l)).OfType<GroupEvent>())
                .OrderByDescending(e => e.When).ThenBy(e => e.What != "beat").ToList();
            var notes = ReadNotes(group);
            var text = notes.Body;
            foreach (var a in world.Merges.Values.Select(m => m.Article)) if (world.Base.ById(a.Id) is { } b && b.Name != a.Name) text = RenameLinks(text, b.Name, a.Name);
            return new(reader.Id, reader.Name, world.Articles.Count(reader.Knows), world.Articles.Count, here is null ? null : new(here.Id, here.Name), next is null ? null : new(next.Id, next.Name), history,
                text, BookBuilder.Passage(world, text), notes.Version);
        }
    }

    private static GroupEvent? Event(World world, Learned l)
    {
        var bare = Things.Bare(l.Article);
        if (Things.Kind(l.Article) == "map") return world.Maps.FirstOrDefault(m => m.Id == bare) is { } m ? new(l.When, "map", m.Name, bare, null) : null;
        if (Things.Kind(l.Article) == "pin") return world.Maps.SelectMany(m => m.Pins).FirstOrDefault(p => p.Id == bare) is { } p ? new(l.When, "pin", p.Name, bare, null) : null;
        if (world.ById(l.Article) is not { } a) return null;
        return new(l.When, l.Part is null ? "article" : "part", a.Name, a.Id, l.Part is null ? null : Beats.Parts(a).FirstOrDefault(x => x.Part == l.Part)?.Text);
    }

    public void SaveNotes(string group, string text, string version)
    {
        lock (_lock)
        {
            var theirs = Theirs(group);
            var notes = ReadNotes(group);
            CheckVersion(notes.Version, version);
            notes.Body = WithBaseNames(theirs, text.ReplaceLineEndings("\n").Trim());
            if (notes.Body.Length > 0) Write(NotesPath(group), notes.Serialize());
            else if (File.Exists(NotesPath(group))) { File.Delete(NotesPath(group)); TidyFolder(VersionDir(group)); }
        }
    }
}
