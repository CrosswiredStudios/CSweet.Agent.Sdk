using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

public static partial class AgentModelJson
{
    private sealed record Assessment<T>(int Attempts, Guid Writer, T? Accepted) where T : class;
    private static readonly SemaphoreSlim[] AssessmentLocks = Enumerable.Range(0, 64)
        .Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    /// <summary>
    /// Reuse one validated judgment for the same immutable evidence and criteria. Bind scope to the
    /// assignment and validator version. Supply text-only messages without mutable report drafts.
    /// The result is not an authorization or a receipt for a downstream effect.
    /// </summary>
    public static async Task<T> AssessOnceAsync<T>(string scope, IChatClient client, IReadOnlyList<ChatMessage> messages,
        AgentModelJsonRequest<T> request, AgentRuntimeContext context, CancellationToken cancellationToken) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        if (messages.Any(m => m.Contents.Any(c => c is not TextContent)))
            throw new ArgumentException("Use text and bound evidence references for a retained assessment.", nameof(messages));
        var key = AgentOperatingStateKey.Create("assessment:v1", new
        {
            scope, request.Operation, request.Schema, type = typeof(T).FullName,
            input = messages.Select(m => new { role = m.Role.Value, m.Text })
        });
        const string schema = "work.assessment.v1";
        var gate = AssessmentLocks[(uint)StringComparer.Ordinal.GetHashCode(key) % AssessmentLocks.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            var prior = await context.Platform.ReadOperatingStateAsync<Assessment<T>>(key, cancellationToken);
            if (prior is not null && (prior.SchemaId != schema || prior.SchemaVersion != 1 || prior.Payload.Attempts < 1))
                throw new InvalidOperationException("Invalid retained assessment.");
            if (prior?.Payload.Accepted is { } valid)
                return request.Normalize is null ? valid : request.Normalize(valid);
            var used = prior?.Payload.Attempts ?? 0;
            if (used > request.CorrectionLimit)
                throw new AgentModelJsonException("The assessment allowance for this evidence is exhausted.");
            var writer = Guid.NewGuid();
            // Reserve before dispatch. An interrupted or uncertain request consumes a slot even after restart.
            async Task Reserve(int index)
            {
                await DurableAgentState.UpdateAsync<Assessment<T>>(context.Platform, key, schema, 1, current =>
                    (current?.Attempts ?? 0) == index && current?.Accepted is null
                        ? new(index + 1, writer, null)
                        : throw new InvalidOperationException("The evidence assessment changed. Read the current result."),
                    cancellationToken);
            }

            var verdict = await ReadCoreAsync(client, messages, request, used, Reserve, cancellationToken);
            var result = await DurableAgentState.UpdateAsync<Assessment<T>>(context.Platform, key, schema, 1, current =>
                current?.Writer == writer && current.Accepted is null
                    ? current with { Accepted = verdict }
                    : throw new InvalidOperationException("The evidence assessment changed before completion."),
                cancellationToken);
            return result.Payload.Accepted!;
        }
        finally { gate.Release(); }
    }
}
