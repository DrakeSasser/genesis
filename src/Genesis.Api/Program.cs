using System.Diagnostics;
using Genesis.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
var worldPath = Path.GetFullPath(builder.Configuration["Genesis:WorldPath"] ?? "../../world", builder.Environment.ContentRootPath);
var samplePath = Path.GetFullPath("../../sample-world", builder.Environment.ContentRootPath);
if (!Directory.Exists(worldPath) && Directory.Exists(samplePath)) CopyFolder(samplePath, worldPath); // a fresh clone has no world yet
var store = new WorldStore(worldPath);
builder.Services.AddSingleton(store);
builder.Services.AddSingleton(new Publisher(store, Path.Combine(builder.Environment.ContentRootPath, "player"),
    Path.GetFullPath(builder.Configuration["Genesis:PublishPath"] ?? "../../publish", builder.Environment.ContentRootPath)));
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
app.UseStaticFiles();

var api = app.MapGroup("/api");

api.MapGet("/book", (WorldStore store) => BookBuilder.Build(store.Load(), Reader.Dm));

api.MapGet("/names", (WorldStore store) => store.Load().Articles.Select(a => new NamedId(a.Id, a.Name)));
api.MapGet("/types", () => WorldStore.Types);

api.MapGet("/articles/{**id}", (WorldStore store, string id) =>
    ArticleDto.From(store.Load(), id));
api.MapPut("/articles/{**id}", (WorldStore store, string id, ArticleSave a) =>
{
    var before = store.Load().ById(id)?.Body ?? "";
    var saved = store.SaveArticle(id, a.Name, a.Type, a.KnownToAll, a.Body, a.Version);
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
internal sealed record BeatEdit(string Name, string? Place, string? Note, List<RevealItem> Reveals);
internal sealed record BeatMove(int To);
internal sealed record BeatGroup(string Group);
internal sealed record FillRequest(string Text, string With, List<TodoRef> Places);

internal sealed record NewArticle(string Name, string Type, string? After, string? Chapter, bool KnownToAll, List<string> Groups);

/// <param name="Groups">The groups that can see it, besides any that can because everyone does.</param>
internal sealed record ArticleDto(string? Id, string Name, string Type, bool KnownToAll, IReadOnlyList<string> Groups, string Body, string Version)
{
    public static ArticleDto From(World world, string id)
    {
        var a = world.ById(id) ?? throw new KeyNotFoundException(id);
        return new(a.Id, a.Name, a.Type, a.KnownToAll, [.. world.Groups.Where(g => g.Articles.Contains(id)).Select(g => g.Id)], a.Body, a.Version);
    }
}

/// <summary>Only the groups that changed are sent, so a reveal made in the meantime isn't undone.</summary>
internal sealed record ArticleSave(string Name, string Type, bool KnownToAll, string Body, string Version, List<string> Show, List<string> Hide);

internal sealed record ChapterDto(string? Title, string Intro, string Outro, bool KnownToAll, string Version)
{
    public static ChapterDto From(ChapterEdges c) => new(c.Article.Name, c.Intro, c.Outro, c.Article.KnownToAll, c.Article.Version);
}

internal sealed record OutlineDto(string Text, string Version)
{
    public static OutlineDto From((string Text, string Version) o) => new(o.Text, o.Version);
}
