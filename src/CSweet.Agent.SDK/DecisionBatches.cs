using System.Diagnostics;
using System.Text.Json.Serialization;

namespace CSweet.Agent.SDK;

/// <summary>Resolve a set of independently checkable choices. No draft is a command receipt.</summary>
public static class DecisionBatches
{
    public sealed record Decision([property: JsonRequired] int Item, string Choice, string Reason);
    public sealed record Answer(Decision[] Decisions);
    private sealed record Snapshot(Decision[] Valid, string[] Problems);

    /// <summary>Use stable item numbers. Bind each to exactly the sources, options and validator version it depends on.</summary>
    public sealed record Input(int Item, string Binding);
    private sealed record Part(Input Source, Decision? Choice, string? Problem);
    private sealed record Journal(Guid Writer, int Spent, int Limit, Part[] Parts);

    /// <summary>Bind scope to all authoritative inputs and the validator version. Keep item numbers stable across repairs.</summary>
    public static Task<IReadOnlyList<Decision>> ResolveAsync(string scope, IReadOnlyList<int> items,
        int batchSize, Func<IReadOnlyList<int>, IReadOnlyList<string>, CancellationToken, Task<Answer>> ask,
        Func<Decision,string?> validate, AgentRuntimeContext context, CancellationToken ct,
        int correctionLimit = 2) =>
        ResolveCoreAsync(scope, items.Select(i => new Input(i, scope)).ToArray(), batchSize, ask, validate, context, ct, correctionLimit, true);

    /// <summary>
    /// Keep occurrence stable at the accountable owner across collaborator and batch changes.
    /// A changed input requires a fresh judgment. It cannot replenish the shared correction allowance.
    /// The returned decisions are provisional. Recheck the combined result and current authority before submission.
    /// </summary>
    public static Task<IReadOnlyList<Decision>> ResolveBoundAsync(string occurrence, IReadOnlyList<Input> inputs,
        int batchSize, Func<IReadOnlyList<int>, IReadOnlyList<string>, CancellationToken, Task<Answer>> ask,
        Func<Decision,string?> validate, AgentRuntimeContext context, CancellationToken ct,
        int correctionLimit = 2) =>
        ResolveCoreAsync(occurrence, inputs, batchSize, ask, validate, context, ct, correctionLimit, false);

    private static async Task<IReadOnlyList<Decision>> ResolveCoreAsync(string scope, IReadOnlyList<Input> inputs,
        int batchSize, Func<IReadOnlyList<int>, IReadOnlyList<string>, CancellationToken, Task<Answer>> ask,
        Func<Decision,string?> validate, AgentRuntimeContext context, CancellationToken ct,
        int correctionLimit, bool legacy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        if (batchSize is < 1 or > 32 || correctionLimit is < 0 or > 5 ||
            inputs.Any(i => i.Item < 0 || string.IsNullOrWhiteSpace(i.Binding)) ||
            inputs.DistinctBy(i => i.Item).Count() != inputs.Count)
            throw new ArgumentException("Supply unique item numbers, input bindings and bounded batch and correction budgets.");
        var key = AgentOperatingStateKey.Create("decisions:v2", new { scope });
        var prior = (await context.Platform.ReadOperatingStateAsync<Journal>(key, ct))?.Payload;
        var parts = prior?.Parts.ToDictionary(p => p.Source.Item) ?? [];
        int corrections = prior?.Spent ?? 0;
        var limit = Math.Min(prior?.Limit ?? correctionLimit, correctionLimit);
        var sources = inputs.ToDictionary(i => i.Item);
        foreach (var input in inputs)
        {
            if (!parts.TryGetValue(input.Item, out var part)) continue;
            if (part.Source != input)
            {
                // A changed basis invalidates a good decision. A pending repair is still a
                // repair even when the author has submitted a different candidate.
                if (part.Choice != null) parts.Remove(input.Item);
                else parts[input.Item] = new(input, null, $"Item {input.Item}: review the changed input. Prior problem: {part.Problem}");
            }
            else if (part.Choice != null && Check(part.Choice) is { } error)
                parts[input.Item] = new(input, null, $"Item {input.Item}: {error}");
        }

        async Task Save()
        {
            var next = new Journal(Guid.NewGuid(), corrections, limit, [..parts.Values]);
            await DurableAgentState.UpdateAsync<Journal>(context.Platform, key, "work.decisions.v2", 1,
                current => current?.Writer == prior?.Writer ? next :
                    throw new InvalidOperationException("Concurrent decision update. Reload current progress."), ct);
            prior = next;
        }

        foreach (var batch in inputs.Select(i => i.Item).Chunk(batchSize))
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var pending = batch.Where(i => parts.GetValueOrDefault(i)?.Choice == null).ToArray();
                if (pending.Length == 0) break;
                var problems = pending.Where(parts.ContainsKey).Select(i => parts[i].Problem!).Distinct().ToArray();
                if (problems.Length > 0 && corrections >= limit)
                {
                    var gap = $"Unresolved items {string.Join(", ", pending)}. {string.Join(" ", problems)}";
                    throw new AgentModelJsonException($"Correction allowance exhausted. Return to the authorized owner. {gap}",
                        gap, corrections + 1);
                }
                if (problems.Length > 0) corrections++;
                // Resume original immutable v1 snapshots before reserving any new calls.
                if (legacy && prior == null)
                {
                    var old = AgentOperatingStateKey.Create("decisions:v1", new { scope, batch, pending, corrections });
                    if ((await context.Platform.ReadOperatingStateAsync<Snapshot>(old, ct))?.Payload is { } snapshot)
                    {
                        foreach (var i in pending)
                        {
                            var d = snapshot.Valid.SingleOrDefault(d => d.Item == i);
                            if (d != null && Check(d) != null) throw new InvalidOperationException("Stale decision checkpoint.");
                            parts[i] = new(sources[i], d, d == null ? string.Join(" ", snapshot.Problems) : null);
                        }
                        continue;
                    }
                }
                foreach (var i in pending)
                    parts.TryAdd(i, new(sources[i], null, $"Item {i}: prior call interrupted. Supply one decision."));
                await Save();
                Decision[] answers;
                string? failure = null;
                try { answers = (await ask(pending, problems, ct)).Decisions ?? []; }
                catch (AgentModelJsonException e) { answers = []; failure = e.Problem; }
                foreach (var i in pending)
                {
                    var replies = answers.Where(d => d != null && d.Item == i).ToArray();
                    string? error = failure ?? (replies.Length == 1 ? Check(replies[0]) :
                        $"Received {replies.Length} decisions. Supply exactly one choice for the requested reference.");
                    parts[i] = error == null ? new(sources[i], replies[0], null) : new(sources[i], null, $"Item {i}: {error}");
                }
                await Save();
                var retained = inputs.Count(i => parts.GetValueOrDefault(i.Item)?.Choice != null);
                Activity.Current?.AddEvent(new ActivityEvent("decisions.checked", tags: new()
                {
                    ["decisions.retained"] = retained, ["decisions.remaining"] = inputs.Count - retained,
                    ["decisions.corrections"] = corrections
                }));
            }
        }
        return inputs.Select(i => parts[i.Item].Choice!).ToArray();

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
