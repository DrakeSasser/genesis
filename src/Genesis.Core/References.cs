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

/// <param name="Offset">How far the printed page numbers are behind the file's own count.</param>
public sealed record RefBook(string Id, string Name, int Pages, int Offset, IReadOnlyList<RefEntry> Entries);

public sealed record RefHit(string Book, string Entry, string Name, string Kind, int Page, string Before, string Match, string After);

/// <summary>
/// The DM's own copies of books, and what was found in them. Kept apart from the world on purpose: most may not be shared, so this
/// folder is in neither repo, and nothing that writes the player site is ever given it.
/// </summary>
public sealed partial class ReferenceStore(string root)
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
    public void SaveBook(string id, string name, int pages, int offset, IReadOnlyList<RefEntry> entries)
    {
        lock (_lock)
        {
            if (!File.Exists(FileOf(id))) throw new InvalidEditException("The book didn't finish copying. Add it again.");
            if (pages is < 1 or > 10_000) throw new InvalidEditException("That book has no pages.");
            Write(new(id, CheckName(name, "book"), pages, offset, [.. entries.Select((e, i) => Checked(e with { Id = $"e-{i + 1}" }, pages))]));
        }
    }

    public void RenameBook(string id, string name) { lock (_lock) Write(Book(id) with { Name = CheckName(name, "book") }); }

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

    [GeneratedRegex("^r-[0-9a-f]{16}$")] private static partial Regex IdPattern();
    [GeneratedRegex(@"[\p{L}\d]+")] private static partial Regex WordPattern();
    [GeneratedRegex(@"[\[\]{}|\s]+")] private static partial Regex NamePattern(); // these would break a link to it
}
