namespace CSweet.Agent.SDK;

/// <summary>A check made by this worker, separate from any product verdict or permission.</summary>
public sealed record RuntimeCheck(string Specialization, bool Available);

/// <summary>One observation from a current runtime in the authorized team roster.</summary>
public sealed record RuntimeObservation(string Specialization, bool Available, long Revision, DateTimeOffset ObservedAt);

/// <summary>Report bounded local self-checks. The broker verifies the active runtime and filters by manifest.</summary>
public sealed record RuntimeChecks(Guid RuntimeId, IReadOnlyList<RuntimeCheck> Checks)
{
    public const string StateKey = "runtime-checks:v1";
    public const string Schema = "work.runtime-checks.v1";

    public bool Matches(Guid runtime) =>
        runtime != Guid.Empty && RuntimeId == runtime && Checks is { Count: > 0 and <= 16 } &&
        Checks.All(c => c?.Specialization is { Length: > 0 and <= 128 } key &&
            key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.')) &&
        Checks.Select(c => c.Specialization).Distinct(StringComparer.Ordinal).Count() == Checks.Count;

    public static async Task PublishAsync(AgentActivationContext activation, IReadOnlyList<RuntimeCheck> checks,
        AgentRuntimeContext context, CancellationToken cancellationToken)
    {
        var snapshot = new RuntimeChecks(Guid.Parse(activation.RuntimeInstanceId), checks.ToArray());
        if (!snapshot.Matches(snapshot.RuntimeId)) throw new ArgumentException("Invalid worker checks.", nameof(checks));
        await DurableAgentState.UpdateAsync<RuntimeChecks>(context.Platform, StateKey, Schema, 1,
            _ => snapshot, cancellationToken);
    }
}
