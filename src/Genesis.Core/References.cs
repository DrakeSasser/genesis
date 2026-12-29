using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Genesis.Core;

/// <summary>Part of a page of a book, from 0 to 1 across and down. Pages count from 0, as the file does.</summary>
public sealed record RefArea(int Page, double X, double Y, double W, double H);

/// <param name="Kind">item, monster, spell, table or section.</param>
/// <param name="Aliases">Names it had before, so links to them still work.</param>
public sealed record RefEntry(string Id, string Name, string Kind, IReadOnlyList<RefArea> Areas, string Text, IReadOnlyList<string>? Aliases = null);

/// <param name="Shareable">Players may open the entries that text they can see links to. Never the rest of the book.</param>
public sealed record RefBook(string Id, string Name, int Pages, IReadOnlyList<RefEntry> Entries, bool Shareable = false);

public sealed record RefHit(string Book, string Entry, string Name, string Kind, int Page, string Before, string Match, string After);

/// <summary>
/// The DM's own copies of books, and what was found in them. Kept apart from the world on purpose: most may not be shared, so this
/// folder is in neither repo, and what writes the player site only ever gets <see cref="ISources"/>.
/// </summary>
public sealed partial class ReferenceStore(string root) : ISources
{
    public const long LargestFile = 1024L * 1024 * 1024;
    public static readonly string[] Kinds = ["item", "monster", "spell", "table", "section"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (DateTime Written, RefBook Book)> _read = [];

    private string FolderOf(string id) => IdPattern().IsMatch(id) ? Path.Combine(root, id) : throw new KeyNotFoundException(id);
    private string InfoOf(string id) => Path.Combine(FolderOf(id), "entries.json");
    public string FileOf(string id) => Path.Combine(FolderOf(id), "book.pdf");

    public List<RefBook> Books()
    {
        lock (_lock)
            return !Directory.Exists(root) ? [] : [.. Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()
                .Where(id => IdPattern().IsMatch(id) && File.Exists(InfoOf(id))).Select(Book).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public RefBook Book(string id)
    {
        lock (_lock)
        {
            var path = InfoOf(id);
            if (!File.Exists(path)) throw new KeyNotFoundException(id);
            var written = File.GetLastWriteTimeUtc(path);
            if (_read.TryGetValue(id, out var had) && had.Written == written) return had.Book;
            var book = JsonSerializer.Deserialize<RefBook>(File.ReadAllText(path), Json)! with { Id = id };
            _read[id] = (written, book);
            return book;
        }
    }

    public RefEntry Entry(string book, string entry) => Book(book).Entries.FirstOrDefault(e => e.Id == entry) ?? throw new KeyNotFoundException(entry);

    /// <summary>Keeps a PDF, and gives back its id. The same file always gets the same one.</summary>
    public async Task<string> KeepFile(Stream from, CancellationToken stop)
    {
        Directory.CreateDirectory(root);
        var temp = Path.Combine(root, Guid.NewGuid().ToString("n") + ".tmp");
        try
        {
            string id;
            using (var to = File.Create(temp))
            {
                using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[256 * 1024];
                var start = new MemoryStream();
                long size = 0;
                for (int n; (n = await from.ReadAsync(buffer, stop)) > 0;)
                {
                    if ((size += n) > LargestFile) throw new InvalidEditException("That file is over 1 GB.");
                    if (start.Length < 1024) start.Write(buffer, 0, (int)Math.Min(n, 1024 - start.Length));
                    sum.AppendData(buffer, 0, n);
                    await to.WriteAsync(buffer.AsMemory(0, n), stop);
                }
                if (!Encoding.Latin1.GetString(start.ToArray()).Contains("%PDF-")) throw new InvalidEditException("That isn't a PDF.");
                id = "r-" + Convert.ToHexStringLower(sum.GetHashAndReset())[..16];
            }
            Directory.CreateDirectory(FolderOf(id));
            File.Move(temp, FileOf(id), true);
            return id;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    /// <summary>Saves what was found in a book. Reading a book again replaces its entries.</summary>
    public void SaveBook(string id, string name, int pages, IReadOnlyList<RefEntry> entries)
    {
        lock (_lock)
        {
            if (!File.Exists(FileOf(id))) throw new InvalidEditException("The book didn't finish copying. Add it again.");
            if (pages is < 1 or > 10_000) throw new InvalidEditException("That book has no pages.");
            // Entries here are guesses, so one that makes no sense is left out. It must not stop the whole book.
            var usable = entries.Where(e => { try { Checked(e, pages); return true; } catch (InvalidEditException) { return false; } });
            Write(new(id, CheckName(name, "book"), pages, [.. usable.Select((e, i) => Checked(e with { Id = $"e-{i + 1}" }, pages))], File.Exists(InfoOf(id)) && Book(id).Shareable));
        }
    }

    public void RenameBook(string id, string name) { lock (_lock) Write(Book(id) with { Name = CheckName(name, "book") }); }

    /// <summary>Lets players open linked entries, or stops it.</summary>
    public void SetShareable(string id, bool on) { lock (_lock) Write(Book(id) with { Shareable = on }); }

    public void DeleteBook(string id)
    {
        lock (_lock)
        {
            if (!Directory.Exists(FolderOf(id))) throw new KeyNotFoundException(id);
            Directory.Delete(FolderOf(id), true);
            _read.Remove(id);
        }
    }

    /// <summary>Adds an entry when it has no id yet. Links to an old name keep working after a new one.</summary>
    public string SaveEntry(string bookId, RefEntry entry)
    {
        lock (_lock)
        {
            var book = Book(bookId);
            var entries = book.Entries.ToList();
            var at = entries.FindIndex(e => e.Id == entry.Id);
            if (at < 0 && entry.Id.Length > 0) throw new KeyNotFoundException(entry.Id);
            if (at < 0)
            {
                var id = "e-" + (entries.Select(e => int.TryParse(e.Id.AsSpan(2), out var n) ? n : 0).DefaultIfEmpty().Max() + 1);
                entries.Add(Checked(entry with { Id = id }, book.Pages));
                Write(book with { Entries = entries });
                return id;
            }
            var old = entries[at];
            var aliases = (old.Aliases ?? []).Append(old.Name).Where(a => a != entry.Name.Trim()).Distinct().ToList();
            entries[at] = Checked(entry with { Aliases = aliases.Count > 0 ? aliases : null }, book.Pages);
            Write(book with { Entries = entries });
            return old.Id;
        }
    }

    public void DeleteEntry(string bookId, string entry)
    {
        lock (_lock)
        {
            var book = Book(bookId);
            Write(book with { Entries = [.. book.Entries.Where(e => e.Id != entry)] });
        }
    }

    /// <summary>Entries whose text has these words, for when the name isn't known. The shortest entries come first, because they are the most exact.</summary>
    public List<RefHit> Search(string query, int most = 40)
    {
        var words = WordPattern().Matches(query).Select(m => m.Value).ToList();
        if (words.Count == 0) return [];
        var phrase = new Regex(string.Join(@"\W+", words.Select(Regex.Escape)), RegexOptions.IgnoreCase);
        return [.. Books().SelectMany(b => b.Entries.Select(e => (Book: b, Entry: e, Match: phrase.Match(e.Text))))
            .Where(x => x.Match.Success).OrderBy(x => x.Entry.Text.Length).Take(most).Select(x =>
            {
                var (t, m) = (x.Entry.Text, x.Match);
                var from = Math.Max(0, m.Index - 50);
                var to = Math.Min(t.Length, m.Index + m.Length + 70);
                return new RefHit(x.Book.Id, x.Entry.Id, x.Entry.Name, x.Entry.Kind, x.Entry.Areas[0].Page, (from > 0 ? "…" : "") + t[from..m.Index], m.Value, t[(m.Index + m.Length)..to] + (to < t.Length ? "…" : ""));
            })];
    }

    // ---- what the player site may ask

    /// <summary>One entry whose pictures still have to be made. Only the browser can draw a PDF.</summary>
    public sealed record Undrawn(string Key, string Book, IReadOnlyList<RefArea> Areas);
    private sealed record Index(string Stamp, Dictionary<string, (RefBook Book, RefEntry Entry)> Names, Dictionary<string, (RefBook Book, RefEntry Entry)> Shared);
    private Index? _index;

    // The first of the entries with one name: a creature, item or spell before a section that only mentions it. The page picks the same way.
    private Index All()
    {
        lock (_lock)
        {
            var books = Books();
            var stamp = string.Join('|', books.Select(b => b.Id + _read[b.Id].Written.Ticks));
            if (_index?.Stamp == stamp) return _index;
            var index = new Index(stamp, [], []);
            foreach (var (b, e) in books.SelectMany(b => b.Entries.Select(e => (b, e))).OrderBy(x => x.e.Kind switch { "section" => 1, "table" => 2, _ => 0 }))
            {
                foreach (var n in (e.Aliases ?? []).Prepend(e.Name).Select(Links.Plain)) if (n.Length > 0) index.Names.TryAdd(n, (b, e));
                if (b.Shareable) index.Shared.TryAdd(KeyOf(b, e), (b, e));
            }
            return _index = index;
        }
    }

    // Made from the place in the book, so an entry that is marked out again gets new pictures.
    private static string KeyOf(RefBook b, RefEntry e) => Article.Hash(b.Id + JsonSerializer.Serialize(e.Areas, Json));
    private string PictureOf(RefBook b, string key, int n) => Path.Combine(FolderOf(b.Id), "shared", $"{key}-{n}.webp");
    private bool Drawn(RefBook b, RefEntry e, string key) => Enumerable.Range(0, e.Areas.Count).All(n => File.Exists(PictureOf(b, key, n)));

    public IReadOnlyDictionary<string, Source> Find(IEnumerable<string> names)
    {
        var (found, all) = (new Dictionary<string, Source>(), default(Index));
        foreach (var n in names.Select(Links.Plain))
            if ((all ??= All()).Names.TryGetValue(n, out var x)) found[n] = new(x.Book.Name, x.Entry.Areas[0].Page + 1, x.Book.Shareable ? KeyOf(x.Book, x.Entry) : null);
        return found;
    }

    public SharedEntry? Shared(string key) => All().Shared.TryGetValue(key, out var x) && Drawn(x.Book, x.Entry, key)
        ? new(key, x.Entry.Name, x.Entry.Kind, x.Book.Name, x.Entry.Areas[0].Page + 1, x.Entry.Text, [.. x.Entry.Areas.Select((_, n) => $"{key}-{n}.webp")], Math.Round(x.Entry.Areas.Max(a => a.W), 2)) : null;

    public string? Picture(string file) => PicturePattern().Match(file) is { Success: true } m && All().Shared.TryGetValue(m.Groups[1].Value, out var x)
        && PictureOf(x.Book, m.Groups[1].Value, int.Parse(m.Groups[2].Value)) is var path && File.Exists(path) ? path : null;

    /// <summary>Which of these names players could open, if someone drew them first.</summary>
    public List<Undrawn> ToDraw(IEnumerable<string> names)
    {
        var all = All();
        return [.. names.Select(Links.Plain).Distinct().Where(all.Names.ContainsKey).Select(n => all.Names[n]).Where(x => x.Book.Shareable)
            .Select(x => (x.Book, x.Entry, Key: KeyOf(x.Book, x.Entry))).Where(x => !Drawn(x.Book, x.Entry, x.Key)).DistinctBy(x => x.Key).Select(x => new Undrawn(x.Key, x.Book.Id, x.Entry.Areas))];
    }

    public async Task KeepPicture(string key, int n, Stream from, CancellationToken stop)
    {
        if (!All().Shared.TryGetValue(key, out var x) || n < 0 || n >= x.Entry.Areas.Count) throw new KeyNotFoundException(key);
        using var picture = new MemoryStream();
        await from.CopyToAsync(picture, stop);
        var bytes = picture.ToArray();
        if (bytes.Length < 16 || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) throw new InvalidEditException("That isn't a picture of an entry.");
        var path = PictureOf(x.Book, key, n);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path + ".tmp", bytes, stop);
        File.Move(path + ".tmp", path, true);
    }

    private void Write(RefBook book)
    {
        var path = InfoOf(book.Id);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(book, Json), new UTF8Encoding(false));
        File.Move(path + ".tmp", path, true);
        _read.Remove(book.Id);
    }

    private static RefEntry Checked(RefEntry e, int pages)
    {
        if (!Kinds.Contains(e.Kind)) throw new InvalidEditException("Pick what kind of entry it is.");
        if (e.Areas.Count is 0 or > 12 || e.Areas.Any(a => a.Page < 0 || a.Page >= pages || !(a.W > 0.005 && a.H > 0.005 && a.X >= -0.01 && a.Y >= -0.01 && a.X + a.W <= 1.01 && a.Y + a.H <= 1.01)))
            throw new InvalidEditException("Pick which part of the page it is on.");
        return e with { Name = CheckName(e.Name, "entry"), Text = e.Text.Length > 60_000 ? e.Text[..60_000] : e.Text };
    }

    private static string CheckName(string name, string what)
    {
        name = NamePattern().Replace(name, " ").Trim();
        return name.Length is > 0 and <= 160 ? name : throw new InvalidEditException($"Give the {what} a name of up to 160 characters.");
    }

    [GeneratedRegex(@"^([0-9a-f]{16})-(\d{1,2})\.webp$")] private static partial Regex PicturePattern();
    [GeneratedRegex("^r-[0-9a-f]{16}$")] private static partial Regex IdPattern();
    [GeneratedRegex(@"[\p{L}\d]+")] private static partial Regex WordPattern();
    [GeneratedRegex(@"[\[\]{}|\s]+")] private static partial Regex NamePattern(); // these would break a link to it
}
