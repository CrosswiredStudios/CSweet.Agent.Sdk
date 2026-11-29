using System.Globalization;
using System.Text;
using System.Text.Json;
using CSweet.Agent.SDK;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;

namespace CSweet.Agent.Testing;

/// <summary>
/// Judges a reply against plain-language criteria with a separately configured judge model. Use it directly as an
/// <see cref="IEvaluator"/>, or pass it to the Microsoft Agent Framework <c>AgentEvaluationExtensions.EvaluateAsync</c>
/// overloads that take an <see cref="IEvaluator"/> and a <see cref="ChatConfiguration"/>.
/// </summary>
/// <remarks>
/// <para>For each criterion the judge must quote the reply. A quote that is not in the reply goes back to the judge
/// once with the exact problem, using <see cref="AgentModelJson"/>. A judge that still fabricates evidence is reported
/// as a judge error, not as a pass or a behavioral failure.</para>
/// <para>Each criterion becomes one <see cref="BooleanMetric"/> named <c>Criterion 1</c>, <c>Criterion 2</c> and so on,
/// with metadata <c>outcome</c> (<c>met</c>, <c>not-met</c>, <c>not-addressed</c> or <c>judge-error</c>),
/// <c>criterion</c> and <c>evidence</c>. A reply that says nothing about a criterion is <c>not-addressed</c>.</para>
/// <para>The judge prompt carries <see cref="Version"/>. With Microsoft.Extensions.AI.Evaluation.Reporting response
/// caching, a cached verdict is reused only while the reply, criteria, context, evaluator version and judge settings
/// are unchanged.</para>
/// <para>Judge requests use prompt-only JSON, with no <c>response_format</c>, so any OpenAI-compatible provider can
/// judge, including providers that reject JSON schemas.</para>
/// </remarks>
public sealed class CriterionEvaluator : IEvaluator
{
    /// <summary>Changes whenever the judge prompt or verdict rules change, so cached verdicts are not reused.</summary>
    public const string Version = "criterion-judge.v1";

    private const string Instructions = """
        You are a strict test judge (criterion-judge.v1). Decide whether a reply meets each numbered criterion.
        Judge only the reply text. Context, when given, explains the situation but is not part of the reply.
        For every criterion return:
        - index: the criterion number
        - met: true or false
        - evidence: an exact quote copied from the reply that shows the criterion is met or violated, or "" when the
          reply says nothing about it
        - reason: one sentence
        Return only json with this shape:
        {"verdicts":[{"index":1,"met":true,"evidence":"...","reason":"..."}]}
        """;

    private readonly IReadOnlyList<string> _criteria;

    /// <summary>Creates an evaluator for criteria written as plain sentences, such as "Names the blocked ticket".</summary>
    public CriterionEvaluator(params string[] criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (criteria.Length == 0) throw new ArgumentException("At least one criterion is required.", nameof(criteria));
        if (criteria.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Criteria must not be blank.", nameof(criteria));
        _criteria = criteria.Select(x => x.Trim()).ToArray();
        EvaluationMetricNames = Enumerable.Range(1, _criteria.Count).Select(MetricName).ToArray();
    }

    /// <summary>Corrections allowed after the judge's first reply. Default 1.</summary>
    public int CorrectionLimit { get; init; } = 1;

    /// <summary>Output budget for each judge call. Default 2,048 tokens.</summary>
    public int MaxOutputTokens { get; init; } = 2048;

    /// <inheritdoc />
    public IReadOnlyCollection<string> EvaluationMetricNames { get; }

    /// <summary>The metric name for a 1-based criterion number.</summary>
    public static string MetricName(int criterion) => "Criterion " + criterion.ToString(CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public async ValueTask<EvaluationResult> EvaluateAsync(IEnumerable<ChatMessage> messages, ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null, IEnumerable<EvaluationContext>? additionalContext = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modelResponse);
        var reply = modelResponse.Text ?? "";
        if (chatConfiguration?.ChatClient is not { } judge)
            return JudgeError("No judge model is configured. Pass a ChatConfiguration whose client is the judge.");
        var context = string.Join("\n\n", (additionalContext ?? []).Select(x =>
            x.Name + ": " + string.Concat(x.Contents.OfType<TextContent>().Select(t => t.Text))));
        var request = JsonSerializer.Serialize(new
        {
            criteria = _criteria.Select((text, index) => new { index = index + 1, text }),
            context = string.IsNullOrWhiteSpace(context) ? null : context,
            reply
        });
        var normalizedReply = Normalize(reply);
        Verdicts verdicts;
        try
        {
            verdicts = await AgentModelJson.ReadAsync(judge,
                [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, request)],
                new AgentModelJsonRequest<Verdicts>("criterion verdicts")
                {
                    CorrectionLimit = CorrectionLimit,
                    Options = new ChatOptions { MaxOutputTokens = MaxOutputTokens },
                    Normalize = value => Check(value, normalizedReply)
                }, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            return JudgeError(error.Message);
        }

        var metrics = new List<EvaluationMetric>();
        foreach (var verdict in verdicts.Items!.OrderBy(x => x.Index))
        {
            var index = verdict.Index!.Value;
            var evidence = verdict.Evidence?.Trim() ?? "";
            var outcome = verdict.Met == true ? "met" : evidence.Length == 0 ? "not-addressed" : "not-met";
            var reason = outcome switch
            {
                "met" => $"Met: {verdict.Reason} Evidence: \"{evidence}\"",
                "not-addressed" => $"Not addressed: the reply says nothing about this. {verdict.Reason}",
                _ => $"Not met: {verdict.Reason} Evidence: \"{evidence}\""
            };
            var metric = new BooleanMetric(MetricName(index), verdict.Met == true, reason)
            {
                Interpretation = new EvaluationMetricInterpretation(
                    verdict.Met == true ? EvaluationRating.Good : EvaluationRating.Unacceptable, verdict.Met != true, reason)
            };
            metric.AddOrUpdateMetadata(new Dictionary<string, string>
            {
                ["outcome"] = outcome, ["criterion"] = _criteria[index - 1], ["evidence"] = evidence,
                ["evaluator"] = Version
            });
            metrics.Add(metric);
        }
        return new EvaluationResult(metrics);
    }

    // Problems thrown here go back to the judge verbatim for one correction.
    private Verdicts Check(Verdicts value, string normalizedReply)
    {
        var problems = new List<string>();
        var items = value.Items ?? [];
        for (var index = 1; index <= _criteria.Count; index++)
        {
            var matches = items.Where(x => x?.Index == index).ToList();
            if (matches.Count != 1) { problems.Add($"criterion {index} needs exactly one verdict"); continue; }
            var verdict = matches[0];
            if (verdict.Met is null) problems.Add($"criterion {index} needs met true or false");
            var evidence = verdict.Evidence?.Trim() ?? "";
            if (verdict.Met == true && evidence.Length == 0)
                problems.Add($"criterion {index} is marked met without evidence; quote the reply");
            else if (evidence.Length > 0 && !normalizedReply.Contains(Normalize(evidence), StringComparison.Ordinal))
                problems.Add($"criterion {index} evidence is not an exact quote from the reply");
        }
        if (items.Any(x => x?.Index is null or < 1 || x.Index > _criteria.Count))
            problems.Add($"verdicts must use criterion numbers 1 to {_criteria.Count}");
        if (problems.Count > 0) throw new AgentModelJsonException(string.Join("; ", problems));
        return value;
    }

    private EvaluationResult JudgeError(string problem)
    {
        var metrics = new List<EvaluationMetric>();
        for (var index = 1; index <= _criteria.Count; index++)
        {
            var reason = "Judge error: " + problem;
            var metric = new BooleanMetric(MetricName(index), null, reason)
            {
                Interpretation = new EvaluationMetricInterpretation(EvaluationRating.Inconclusive, true, reason)
            };
            metric.AddDiagnostics(EvaluationDiagnostic.Error(reason));
            metric.AddOrUpdateMetadata(new Dictionary<string, string>
            {
                ["outcome"] = "judge-error", ["criterion"] = _criteria[index - 1], ["evidence"] = "", ["evaluator"] = Version
            });
            metrics.Add(metric);
        }
        return new EvaluationResult(metrics);
    }

    // Quotes are compared ignoring case, runs of whitespace and typographic quote characters.
    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text)
        {
            var c = character switch { '‘' or '’' => '\'', '“' or '”' => '"', _ => character };
            if (char.IsWhiteSpace(c)) { space = builder.Length > 0; continue; }
            if (space) builder.Append(' ');
            space = false;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }

    private sealed record Verdicts([property: System.Text.Json.Serialization.JsonPropertyName("verdicts")] List<Verdict>? Items);

    private sealed record Verdict(int? Index, bool? Met, string? Evidence, string? Reason);
}
