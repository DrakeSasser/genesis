using System.Diagnostics;
using Genesis.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
FrontEnd.Refresh(builder.Environment.ContentRootPath);
var worldPath = Path.GetFullPath(builder.Configuration["Genesis:WorldPath"] ?? "../../world", builder.Environment.ContentRootPath);
var samplePath = Path.GetFullPath("../../sample-world", builder.Environment.ContentRootPath);
if (!Directory.Exists(worldPath) && Directory.Exists(samplePath)) CopyFolder(samplePath, worldPath); // a fresh clone has no world yet
var refs = new ReferenceStore(Path.GetFullPath(builder.Configuration["Genesis:ReferencesPath"] ?? "../../references", builder.Environment.ContentRootPath));
var store = new WorldStore(worldPath, refs);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton(new Publisher(store, Path.Combine(builder.Environment.ContentRootPath, "player"),
    Path.GetFullPath(builder.Configuration["Genesis:PublishPath"] ?? "../../publish", builder.Environment.ContentRootPath), refs));
builder.Services.AddSingleton(refs);
builder.Services.AddSingleton<Revealer>();
builder.Services.AddSingleton<LiveSite>();
builder.Services.AddSingleton<CommentLink>();
builder.Services.AddHostedService(s => s.GetRequiredService<LiveSite>());

var app = builder.Build();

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

var api = app.MapGroup("/api");

api.MapGet("/book", (WorldStore store) => BookBuilder.Build(store.Load(), Reader.Dm));

api.MapGet("/names", (WorldStore store) => store.Load().Articles.Select(a => new NamedId(a.Id, a.Name)));
api.MapGet("/types", () => WorldStore.Types);

api.MapGet("/articles/{**id}", (WorldStore store, string id) =>
    ArticleDto.From(store.Load(), id));
api.MapPut("/articles/{**id}", (WorldStore store, string id, ArticleSave a) =>
{
    var before = store.Load().ById(id)?.Body ?? "";
    var saved = store.SaveArticle(id, a.Name, a.Type, a.KnownToAll, a.Body, a.Version, a.Reference, a.ShowReference);
    if (a.Show.Count + a.Hide.Count > 0) store.SetAccess(id, a.Show, a.Hide);
    return new { article = ArticleDto.From(store.Load(), id), filled = Todos.Between(before, saved.Body) };
});
api.MapPost("/articles", (WorldStore store, NewArticle a) =>
{
    var made = store.CreateArticle(a.Name, a.Type, a.After, a.Chapter, a.KnownToAll);
    if (a.Groups.Count > 0) store.SetAccess(made.Id, a.Groups, []);
    return ArticleDto.From(store.Load(), made.Id);
});

api.MapGet("/chapters/{slug}", (WorldStore store, string slug) => ChapterDto.From(store.Load().Chapter(slug)));
api.MapPut("/chapters/{slug}", (WorldStore store, string slug, ChapterDto c) =>
{
    var before = store.Load().Chapter(slug).Article.Body;
    var saved = store.SaveChapter(slug, c.Intro, c.Outro, c.KnownToAll, c.Version);
    return new { chapter = ChapterDto.From(saved), filled = Todos.Between(before, saved.Article.Body) };
});

api.MapGet("/todos", (WorldStore store) => Todos.All(store.Load()).Select(t => new
{
    t.Text,
    Places = t.Places.Select(p => new { p.Where, p.Index, p.Anchor, p.Nth, p.Name, p.Chapter, Kind = p.Kind.ToString().ToLowerInvariant(), p.Before, p.After, p.Version }),
}));
api.MapPost("/todos/fill", (WorldStore store, FillRequest q) => store.FillTodos(q.Text, q.With, q.Places));
api.MapPost("/todos/undo", (WorldStore store, List<FilledFile> files) => { store.UndoFill(files); return new { done = true }; });

api.MapGet("/outline", (WorldStore store) => OutlineDto.From(store.ReadOutline()));
api.MapPut("/outline", (WorldStore store, OutlineDto o) => OutlineDto.From(store.SaveOutline(o.Text, o.Version)));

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

api.MapGet("/parts/{**id}", (WorldStore store, string id) => Beats.Parts(store.Load().ById(id) ?? throw new KeyNotFoundException(id)));
api.MapGet("/beats", (WorldStore store) => Beats.Views(store.Load()));
api.MapPost("/beats", (WorldStore store, BeatEdit b) => new { id = store.AddBeat(b.Name, b.Place, b.Note, b.Reveals) });
api.MapPut("/beats/{id}", (WorldStore store, string id, BeatEdit b) => { store.UpdateBeat(id, b.Name, b.Place, b.Note, b.Reveals); return new { id }; });
api.MapDelete("/beats/{id}", (WorldStore store, string id) => { store.DeleteBeat(id); return new { id }; });
api.MapPost("/beats/{id}/move", (WorldStore store, string id, BeatMove m) => { store.MoveBeat(id, m.To); return new { id }; });
api.MapPost("/beats/{id}/reach", (WorldStore store, Revealer r, LiveSite site, string id, RevealRequest q) =>
{
    store.CheckBeat(id);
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
api.MapPost("/maps", (WorldStore store, MapEdit m) =>
{
    var id = store.AddMap(m.Name, m.Picture, m.KnownToAll);
    if (m.Show.Count > 0) store.SetAccess("map/" + id, m.Show, []);
    return new { id };
});
api.MapPut("/maps/{id}", (WorldStore store, string id, MapEdit m) =>
{
    store.UpdateMap(id, m.Name, m.Picture, m.KnownToAll);
    if (m.Show.Count + m.Hide.Count > 0) store.SetAccess("map/" + id, m.Show, m.Hide);
    return new { id };
});
api.MapDelete("/maps/{id}", (WorldStore store, string id) => { store.DeleteMap(id); return new { id }; });
api.MapPost("/maps/{id}/pins", (WorldStore store, string id, PinSave p) =>
{
    var pin = store.AddPin(id, p.Pin);
    if (p.Show.Count > 0) store.SetAccess("pin/" + pin, p.Show, []);
    return new { id = pin };
});
api.MapPut("/maps/{id}/pins/{pin}", (WorldStore store, string id, string pin, PinSave p) =>
{
    store.UpdatePin(id, pin, p.Pin);
    if (p.Show.Count + p.Hide.Count > 0) store.SetAccess("pin/" + pin, p.Show, p.Hide);
    return new { id = pin };
});
api.MapDelete("/maps/{id}/pins/{pin}", (WorldStore store, string id, string pin) => { store.DeletePin(id, pin); return new { id = pin }; });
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

api.MapPost("/groups", (WorldStore store, GroupName g) => new { id = store.AddGroup(g.Name) });
api.MapPut("/groups/{id}", (WorldStore store, string id, GroupName g) => { store.RenameGroup(id, g.Name); return new { id }; });
api.MapDelete("/groups/{id}", (WorldStore store, Publisher p, LiveSite site, string id) => { store.DeleteGroup(id); return Rebuild(store, p, site); });
api.MapPost("/groups/{id}/link", (WorldStore store, Publisher p, LiveSite site, string id, Confirm _) => { store.ReplaceLink(id); return Rebuild(store, p, site); });

// The real player page, for the DM to check. Same page, same data and same rules as the published site, but built on request.
// It is opened from 127.0.0.1 so its display settings stay apart from the DM's own.
var playerAssets = Path.Combine(app.Environment.ContentRootPath, "player", "assets");
if (Directory.Exists(playerAssets))
    app.UseStaticFiles(new StaticFileOptions { RequestPath = "/preview/assets", FileProvider = new PhysicalFileProvider(playerAssets), OnPrepareResponse = c => PreviewHeaders(c.Context.Response) });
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

if (app.Configuration.GetValue<bool>("Genesis:OpenBrowser"))
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        try { Process.Start(new ProcessStartInfo(app.Urls.First()) { UseShellExecute = true }); }
        catch (Exception e) { app.Logger.LogWarning("Open {Url} in your browser ({Reason})", app.Urls.First(), e.Message); }
    });

app.Run();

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

internal sealed record NewArticle(string Name, string Type, string? After, string? Chapter, bool KnownToAll, List<string> Groups);

/// <param name="Groups">The groups that can see it, besides any that can because everyone does.</param>
internal sealed record ArticleDto(string? Id, string Name, string Type, bool KnownToAll, IReadOnlyList<string> Groups, string Body, string Version, string? Reference, bool ShowReference)
{
    public static ArticleDto From(World world, string id)
    {
        var a = world.ById(id) ?? throw new KeyNotFoundException(id);
        return new(a.Id, a.Name, a.Type, a.KnownToAll, [.. world.Groups.Where(g => g.Articles.Contains(id)).Select(g => g.Id)], a.Body, a.Version, a.Reference, a.ShowReference);
    }
}

/// <summary>Only the groups that changed are sent, so a reveal made in the meantime isn't undone.</summary>
internal sealed record ArticleSave(string Name, string Type, bool KnownToAll, string Body, string Version, List<string> Show, List<string> Hide, string? Reference = null, bool? ShowReference = null);

/// <summary>An entry without its text, for lists and links. Start is its first words.</summary>
internal sealed record RefName(string Id, string Name, string Kind, int Page, string Start, IReadOnlyList<string>? Aliases);
internal sealed record RefSave(string Name, int Pages, List<RefEntry> Entries);

internal sealed record ChapterDto(string? Title, string Intro, string Outro, bool KnownToAll, string Version)
{
    public static ChapterDto From(ChapterEdges c) => new(c.Article.Name, c.Intro, c.Outro, c.Article.KnownToAll, c.Article.Version);
}

internal sealed record OutlineDto(string Text, string Version)
{
    public static OutlineDto From((string Text, string Version) o) => new(o.Text, o.Version);
}
