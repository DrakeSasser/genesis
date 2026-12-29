using Genesis.Core;

// Plain checks with no test packages, so they run anywhere:  dotnet run --project tests/Genesis.Tests
// Every check gets its own copy of the sample world, so your real one is never touched.

var repo = FindRepo();
var source = Path.Combine(repo, "sample-world");
var real = Path.Combine(repo, "world");
var failed = 0;

Check("Reading and saving an article changes nothing in the file", w =>
{
    foreach (var f in Directory.EnumerateFiles(Path.Combine(w.Root, "articles"), "*.md", SearchOption.AllDirectories))
    {
        var text = File.ReadAllText(f).ReplaceLineEndings("\n");
        Equal(text, Article.Parse("x", text).Serialize(), Path.GetFileName(f));
    }
});

Check("Every article is in the DM's book once, with no problems", w =>
{
    var (world, book) = w.Book("dm");
    Equal(world.Articles.Count, book.Chapters.SelectMany(c => c.Items).Count(i => i.Id is not null));
    Equal("", string.Join("; ", book.Problems));
    Equal(0, book.Unplaced.Count);
});

Check("A group reads only what it has learned", w =>
{
    w.Fixture();
    var text = w.Text("tuesday");
    Has(text, "Public words"); Has(text, "Learned secret");
    foreach (var s in new[] { "Other secret", "Maybe later", "Whispered", "Name me", "Hidden Order", "vault.png", ":::", "{dm", "{todo", "17" }) Lacks(text, s);
    Lacks(w.Text("sunday"), "Learned secret");
});

Check("A DM-only note with another marker inside is hidden to its end", w =>
{
    w.Fixture();
    foreach (var note in new[] { "{dm: Sly {check insight 15} tail}", "{dm: Sly {todo: who} tail}", "{dm: Sly {dm: deeper {todo: x} more} tail}", "{dm: Sly {todo: who} tail", "{dm: Sly {todo: who tail" })
    {
        w.File("articles/place/town.md", $"---\nname: \"Town\"\ntype: \"place\"\nvisibility: \"dm\"\n---\n\nPublic start. {note}\n");
        var text = w.Text("tuesday");
        Has(text, "Public start.");
        foreach (var s in new[] { "Sly", "tail", "more", "}\"", "who" }) Lacks(text, s);
    }
});

Check("To-dos are listed in the book's order, and exact matches are grouped", w =>
{
    w.TodoFixture();
    var todos = Todos.All(w.Store.Load());
    Equal("Mayor|Say more|Rook's tell|mayor|Lost", string.Join("|", todos.Select(t => t.Text)));
    var mayor = todos[0].Places;
    Equal("One, intro|Town|Town|Rook|One, outro", string.Join("|", mayor.Select(p => p.Name)));
    Equal("0 0|0 0|1 1|0 0|1 0", string.Join("|", mayor.Select(p => $"{p.Index} {p.Nth}")));
    Equal("intro-one|place-town|place-town|person-rook|outro-one", string.Join("|", mayor.Select(p => p.Anchor)));
    Equal("Text|Text|Dm|Dm|Text", string.Join("|", mayor.Select(p => p.Kind)));
    Equal("The town is run by |, a friend of the Spy.", mayor[1].Before + "|" + mayor[1].After);
    Equal(null, todos[^1].Places[0].Anchor); // its article isn't in the outline
});

Check("Filling in a to-do changes the chosen places and nothing else", w =>
{
    w.TodoFixture();
    string All() => string.Join("\n====\n", Directory.EnumerateFiles(w.Root, "*.md", SearchOption.AllDirectories).Order().Select(f => f + File.ReadAllText(f)));
    var original = All();
    var places = Todos.All(w.Store.Load())[0].Places;
    var done = w.Store.FillTodos("Mayor", "[[Rook]] $1", [.. places.Where(p => p.Name != "Rook").Select(p => new TodoRef(p.Where, p.Index, p.Version))]);
    Equal(2, done.Count);
    var expected = original.Split("\n====\n").Select(f => f.Contains("rook.md") ? f : f.Replace("{todo: Mayor}", "[[Rook]] $1").Replace("{todo:  Mayor }", "[[Rook]] $1"));
    Equal(string.Join("\n====\n", expected), All());
    Equal("Rook", string.Join("|", Todos.All(w.Store.Load()).Single(t => t.Text == "Mayor").Places.Select(p => p.Name)));
    w.Store.UndoFill(done);
    Equal(original, All());
});

Check("Filling in is all or nothing when a file has changed", w =>
{
    w.TodoFixture();
    var refs = Todos.All(w.Store.Load())[0].Places.Select(p => new TodoRef(p.Where, p.Index, p.Version)).ToList();
    var town = File.ReadAllText(Path.Combine(w.Root, "articles/place/town.md"));
    File.AppendAllText(Path.Combine(w.Root, "articles/person/rook.md"), "\nEdited elsewhere.\n");
    Throws<ConflictException>(() => w.Store.FillTodos("Mayor", "X", refs));
    Equal(town, File.ReadAllText(Path.Combine(w.Root, "articles/place/town.md")));
    var fresh = Todos.All(w.Store.Load())[0].Places[1];
    Throws<ConflictException>(() => w.Store.FillTodos("Say more", "X", [new(fresh.Where, fresh.Index, fresh.Version)])); // not that to-do
    Throws<InvalidEditException>(() => w.Store.FillTodos("Mayor", "a\n:::dm\nb", [new(fresh.Where, fresh.Index, fresh.Version)]));
    Throws<KeyNotFoundException>(() => w.Store.FillTodos("Mayor", "X", [new("../outline", 0, "")]));
    var done = w.Store.FillTodos("Mayor", "X", [new(fresh.Where, fresh.Index, fresh.Version)]);
    File.AppendAllText(Path.Combine(w.Root, "articles/place/town.md"), "\nMore.\n");
    Throws<ConflictException>(() => w.Store.UndoFill(done));
});

Check("Removing a to-do leaves a tidy sentence", w =>
{
    foreach (var (from, to) in new[] { ("Run by {todo: a}.", "Run by."), ("A {todo: a} b", "A b"), ("One.\n\n{todo: a}\n\nTwo.", "One.\n\nTwo."), ("One. {todo: a}\n\nTwo.", "One.\n\nTwo."), ("{todo: a}", ""), ("{todo: a}\n\nB.", "B."), ("A.\n\n\n\nB {todo: a} c.", "A.\n\n\n\nB c."), ("- a\n- {todo: a} b", "- a\n- b") })
    {
        w.File("articles/place/x.md", $"---\nname: \"X\"\ntype: \"place\"\n---\n\n{from}\n");
        var p = Todos.All(w.Store.Load()).Single(t => t.Text == "a").Places[0];
        w.Store.FillTodos("a", " ", [new(p.Where, p.Index, p.Version)]);
        Equal(to, w.Get("place/x").Body);
    }
});

Check("An ordinary edit shows which to-dos it replaced, and with what", _ =>
{
    string Diff(string a, string b) => string.Join("; ", Todos.Between(a, b).Select(r => $"{r.Text}={r.With ?? "?"}"));
    Equal("", Diff("A {todo: x} b.", "A {todo: x} b, and more."));
    Equal("x=Vey", Diff("Run by {todo: x} since spring.", "Run by Vey since spring. More words."));
    Equal("x=Vey; y=the pier", Diff("Run by {todo: x} from {todo: y}.", "Run by Vey from the pier."));
    Equal("x=Vey", Diff("1. North {todo: x}\n2. South {todo: x}", "1. North {todo: x}\n2. South Vey"));
    Equal("x=?", Diff("One. {todo: x}\n\nTwo.", "One.\n\nTwo."));
    Equal("x={todo: y}", Diff("Run by {todo: x} now.", "Run by {todo: y} now."));
    Equal("x=?", Diff("Run by {todo: x} now.", "All of it was rewritten."));
    Equal("x=Vey", Diff("{todo: x}", "Vey"));
    Equal("x=?", Diff("a{todo: x}{todo: y}b", "aVey{todo: y}b"));
});

Check("New groups know nothing that is still hidden", w =>
{
    w.Fixture();
    Lacks(w.Text("nobody"), "Public words");
});

Check("Mistakes in a block hide text instead of showing it", w =>
{
    w.Fixture();
    w.File("articles/place/open.md", "---\nname: \"Open Block\"\nvisibility: \"players\"\n---\n\nFine.\n\n:::dm #a\nUnclosed secret\n\nMore secret");
    w.File("articles/place/odd.md", "---\nname: \"Odd Block\"\nvisibility: \"players\"\n---\n\n:::secret\nOdd secret\n:::\n\nShown {dm: inline secret");
    w.File("articles/place/bare.md", "No fields at all, so hidden.");
    w.File("outline.txt", "# One\nOpen Block\nOdd Block\nplace/bare\n");
    var text = w.Text("tuesday");
    Has(text, "Fine."); Has(text, "Shown");
    foreach (var s in new[] { "Unclosed", "More secret", "Odd secret", "inline secret", "No fields" }) Lacks(text, s);
    True(w.Book("dm").Item2.Problems.Count >= 2, "the DM is told");
});

Check("A secret name in readable text is reported for that group", w =>
{
    w.Fixture();
    var a = w.Get("place/town");
    w.Store.SaveArticle(a.Id, a.Name, a.Type, true, "They fear the hidden order.", a.Version);
    True(w.Book("tuesday").Item2.Problems.Any(p => p.Contains("Hidden Order")), "reported");
});

Check("Links to hidden articles become plain text", w =>
{
    w.Fixture();
    var blocks = w.Text("tuesday");
    Has(blocks, "meets Rook"); Lacks(blocks, "person-rook");
    Has(w.Text("dm"), "#person-rook");
});

Check("Renaming an article updates links, the outline and intros", w =>
{
    w.Fixture();
    w.File("chapters/one.md", "---\nname: \"One\"\ntype: \"chapter\"\nvisibility: \"dm\"\n---\n\n# Intro\n\nMeet [[Rook]].\n\n# Outro\n");
    var a = w.Get("person/rook");
    w.Store.SaveArticle(a.Id, "Raven", a.Type, false, a.Body, a.Version);
    var (world, book) = w.Book("dm");
    Has(w.Get("place/town").Body, "[[Raven]]"); Has(world.Chapter("one").Intro, "[[Raven]]");
    Equal("", string.Join("; ", book.Problems)); Equal(0, book.Unplaced.Count);
    Has(File.ReadAllText(Path.Combine(w.Root, "outline.txt")), "  Raven");
});

Check("Saving over someone else's edit is refused", w =>
{
    w.Fixture();
    var a = w.Get("place/town");
    w.Store.SaveArticle(a.Id, a.Name, a.Type, true, "First", a.Version);
    Throws<ConflictException>(() => w.Store.SaveArticle(a.Id, a.Name, a.Type, true, "Second", a.Version));
    Equal("First", w.Get("place/town").Body);
});

Check("New articles land where they were asked to, hidden", w =>
{
    w.Fixture();
    var a = w.Store.CreateArticle("Café Óra", "place", "Town", null);
    Equal("place/cafe-ora", a.Id); Equal(false, a.KnownToAll);
    var names = w.Book("dm").Item2.Chapters[0].Items.Select(i => i.Name).ToList();
    Equal("Town,Rook,Café Óra,Hidden Order", string.Join(",", names)); // after everything nested under Town
    Throws<InvalidEditException>(() => w.Store.CreateArticle("town", "place", null, "One"));
    Throws<InvalidEditException>(() => w.Store.CreateArticle("Bad [name]", "place", null, "One"));
    Throws<InvalidEditException>(() => w.Store.CreateArticle("Escape", "../../x", null, "One"));
});

Check("Only known articles can be saved, so no path escapes the folder", w =>
    Throws<KeyNotFoundException>(() => w.Store.SaveArticle("../outline", "x", "place", false, "x", "x")));

Check("Intros and outros start hidden and follow the same rules", w =>
{
    w.Fixture();
    var c = w.Store.SaveChapter("one", "Opening words.\n\n:::dm\nIntro secret\n:::", "Closing words.", false, w.Store.Load().Chapter("one").Article.Version);
    Lacks(w.Text("tuesday"), "Opening words");
    w.Store.SaveChapter("one", c.Intro, c.Outro, true, c.Article.Version);
    var text = w.Text("tuesday");
    Has(text, "Opening words"); Has(text, "Closing words"); Lacks(text, "Intro secret");
    var v = w.Store.ReadOutline();
    w.Store.SaveOutline(v.Text.Replace("# One", "# Uno"), v.Version);
    Has(w.Text("tuesday"), "Opening words"); // a retitled chapter keeps them
});

Check("Windows line endings are read the same way", w =>
{
    var text = "---\r\nname: \"A\"\r\nvisibility: \"players\"\r\n---\r\n\r\nOne\r\n\r\n:::dm #x\r\nTwo\r\n:::\r\n";
    var a = Article.Parse("a", text);
    Equal("A", a.Name); Equal(true, a.KnownToAll); Equal(2, Blocks.Split(a.Body).Count);
});

Check("DM-only blocks get an id so each can be revealed alone", _ =>
{
    var body = Blocks.AddMissingIds(":::dm\nA\n:::\n\n:::dm #keep\nB\n:::");
    var ids = Blocks.Split(body).Select(b => b.PartId).ToList();
    True(ids[0]?.Length == 6 && ids[1] == "keep", body);
});

Check("The sample world behaves as the spec describes", w =>
{
    var early = w.Text("new-group");
    foreach (var t in new[] { "doppelganger", "bribes", "cellar", "follows them", "name the innkeeper" }) Lacks(early, t);
    Has(early, "ruled by the Captain"); Lacks(early, "person-captain-vey");
    var later = w.Text("later-on");
    Has(later, "The real Vey is dead"); Lacks(later, "answers to"); Has(later, "dead. Insight check"); Lacks(later, "DC 15"); Lacks(later, " 15");
});

Check("The player site holds only what each group knows", w =>
{
    var site = w.Publisher(out var output);
    var groups = site.Publish();
    var files = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(output, f).Replace('\\', '/'), File.ReadAllText);
    var all = string.Join("\n", files.Values);
    foreach (var t in new[] { "answers to", "Drowned Choir", "bribes", "follows them home", "New group", "Later on", "later-on", "captain-vey#", "person/" }) Lacks(all, t);
    var (a, b) = (groups[0], groups[1]);
    True(a.Link.Length == 20 && a.Link != b.Link, "separate links");
    Lacks(files[$"{a.Link}/book.json"], "Captain Vey"); Has(files[$"{b.Link}/book.json"], "Captain Vey");
    Lacks(files["index.html"], a.Link); Lacks(files["404.html"], a.Link); Lacks(files["robots.txt"], a.Link);
    Has(files[$"{b.Link}/book.json"], "(#a-captain-vey)"); // links still work under their new names
    Equal(a.Link, w.Publisher(out _).Preview()[0].Link, "links stay the same");
});

Check("Publishing shows what is new, and leaves other groups alone", w =>
{
    var site = w.Publisher(out var output);
    var first = site.Publish();
    var other = Path.Combine(output, first[1].Link, "book.json");
    var before = File.ReadAllText(other);
    var g = Path.Combine(w.Root, "groups.json");
    File.WriteAllText(g, new System.Text.RegularExpressions.Regex("\"place/saltmere\"").Replace(File.ReadAllText(g), "\"place/saltmere\", \"person/captain-vey\"", 1));
    var next = site.Preview();
    Equal("The Gull and Anchor", string.Join(",", next[0].Gaps));
    Equal("Captain Vey", string.Join(",", next[0].Added)); Equal(0, next[1].Added.Count + next[1].Changed.Count);
    site.Publish();
    Equal(before, File.ReadAllText(other));
});

Check("A leak for one group stops the whole publish", w =>
{
    var site = w.Publisher(out var output);
    var g = Path.Combine(w.Root, "groups.json");
    File.WriteAllText(g, File.ReadAllText(g).Replace("#doppelganger", "#loyalty"));
    Throws<InvalidEditException>(() => site.Publish());
    True(!Directory.Exists(output), "nothing written");
    True(site.Preview()[1].Blocked.Count == 1, "reason shown");
});

Check("Publishing never clears a folder it didn't make", w =>
{
    var site = w.Publisher(out var output);
    Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "thesis.txt"), "x");
    Throws<InvalidEditException>(() => site.Publish());
    True(File.Exists(Path.Combine(output, "thesis.txt")), "still there");
});

RevealItem Vey(string? part = null) => new("person/captain-vey", part);

Check("Revealing a secret shows exactly that text, to that group only", w =>
{
    var site = w.Publisher(out var output); site.Publish();
    var r = new Revealer(w.Store, site);
    var links = w.Store.Load().Groups.ToDictionary(g => g.Id, g => g.Link);
    var other = File.ReadAllText(Path.Combine(output, links["later-on"], "book.json"));
    var p = r.Preview("new-group", [Vey("doppelganger")]);
    Equal("Captain Vey", string.Join(",", p.Shown.Select(s => s.Name))); True(p.Shown[0].IsNew, "comes with its article");
    var text = string.Join("\n", p.Shown[0].Blocks.Select(b => b.Text));
    Has(text, "since winter"); Has(text, "The real Vey is dead"); Lacks(text, "answers to");
    Lacks(w.Text("new-group"), "real Vey"); // looking changes nothing
    Lacks(File.ReadAllText(Path.Combine(output, links["new-group"], "book.json")), "Captain Vey");
    True(r.Reveal("new-group", [Vey("doppelganger")]), "site rebuilt");
    var now = File.ReadAllText(Path.Combine(output, links["new-group"], "book.json"));
    Has(now, "The real Vey is dead"); Lacks(now, "answers to"); Has(now, "\"recent\":[{\"anchor\":\"a-captain-vey\"");
    Equal(other, File.ReadAllText(Path.Combine(output, links["later-on"], "book.json")));
});

Check("A reveal leaves unfinished edits elsewhere at home", w =>
{
    var site = w.Publisher(out var output); site.Publish();
    var town = w.Get("place/saltmere");
    w.Store.SaveArticle(town.Id, town.Name, town.Type, false, town.Body + "\n\nHalf a thought about", town.Version);
    var fresh = w.Store.CreateArticle("The Lighthouse", "place", "Saltmere", null);
    var r = new Revealer(w.Store, site);
    r.Reveal("new-group", [Vey()]);
    var files = string.Join("", Directory.EnumerateFiles(output, "book.json", SearchOption.AllDirectories).Select(File.ReadAllText));
    Lacks(files, "Half a thought"); Lacks(files, "Lighthouse");
    Equal(0, site.Preview()[1].Added.Count); True(site.Preview()[0].Changed.Contains("Saltmere"), "still waiting to be published");
    // An article written since the last publish can be revealed, and lands in its place.
    w.Store.SaveArticle(fresh.Id, fresh.Name, fresh.Type, false, "It hasn't been lit in years.", fresh.Version);
    r.Reveal("new-group", [new(fresh.Id)]);
    var names = w.Store.Snapshot.Load().Outline[0].Nodes.Select(n => n.Title);
    Equal("Introduction,Saltmere,The Gull and Anchor,The Lighthouse,Tidebound", string.Join(",", names));
});

Check("The DM is told when an edited article changes another group's page", w =>
{
    var site = w.Publisher(out _); site.Publish();
    var a = w.Get("person/captain-vey");
    w.Store.SaveArticle(a.Id, a.Name, a.Type, false, a.Body.Replace("since winter", "since spring"), a.Version);
    var p = new Revealer(w.Store, site).Preview("new-group", [Vey()]);
    Equal("Later on: Captain Vey", string.Join("; ", p.Others.Select(o => $"{o.Group}: {string.Join(",", o.Articles)}")));
});

Check("A renamed article can be revealed without breaking the published copy", w =>
{
    var site = w.Publisher(out var output); site.Publish();
    var a = w.Get("person/captain-vey");
    w.Store.SaveArticle(a.Id, "Captain Moss", a.Type, false, a.Body, a.Version);
    new Revealer(w.Store, site).Reveal("new-group", [Vey()]);
    var link = w.Store.Load().Groups[0].Link;
    var text = File.ReadAllText(Path.Combine(output, link, "book.json"));
    Has(text, "Captain Moss"); Has(text, "[the Captain](#a-captain-moss)");
});

Check("A reveal that names a secret is stopped, unless that is revealed too", w =>
{
    var site = w.Publisher(out var output); site.Publish();
    var r = new Revealer(w.Store, site);
    var p = r.Preview("new-group", [Vey("loyalty")]);
    True(p.Blocked.Count == 1 && p.Mentions.Any(m => m.Secret && m.Name == "Drowned Choir"), "named and blocked");
    Throws<InvalidEditException>(() => r.Reveal("new-group", [Vey("loyalty")]));
    Lacks(w.Text("new-group"), "answers to");
    r.Reveal("new-group", [Vey("loyalty"), new("faction/drowned-choir")]);
    Has(w.Text("new-group"), "answers to");
    Equal("", string.Join(",", Directory.EnumerateDirectories(w.Root).Select(Path.GetFileName).Where(d => d!.StartsWith(".published."))), "leftovers");
});

Check("A reveal can be taken back", w =>
{
    var site = w.Publisher(out var output); site.Publish();
    var r = new Revealer(w.Store, site);
    r.Reveal("new-group", [Vey("doppelganger")]);
    r.TakeBack("new-group", Vey("doppelganger"));
    var text = File.ReadAllText(Path.Combine(output, w.Store.Load().Groups[0].Link, "book.json"));
    Has(text, "since winter"); Lacks(text, "real Vey");
    r.TakeBack("new-group", Vey());
    Lacks(File.ReadAllText(Path.Combine(output, w.Store.Load().Groups[0].Link, "book.json")), "Captain Vey");
    Equal(0, w.Store.Load().Groups[0].Learned.Count);
    // Undoing a reveal that brought its article along takes both away again.
    var undo = r.Preview("new-group", [Vey("doppelganger")]).Undo;
    Equal("person/captain-vey,", string.Join(",", undo.Select(i => i.Article + "," + i.Part)));
});

Check("Before the first publish, a reveal is only remembered", w =>
{
    var site = w.Publisher(out var output);
    True(!new Revealer(w.Store, site).Reveal("new-group", [Vey()]), "not built");
    True(!Directory.Exists(output), "no site"); Has(w.Text("new-group"), "since winter");
});

Check("A block with no id can still be revealed", w =>
{
    w.File("articles/person/captain-vey.md", w.Get("person/captain-vey").Serialize().Replace(":::dm #loyalty", ":::dm").Replace("[[Drowned Choir]]", "someone"));
    var r = new Revealer(w.Store, w.Publisher(out _));
    r.Reveal("new-group", [new("person/captain-vey", null, 1)]);
    var text = w.Text("new-group");
    Has(text, "answers to"); Lacks(text, "real Vey");
});

Check("Choosing who can see an article waits for the next publish", w =>
{
    w.Fixture();
    var p = w.Publisher(out var output);
    var reveal = new Revealer(w.Store, p);
    string Site(string group) => File.ReadAllText(Path.Combine(output, w.Store.Load().Groups.Single(g => g.Id == group).Link, "book.json"));
    p.Publish();
    var made = w.Store.CreateArticle("Old Mill", "place", "Town", null);
    Equal(false, made.KnownToAll);
    w.Store.SetAccess(made.Id, ["tuesday"], []);
    w.Store.SetAccess("person/rook", ["tuesday"], []); // already published, but hidden from them
    Has(w.Text("tuesday"), "Old Mill"); // the DM's preview of the next publish
    Lacks(w.Text("sunday"), "Old Mill");
    Lacks(Publisher.ToJson(p.PreviewBook("tuesday", false)!.Value.Book), "A spy.");
    Has(Publisher.ToJson(p.PreviewBook("tuesday", true)!.Value.Book), "A spy.");

    reveal.Reveal("tuesday", [new("place/town", "two")]); // an unrelated reveal sends only itself
    Has(Site("tuesday"), "Other secret");
    Lacks(Site("tuesday"), "A spy.");
    Lacks(Site("tuesday"), "Old Mill");
    Has(string.Join(" ", reveal.Preview("tuesday", [new("person/rook")]).Shown.Select(s => s.Name)), "Rook"); // still new to them

    p.Publish();
    Has(Site("tuesday"), "A spy.");
    Has(Site("tuesday"), "Old Mill");
    Lacks(Site("sunday"), "A spy.");
    Equal(1, w.Store.Load().Groups[0].Learned.Count); // only the reveal counts as learned in play
    Lacks(File.ReadAllText(Path.Combine(w.Root, "groups.json")), "pending");
});

Check("Hiding an article from a group takes its secrets back too", w =>
{
    w.Fixture();
    w.Store.SetAccess("place/town", [], ["tuesday"]);
    var g = w.Store.Load().Groups[0];
    Equal(0, g.Articles.Count + g.Parts.Count);
    Lacks(w.Text("tuesday"), "Public words");
    Has(w.Text("sunday"), "Public words");
    Throws<InvalidEditException>(() => w.Store.SetAccess("place/town", ["nobody-here"], []));
    Equal(true, w.Store.CreateArticle("Fair", "event", null, "One", true).KnownToAll);
    Has(w.Text("nobody"), "Fair");
});

Check("Revealing something that was waiting sends it now", w =>
{
    w.Fixture();
    var p = w.Publisher(out var output);
    p.Publish();
    w.Store.SetAccess("person/rook", ["tuesday"], []);
    new Revealer(w.Store, p).Reveal("tuesday", [new("person/rook")]);
    Has(File.ReadAllText(Path.Combine(output, w.Store.Load().Groups[0].Link, "book.json")), "A spy.");
    Equal(0, w.Store.Load().Groups[0].Pending.Count);
});

Check("The player preview is exactly what gets published", w =>
{
    var p = w.Publisher(out var output);
    Equal(null, p.PreviewBook("later-on", false));
    Equal(null, p.PreviewBook("no-such-group", true));
    var next = Publisher.ToJson(p.PreviewBook("later-on", true)!.Value.Book);
    p.Publish();
    var link = w.Store.Load().Groups.Single(g => g.Id == "later-on").Link;
    Equal(File.ReadAllText(Path.Combine(output, link, "book.json")), next);
    Equal(next, Publisher.ToJson(p.PreviewBook("later-on", false)!.Value.Book));
});

Check("Lists typed into scenes become beats, and the scenes are left alone", w =>
{
    File.Delete(Path.Combine(w.Root, "beats.json"));
    var scene = w.Get("scene/arrival").Serialize().Replace("type: \"scene\"", "type: \"scene\"\nreveals: [\"Tidebound\", \"Captain Vey#doppelganger\", \"Nobody\"]");
    w.File("articles/scene/arrival.md", scene);
    var beat = w.Store.Load().Beats.Single();
    Equal("Arrival|scene/arrival|term/tidebound,person/captain-vey#doppelganger", $"{beat.Name}|{beat.Place}|{Items(beat)}");
    w.Store.Reach("later-on", beat.Id, DateTimeOffset.UtcNow);
    w.Store.AddBeat("Another", null, null, []); // the first change writes beats.json
    Equal("Arrival,Another", string.Join(",", w.Store.Load().Beats.Select(b => b.Name)));
    True(Beats.Views(w.Store.Load())[0].Progress.Single(p => p.Group == "later-on").When is not null, "still reached");
    Equal(scene, File.ReadAllText(Path.Combine(w.Root, "articles/scene/arrival.md")));
});

Check("Beats can be added, edited, moved and deleted", w =>
{
    var id = w.Store.AddBeat(" The bell rings ", "place/saltmere", " ", [new("place/saltmere", null, 0), new("person/captain-vey", "loyalty")]);
    var b = w.Store.Load().Beats[^1];
    Equal("The bell rings||place/saltmere#cellar,person/captain-vey#loyalty", $"{b.Name}|{b.Note}|{Items(b)}");
    w.Store.MoveBeat(id, 0);
    Equal(id, w.Store.Load().Beats[0].Id);
    w.Store.MoveBeat(id, 99);
    Equal(id, w.Store.Load().Beats[^1].Id);
    w.Store.UpdateBeat(id, "Renamed", null, "First\r\nsecond", []);
    Equal("Renamed||First\nsecond|0", string.Join("|", w.Store.Load().Beats[^1] is var u ? new[] { u.Name, u.Place, u.Note, u.Reveals.Count.ToString() } : []));
    Throws<InvalidEditException>(() => w.Store.AddBeat(" ", null, null, []));
    Throws<InvalidEditException>(() => w.Store.AddBeat("x", "place/nowhere", null, []));
    Throws<KeyNotFoundException>(() => w.Store.UpdateBeat("b-none", "x", null, null, []));
    w.Store.Reach("later-on", id, DateTimeOffset.UtcNow);
    w.Store.DeleteBeat(id);
    True(w.Store.Load().Beats.All(x => x.Id != id) && w.Store.Load().Groups.All(g => g.Reached.Count == 0), "gone everywhere");
});

Check("Each group has its own place in the story", w =>
{
    var t = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    BeatProgress At(string beat, string group) => Beats.Views(w.Store.Load()).Single(b => b.Id == beat).Progress.Single(p => p.Group == group);
    Equal(0, At("b-harbor", "new-group").Left);
    Equal(1, At("b-slip", "new-group").Left);
    Equal(0, At("b-slip", "later-on").Left);
    w.Store.Reach("new-group", "b-slip", t); // out of order is fine
    w.Store.Reach("new-group", "b-harbor", t.AddDays(1));
    True(At("b-harbor", "new-group").Here && !At("b-slip", "new-group").Here, "here is the last one reached");
    w.Store.Reach("new-group", "b-slip", t.AddDays(2));
    Equal(t, At("b-slip", "new-group").When); // reaching it again keeps the date
    True(At("b-harbor", "later-on").When is null, "other groups are not affected");
    w.Store.Unreach("new-group", "b-harbor");
    True(At("b-slip", "new-group").Here, "back to the one before");
    File.Delete(Path.Combine(w.Root, "articles/person/captain-vey.md"));
    var gone = Beats.Views(w.Store.Load()).Single(b => b.Id == "b-slip");
    True(gone.Reveals[0].Missing && gone.Progress[0].Left == 0, "a deleted article is reported, not counted");
});

Check("Players never get beats, their notes or anyone's progress", w =>
{
    var p = w.Publisher(out var output);
    w.Store.Reach("later-on", "b-slip", DateTimeOffset.UtcNow);
    p.Publish();
    new Revealer(w.Store, p).Reveal("new-group", [new("person/captain-vey")]);
    foreach (var f in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(Path.Combine(w.Root, ".published"), "*", SearchOption.AllDirectories)))
        foreach (var s in new[] { "slips up", "comes ashore", "b-slip", "forgetting something", "\"beats\"", "reached" }) Lacks(File.ReadAllText(f), s);
    Has(System.Text.Json.JsonSerializer.Serialize(w.Book("dm").Item2), "comes ashore");
});

Check("The DM can tell what a group has from what is still waiting", w =>
{
    w.Fixture();
    var p = w.Publisher(out var output);
    p.Publish();
    w.Store.SetAccess("person/rook", ["tuesday"], []);
    BookItem Rook() => w.Book("dm").Item2.Chapters.SelectMany(c => c.Items).First(i => i.Id == "person/rook");
    Equal(1, Rook().Waiting?.Count ?? 0);
    Equal(true, Rook().KnownBy.Contains(Rook().Waiting![0]));
    p.Publish();
    Equal(true, Rook().Waiting is null && Rook().KnownBy.Count == 1);
    foreach (var f in Directory.EnumerateFiles(output, "book.json", SearchOption.AllDirectories)) Lacks(File.ReadAllText(f), "\"waiting\"");
});

Check("Players get only the maps and pins they may see, and nothing about the rest", w =>
{
    w.Fixture();
    var (map, pins) = w.MapFixture();
    var p = w.Publisher(out var output);
    string Site(string g) => File.ReadAllText(Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, "book.json"));
    bool HasFile(string g, string f) => File.Exists(Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, f));

    p.Publish(); // shown to nobody yet, so it isn't there at all
    foreach (var s in new[] { "Isle", "Harbor", map, ".webp" }) Lacks(Site("tuesday"), s);

    w.Store.SetAccess("map/" + map, ["tuesday"], []);
    w.Store.SetAccess("pin/" + pins["Sunday den"], ["sunday"], []);
    p.Publish();
    var text = Site("tuesday");
    Has(text, "Isle"); Has(text, "Harbor"); Has(text, "Boats come in.");
    foreach (var s in new[] { "Vault", "gold is here", "Whispered on the map", "Tuesday plan", "Sunday den", "\"edit\"", "\"waiting\"", "\"picture\"", "place/town", w.MapFile, "Hidden Order](", "sunday" }) Lacks(text, s);
    Has(text, "(#a-town)"); Has(text, "\"anchor\":\"a-town\""); // the article it is about, under the player's name for it
    True(HasFile("tuesday", w.MapCopy) && !HasFile("tuesday", w.MapFile), "only the flattened copy is sent");
    True(!HasFile("sunday", w.MapCopy), "and only to that group");
    Lacks(Site("sunday"), "Isle"); // its pin alone doesn't give away the map
    foreach (var f in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)) Lacks(File.ReadAllText(f), "Vault");
});

Check("A pin that belongs to one group never reaches another", w =>
{
    w.Fixture();
    var (map, pins) = w.MapFixture();
    foreach (var g in new[] { "tuesday", "sunday" }) w.Store.SetAccess("map/" + map, [g], []);
    w.Store.SetAccess("pin/" + pins["Tuesday plan"], ["tuesday", "sunday"], []); // even if the file says so
    string Pins(string g) => string.Join(",", w.Book(g).Item2.Maps[0].Pins.Select(p => p.Name));
    Equal("Harbor,Tuesday plan", Pins("tuesday"));
    Equal("Harbor", Pins("sunday"));
    var plan = w.Store.Load().Maps[0].Pins.First(p => p.Name == "Tuesday plan");
    w.Store.UpdatePin(map, plan.Id, new(plan.Name, plan.Note, plan.X, plan.Y, plan.Size, plan.Color, null, "sunday", true)); // handed over: it starts hidden again
    Equal("Harbor", Pins("sunday")); Equal("Harbor", Pins("tuesday"));
    w.Store.DeletePin(map, plan.Id);
    Lacks(File.ReadAllText(Path.Combine(w.Root, "groups.json")), plan.Id);
});

Check("Showing a map or a pin in play sends that and nothing else", w =>
{
    w.Fixture();
    var (map, pins) = w.MapFixture();
    var p = w.Publisher(out var output);
    var r = new Revealer(w.Store, p);
    string Site(string g) => File.ReadAllText(Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, "book.json"));
    p.Publish();
    Has(string.Join(" ", r.PreviewMap("tuesday", map, pins["Vault"]).Blocked), "Show them the map first");
    Throws<InvalidEditException>(() => r.RevealMap("tuesday", map, pins["Vault"]));
    var see = r.PreviewMap("tuesday", map, null);
    Equal("Harbor", string.Join(",", see.Pins.Select(x => x.Name))); True(see.NewMap, "new to them");
    Lacks(Site("tuesday"), "Isle"); // looking changes nothing
    r.RevealMap("tuesday", map, null);
    Has(Site("tuesday"), "Harbor"); Lacks(Site("tuesday"), "Vault"); Lacks(Site("sunday"), "Isle");
    Has(Site("tuesday"), $"\"anchor\":\"map-{map}\""); // listed under Recently learned

    var harbor = w.Store.Load().Maps[0].Pins.First(x => x.Name == "Harbor");
    w.Store.UpdatePin(map, harbor.Id, new(harbor.Name, "HALF WRITTEN", .5, .5, "small", "#112233", null, null, true)); // an edit elsewhere on the map
    var one = r.PreviewMap("tuesday", map, pins["Vault"]);
    Equal("Vault", string.Join(",", one.Pins.Select(x => x.Name))); Has(one.Pins[0].Note[0].Text, "gold is here"); Lacks(one.Pins[0].Note[0].Text, "Whispered");
    r.RevealMap("tuesday", map, pins["Vault"]);
    Has(Site("tuesday"), "gold is here"); Lacks(Site("tuesday"), "HALF WRITTEN"); Lacks(Site("tuesday"), "Whispered on the map");
    r.TakeBack("tuesday", new("map/" + map));
    Lacks(Site("tuesday"), "Isle"); Lacks(Site("tuesday"), "gold is here");
});

Check("A secret name on a map stops it from going out", w =>
{
    w.Fixture();
    var (map, pins) = w.MapFixture();
    w.Store.AddPin(map, new("Lair of the hidden order", "", .1, .1, "small", "#112233", null, null, true));
    w.Store.SetAccess("map/" + map, ["tuesday"], []);
    var p = w.Publisher(out _);
    True(p.Preview().First(g => g.Id == "tuesday").Blocked.Count > 0, "blocked");
    Throws<InvalidEditException>(() => p.Publish());
});

Check("A group's marker is its own, and shows without publishing", w =>
{
    w.Fixture();
    var (map, _) = w.MapFixture();
    foreach (var g in new[] { "tuesday", "sunday" }) w.Store.SetAccess("map/" + map, [g], []);
    var p = w.Publisher(out var output);
    p.Publish();
    w.Store.SetMarker(map, "tuesday", new(.25, 7));
    p.WriteSite();
    Equal(0, p.Preview().Sum(g => g.Changed.Count)); // it isn't an edit waiting to go out
    string Site(string g) => File.ReadAllText(Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, "book.json"));
    Has(Site("tuesday"), "\"x\":0.25,\"y\":1"); Lacks(Site("sunday"), "0.25");
    Equal(1, w.Book("dm").Item2.Maps[0].Markers.Count);
    w.Store.SetMarker(map, "tuesday", null);
    Equal(0, w.Book("tuesday").Item2.Maps[0].Markers.Count);
});

Check("Only real pictures are kept, whatever they are called", w =>
{
    string Keep(byte[] b) => w.Store.KeepMapFile(new MemoryStream(b), default).GetAwaiter().GetResult();
    byte[] T(string s) => System.Text.Encoding.Latin1.GetBytes(s);
    foreach (var (bytes, kind) in new[] { ("\x89PNG\r\n", "png"), ("GIF89a", "gif"), ("RIFF1234WEBPVP8 ", "webp"), ("1234ftypavif", "avif"), ("1234ftypisom", "mp4"), ("\x1A\x45\xDF\xA3", "webm"), ("<?xml?>\n<svg>", "svg") })
        Has(Keep(T(bytes)), "." + kind);
    foreach (var bad in new[] { "<html><script>", "MZ program", "1234ftypheic", "" }) Throws<InvalidEditException>(() => Keep(T(bad)));
    True(Directory.EnumerateFiles(w.Store.MapsDir, "*.tmp").Count() == 0, "nothing left behind");
    var svg = Keep(T("<svg>")); var png = Keep(T("\x89PNG\r\n"));
    foreach (var bad in new MapPicture[] { new(svg, svg, null, 10, 10), new("../world.json", png, null, 10, 10), new("00000000000000000000.png", png, null, 10, 10) })
        Throws<InvalidEditException>(() => w.Store.AddMap("M", bad, false)); // players never get a drawing's source
});

Check("Renaming an article updates the pins that link to it", w =>
{
    w.Fixture();
    w.MapFixture();
    var town = w.Get("place/town");
    w.Store.SaveArticle(town.Id, "Port", town.Type, false, town.Body, town.Version);
    Has(w.Store.Load().Maps[0].Pins.First(p => p.Name == "Harbor").Note, "[[Port]]");
});

Check("Players only learn where something is from if the DM lets them, and get nothing out of the book", w =>
{
    var (refs, id, _) = w.BookFixture();
    True(!refs.Book(id).Shareable, "books start private");
    var town = w.Get("place/town");
    string Body(string s) { town = w.Get("place/town"); w.Store.SaveArticle(town.Id, town.Name, town.Type, false, s, town.Version, "Lyre of Testing"); return s; }
    Body("Hear the [[ref:Lyre of Testing|old lyre]], or a [[ref:lyre of testing]], or the [[ref:Lyre of Testing|loud one|show]], or a [[ref:Nothing Known]]. {dm: [[ref:Hidden Drum]]}");
    Has(w.Text("dm"), "{ref: Lyre of Testing|old lyre|}"); Has(w.Text("dm"), "{ref: lyre of testing|lyre of testing|source}"); Has(w.Text("dm"), "\"Reference\":\"Lyre of Testing\"");
    var (map, _) = w.MapFixture();
    w.Store.AddPin(map, new("Shop", "Sells the [[ref:Lyre of Testing|lyre]].", .1, .1, "small", "#112233", null, null, true));
    w.Store.SetAccess("map/" + map, ["tuesday"], []);
    var site = w.Publisher(out var output, refs); site.Publish();
    string All() => string.Join("\n", Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
    Has(All(), "Hear the old lyre, or a {source: lyre of testing|The Costly Tome|4|}, or the {source: loud one|The Costly Tome|4|}, or a Nothing Known."); Has(All(), "Sells the lyre.");
    foreach (var s in new[] { "ref:", "Printed words", "\"reference\"", "showReference", "\"source\"", "Hidden Drum", "Drum", id }) Lacks(All(), s);
    // Which entry an article is stays private too, until its box is ticked. Then players get the book and page.
    town = w.Get("place/town");
    w.Store.SaveArticle(town.Id, town.Name, town.Type, false, "A lyre.", town.Version, null, true);
    Has(File.ReadAllText(Path.Combine(w.Root, "articles/place/town.md")), "show_reference: true");
    Has(string.Join(";", site.Preview().Single(g => g.Id == "tuesday").Changed), "Town");
    site.Publish(); Has(All(), "{source: |The Costly Tome|4|}"); Lacks(All(), "Lyre of Testing");
    town = w.Get("place/town"); w.Store.SaveArticle(town.Id, town.Name, town.Type, false, "A lyre.", town.Version, "");
    Lacks(File.ReadAllText(Path.Combine(w.Root, "articles/place/town.md")), "reference");
    // Nothing out of the books is kept with the world.
    foreach (var f in Directory.EnumerateFiles(Path.Combine(w.Root, ".published"), "*", SearchOption.AllDirectories)) Lacks(File.ReadAllText(f), "Printed words");
    Has(File.ReadAllText(Path.Combine(repo, ".gitignore")), "/references/");
});

Check("A source reaches players only by a publish or a reveal, never on the back of another one", w =>
{
    var (refs, id, _) = w.BookFixture();
    var town = w.Get("place/town");
    w.Store.SaveArticle(town.Id, town.Name, town.Type, false, "A [[ref:Lyre of Testing]] and a [[ref:Hidden Drum]].", town.Version);
    var site = w.Publisher(out var output, refs); site.Publish();
    // As it was before Genesis kept sources: links are out there, and nobody has checked what they would say.
    File.Delete(Path.Combine(w.Root, ".published", "sources.json"));
    string Page(string g) => File.ReadAllText(Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, "book.json"));
    new Revealer(w.Store, site).Reveal("tuesday", [new("person/rook")]);
    Has(Page("tuesday"), "A Lyre of Testing and a Hidden Drum."); Lacks(Page("tuesday"), "Tome");
    // Revealing an article with a source says so first.
    var rook = w.Get("person/rook"); w.Store.SaveArticle(rook.Id, rook.Name, rook.Type, false, "Carries a [[ref:Hidden Drum]].", rook.Version);
    var preview = new Revealer(w.Store, site).Preview("sunday", [new("person/rook")]);
    Has(string.Join(";", preview.Shown.SelectMany(s => s.Blocks).Select(b => b.Text)), "{source: Hidden Drum|The Costly Tome|6|}");
    // The same words elsewhere would change as well, so that is shown, and only for what is being revealed.
    True(preview.Shown.Any(s => s.Name == "Town"), "the change to Town is shown"); Lacks(string.Join(";", preview.Shown.SelectMany(s => s.Blocks).Select(b => b.Text)), "Lyre of Testing|");
    // Renaming the book waits for a publish.
    site.Publish(); refs.RenameBook(id, "Another Name"); new Revealer(w.Store, site).TakeBack("tuesday", new("person/rook"));
    Has(Page("tuesday"), "The Costly Tome"); Lacks(Page("tuesday"), "Another Name");
});

Check("Files written by an older Genesis still open", w =>
{
    var (refs, id, _) = w.BookFixture();
    var site = w.Publisher(out var output, refs); site.Publish();
    var path = Path.Combine(output, w.Store.Load().Groups.First(g => g.Id == "tuesday").Link, "book.json");
    // Each of these was added after somebody had already published.
    var page = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    foreach (var part in new[] { "shared", "maps", "recent" })
    {
        page.Remove(part); File.WriteAllText(path, page.ToJsonString());
        Equal(0, site.Preview().Single(g => g.Id == "tuesday").Changed.Count, "without " + part);
    }
    foreach (var broken in new[] { "{}", "", "not json" }) { File.WriteAllText(path, broken); True(site.Preview().Single(g => g.Id == "tuesday").Added.Contains("Town"), "still previews"); }
    File.Delete(Path.Combine(w.Root, ".published", "sources.json")); site.WriteSite();
    // A book from before sharing, when printed page numbers were kept.
    File.WriteAllText(Path.Combine(w.Root, "references", id, "entries.json"), $$"""{"id":"{{id}}","name":"Old","pages":10,"offset":1,"entries":[{"id":"e-1","name":"Lyre","kind":"item","areas":[{"page":3,"x":0.1,"y":0.1,"w":0.4,"h":0.2}],"text":"Words"}]}""");
    True(!refs.Book(id).Shareable, "private"); Equal(4, refs.Find(["lyre"])["lyre"].Page);
});

Check("Players can open only linked entries of a shareable book, and only while it is shareable", w =>
{
    var (refs, id, draw) = w.BookFixture();
    var town = w.Get("place/town");
    w.Store.SaveArticle(town.Id, town.Name, town.Type, false, "A [[ref:Lyre of Testing]], and [[ref:Hidden Drum|a sound]]. {dm: [[ref:Third Thing]]}", town.Version);
    Equal(0, refs.ToDraw(w.Store.Load().SourceNames()).Count); // a private book is never drawn
    refs.SetShareable(id, true);
    var waiting = refs.ToDraw(w.Store.Load().SourceNames());
    Equal(2, waiting.Count); // not the one whose link keeps its source to itself
    var site = w.Publisher(out var output, refs);
    string Of(string g, string f) => Path.Combine(output, w.Store.Load().Groups.First(x => x.Id == g).Link, f);
    site.Publish(); Has(File.ReadAllText(Of("tuesday", "book.json")), "|The Costly Tome|4|}"); Lacks(File.ReadAllText(Of("tuesday", "book.json")), "Printed words"); // no picture yet, so only the source
    foreach (var u in waiting) draw(u);
    Equal(0, refs.ToDraw(w.Store.Load().SourceNames()).Count);
    var key = waiting.Single(u => u.Areas[0].Page == 3).Key;
    Equal("Lyre of Testing (The Costly Tome)", string.Join(";", site.Preview().Single(g => g.Id == "tuesday").Opens));
    site.Publish();
    var page = File.ReadAllText(Of("tuesday", "book.json"));
    Has(page, $"|4|{key}}}"); Has(page, "Printed words from the tome."); True(File.Exists(Of("tuesday", key + "-0.webp")), "the picture is sent");
    foreach (var s in new[] { "Drum words", "Third words", id }) Lacks(page, s);
    Equal(1, Directory.EnumerateFiles(output, "*.webp", SearchOption.AllDirectories).Count(f => f.Contains(w.Store.Load().Groups.First(x => x.Id == "tuesday").Link)));
    Lacks(File.ReadAllText(Of("nobody", "book.json")), "Printed words"); True(!File.Exists(Of("nobody", key + "-0.webp")), "not for a group that can't see the link");
    foreach (var f in Directory.EnumerateFiles(Path.Combine(w.Root, ".published"), "*", SearchOption.AllDirectories)) Lacks(File.ReadAllText(f), "Printed words");
    // A secret name inside the entry stops it, as it would anywhere else.
    refs.SaveEntry(id, refs.Entry(id, "e-1") with { Text = "Made by the Hidden Order." });
    Throws<InvalidEditException>(() => site.Publish()); refs.SaveEntry(id, refs.Entry(id, "e-1") with { Text = "Printed words from the tome." });
    // Turning it off takes it down the next time the site is written, without a publish.
    refs.SetShareable(id, false); site.WriteSite();
    Lacks(File.ReadAllText(Of("tuesday", "book.json")), "Printed words"); Has(File.ReadAllText(Of("tuesday", "book.json")), "|The Costly Tome|4|}"); True(!File.Exists(Of("tuesday", key + "-0.webp")), "the picture is gone");
    Equal(null, refs.Picture(key + "-0.webp")); Equal(null, refs.Picture("../" + id + "/book.pdf"));
    // Reading a book again keeps the choice, and marking an entry out again needs a new picture.
    refs.SetShareable(id, true); refs.SaveBook(id, "The Costly Tome", 10, refs.Book(id).Entries); True(refs.Book(id).Shareable, "kept"); True(refs.Shared(key) is not null, "still drawn");
    refs.SaveEntry(id, refs.Entry(id, "e-1") with { Areas = [new(3, .2, .2, .3, .3)] }); True(refs.Shared(key) is null, "the old picture isn't used");
    Throws<KeyNotFoundException>(() => refs.KeepPicture("0123456789abcdef", 0, new MemoryStream("RIFF1234WEBPVP8 x"u8.ToArray()), default).GetAwaiter().GetResult());
});

Check("Entries can be found by name or words, corrected, and still linked by an old name", w =>
{
    var refs = new ReferenceStore(Path.Combine(w.Root, "references"));
    string Keep(string s) => refs.KeepFile(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(s)), default).GetAwaiter().GetResult();
    Throws<InvalidEditException>(() => Keep("MZ not a book"));
    var id = Keep("%PDF-1.4 a");
    Equal(id, Keep("%PDF-1.4 a")); // the same file is the same book
    Equal(0, refs.Books().Count); // not listed until it has been read
    RefArea a = new(3, .1, .1, .4, .2);
    refs.SaveBook(id, "Tome", 10, [new("", "Lyer", "item", [a], "It sings, and\n\nthe sirens answer."), new("", "Long one", "section", [a], "Much is said of how the sirens answer when called upon in verse.")]);
    // One bad guess doesn't stop a book from being added.
    var odd = Keep("%PDF-1.4 odd");
    refs.SaveBook(odd, "Odd", 10, [new("", "Class", "section", [], ""), new("", "Fine", "item", [a], "Words."), new("", "Off the page", "item", [new(3, .9, .1, .4, .2)], "")]);
    Equal("Fine", string.Join(",", refs.Book(odd).Entries.Select(e => e.Name))); refs.DeleteBook(odd);
    Equal("Lyer,Long one", string.Join(",", refs.Search("SIRENS answer").Select(h => h.Name)));
    Equal(1, refs.Search("sings and the").Count); // across a paragraph break
    Equal(0, refs.Search("...").Count);
    var e = refs.Entry(id, "e-1");
    refs.SaveEntry(id, e with { Name = "Lyre [of] {Sirens}|" });
    Equal("Lyre of Sirens", refs.Entry(id, "e-1").Name); Equal("Lyer", string.Join(",", refs.Entry(id, "e-1").Aliases!));
    Equal("e-3", refs.SaveEntry(id, new("", "New", "table", [a], "")));
    refs.DeleteEntry(id, "e-2"); Equal(2, refs.Book(id).Entries.Count);
    foreach (var bad in new RefEntry[] { new("", "", "item", [a], ""), new("", "X", "nonsense", [a], ""), new("", "X", "item", [], ""), new("", "X", "item", [a with { Page = 10 }], ""), new("", "X", "item", [a with { W = 2 }], "") })
        Throws<InvalidEditException>(() => refs.SaveEntry(id, bad));
    foreach (var bad in new[] { "../world", "r-1", "" }) Throws<KeyNotFoundException>(() => refs.FileOf(bad));
    refs.DeleteBook(id); Equal(0, refs.Books().Count);
});

Check("Comments are matched to what each group can read", w =>
{
    w.Fixture();
    w.Store.EnsureLinks();
    var world = w.Store.Load();
    string By(string article, string quote) => string.Join(",", Comments.SeenBy(world, article, quote).Select(g => g.Name));
    Equal("Tuesday,Sunday", By("place/town", "Public WORDS, ada"));
    Equal("Tuesday", By("place/town", "Learned secret"));
    Equal("", By("place/town", "Other secret"));
    Equal("Tuesday,Sunday", By("place/town", "")); // the article itself
    Equal("", By("person/rook", ""));
    Equal("Hidden Order", string.Join(",", Comments.Leaks(world, world.Groups, "Is this the hidden order?")));
    Equal("cafe12ß", Comments.Letters("Café, 12 ß!"));
});

Check("The DM's own comments stay on this computer, whatever the site sends", w =>
{
    w.Fixture();
    var id = w.Store.AddPrivateComment("place/town", "Other secret", 0, " Use this later ");
    CommentThread T(string i) => new(i, "k", "place/town", "", 0, "everyone", null, 1);
    CommentNote N(string i) => new("n" + i, i, "k", false, "Sam", "Hi", 1);
    w.Store.KeepSiteComments([T("a"), T(id)], [N("a"), N(id)]); // even if it claims the same id
    var f = w.Store.ReadComments();
    Equal($"{id},a", string.Join(",", f.Threads.Select(t => t.Id)));
    Equal("Use this later,Hi", string.Join(",", f.Notes.Select(n => n.Text)));
    w.Store.KeepSiteComments([], []);
    Equal(1, w.Store.ReadComments().Threads.Count);
    var p = w.Publisher(out var output);
    p.Publish();
    foreach (var file in Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)) foreach (var s in new[] { "Use this later", "Sam", "\"key\"" }) Lacks(File.ReadAllText(file), s);
    w.Store.DeletePrivately(id, f.Notes[0].Id);
    Equal(0, w.Store.ReadComments().Threads.Count);
    Throws<InvalidEditException>(() => w.Store.AddPrivateComment("place/town", "", 0, "  "));
});

Check("The comment service is told only what each page shows", w =>
{
    w.Fixture();
    var p = w.Publisher(out _);
    p.Publish();
    var tuesday = w.Store.Load().Groups.Single(g => g.Id == "tuesday");
    var (key, articles) = p.Map()[tuesday.Link];
    Equal("a-town=place/town", string.Join(",", articles.Select(a => $"{a.Key}={a.Value}")));
    True(key == tuesday.Key && key.Length == 20, "has its own key");
    w.Store.ReplaceLink("tuesday");
    Equal(key, w.Store.Load().Groups.Single(g => g.Id == "tuesday").Key); // a new link keeps the group's comments
    w.Store.DeleteGroup("tuesday");
    w.Store.AddGroup("Tuesday");
    True(w.Store.Load().Groups.Single(g => g.Name == "Tuesday").Key != key, "a new group with an old name starts empty");
});

Check("Recent items are newest first", w =>
{
    var id = w.Store.AddGroup("Fridays");
    var t = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    w.Store.Learn(id, [new("term/tidebound")], t);
    w.Store.Learn(id, [Vey(), Vey("doppelganger")], t.AddDays(1));
    var recent = w.Book(id).Item2.Recent;
    Equal("Captain Vey,Tidebound", string.Join(",", recent.Select(x => x.Name)));
    Has(recent[0].Blocks[0].Text, "real Vey is dead");
});

Check("Groups can be added, renamed and removed, and links replaced", w =>
{
    var id = w.Store.AddGroup("Tuesday Night");
    Equal("tuesday-night", id);
    Throws<InvalidEditException>(() => w.Store.AddGroup("tuesday night")); Throws<InvalidEditException>(() => w.Store.AddGroup("DM"));
    Equal(1, w.Book(id).Item2.Chapters.Sum(c => c.Items.Count)); // only what everyone knows
    var link = w.Store.Load().Groups.First(g => g.Id == id).Link;
    w.Store.ReplaceLink(id); w.Store.RenameGroup(id, "Wednesday");
    var g = w.Store.Load().Groups.First(g => g.Id == id);
    True(g.Link != link && g.Name == "Wednesday", "changed");
    w.Store.DeleteGroup(id); True(w.Store.Load().Groups.All(g => g.Id != id), "gone");
});

Check("The spec lists every source file", _ =>
{
    var spec = File.ReadAllText(Path.Combine(repo, "docs/SPEC.md"));
    var files = new[] { "src/Genesis.Core", "src/Genesis.Api", "src/Genesis.Web/src", "src/Genesis.Web/src/lib" }
        .SelectMany(d => Directory.EnumerateFiles(Path.Combine(repo, d))).Select(f => Path.GetFileName(f)!).Where(f => Path.GetExtension(f) is ".cs" or ".svelte" or ".ts" or ".css");
    Equal("", string.Join(", ", files.Where(f => !spec.Contains($"`{f}`"))), "Add these to section 3:");
});

if (Directory.Exists(real))
{
    Check("Your world: reading and saving changes nothing", _ =>
    {
        foreach (var f in Directory.EnumerateFiles(Path.Combine(real, "articles"), "*.md", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(f).ReplaceLineEndings("\n");
            Equal(Article.Parse("x", text).Body, Article.Parse("x", Article.Parse("x", text).Serialize()).Body, Path.GetFileName(f));
        }
    });

    Check("Your world: nothing from it is in the code, docs or tests", _ =>
    {
        var world = new WorldStore(real).Load();
        var sample = new WorldStore(source).Load();
        // One-word names like "Humans" are too common to look for, unless the name itself is a secret.
        var names = world.Articles.SelectMany(a => a.Aliases.Prepend(a.Name).Where(n => a.SecretName || n.Contains(' '))).Append(world.Title)
            .Where(n => n.Length > 4 && sample.Find(n) is null && n != sample.Title).Distinct().ToList();
        var skip = new[] { "world", "publish", "bin", "obj", "node_modules", "wwwroot", "player", ".git", ".vs" };
        var found = Files(new DirectoryInfo(repo), skip).Where(f => f.Length < 2_000_000 && f.Extension is ".cs" or ".md" or ".ts" or ".js" or ".svelte" or ".css" or ".html" or ".json" or ".py" or ".txt" or ".cmd" or ".svg")
            .SelectMany(f => { var t = File.ReadAllText(f.FullName); return names.Where(n => t.Contains(n, StringComparison.OrdinalIgnoreCase)).Select(n => $"{Path.GetRelativePath(repo, f.FullName)}: {n}"); }).ToList();
        Equal("", string.Join("; ", found));
    });
}

Console.WriteLine(failed == 0 ? "\nAll checks passed." : $"\n{failed} failed.");
return failed == 0 ? 0 : 1;

void Check(string name, Action<TestWorld> test)
{
    using var w = new TestWorld(source);
    try { test(w); Console.WriteLine($"  ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"  FAIL  {name}\n        {e.GetType().Name}: {e.Message}"); }
}

static string Items(Beat b) => string.Join(",", b.Reveals.Select(i => i.Article + (i.Part is null ? "" : "#" + i.Part)));
static void Equal<T>(T expected, T actual, string what = "") { if (!Equals(expected, actual)) throw new($"{what} expected <{expected}> but got <{actual}>"); }
static void True(bool ok, string what) { if (!ok) throw new("not true: " + what); }
static void Has(string text, string part) { if (!text.Contains(part, StringComparison.OrdinalIgnoreCase)) throw new($"missing \"{part}\" in: {text}"); }
static void Lacks(string text, string part) { if (text.Contains(part, StringComparison.OrdinalIgnoreCase)) throw new($"found \"{part}\""); }
static void Throws<T>(Action a) where T : Exception { try { a(); } catch (T) { return; } throw new($"no {typeof(T).Name}"); }

static IEnumerable<FileInfo> Files(DirectoryInfo d, string[] skip) =>
    d.EnumerateFiles().Concat(d.EnumerateDirectories().Where(x => !skip.Contains(x.Name)).SelectMany(x => Files(x, skip)));

static string FindRepo()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        if (Directory.Exists(Path.Combine(d.FullName, "sample-world"))) return d.FullName;
    throw new DirectoryNotFoundException("sample-world");
}

internal sealed class TestWorld : IDisposable
{
    public TestWorld(string source)
    {
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(Root, Path.GetRelativePath(source, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            System.IO.File.Copy(f, to);
        }
        Store = new WorldStore(Root);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "genesis-" + Guid.NewGuid().ToString("n"));
    public WorldStore Store { get; private set; }

    public void Dispose() => Directory.Delete(Root, true);

    public Publisher Publisher(out string output, ISources? sources = null)
    {
        File("player/player.html", "<script src=\"./assets/player.js\"></script>");
        File("player/assets/player.js", "app");
        output = Path.Combine(Root, "publish");
        return new(Store, Path.Combine(Root, "player"), output, sources);
    }

    public void File(string path, string text)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, text);
    }

    public Article Get(string id) => Store.Load().ById(id)!;

    public (World, Book) Book(string reader)
    {
        var world = Store.Load();
        return (world, BookBuilder.Build(world, world.Readers.FirstOrDefault(r => r.Id == reader) ?? Reader.Dm));
    }

    /// <summary>The tiny world, with a book of three entries. Draw stands in for the browser.</summary>
    public (ReferenceStore Refs, string Book, Action<ReferenceStore.Undrawn> Draw) BookFixture()
    {
        Fixture();
        var refs = new ReferenceStore(Path.Combine(Root, "references"));
        Store = new WorldStore(Root, refs);
        var id = refs.KeepFile(new MemoryStream("%PDF-1.7 not really"u8.ToArray()), default).GetAwaiter().GetResult();
        refs.SaveBook(id, "The Costly Tome", 10, [new("", "Lyre of Testing", "item", [new(3, .1, .1, .4, .2)], "Printed words from the tome."),
            new("", "Hidden Drum", "item", [new(5, .1, .1, .4, .2)], "Drum words."), new("", "Third Thing", "item", [new(7, .1, .1, .4, .2)], "Third words.")]);
        return (refs, id, u => { for (var n = 0; n < u.Areas.Count; n++) refs.KeepPicture(u.Key, n, new MemoryStream("RIFF1234WEBPVP8 drawn"u8.ToArray()), default).GetAwaiter().GetResult(); });
    }

    /// <summary>Everything this reader is sent, as the browser would receive it.</summary>
    public string Text(string reader) => System.Text.Json.JsonSerializer.Serialize(Book(reader).Item2.Chapters);

    /// <summary>The same to-do in every kind of place.</summary>
    public void TodoFixture()
    {
        Fixture();
        string Page(string name, string type, string body) => $"---\nname: \"{name}\"\ntype: \"{type}\"\nvisibility: \"dm\"\n---\n\n{body}\n";
        File("articles/place/town.md", Page("Town", "place", "The town is run by {todo: Mayor}, a friend of [[Rook|the Spy]].\n\n:::dm #one\n**{todo:  Mayor }** is guilty.\n:::\n\n{todo: Say more}"));
        File("articles/person/rook.md", Page("Rook", "person", "Rook watches. {dm: She fears {todo: Mayor} most.}\n\n{todo: Rook's tell} {todo: mayor}"));
        File("articles/person/stray.md", Page("Stray", "person", "{todo: Lost}"));
        File("chapters/one.md", "---\nname: \"One\"\ntype: \"chapter\"\nvisibility: \"dm\"\n---\n\n# Intro\n\nMeet {todo: Mayor}.\n\n# Outro\n\nGoodbye, {todo: Mayor}.\n");
        File("outline.txt", "# One\nTown\n  Rook\nHidden Order\n");
    }

    public string MapFile { get; private set; } = "";
    public string MapCopy { get; private set; } = "";

    /// <summary>A map with a pin of every kind. Shown to nobody.</summary>
    public (string Map, Dictionary<string, string> Pins) MapFixture()
    {
        string Keep(string s) => Store.KeepMapFile(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(s)), default).GetAwaiter().GetResult();
        (MapFile, MapCopy) = (Keep("<svg>hidden layer</svg>"), Keep("RIFF1234WEBPVP8 flat"));
        var map = Store.AddMap("Isle", new(MapFile, MapCopy, null, 2000, 1000), false);
        var pins = new Dictionary<string, string>();
        void Pin(string name, string note, string? article, string? group, bool all) => pins[name] = Store.AddPin(map, new(name, note, .3, .4, "medium", "#A03030", article, group, all));
        Pin("Harbor", "Boats come in. See [[Town]] and [[Hidden Order|them]].", "place/town", null, true);
        Pin("Vault", "The gold is here. {dm: Whispered on the map}", null, null, false);
        Pin("Tuesday plan", "They mean to rob it.", null, "tuesday", false);
        Pin("Sunday den", "Where they sleep.", null, "sunday", false);
        return (map, pins);
    }

    /// <summary>Replaces the world with a tiny one that has one of every kind of hiding place.</summary>
    public void Fixture()
    {
        foreach (var d in new[] { "articles", "chapters" }) if (Directory.Exists(Path.Combine(Root, d))) Directory.Delete(Path.Combine(Root, d), true);
        File("articles/place/town.md", "---\nname: \"Town\"\ntype: \"place\"\nvisibility: \"dm\"\n---\n\nPublic words. Ada meets [[Rook]]. {dm: Whispered} {todo: Name me} {check insight 17}\n\n![[vault.png]]\n\n:::dm #one\nLearned secret\n:::\n\n:::dm #two\nOther secret\n:::\n\n:::hook\nMaybe later\n:::\n");
        File("articles/person/rook.md", "---\nname: \"Rook\"\ntype: \"person\"\nvisibility: \"dm\"\n---\n\nA spy.\n");
        File("articles/faction/order.md", "---\nname: \"Hidden Order\"\ntype: \"faction\"\nvisibility: \"dm\"\nsecret_name: true\n---\n\nThe villains.\n");
        File("outline.txt", "# One\nTown\n  Rook\nHidden Order\n");
        File("groups.json", """[{"id":"tuesday","name":"Tuesday","articles":["place/town"],"parts":["place/town#one"]},{"id":"sunday","name":"Sunday","articles":["place/town"],"parts":[]},{"id":"nobody","name":"Nobody","articles":[],"parts":[]}]""");
    }
}
