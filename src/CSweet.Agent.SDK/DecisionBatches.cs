using System.Diagnostics;
using System.Text.Json.Serialization;

namespace CSweet.Agent.SDK;

/// <summary>Resolve a set of independently checkable choices. No draft is a command receipt.</summary>
public static class DecisionBatches
{
    public sealed record Decision([property: JsonRequired] int Item, string Choice, string Reason);
    public sealed record Answer(Decision[] Decisions);
    private sealed record Snapshot(Decision[] Valid, string[] Problems);

    /// <summary>Bind scope to all authoritative inputs and the validator version. Keep item numbers stable across repairs.</summary>
    public static async Task<IReadOnlyList<Decision>> ResolveAsync(string scope, IReadOnlyList<int> items,
        int batchSize, Func<IReadOnlyList<int>, IReadOnlyList<string>, CancellationToken, Task<Answer>> ask,
        Func<Decision,string?> validate, AgentRuntimeContext context, CancellationToken ct,
        int correctionLimit = 2)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        if (batchSize is < 1 or > 32 || correctionLimit is < 0 or > 5 || items.Any(i => i < 0) ||
            items.Distinct().Count() != items.Count) throw new ArgumentException("Supply unique item numbers and bounded batch and correction budgets.");
        var accepted = new Dictionary<int,Decision>();
        int corrections = 0;
        foreach (var batch in items.Chunk(batchSize))
        {
            var pending = batch;
            string[] problems = [];
            while (pending.Length != 0)
            {
                ct.ThrowIfCancellationRequested();
                var key = AgentOperatingStateKey.Create("decisions:v1", new { scope, batch, pending, corrections });
                bool fresh = false;
                var result = await DurableWorkHandoff.GetOrCreateAsync(key, "work.decisions.v1", async () =>
                {
                    fresh = true;
                    Decision[] answers;
                    try { answers = (await ask(pending, problems, ct)).Decisions ?? []; }
                    catch (AgentModelJsonException e) { return new Snapshot([], [e.Problem]); }
                    var good = new List<Decision>();
                    var errors = new List<string>();
                    foreach (var id in pending)
                    {
                        var replies = answers.Where(d => d != null && d.Item == id).ToArray();
                        if (replies.Length != 1) { errors.Add($"Supply one decision for item {id}."); continue; }
                        var d = replies[0];
                        var error = Check(d);
                        if (error == null) good.Add(d);
                        else errors.Add($"Item {id}: {error}");
                    }
                    return new Snapshot([..good], [..errors]);
                }, context, ct);
                foreach (var d in result.Valid)
                    if (!pending.Contains(d.Item) || Check(d) != null || !accepted.TryAdd(d.Item, d))
                        throw new InvalidOperationException("A checkpoint no longer matches its decision inputs.");
                pending = batch.Where(i => !accepted.ContainsKey(i)).ToArray();
                Activity.Current?.AddEvent(new ActivityEvent("decisions.checked", tags: new()
                {
                    ["decisions.replayed"] = !fresh, ["decisions.retained"] = accepted.Count,
                    ["decisions.remaining"] = items.Count - accepted.Count, ["decisions.corrections"] = corrections
                }));
                problems = result.Problems;
                if (pending.Length != 0 && corrections++ >= correctionLimit)
                    throw new AgentModelJsonException($"Unresolved items {string.Join(", ",pending)}. {string.Join(" ", problems)}");
            }
        }
        return items.Select(i => accepted[i]).ToArray();

        string? Check(Decision d) => string.IsNullOrWhiteSpace(d.Choice) || string.IsNullOrWhiteSpace(d.Reason)
            ? "Choose an available option and explain the judgment." : validate(d);
    }
}

/// <summary>Search only content the current actor has already been authorized to read. Always retain an exact path back to the source.</summary>
public sealed class EvidenceSections
{
    public sealed record Section(int Offset, string Text);
    private readonly string source;
    private readonly Section[] sections;

    public EvidenceSections(string source, int size = 1600)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        if (size is < 128 or > 16384) throw new ArgumentOutOfRangeException(nameof(size));
        var parts = new List<Section>();
        for (int start = 0; start < source.Length;)
        {
            int end = Math.Min(source.Length, start + size);
            if (end < source.Length)
            {
                int split = source.LastIndexOfAny(['\n',' ','\t'], end - 1, end - start);
                if (split > start + size / 2) end = split + 1;
                if (char.IsHighSurrogate(source[end - 1])) end--;
            }
            parts.Add(new(start, source[start..end]));
            start = end;
        }
        sections = parts.ToArray();
    }

    public int Length => source.Length;
    public Section Read(int offset) => sections.FirstOrDefault(s => s.Offset == offset)
        ?? throw new ArgumentOutOfRangeException(nameof(offset));
    public IReadOnlyList<int> Offsets => sections.Select(s => s.Offset).ToArray();
    public IReadOnlyList<Section> Select(string question, int count)
    {
        if (count is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(count));
        var terms = question.Split([' ', '\t', '\n', '\r', ',', '.', ':', '/', '(', ')', '"'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 5).Distinct(StringComparer.OrdinalIgnoreCase).Take(256).ToArray();
        return sections.OrderByDescending(s => terms.Count(t => s.Text.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(s => s.Offset).Take(count).OrderBy(s => s.Offset).ToArray();
    }
}
