using System.Net.Http.Headers;
using System.Text.Json;
using Genesis.Core;

/// <param name="State">off (no player site), ready (not turned on), on, or offline (showing the last copy).</param>
internal sealed record CommentState(string State, string? Message, IReadOnlyList<ThreadView> Threads);

/// <summary>Talks to the comment service on the player site. The DM's private notes never go through here.</summary>
internal sealed class CommentLink(WorldStore store, LiveSite site, ILogger<CommentLink> log) : IDisposable
{
    private sealed record SiteThread(string Id, string? Grp, string Article, string Quote, int Nth, string Audience, long? Resolved, long Created);
    private sealed record SiteNote(string Id, string Thread, string? Grp, int Dm, string Name, string Text, long Created);
    private sealed record Everything(List<SiteThread> Threads, List<SiteNote> Notes);
    private sealed record Refusal(string? Message);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public void Dispose() => _http.Dispose();

    public async Task<CommentState> Read(CancellationToken stop)
    {
        var (state, message) = (site.Status.State == "off" ? "off" : site.Comments is null ? "ready" : "on", (string?)null);
        if (state == "on")
            try
            {
                var all = (await Send<Everything>(HttpMethod.Get, "comments", null, stop))!;
                store.KeepSiteComments([.. all.Threads.Select(t => new CommentThread(t.Id, t.Grp, t.Article, t.Quote, t.Nth, t.Audience, t.Resolved, t.Created))],
                    [.. all.Notes.Select(n => new CommentNote(n.Id, n.Thread, n.Grp, n.Dm == 1, n.Name, n.Text, n.Created))]);
            }
            catch (InvalidEditException e) { (state, message) = ("offline", e.Message); }
        return new(state, message, Comments.Views(store.Load(), store.ReadComments()));
    }

    public async Task Add(string article, string quote, int nth, string text, bool everyone, CancellationToken stop)
    {
        quote = quote.Trim();
        if (quote.Length > 500) throw new InvalidEditException("Pick a shorter piece of text.");
        if (!everyone) { store.AddPrivateComment(article, quote, nth, text); return; }
        text = WorldStore.CheckComment(text);
        var world = store.Load();
        world = world.With([.. world.Groups.Select(g => g.Live)]);
        var groups = Comments.SeenBy(world, article, quote);
        if (groups.Count == 0) throw new InvalidEditException("No group can see that text yet, so it can only be a comment for you.");
        CheckSecrets(world, groups, text);
        await Send<object>(HttpMethod.Post, "thread", new { article, quote, nth, text }, stop);
    }

    public async Task Reply(string thread, string text, CancellationToken stop)
    {
        if (store.IsPrivateComment(thread)) { store.ReplyPrivately(thread, text); return; }
        text = WorldStore.CheckComment(text);
        var world = store.Load();
        var t = store.ReadComments().Threads.FirstOrDefault(t => t.Id == thread) ?? throw new InvalidEditException("That comment no longer exists.");
        CheckSecrets(world, world.Groups.Select(g => g.Live).Where(g => t.Group is null || g.Key == t.Group), text);
        await Send<object>(HttpMethod.Post, "reply", new { thread, text }, stop);
    }

    public async Task Resolve(string thread, bool resolved, CancellationToken stop)
    {
        if (store.IsPrivateComment(thread)) store.ResolvePrivately(thread, resolved);
        else await Send<object>(HttpMethod.Post, "resolve", new { thread, resolved }, stop);
    }

    public async Task Delete(string thread, string? note, CancellationToken stop)
    {
        if (store.IsPrivateComment(thread)) store.DeletePrivately(thread, note);
        else await Send<object>(HttpMethod.Post, "delete", new { thread, note }, stop);
    }

    private static void CheckSecrets(World world, IEnumerable<Reader> groups, string text)
    {
        if (Comments.Leaks(world, groups, text) is { Count: > 0 } names)
            throw new InvalidEditException($"Not sent. It names {string.Join(" and ", names.Select(n => $"\"{n}\""))}, which players haven't learned.");
    }

    private async Task<T?> Send<T>(HttpMethod method, string what, object? body, CancellationToken stop) where T : class
    {
        if (site.Comments is not var (address, key)) throw new InvalidEditException("Comments with players aren't turned on yet.");
        try
        {
            using var request = new HttpRequestMessage(method, $"{address}/api/dm/{what}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await _http.SendAsync(request, stop);
            var text = await response.Content.ReadAsStringAsync(stop);
            if (response.IsSuccessStatusCode) return JsonSerializer.Deserialize<T>(text, Json);
            log.LogWarning("The comment service answered {Status}: {Text}", (int)response.StatusCode, text.Length > 300 ? text[..300] : text);
            string? said = null;
            try { said = JsonSerializer.Deserialize<Refusal>(text, Json)?.Message; } catch (JsonException) { /* an error page from the host */ }
            throw new InvalidEditException(said ?? "The comment service isn't answering properly yet. If you just turned it on, give it a minute.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !stop.IsCancellationRequested)
        {
            log.LogWarning("Couldn't reach the comment service: {Reason}", e.Message);
            throw new InvalidEditException("Couldn't reach the player site.");
        }
    }
}
