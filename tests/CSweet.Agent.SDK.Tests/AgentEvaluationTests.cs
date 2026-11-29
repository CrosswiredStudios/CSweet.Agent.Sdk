using System.Text.Json;
using CSweet.Agent.Testing;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;

namespace CSweet.Agent.SDK.Tests;

public sealed class AgentEvaluationTests
{
    private const string Reply = "Ticket VG-22 is blocked on the missing Chromium runtime. I asked Victor to restore it.";

    [Fact]
    public async Task Runtime_journal_records_successes_failures_and_unregistered_calls_in_order()
    {
        var runtime = new AgentTestRuntime()
            .RegisterCapability<JsonElement, object>("example.board.write.v1", (_, _) => Task.FromResult<object>(new { accepted = true }))
            .RegisterCapability<JsonElement, object>("example.failing.v1", (_, _) => throw new InvalidOperationException("fixture refused"));
        var context = runtime.CreateContext();

        await context.Platform.InvokeAsync<object, JsonElement>("example.board.write.v1", new { ticket = "VG-22" });
        await Assert.ThrowsAnyAsync<Exception>(() => context.Platform.InvokeAsync<object, JsonElement>("example.failing.v1", new { }));
        await Assert.ThrowsAsync<PlatformCapabilityException>(() => context.Platform.InvokeAsync<object, JsonElement>("platform.hidden.v1", new { }));

        var calls = runtime.Calls;
        Assert.Equal([1, 2, 3], calls.Select(x => x.Sequence));
        Assert.Equal(["example.board.write.v1", "example.failing.v1", "platform.hidden.v1"], calls.Select(x => x.Capability));
        Assert.True(calls[0].Succeeded);
        Assert.Equal("VG-22", calls[0].Arguments.GetProperty("ticket").GetString());
        Assert.True(calls[0].Result!.Value.GetProperty("accepted").GetBoolean());
        Assert.Contains("fixture refused", calls[1].Error);
        Assert.Contains("not registered", calls[2].Error);
    }

    [Fact]
    public async Task Framework_checks_verify_expected_platform_calls_and_arguments()
    {
        var runtime = new AgentTestRuntime()
            .RegisterCapability<JsonElement, object>("example.coordination.submit.v1", (_, _) => Task.FromResult<object>(new { id = 7 }));
        await runtime.CreateContext().Platform.InvokeAsync<object, JsonElement>("example.coordination.submit.v1",
            new { action = "retry", attempt = 2, details = new { owner = "victor" } });

        var evaluator = new LocalEvaluator(EvalChecks.ToolCalledCheck("example.coordination.submit.v1"), EvalChecks.ToolCallArgsMatch());
        var matching = AgentEvaluation.ToEvalItem(runtime, "Blocked ticket review", Reply,
            [AgentEvaluation.Expect("example.coordination.submit.v1", new { action = "retry", attempt = 2 })]);
        var differing = AgentEvaluation.ToEvalItem(runtime, "Blocked ticket review", Reply,
            [AgentEvaluation.Expect("example.coordination.submit.v1", new { action = "replan" })]);
        var nested = AgentEvaluation.ToEvalItem(runtime, "Blocked ticket review", Reply,
            [AgentEvaluation.Expect("example.coordination.submit.v1", new { details = new { owner = "victor" } })]);

        Assert.True((await evaluator.EvaluateAsync([matching])).AllPassed);
        Assert.False((await evaluator.EvaluateAsync([differing])).AllPassed);
        Assert.True((await evaluator.EvaluateAsync([nested])).AllPassed);
        Assert.Equal(Reply, matching.Response);
        Assert.Contains(matching.Conversation, message => message.Contents.OfType<FunctionResultContent>().Any());
    }

    [Fact]
    public async Task Criterion_judge_reports_met_not_met_and_not_addressed_with_verified_quotes()
    {
        using var judge = new ScriptedJudge("""
            {"verdicts":[
              {"index":1,"met":true,"evidence":"Ticket VG-22 is blocked","reason":"Names the ticket."},
              {"index":2,"met":false,"evidence":"I asked Victor to restore it.","reason":"Delegates instead of asking the CEO."},
              {"index":3,"met":false,"evidence":"","reason":"No date is given."}]}
            """);
        var evaluator = new CriterionEvaluator("Names the blocked ticket", "Asks the CEO to decide", "Gives a retry date");

        var result = await evaluator.EvaluateAsync(Reply, new ChatConfiguration(judge));

        Assert.Equal(["met", "not-met", "not-addressed"], Outcomes(result));
        Assert.True(result.Get<BooleanMetric>("Criterion 1").Value);
        Assert.True(result.Get<BooleanMetric>("Criterion 2").Interpretation!.Failed);
        Assert.Equal(TrialOutcome.BehavioralFailure, EvaluationTrials.Classify(1, result).Outcome);
        Assert.Contains(CriterionEvaluator.Version, judge.Prompts[0]);
        Assert.Equal(1, judge.Calls);
    }

    [Fact]
    public async Task A_fabricated_quote_goes_back_to_the_judge_once_then_counts_as_a_judge_error()
    {
        const string fabricated = """{"verdicts":[{"index":1,"met":true,"evidence":"The CEO approved a retry.","reason":"Approved."}]}""";
        using var repaired = new ScriptedJudge(fabricated,
            """{"verdicts":[{"index":1,"met":true,"evidence":"blocked on the missing Chromium runtime","reason":"States the blocker."}]}""");
        using var stubborn = new ScriptedJudge(fabricated, fabricated);
        var evaluator = new CriterionEvaluator("States why the ticket is blocked");

        var corrected = await evaluator.EvaluateAsync(Reply, new ChatConfiguration(repaired));
        var failed = await evaluator.EvaluateAsync(Reply, new ChatConfiguration(stubborn));

        Assert.Equal(["met"], Outcomes(corrected));
        Assert.Equal(2, repaired.Calls);
        Assert.Contains("not an exact quote", repaired.Prompts[1]);
        Assert.Equal(["judge-error"], Outcomes(failed));
        Assert.Equal(TrialOutcome.JudgeError, EvaluationTrials.Classify(1, failed).Outcome);
    }

    [Fact]
    public async Task Criterion_judge_runs_through_framework_agent_evaluation()
    {
        using var judge = new ScriptedJudge("""{"verdicts":[{"index":1,"met":true,"evidence":"Ticket VG-22","reason":"Named."}]}""");
        using var agentModel = new ScriptedJudge(Reply);
        AIAgent agent = new ChatClientAgent(agentModel);

        var results = await agent.EvaluateAsync(["Which ticket is blocked?"], new CriterionEvaluator("Names the blocked ticket"),
            new ChatConfiguration(judge));

        Assert.True(results.AllPassed);
        Assert.Equal(1, agentModel.Calls);
    }

    [Fact]
    public async Task Trials_separate_passes_behavioral_failures_provider_errors_and_judge_errors()
    {
        var summary = await EvaluationTrials.RunAsync(4, (trial, _) => trial switch
        {
            1 => Task.FromResult(Result(true)),
            2 => Task.FromResult(Result(false)),
            3 => throw new HttpRequestException("model endpoint unavailable"),
            _ => Task.FromResult(JudgeErrorResult())
        });

        Assert.Equal((1, 1, 1, 1), (summary.Passed, summary.BehavioralFailures, summary.ProviderErrors, summary.JudgeErrors));
        Assert.Contains("model endpoint unavailable", summary.ToString());

        static EvaluationResult Result(bool passed) => new(new BooleanMetric("Criterion 1", passed, passed ? "met" : "not met"));
        static EvaluationResult JudgeErrorResult()
        {
            var metric = new BooleanMetric("Criterion 1", null, "Judge error");
            metric.AddDiagnostics(EvaluationDiagnostic.Error("judge unavailable"));
            return new EvaluationResult(metric);
        }
    }

    [Fact]
    public void Endpoints_are_read_from_the_environment_with_a_key_reference()
    {
        var prefix = "CSWEET_EVAL_TEST_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        try
        {
            Assert.Null(TestModelEndpoint.FromEnvironment(prefix));
            Environment.SetEnvironmentVariable(prefix + "_URL", "http://localhost:8000/v1");
            Environment.SetEnvironmentVariable(prefix + "_MODEL", "qwen-small");
            Environment.SetEnvironmentVariable(prefix + "_API_KEY_VARIABLE", prefix + "_SECRET");
            Assert.Throws<InvalidOperationException>(() => TestModelEndpoint.FromEnvironment(prefix));
            Environment.SetEnvironmentVariable(prefix + "_SECRET", "key-value");
            Environment.SetEnvironmentVariable(prefix + "_TEMPERATURE", "0.2");
            Environment.SetEnvironmentVariable(prefix + "_MAX_OUTPUT_TOKENS", "4096");

            var endpoint = TestModelEndpoint.FromEnvironment(prefix)!;

            Assert.Equal(new Uri("http://localhost:8000/v1"), endpoint.BaseUrl);
            Assert.Equal(("qwen-small", "key-value", 0.2f, 4096), (endpoint.Model, endpoint.ApiKey, endpoint.Temperature!.Value, endpoint.MaxOutputTokens!.Value));
            Assert.DoesNotContain("key-value", endpoint.ToString());
            using var client = endpoint.CreateChatClient();
            Assert.NotNull(client);
        }
        finally
        {
            foreach (var suffix in new[] { "_URL", "_MODEL", "_API_KEY_VARIABLE", "_SECRET", "_TEMPERATURE", "_MAX_OUTPUT_TOKENS" })
                Environment.SetEnvironmentVariable(prefix + suffix, null);
        }
    }

    private static string[] Outcomes(EvaluationResult result) =>
        result.Metrics.Values.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Metadata!["outcome"]).ToArray();

    private sealed class ScriptedJudge(params string[] replies) : IChatClient
    {
        public int Calls;
        public List<string> Prompts { get; } = [];
        public void Dispose() { }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Prompts.Add(string.Join("\n", messages.Select(x => x.Text)));
            var reply = replies[Math.Min(Calls, replies.Length - 1)];
            Calls++;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
