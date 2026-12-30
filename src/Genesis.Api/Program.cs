using System.Diagnostics;
using Genesis.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

for (var first = true; await Run(args, first); first = false) { }

// Serves the world that's open. Returns true to go on with another one, or false when Genesis is closed.
static async Task<bool> Run(string[] args, bool first)
{
    var builder = WebApplication.CreateBuilder(args);
    if (first) FrontEnd.Refresh(builder.Environment.ContentRootPath);
    string Folder(string name, string usual) => Path.GetFullPath(builder.Configuration["Genesis:" + name] ?? usual, builder.Environment.ContentRootPath);
    var mainPath = Folder("WorldPath", "../../world");
    var samplePath = Path.GetFullPath("../../sample-world", builder.Environment.ContentRootPath);
    if (!Directory.Exists(mainPath) && Directory.Exists(samplePath)) CopyFolder(samplePath, mainPath); // a fresh clone has no world yet
    var worlds = new Worlds(mainPath, Folder("WorldsPath", "../../worlds"));
    var open = worlds.Open;
    var worldPath = worlds.FolderOf(open);
    var refs = new ReferenceStore(Folder("ReferencesPath", "../../references"));
    var rules = new RuleBook(Folder("RulesPath", "../../rules"));
    var store = new WorldStore(worldPath, refs, rules: rules);
    builder.Services.AddSingleton(store);
    builder.Services.AddSingleton(new Publisher(store, Path.Combine(builder.Environment.ContentRootPath, "player"),
        worlds.PublishFolderOf(open, Folder("PublishPath", "../../publish")), refs));
    builder.Services.AddSingleton(refs);
    builder.Services.AddSingleton(rules);
    builder.Services.AddSingleton<Revealer>();
    builder.Services.AddSingleton<LiveSite>();
    builder.Services.AddSingleton<CommentLink>();
    builder.Services.AddHostedService(s => s.GetRequiredService<LiveSite>());

    builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(5));

    var app = builder.Build();
    var another = false;

    app.UseExceptionHandler(e => e.Run(async http =>
    {
        var error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
        (http.Response.StatusCode, var message) = error switch
        {
            ConflictException => (409, error.Message),
            InvalidEditException => (400, error.Message),
            KeyNotFoundException => (404, "That article no longer exists."),
            _ => (500, "Something went wrong. The Genesis window has the details."),
        };
        await http.Response.WriteAsJsonAsync(new { message });
    }));

    app.UseDefaultFiles();
    var types = new FileExtensionContentTypeProvider();
    types.Mappings[".mjs"] = "text/javascript";
    foreach (var e in new[] { ".pfb", ".icc" }) types.Mappings[e] = "application/octet-stream"; // the PDF reader's fonts and colors
    app.UseStaticFiles(new StaticFileOptions
    {
        ContentTypeProvider = types,
        OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache", // so a rebuilt page shows up at once
    });

    // Every page says which world it is showing. A tab left open from before a switch must not save into the wrong one.
    app.Use(async (http, next) =>
    {
        if (http.Request.Path.StartsWithSegments("/api") && http.Request.Headers["X-World"].FirstOrDefault() is { Length: > 0 } showing && showing != open)
        {
            http.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
            await http.Response.WriteAsJsonAsync(new { message = $"Nothing was saved. Genesis has {store.Title()} open now, and this page is from another world. Reload it to go on." });
            return;
        }
        await next();
    });

    var api = app.MapGroup("/api");

    object AllWorlds() => new { open, worlds = worlds.List() };
    api.MapGet("/worlds", AllWorlds);
    api.MapPost("/worlds", (GroupName w) => new { id = worlds.Create(w.Name) });
    api.MapPut("/worlds/name", (WorldStore store, GroupName w) => { store.Rename(w.Name); return AllWorlds(); });
    api.MapPut("/worlds/player-page", (WorldStore store, Confirm on) => { store.UsePlayerPage(on.Yes); return AllWorlds(); });
    // Everything below is made for one world, so the server starts again with the other. It takes about a second, and the page waits for it.
    api.MapPost("/worlds/open", (HttpContext http, LiveSite site, WorldStep to) =>
    {
        if (site.Status.State == "sending") throw new InvalidEditException("Players are being sent the last changes. Try again when that's done.");
        worlds.Use(to.Id);
        another = true;
        http.Response.OnCompleted(() => { app.Lifetime.StopApplication(); return Task.CompletedTask; });
        return new { id = to.Id };
    });

    // With a group, this and the next few are about that group's version. Without one, they are about the base.
    api.MapGet("/book", (WorldStore store, string? group) => BookBuilder.Build(In(store.Load(), group), Reader.Dm));

    api.MapGet("/names", (WorldStore store, string? group) => In(store.Load(), group).Articles.Select(a => new NamedId(a.Id, a.Name)));
    // Every change answers with the new list.
    api.MapGet("/types", (WorldStore store) => store.Types());
    api.MapPost("/types", (WorldStore store, TypeName t) => { store.AddType(t.Name); return store.Types(); });
    api.MapPut("/types", (WorldStore store, TypeStep t) => { store.RenameType(t.Name, t.To ?? ""); return store.Types(); });
    api.MapPost("/types/remove", (WorldStore store, TypeStep t) => { store.RemoveType(t.Name, t.To); return store.Types(); });

    api.MapGet("/articles/{**id}", (WorldStore store, string id, string? group) => ArticleDto.From(store.Load(), id, group));
    api.MapPut("/articles/{**id}", (WorldStore store, Revealer r, LiveSite site, string id, string? group, ArticleSave a) =>
    {
        if (group is not null)
        {
            store.SaveVersion(group, id, a.Name, a.Type, a.KnownToAll, a.Body, a.Version, a.Reference, a.ShowReference);
            var sent = a.Send && r.SendVersion(group, id);
            if (sent) site.Send();
            return new { article = ArticleDto.From(store.Load(), id, group), filled = (IReadOnlyList<Replaced>)[], published = sent };
        }
        var before = store.Load().ById(id)?.Body ?? "";
        var saved = store.SaveArticle(id, a.Name, a.Type, a.KnownToAll, a.Body, a.Version, a.Reference, a.ShowReference);
        if (a.Show.Count + a.Hide.Count > 0) store.SetAccess(id, a.Show, a.Hide);
        return new { article = ArticleDto.From(store.Load(), id), filled = Todos.Between(before, saved.Body), published = false };
    });
    api.MapPost("/articles", (WorldStore store, string? group, NewArticle a) =>
    {
        if (group is not null)
        {
            var own = store.CreateOwn(group, a.Name, a.Type, a.After, a.Chapter, a.KnownToAll);
            return ArticleDto.From(store.Load(), own, group);
        }
        var made = store.CreateArticle(a.Name, a.Type, a.After, a.Chapter, a.KnownToAll);
        if (a.Groups.Count > 0) store.SetAccess(made.Id, a.Groups, []);
        return ArticleDto.From(store.Load(), made.Id);
    });

    // Deleting from the base. It asks first, because a group may have made the article its own.
    api.MapGet("/deleting/{**id}", (WorldStore store, string id, string? group) => store.Load() is var world && group is null ? new { groups = store.DeleteEffects(id), version = world.Item(id)?.Version, own = false }
        : new { groups = (IReadOnlyList<DeleteEffect>)[], version = (string?)WorldStore.VersionOf(world, group!, id), own = world.Item(id) is null });
    api.MapPost("/delete", (WorldStore store, DeleteRequest q) => { store.Delete(q.Article, q.Keep, q.Version); return new { done = true }; });

    // What each group has that differs from the base.
    api.MapGet("/versions", (WorldStore store) => { var world = store.Load(); return world.Groups.Select(g => WorldStore.Changes(world, g.Id) is var c ? new { g.Id, Changes = c.Count, Conflicts = c.Count(x => x.Conflicts > 0 || x.Kind == "orphan") } : null); });
    api.MapGet("/versions/{group}", (WorldStore store, string group) => WorldStore.Changes(store.Load(), group).Select(c => new
    {
        c.Id, c.Name, c.BaseName, c.Kind, c.Type, c.Known, c.Conflicts, c.Same, c.Version, c.Where,
        Parts = c.Parts.Select(p => new { p.Id, p.Label, p.Held, Base = p.Base.Select(ParagraphDto.From), Theirs = p.Theirs.Select(ParagraphDto.From) }),
    }));
    api.MapPost("/versions/{group}/settle", (WorldStore store, string group, VersionStep s) => { store.Settle(group, s.Article, s.Part, s.UseBase, s.Version); return new { done = true }; });
    api.MapPost("/versions/{group}/back", (WorldStore store, string group, VersionStep s) => { store.BackToBase(group, s.Article, s.Version); return new { done = true }; });
    api.MapPost("/versions/{group}/leave-out", (WorldStore store, string group, VersionStep s) => { store.LeaveOut(group, s.Article, s.Version); return new { done = true }; });
    api.MapPost("/versions/{group}/to-base", (WorldStore store, string group, VersionStep s) => { store.MoveToBase(group, s.Article, s.Version); return new { done = true }; });
    api.MapPost("/versions/{group}/keep", (WorldStore store, string group, VersionStep s) => { store.KeepOrphan(group, s.Article); return new { done = true }; });

    // One group at a glance, and the DM's notes about it.
    api.MapGet("/groups/{group}/page", (WorldStore store, string group) => store.ViewGroup(group));
    api.MapPut("/groups/{group}/notes", (WorldStore store, string group, NotesEdit n) => { store.SaveNotes(group, n.Text, n.Version); return store.ViewGroup(group); });

    api.MapGet("/chapters/{slug}", (WorldStore store, string slug, string? group) => ChapterDto.From(store.Load(), slug, group));
    api.MapPut("/chapters/{slug}", (WorldStore store, string slug, string? group, ChapterDto c) =>
    {
        if (group is not null)
        {
            store.SaveChapterFor(group, slug, c.Intro, c.Outro, c.KnownToAll, c.Version);
            return new { chapter = ChapterDto.From(store.Load(), slug, group), filled = (IReadOnlyList<Replaced>)[] };
        }
        var before = store.Load().Chapter(slug).Article.Body;
        var saved = store.SaveChapter(slug, c.Intro, c.Outro, c.KnownToAll, c.Version);
        return new { chapter = ChapterDto.From(store.Load(), slug, null), filled = Todos.Between(before, saved.Article.Body) };
    });

    api.MapGet("/todos", (WorldStore store) => Todos.All(store.Load()).Select(t => new
    {
        t.Text,
        Places = t.Places.Select(p => new { p.Where, p.Index, p.Anchor, p.Nth, p.Name, p.Chapter, Kind = p.Kind.ToString().ToLowerInvariant(), p.Before, p.After, p.Version }),
    }));
    api.MapPost("/todos/fill", (WorldStore store, FillRequest q) => store.FillTodos(q.Text, q.With, q.Places));
    api.MapPost("/todos/undo", (WorldStore store, List<FilledFile> files) => { store.UndoFill(files); return new { done = true }; });

    api.MapGet("/outline", (WorldStore store, string? group) => OutlineDto.From(group is null ? store.ReadOutline() : store.ReadOutlineFor(group)));
    api.MapPut("/outline", (WorldStore store, string? group, OutlineDto o) => OutlineDto.From(group is null ? store.SaveOutline(o.Text, o.Version) : store.SaveOutlineFor(group, o.Text, o.Version)));

    api.MapGet("/publish", (Publisher p, WorldStore store) => new { folder = p.Output, groups = p.Preview(), published = store.HasSnapshot });
    api.MapPost("/publish", (Publisher p, LiveSite site, Confirm _) =>
    {
        var groups = p.Publish();
        site.Send();
        return new { folder = p.Output, groups };
    });

    api.MapGet("/site", (LiveSite site) => site.Status);
    api.MapPost("/site", (LiveSite site, Confirm _) => { site.Send(); return site.Status; });

    api.MapPost("/reveal/preview", (Revealer r, RevealRequest q) => r.Preview(q.Group, q.Items));
    api.MapPost("/reveal", (Revealer r, LiveSite site, RevealRequest q) => Sent(site, r.Reveal(q.Group, q.Items)));
    api.MapPost("/reveal/undo", (Revealer r, LiveSite site, RevealRequest q) =>
    {
        var built = false;
        foreach (var i in q.Items) built = r.TakeBack(q.Group, i);
        return Sent(site, built);
    });

    api.MapGet("/parts/{**id}", (WorldStore store, string id, string? group) => Beats.Parts(In(store.Load(), group).ById(id) ?? throw new KeyNotFoundException(id)));
    api.MapGet("/beats", (WorldStore store, string? group) => Beats.Views(In(store.Load(), group)));
    api.MapPost("/beats", (WorldStore store, string? group, BeatEdit b) => new { id = group is null ? store.AddBeat(b.Name, b.Place, b.Note, b.Reveals) : store.SaveBeatFor(group, null, b.Name, b.Place, b.Note, b.Reveals) });
    api.MapPut("/beats/{id}", (WorldStore store, string id, string? group, BeatEdit b) =>
    {
        if (group is null) store.UpdateBeat(id, b.Name, b.Place, b.Note, b.Reveals); else store.SaveBeatFor(group, id, b.Name, b.Place, b.Note, b.Reveals);
        return new { id };
    });
    api.MapPost("/beats/{id}/move", (WorldStore store, string id, string? group, BeatMove m) => { if (group is null) store.MoveBeat(id, m.To); else store.MoveBeatFor(group, id, m.To); return new { id }; });
    api.MapPost("/beats/{id}/reach", (WorldStore store, Revealer r, LiveSite site, string id, RevealRequest q) =>
    {
        store.CheckBeat(q.Group, id);
        var built = q.Items.Count > 0 && r.Reveal(q.Group, q.Items); // if this is refused, the beat isn't reached either
        store.Reach(q.Group, id, DateTimeOffset.UtcNow);
        return Sent(site, built);
    });
    api.MapPost("/beats/{id}/unreach", (WorldStore store, string id, BeatGroup g) => { store.Unreach(g.Group, id); return new { id }; });

    api.MapGet("/comments", (CommentLink c, CancellationToken stop) => c.Read(stop));
    api.MapPost("/comments", async (CommentLink c, NewComment n, CancellationToken stop) => { await c.Add(n.Article, n.Quote, n.Nth, n.Text, n.Audience == "everyone", stop); return new { done = true }; });
    api.MapPost("/comments/reply", async (CommentLink c, CommentAction a, CancellationToken stop) => { await c.Reply(a.Thread, a.Text ?? "", stop); return new { done = true }; });
    api.MapPost("/comments/resolve", async (CommentLink c, CommentAction a, CancellationToken stop) => { await c.Resolve(a.Thread, a.Resolved, stop); return new { done = true }; });
    api.MapPost("/comments/delete", async (CommentLink c, CommentAction a, CancellationToken stop) => { await c.Delete(a.Thread, a.Note, stop); return new { done = true }; });
    api.MapPost("/comments/on", async (LiveSite site, Confirm _, CancellationToken stop) => { await site.TurnOnComments(stop); return site.Status; });
    api.MapPost("/comments/off", (LiveSite site, Confirm _) => { site.TurnOffComments(); return site.Status; });

    // A picture is sent as plain bytes, not a form, because other websites can send forms to this computer.
    api.MapPut("/maps/files", async (WorldStore store, HttpRequest request, CancellationToken stop) =>
    {
        if (request.ContentType != "application/x-genesis-map") return Results.StatusCode(415);
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = WorldStore.LargestMapFile + 1024;
        return Results.Ok(new { file = await store.KeepMapFile(request.Body, stop) });
    });
    api.MapGet("/maps/files/{file}", (WorldStore store, HttpResponse response, string file) => MapFile(store.MapsDir, file, response, "private, max-age=31536000, immutable"));
    // For one group, KnownToAll is whether that group can see it.
    api.MapPost("/maps", (WorldStore store, string? group, MapEdit m) =>
    {
        if (group is not null) return new { id = store.SaveMapFor(group, null, m.Name, m.Picture, m.KnownToAll) };
        var id = store.AddMap(m.Name, m.Picture, m.KnownToAll);
        if (m.Show.Count > 0) store.SetAccess("map/" + id, m.Show, []);
        return new { id };
    });
    api.MapPut("/maps/{id}", (WorldStore store, string id, string? group, MapEdit m) =>
    {
        if (group is not null) return new { id = store.SaveMapFor(group, id, m.Name, m.Picture, m.KnownToAll) };
        store.UpdateMap(id, m.Name, m.Picture, m.KnownToAll);
        if (m.Show.Count + m.Hide.Count > 0) store.SetAccess("map/" + id, m.Show, m.Hide);
        return new { id };
    });
    api.MapPost("/maps/{id}/pins", (WorldStore store, string id, string? group, PinSave p) =>
    {
        if (group is not null) return new { id = store.SavePinFor(group, id, null, p.Pin, p.Pin.KnownToAll) };
        var pin = store.AddPin(id, p.Pin);
        if (p.Show.Count > 0) store.SetAccess("pin/" + pin, p.Show, []);
        return new { id = pin };
    });
    api.MapPut("/maps/{id}/pins/{pin}", (WorldStore store, string id, string pin, string? group, PinSave p) =>
    {
        if (group is not null) return new { id = store.SavePinFor(group, id, pin, p.Pin, p.Pin.KnownToAll) };
        store.UpdatePin(id, pin, p.Pin);
        if (p.Show.Count + p.Hide.Count > 0) store.SetAccess("pin/" + pin, p.Show, p.Hide);
        return new { id = pin };
    });
    api.MapPost("/maps/{id}/marker", (WorldStore store, Publisher p, LiveSite site, string id, MarkerMove m) =>
    {
        store.SetMarker(id, m.Group, m.At);
        // Only worth sending if they have the map.
        if (!store.HasSnapshot || p.PreviewBook(m.Group, false) is not var (book, _) || book.Maps.All(x => x.Id != id)) return new { published = false };
        p.WriteSite();
        return Sent(site, true);
    });
    api.MapPost("/maps/reveal/preview", (Revealer r, MapReveal q) => r.PreviewMap(q.Group, q.Map, q.Pin));
    api.MapPost("/maps/reveal", (Revealer r, LiveSite site, MapReveal q) => Sent(site, r.RevealMap(q.Group, q.Map, q.Pin)));

    // The DM's own books. Only this computer can ask for them.
    api.MapGet("/references", (ReferenceStore refs) => refs.Books().Select(b => new
    {
        b.Id, b.Name, b.Pages, b.Shareable, Entries = b.Entries.Select(e => new RefName(e.Id, e.Name, e.Kind, e.Areas[0].Page, e.Text.Length > 170 ? e.Text[..170] + "…" : e.Text, e.Aliases)),
    }));
    api.MapGet("/references/search", (ReferenceStore refs, string q) => refs.Search(q));
    api.MapPut("/references/file", async (ReferenceStore refs, HttpRequest request, CancellationToken stop) =>
    {
        if (request.ContentType != "application/x-genesis-reference") return Results.StatusCode(415);
        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = ReferenceStore.LargestFile + 1024;
        return Results.Ok(new { id = await refs.KeepFile(request.Body, stop) });
    });
    api.MapPut("/references/{id}", (ReferenceStore refs, HttpRequest request, string id, RefSave b) => { refs.SaveBook(id, b.Name, b.Pages, b.Entries); return new { id }; });
    api.MapPut("/references/{id}/name", (ReferenceStore refs, string id, GroupName n) => { refs.RenameBook(id, n.Name); return new { id }; });
    // Players lose what they could open as soon as the book stops being shareable. What they could see is only added by a publish or a reveal.
    api.MapPut("/references/{id}/shareable", (ReferenceStore refs, WorldStore store, Publisher p, LiveSite site, string id, Confirm on) =>
    {
        var was = refs.Book(id).Shareable;
        refs.SetShareable(id, on.Yes);
        return was && !on.Yes ? Rebuild(store, p, site) : Sent(site, false);
    });
    api.MapGet("/references/undrawn", (ReferenceStore refs, WorldStore store) => refs.ToDraw(store.Load().SourceNames()));
    api.MapPut("/references/pictures/{key}/{n:int}", async (ReferenceStore refs, HttpRequest request, string key, int n, CancellationToken stop) =>
    {
        if (request.ContentType != "application/x-genesis-picture") return Results.StatusCode(415);
        await refs.KeepPicture(key, n, request.Body, stop);
        return Results.Ok(new { key });
    });
    api.MapDelete("/references/{id}", (ReferenceStore refs, WorldStore store, Publisher p, LiveSite site, string id) =>
    {
        var was = refs.Book(id).Shareable;
        refs.DeleteBook(id);
        return was ? Rebuild(store, p, site) : Sent(site, false);
    });
    api.MapGet("/references/{id}/file", (ReferenceStore refs, HttpResponse response, string id) =>
    {
        var path = refs.FileOf(id);
        if (!File.Exists(path)) return Results.NotFound();
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "private, no-cache";
        return Results.File(path, "application/pdf", enableRangeProcessing: true);
    });
    api.MapGet("/references/{id}/entries/{entry}", (ReferenceStore refs, string id, string entry) => refs.Entry(id, entry));
    api.MapPost("/references/{id}/entries", (ReferenceStore refs, string id, RefEntry e) => new { id = refs.SaveEntry(id, e with { Id = "" }) });
    api.MapPut("/references/{id}/entries/{entry}", (ReferenceStore refs, string id, string entry, RefEntry e) => new { id = refs.SaveEntry(id, e with { Id = entry }) });
    api.MapDelete("/references/{id}/entries/{entry}", (ReferenceStore refs, string id, string entry) => { refs.DeleteEntry(id, entry); return new { id = entry }; });

    // The free rules. The list and texts are the same files players get, but with everything in them.
    api.MapGet("/rules/sharing", (WorldStore store) => store.RuleSharing);
    api.MapPut("/rules/sharing", (WorldStore store, Publisher p, LiveSite site, RuleSharing sharing) =>
    {
        if (sharing == store.RuleSharing) return Sent(site, false);
        store.RuleSharing = sharing;
        return Rebuild(store, p, site);
    });
    api.MapGet("/rules/{file}", (RuleBook rules, string file) => RuleFile(rules, new(true, true), file));

    api.MapPost("/groups", (WorldStore store, GroupName g) => new { id = store.AddGroup(g.Name) });
    api.MapPut("/groups/{id}", (WorldStore store, string id, GroupName g) => { store.RenameGroup(id, g.Name); return new { id }; });
    api.MapDelete("/groups/{id}", (WorldStore store, Publisher p, LiveSite site, string id) => { store.DeleteGroup(id); return Rebuild(store, p, site); });
    api.MapPost("/groups/{id}/link", (WorldStore store, Publisher p, LiveSite site, string id, Confirm _) => { store.ReplaceLink(id); return Rebuild(store, p, site); });

    // The real player page, for the DM to check. Same page, same data and same rules as the published site, but built on request.
    // It is opened from 127.0.0.1 so its display settings stay apart from the DM's own.
    var playerAssets = Path.Combine(app.Environment.ContentRootPath, "player", "assets");
    if (Directory.Exists(playerAssets))
        app.UseStaticFiles(new StaticFileOptions { RequestPath = "/preview/assets", FileProvider = new PhysicalFileProvider(playerAssets), OnPrepareResponse = c => PreviewHeaders(c.Context.Response) });
    app.MapGet("/preview/{group}/rules/{file}", (RuleBook rules, WorldStore store, string group, string file) => RuleFile(rules, store.RuleSharing, file));
    app.MapGet("/preview/{group}/{when:regex(^(now|next)$)}/{file?}", (Publisher p, HttpResponse response, string group, string when, string? file) =>
    {
        if (p.PreviewBook(group, when == "next") is not var (book, folder)) return Results.NotFound();
        PreviewHeaders(response);
        if (file is null) return Results.Content(p.PlayerPage("/preview/assets/"), "text/html; charset=utf-8");
        if (file == "book.json") return Results.Content(Publisher.ToJson(book), "application/json");
        if (Publisher.MapFiles(book).Contains(file)) return MapFile(p.MapsDir, file, response, "no-store");
        if (p.SharedPicture(book, file) is { } picture) { response.Headers.XContentTypeOptions = "nosniff"; return Results.File(picture, "image/webp"); }
        return file == book.Cover ? Results.File(Path.Combine(folder, file), "image/svg+xml") : Results.NotFound();
    });

    var images = Path.Combine(worldPath, "images");
    if (Directory.Exists(images))
        app.UseStaticFiles(new StaticFileOptions { RequestPath = "/api/images", FileProvider = new PhysicalFileProvider(images) });

    if (first && app.Configuration.GetValue<bool>("Genesis:OpenBrowser"))
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            try { Process.Start(new ProcessStartInfo(app.Urls.First()) { UseShellExecute = true }); }
            catch (Exception e) { app.Logger.LogWarning("Open {Url} in your browser ({Reason})", app.Urls.First(), e.Message); }
        });

    await app.RunAsync();
    return another;
}

static IResult RuleFile(RuleBook rules, RuleSharing sharing, string file) =>
    rules.Files(sharing).TryGetValue(file, out var text) ? Results.Text(text, "application/json") : Results.NotFound();

static void PreviewHeaders(HttpResponse r)
{
    r.Headers.CacheControl = "no-store";
    r.Headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'self' http://localhost:*";
}

// Opened by itself, a drawing could run scripts with access to everything here, so it is shut in.
static IResult MapFile(string folder, string file, HttpResponse response, string cache)
{
    var path = Path.Combine(folder, Path.GetFileName(file));
    if (Path.GetFileName(file) != file || !File.Exists(path)) return Results.NotFound();
    response.Headers.ContentSecurityPolicy = "default-src 'none'; img-src data:; style-src 'unsafe-inline'; sandbox";
    response.Headers.XContentTypeOptions = "nosniff";
    response.Headers.CacheControl = cache;
    return Results.File(path, Maps.ContentType(file), enableRangeProcessing: true);
}

static World In(World world, string? group) => group is null ? world : world.For(world.Groups.FirstOrDefault(g => g.Id == group) ?? throw new InvalidEditException("That group no longer exists."));

static object Sent(LiveSite site, bool built) { if (built) site.Send(); return new { published = built }; }

static object Rebuild(WorldStore store, Publisher p, LiveSite site)
{
    if (store.HasSnapshot) p.WriteSite();
    return Sent(site, store.HasSnapshot);
}

static void CopyFolder(string from, string to)
{
    foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(to, Path.GetRelativePath(from, f));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(f, target);
    }
}

// Needs a JSON body, which other websites can't send to this computer.
internal sealed record Confirm(bool Yes);
internal sealed record RevealRequest(string Group, List<RevealItem> Items);
internal sealed record GroupName(string Name);
internal sealed record WorldStep(string Id);
internal sealed record NewComment(string Article, string Quote, int Nth, string Text, string Audience);
internal sealed record CommentAction(string Thread, string? Note, string? Text, bool Resolved);
internal sealed record MapEdit(string Name, MapPicture Picture, bool KnownToAll, List<string> Show, List<string> Hide);
internal sealed record PinSave(PinEdit Pin, List<string> Show, List<string> Hide);
internal sealed record MarkerMove(string Group, Spot? At);
internal sealed record MapReveal(string Group, string Map, string? Pin);
internal sealed record BeatEdit(string Name, string? Place, string? Note, List<RevealItem> Reveals);
internal sealed record BeatMove(int To);
internal sealed record BeatGroup(string Group);
internal sealed record FillRequest(string Text, string With, List<TodoRef> Places);

internal sealed record TypeName(string Name);
/// <param name="To">Its new name, or what its articles become when it is removed.</param>
internal sealed record TypeStep(string Name, string? To);
internal sealed record NewArticle(string Name, string Type, string? After, string? Chapter, bool KnownToAll, List<string> Groups);

/// <param name="Groups">The groups that can see it, besides any that can because everyone does.</param>
internal sealed record ArticleDto(string? Id, string Name, string Type, bool KnownToAll, IReadOnlyList<string> Groups, string Body, string Version, string? Reference, bool ShowReference)
{
    /// <param name="group">Whose version. KnownToAll is then whether that group can see it.</param>
    public static ArticleDto From(World world, string id, string? group = null)
    {
        if (group is not null)
        {
            var reader = world.Groups.FirstOrDefault(g => g.Id == group) ?? throw new InvalidEditException("That group no longer exists.");
            var own = world.For(reader).ById(id) ?? throw new KeyNotFoundException(id);
            return new(own.Id, own.Name, own.Type, reader.Knows(own), [], own.Body, WorldStore.VersionOf(world, group, id), own.Reference, own.ShowReference);
        }
        var a = world.ById(id) ?? throw new KeyNotFoundException(id);
        return new(a.Id, a.Name, a.Type, a.KnownToAll, [.. world.Groups.Where(g => g.Articles.Contains(id)).Select(g => g.Id)], a.Body, a.Version, a.Reference, a.ShowReference);
    }
}

/// <summary>Only the groups that changed are sent, so a reveal made in the meantime isn't undone.</summary>
internal sealed record ArticleSave(string Name, string Type, bool KnownToAll, string Body, string Version, List<string> Show, List<string> Hide, string? Reference = null, bool? ShowReference = null, bool Send = false);
internal sealed record NotesEdit(string Text, string Version);
internal sealed record DeleteRequest(string Article, List<string> Keep, string Version);
internal sealed record VersionStep(string Article, string Version, string? Part, bool UseBase);

/// <summary>One paragraph for comparing versions, with the kind of block it is in.</summary>
internal sealed record ParagraphDto(string Kind, string Text)
{
    public static ParagraphDto From(Unit u) => new(u.Kind switch { BlockKind.Dm => "dm", BlockKind.Hook => "hook", BlockKind.ReadAloud => "read-aloud", _ => "text" }, u.Text);
}

/// <summary>An entry without its text, for lists and links. Start is its first words.</summary>
internal sealed record RefName(string Id, string Name, string Kind, int Page, string Start, IReadOnlyList<string>? Aliases);
internal sealed record RefSave(string Name, int Pages, List<RefEntry> Entries);

internal sealed record ChapterDto(string? Title, string Intro, string Outro, bool KnownToAll, string Version)
{
    public static ChapterDto From(World world, string slug, string? group)
    {
        var c = In(world, group).Chapter(slug);
        return new(c.Article.Name, c.Intro, c.Outro, c.Article.KnownToAll, group is null ? c.Article.Version : WorldStore.VersionOf(world, group, "chapters/" + slug));
    }
    private static World In(World world, string? group) => group is null ? world : world.For(world.Groups.FirstOrDefault(g => g.Id == group) ?? throw new InvalidEditException("That group no longer exists."));
}

internal sealed record OutlineDto(string Text, string Version)
{
    public static OutlineDto From((string Text, string Version) o) => new(o.Text, o.Version);
}
