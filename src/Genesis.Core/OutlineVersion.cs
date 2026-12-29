namespace Genesis.Core;

/// <summary>
/// The order of one group's book, kept as the few lines that moved. Everything else stays where the base has it, so a new article in the base
/// lands in the right place for every group. Lines are known by the article's id, "#Title" for a chapter and "=Title" for a heading.
/// </summary>
internal sealed class OutlineTree
{
    private sealed class Line(string key, string title)
    {
        public string Key { get; } = key;
        public string Title { get; } = title;
        public Line? Parent;
        public int Skipped; // extra indentation, kept as it was typed
        public readonly List<Line> Kids = [];
    }

    private readonly Line _root = new("", "");
    private readonly Dictionary<string, Line> _all = [];

    private OutlineTree() => _all[""] = _root;

    /// <param name="idOf">The id of the article with this name, if there is one.</param>
    /// <param name="keyOf">For a chapter or heading that is known under another title.</param>
    public static OutlineTree Read(IReadOnlyList<OutlineChapter> outline, Func<string, string?> idOf, Func<string, string>? keyOf = null)
    {
        var tree = new OutlineTree();
        string Free(string key) { var k = key; for (var n = 2; tree._all.ContainsKey(k); n++) k = $"{key}~{n}"; return keyOf?.Invoke(k) is { } known && !tree._all.ContainsKey(known) ? known : k; }
        foreach (var c in outline)
        {
            var chapter = tree.Add(new(Free("#" + c.Title), c.Title), tree._root);
            var above = new Stack<(int Depth, Line Line)>();
            above.Push((-1, chapter));
            foreach (var n in c.Nodes)
            {
                while (above.Count > 1 && above.Peek().Depth >= n.Depth) above.Pop();
                var key = n.IsGroup ? Free("=" + n.Title) : idOf(n.Title) ?? "?" + n.Title;
                if (tree._all.ContainsKey(key)) continue; // listed twice, and only the first counts
                var line = tree.Add(new(key, n.Title) { Skipped = n.Depth - above.Peek().Depth - 1 }, above.Peek().Line);
                above.Push((n.Depth, line));
            }
        }
        return tree;
    }

    private Line Add(Line line, Line parent)
    {
        _all[line.Key] = line;
        line.Parent = parent;
        parent.Kids.Add(line);
        return line;
    }

    public bool Has(string key) => _all.ContainsKey(key);
    public IEnumerable<string> Keys => Under(_root).Select(l => l.Key);

    /// <summary>Takes articles out. What was under one moves up into its place.</summary>
    public void Drop(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            if (!_all.TryGetValue(key, out var line) || line.Parent is not { } parent) { _all.Remove(key); continue; }
            var at = parent.Kids.IndexOf(line);
            parent.Kids.RemoveAt(at);
            parent.Kids.InsertRange(at, line.Kids);
            foreach (var k in line.Kids) (k.Parent, k.Skipped) = (parent, line.Skipped);
            _all.Remove(key);
        }
    }

    /// <summary>Takes out chapters and headings with nothing under them.</summary>
    public void DropEmpty(IEnumerable<string> keys) => Drop([.. keys.Where(k => _all.TryGetValue(k, out var line) && line.Kids.Count == 0)]);

    /// <summary>Puts lines where a group has them.</summary>
    /// <param name="titleOf">What a line that isn't here yet is called. Null for one that doesn't exist any more.</param>
    public void Move(IReadOnlyDictionary<string, Place> places, Func<string, string?> titleOf)
    {
        var from = new Dictionary<string, (Line Parent, Line? After)>();
        foreach (var key in places.Keys)
            if (_all.TryGetValue(key, out var line)) { var at = line.Parent!.Kids.IndexOf(line); from[key] = (line.Parent, at > 0 ? line.Parent.Kids[at - 1] : null); }
            else if (titleOf(key) is { } title && !_all.ContainsKey("?" + title)) _all[key] = new(key, title);
        foreach (var key in from.Keys) { var line = _all[key]; line.Parent!.Kids.Remove(line); line.Parent = null; }

        var left = places.Where(p => _all.ContainsKey(p.Key) && !p.Value.Out).ToList();
        while (left.Count > 0)
        {
            bool Waits(string? key)
            {
                if (key is null || !_all.TryGetValue(key, out var x)) return false;
                while (x.Parent is not null) x = x.Parent; // it may be under something that still has to move
                return left.Any(l => l.Key == x.Key);
            }
            var next = left.FindIndex(p => !Waits(p.Value.After) && !Waits(p.Value.Parent));
            var (key, place) = left[Math.Max(next, 0)];
            left.RemoveAt(Math.Max(next, 0));
            var line = _all[key];
            var chapter = key.StartsWith('#');
            Line? Placed(string? k) => k is not null && _all.TryGetValue(k, out var x) && Attached(x) && x.Key.StartsWith('#') == chapter ? x : null;
            var after = Placed(place.After);
            // It stays under what it is under. The line above it only counts if that is still there too.
            var under = place.Parent is not null && _all.TryGetValue(place.Parent, out var p) && p != _root && Attached(p) ? p : null;
            if (!chapter && place.Parent is not null && after?.Parent != under) after = null;
            var parent = chapter ? _root : after?.Parent ?? under ?? (place.Chapter is not null && _all.TryGetValue("#" + place.Chapter, out var c) && Attached(c) ? c : null);
            var first = place.First;
            // Where it should go no longer exists. It stays where the base has it, or becomes one the DM still has to place.
            if (parent is null && from.TryGetValue(key, out var old) && Attached(old.Parent)) (parent, after, first) = (old.Parent, old.After is { } o && o.Parent == old.Parent ? o : null, old.After is null);
            if (parent is null) continue;
            line.Parent = parent;
            line.Skipped = 0;
            parent.Kids.Insert(after is not null ? parent.Kids.IndexOf(after) + 1 : first ? 0 : parent.Kids.Count, line);
        }
    }

    /// <summary>The title in a key, without the number that tells two of the same title apart.</summary>
    public static string TitleIn(string key) => key.LastIndexOf('~') is > 0 and var at && int.TryParse(key[(at + 1)..], out _) ? key[1..at] : key[1..];

    private bool Attached(Line? line) { for (; line is not null; line = line.Parent) if (line == _root) return true; return false; }

    /// <summary>Where a line is, going by what is still around it somewhere else.</summary>
    public Place? PlaceOf(string key, Func<string, bool> there)
    {
        if (!_all.TryGetValue(key, out var line) || !Attached(line)) return null;
        var top = line; while (top.Parent != _root) top = top.Parent!;
        var after = line.Parent!.Kids.TakeWhile(k => k != line).LastOrDefault(k => there(k.Key))?.Key;
        return new(after, top.Key[1..], after is null, line.Parent.Key);
    }

    /// <summary>The fewest moves that turn this order into the other one.</summary>
    public Dictionary<string, Place> To(OutlineTree other)
    {
        var places = new Dictionary<string, Place>();
        void Compare(Line theirs, string? chapter)
        {
            var here = _all.GetValueOrDefault(theirs.Key)?.Kids.Select(k => k.Key).ToList() ?? [];
            var kept = Order.Kept(here, [.. theirs.Kids.Select(k => k.Key)]);
            for (var i = 0; i < theirs.Kids.Count; i++)
            {
                var k = theirs.Kids[i];
                var before = i > 0 ? theirs.Kids[i - 1].Key : null;
                if (!kept.Contains(k.Key)) places[k.Key] = theirs == other._root ? new(before, null, before is null) : new(before, chapter, before is null, theirs.Key);
                Compare(k, chapter ?? k.Key[1..]);
            }
        }
        Compare(other._root, null);
        foreach (var line in Under(_root)) if (!other._all.ContainsKey(line.Key) && !(places.TryGetValue(line.Parent!.Key, out var p) && p.Out)) places[line.Key] = new(null, null, false, null, true);
        return places;
    }

    /// <summary>Where a line is, for telling the DM.</summary>
    public string? Where(string key, Func<string, string> name)
    {
        if (!_all.TryGetValue(key, out var line) || !Attached(line)) return null;
        var at = line.Parent!.Kids.IndexOf(line);
        var top = line; while (top.Parent != _root) top = top.Parent!;
        var place = at > 0 ? $"After {name(line.Parent.Kids[at - 1].Key)}" : line.Parent == _root ? "First" : line.Parent == top ? "First" : $"Under {name(line.Parent.Key)}";
        return line == top ? place : $"{place}, in {name(top.Key)}";
    }

    /// <param name="name">What each line is called for this reader.</param>
    public List<OutlineChapter> Chapters(Func<string, string, string> name)
    {
        var result = new List<OutlineChapter>();
        foreach (var c in _root.Kids)
        {
            var nodes = new List<OutlineNode>();
            void Write(Line line, int depth) { foreach (var k in line.Kids) { nodes.Add(new(depth + k.Skipped, name(k.Key, k.Title), k.Key.StartsWith('=')) { Key = k.Key }); Write(k, depth + k.Skipped + 1); } }
            Write(c, 0);
            result.Add(new(name(c.Key, c.Title), nodes) { Key = c.Key });
        }
        return result;
    }

    private static IEnumerable<Line> Under(Line line) => line.Kids.SelectMany(k => Under(k).Prepend(k));
}

internal static class Order
{
    /// <summary>The longest run of things that are in the same order in both lists.</summary>
    public static HashSet<string> Kept(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var n = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--) for (var j = b.Count - 1; j >= 0; j--) n[i, j] = a[i] == b[j] ? n[i + 1, j + 1] + 1 : Math.Max(n[i + 1, j], n[i, j + 1]);
        var kept = new HashSet<string>();
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
            if (a[i] == b[j]) { kept.Add(a[i]); i++; j++; } else if (n[i + 1, j] >= n[i, j + 1]) i++; else j++;
        return kept;
    }

    /// <summary>The fewest moves that turn one list into the other. Whatever is only in the first is left out of this.</summary>
    public static Dictionary<string, Place> Moves(IReadOnlyList<string> from, IReadOnlyList<string> to)
    {
        var kept = Kept(from, to);
        return to.Select((k, i) => (k, Place: new Place(i > 0 ? to[i - 1] : null, null, i == 0))).Where(x => !kept.Contains(x.k)).ToDictionary(x => x.k, x => x.Place);
    }

    public static List<string> Moved(IReadOnlyList<string> from, IEnumerable<KeyValuePair<string, Place>> places, Func<string, bool> exists)
    {
        var left = places.Where(p => exists(p.Key)).ToList();
        var result = from.Where(k => left.All(l => l.Key != k)).ToList();
        while (left.Count > 0)
        {
            var next = Math.Max(0, left.FindIndex(p => p.Value.After is null || left.All(l => l.Key != p.Value.After)));
            var (key, place) = left[next];
            left.RemoveAt(next);
            var at = place.After is null ? -1 : result.IndexOf(place.After);
            result.Insert(at >= 0 ? at + 1 : place.First ? 0 : result.Count, key);
        }
        return result;
    }
}
