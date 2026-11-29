using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI.Evaluation;

namespace CSweet.Agent.Testing;

/// <summary>How one live trial ended.</summary>
public enum TrialOutcome
{
    /// <summary>Every metric passed.</summary>
    Passed,
    /// <summary>The agent ran and at least one metric failed: the behavior is wrong.</summary>
    BehavioralFailure,
    /// <summary>The model under test or the scenario threw before an evaluation was produced.</summary>
    ProviderError,
    /// <summary>The judge could not produce a verified verdict.</summary>
    JudgeError
}

/// <summary>One trial's outcome, its evaluation when there is one, and the error or failure reasons.</summary>
public sealed record TrialResult(int Trial, TrialOutcome Outcome, EvaluationResult? Evaluation, string? Detail);

/// <summary>The outcomes of repeated live trials of one scenario.</summary>
public sealed record TrialSummary(IReadOnlyList<TrialResult> Trials)
{
    public int Passed => Count(TrialOutcome.Passed);
    public int BehavioralFailures => Count(TrialOutcome.BehavioralFailure);
    public int ProviderErrors => Count(TrialOutcome.ProviderError);
    public int JudgeErrors => Count(TrialOutcome.JudgeError);

    private int Count(TrialOutcome outcome) => Trials.Count(x => x.Outcome == outcome);

    /// <summary>A short report with counts and the detail of every trial that did not pass.</summary>
    public override string ToString()
    {
        var report = new StringBuilder(string.Create(CultureInfo.InvariantCulture,
            $"{Passed}/{Trials.Count} passed; {BehavioralFailures} behavioral failures, {ProviderErrors} provider errors, {JudgeErrors} judge errors."));
        foreach (var trial in Trials.Where(x => x.Outcome != TrialOutcome.Passed))
            report.Append(CultureInfo.InvariantCulture, $"\nTrial {trial.Trial}: {trial.Outcome}: {trial.Detail}");
        return report.ToString();
    }
}

/// <summary>
/// Runs a live-model scenario several times from fresh state and separates real behavioral failures from provider and
/// judge problems. Live models vary between runs, so one pass proves little. Use one trial by default and repeat
/// explicitly when measuring a model.
/// </summary>
public static class EvaluationTrials
{
    /// <param name="count">Trials to run, 1 to 100.</param>
    /// <param name="trial">Runs one trial from fresh state and evaluates it. It receives the 1-based trial number.</param>
    /// <param name="cancellationToken">Stops between and during trials.</param>
    public static async Task<TrialSummary> RunAsync(int count,
        Func<int, CancellationToken, Task<EvaluationResult>> trial, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 100);
        ArgumentNullException.ThrowIfNull(trial);
        var results = new List<TrialResult>(count);
        for (var number = 1; number <= count; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EvaluationResult evaluation;
            try { evaluation = await trial(number, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                results.Add(new(number, TrialOutcome.ProviderError, null, error.GetType().Name + ": " + error.Message));
                continue;
            }
            results.Add(Classify(number, evaluation));
        }
        return new TrialSummary(results);
    }

    /// <summary>Classifies one evaluation: judge errors first, then failed metrics.</summary>
    public static TrialResult Classify(int trial, EvaluationResult evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var metrics = evaluation.Metrics.Values.ToList();
        var judgeErrors = metrics.Where(x => x.ContainsDiagnostics(d => d.Severity == EvaluationDiagnosticSeverity.Error)).ToList();
        if (judgeErrors.Count > 0)
            return new(trial, TrialOutcome.JudgeError, evaluation, string.Join("; ", judgeErrors.Select(x => x.Name + ": " + x.Reason)));
        var failed = metrics.Where(Failed).ToList();
        return failed.Count == 0
            ? new(trial, TrialOutcome.Passed, evaluation, null)
            : new(trial, TrialOutcome.BehavioralFailure, evaluation, string.Join("; ", failed.Select(x => x.Name + ": " + x.Reason)));
    }

    // Same rule as Microsoft Agent Framework's AgentEvaluationResults: a failed interpretation or a false boolean fails.
    private static bool Failed(EvaluationMetric metric) =>
        metric.Interpretation?.Failed == true || metric is BooleanMetric { Value: false };
}
