namespace CSweet.Agent.SDK;

public static partial class BrowserScenarios
{
    /// <summary>Archive an immutable record by placing this line before the generated block.</summary>
    public const string Historical = "<!-- csweet:observed:historical -->";

    // Both sides use the same bounded inventory. Never silently drop an earlier record at a limit.
    public static IReadOnlyList<(string Path, ScenarioCapture Capture)> ActiveRecords(string root)
    {
        var skip = new HashSet<string>([".git", "node_modules", "dist", "build", "out", "test-results", ".csweet", "qa"],
            StringComparer.OrdinalIgnoreCase);
        var records = new List<(string Path, ScenarioCapture Capture)>();
        var stack = new Stack<string>([root]);
        var count = 0;
        while (stack.TryPop(out var directory))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++count > 50000) throw new ArgumentException("Browser record discovery exceeded the source inventory limit.");
                var attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    if (!skip.Contains(Path.GetFileName(path))) stack.Push(path);
                    continue;
                }
                if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
                var name = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (new FileInfo(path).Length > 4_194_304)
                    throw new ArgumentException($"Split oversized Markdown before checking browser records: {name}.");
                var text = File.ReadAllText(path);
                var begin = text.IndexOf(RecordBegin, StringComparison.Ordinal);
                var end = text.IndexOf(RecordEnd, StringComparison.Ordinal);
                if (begin < 0 && end < 0) continue;
                if (begin >= 0 && text[..begin].Split('\n').Any(line => line.Trim() == Historical)) continue;
                if (begin < 0 || end < begin || text.LastIndexOf(RecordBegin, StringComparison.Ordinal) != begin ||
                    text.LastIndexOf(RecordEnd, StringComparison.Ordinal) != end || ReadRecord(text) is not { Scenarios: not null } capture)
                    throw new ArgumentException($"Restore the single generated browser record in {name} before submission.");
                if (records.Count >= 32) throw new ArgumentException("Archive obsolete browser records before adding more than 32 active records.");
                records.Add((name, capture));
            }
        }
        return records.OrderBy(r => r.Path, StringComparer.Ordinal).ToArray();
    }
}
