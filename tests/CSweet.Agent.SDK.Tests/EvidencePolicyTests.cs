using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK.Tests;

public sealed class EvidencePolicyTests
{
    private const string Journey = "From a new session, sign in, observe the confirmation instructions before confirming, then return to the list in order.";
    private const string Spliced = "Independent run A signed in and returned to the list. Author fixture B injected a confirmed account directly. No prompt captured.";
    private const string Complete = "Single independent run from new session: sign in, saw 'Confirm to continue', clicked Confirm, observed list.";

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    public async Task Journeys_need_both_independent_observations_and_supported_order(bool supported, bool observed, int gaps)
    {
        using var client = new BranchDiffTechnicalReviewTests.Client((_, _) =>
            JsonSerializer.Serialize(new { assessments = new[] { new { supported, requiresJourney = true, reason = "Evidence assessment" } } }));
        var runs = new Dictionary<int,string>();
        if (observed) runs.Add(0, supported ? Complete : Spliced);
        var errors = await QualityEvidenceReview.GapsAsync(client, [Journey], "Passed", "Author run", default, runs);
        Assert.Equal(gaps, errors.Count);
    }

    [LocalFact, Trait("Category", "LocalInference")]
    public async Task Focused_checks_can_use_direct_measurements_but_never_infer_them_from_a_visible_page()
    {
        using var client = new Inference();
        foreach (var measured in new[] { false, true })
        {
            var evidence = Complete + (measured ? " Network recorder counted 0 external media requests throughout this session." : "");
            var errors = await QualityEvidenceReview.GapsAsync(client,
                ["The session makes zero external media requests.", Journey], "Proposed pass",
                "List visible.", default, new Dictionary<int,string> { [1] = evidence });
            if (measured) Assert.Empty(errors);
            else Assert.Contains(errors, e => e.StartsWith("Criterion 1", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Scope_does_not_erase_a_confirmed_defect_or_grant_manager_authority()
    {
        var proposal = new BranchDiffTechnicalReview.Decision("candidate", "target", true, "Passed", [])
            { Advisories = ["Duplicate charge on ordinary checkout."] };
        // First live response incorrectly treated separate ownership as optional.
        const string bad = """
            {"reviews":[{"action":"optional","reason":"Duplicate charge is a separate existing defect outside the current typography ticket; no owner or disposition recorded, so it should be tracked separately rather than blocking the typography change.","criterionNumber":null,"check":null}]}
            """;
        var attempts = 0;
        using var client = new BranchDiffTechnicalReviewTests.Client((_, _) => ++attempts == 1 ? bad :
            JsonSerializer.Serialize(new { reviews = new[] { new { confirmedDefect = true, withinScope = false,
                unresolvedContradiction = false, separatelyAssigned = attempts != 3, reason = "Separate issue." } } }));
        var held = await BranchDiffTechnicalReview.ReviewAdvisoriesAsync(proposal, "No direction.", false, client, default);
        Assert.Equal(3, attempts);
        Assert.True(held.Approved);
        Assert.Empty(held.OwnerFindings);
        Assert.Contains("Separate issue.", Assert.Single(held.SeparateFindings));
        var assigned = await BranchDiffTechnicalReview.ReviewAdvisoriesAsync(proposal, "Manager assigned the separate defect.",
            false, client, default, hasManagerDirection: true);
        Assert.True(assigned.Approved);
        Assert.Empty(assigned.SeparateFindings);
        Assert.Single(assigned.Advisories);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unrelated_observation_preserves_the_in_scope_repair_or_measurement(bool contradiction)
    {
        var proposal = new BranchDiffTechnicalReview.Decision("source", "target", true, "Checked", [])
        {
            Advisories = ["Initial counter unclear", "Displayed balance is stale"],
            Criteria = [new("Show the updated balance", true, "Refund succeeded", [0])]
        };
        using var client = new BranchDiffTechnicalReviewTests.Client((_, _) => JsonSerializer.Serialize(new
        {
            reviews = new object[]
            {
                new { confirmedDefect = false, withinScope = false, unresolvedContradiction = true,
                    reason = "No required observation depends on the initial count." },
                new { confirmedDefect = !contradiction, withinScope = true, unresolvedContradiction = contradiction,
                    criterionNumber = 1, check = "Measure displayed balance immediately after refund.",
                    reason = "Displayed balance diverges from the account." }
            }
        }));
        var result = await BranchDiffTechnicalReview.ReviewAdvisoriesAsync(proposal, "Source", false, client, default);
        Assert.False(result.Approved);
        Assert.False(Assert.Single(result.Criteria).Satisfied);
        Assert.Contains("counter", Assert.Single(result.SeparateFindings));
        Assert.Contains("balance", Assert.Single(result.Findings));
        Assert.Equal(contradiction, result.VerificationRequest != null);
        Assert.Empty(result.OwnerFindings);
    }

    [LocalFact, Trait("Category","LocalInference")]
    public async Task Live_review_challenges_stitched_steps_and_visible_state_contradictions()
    {
        using var client = new Inference();
        foreach (var evidence in new[] { Spliced, Complete })
        {
            var gaps = await QualityEvidenceReview.GapsAsync(client, [Journey], "Passed", evidence, default,
                new Dictionary<int,string> { [0] = evidence });
            Assert.Equal(evidence == Spliced, gaps.Count > 0);
        }

        var missing = await QualityEvidenceReview.GapsAsync(client,
            ["The published verification command runs on a clean checkout.", "The shared size change preserves the existing maximum display."],
            "Both passed in the author's workspace.",
            "On a clean checkout the verification command imports an untracked helper and requires dist without a build step. The maximum display consumer was never checked after the size changed.", default);
        Assert.Equal(2, missing.Count);

        var decision = new BranchDiffTechnicalReview.Decision("candidate", "target", true, "Passed", [])
        {
            Advisories = ["Current balance is 0 but displayed balance is 10. Probably refreshes next frame."],
            Criteria = [new("The visible balance must match the account after a refund.", true, "Author checks passed.", [0])]
        };
        var reviewed = await BranchDiffTechnicalReview.ReviewAdvisoriesAsync(decision,
            "Refund recorded balance=0, visibleBalance=10. Only snapshot is at trigger time. No next-frame sample.", false, client, default);
        Assert.False(reviewed.Approved);
        Assert.Empty(reviewed.OwnerFindings);
        Assert.NotNull(reviewed.VerificationRequest);
        Assert.NotEmpty(reviewed.Findings);
        var separate = decision with
        {
            Advisories = ["Confirmed: a duplicate charge occurs on ordinary checkout. This is an existing defect outside the current typography ticket."],
            Criteria = [new("Update the receipt font.", true, "Receipt renders in the required font.", [0])]
        };
        var held = await BranchDiffTechnicalReview.ReviewAdvisoriesAsync(separate,
            "Normal checkout sent two charges. Reproduced twice. No owner or disposition recorded.", false, client, default);
        Assert.True(held.Approved && held.SeparateFindings.Count == 1 && held.OwnerFindings.Count == 0, JsonSerializer.Serialize(held));
    }

    internal sealed class LocalFactAttribute : FactAttribute
    {
        public LocalFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CSWEET_REVIEW_MODEL_URL")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CSWEET_REVIEW_MODEL")))
                Skip = "Configure the local review model for live evidence judgments.";
        }
    }

    internal sealed class Inference : IChatClient
    {
        // A series of independent local-server judgments must not inherit a connection
        // the server retired during the previous generation. Do not replay failed posts.
        private readonly HttpClient http = new(new SocketsHttpHandler {
            PooledConnectionLifetime = TimeSpan.Zero, AllowAutoRedirect = false
        }) { Timeout = TimeSpan.FromMinutes(3) };
        public void Dispose() => http.Dispose();
        public object? GetService(Type type, object? key = null) => null;
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var endpoint = Environment.GetEnvironmentVariable("CSWEET_REVIEW_MODEL_URL")!.TrimEnd('/') + "/chat/completions";
            using var response = await http.PostAsJsonAsync(endpoint, new {
                model = Environment.GetEnvironmentVariable("CSWEET_REVIEW_MODEL"), temperature = 0, max_tokens = 4096,
                messages = messages.Select(m => new { role = m.Role.Value, content = m.Text }),
                response_format = options?.ResponseFormat is ChatResponseFormatJson format && format.Schema is { } schema
                    ? (object)new { type = "json_schema", json_schema = new { name = "assessment",
                    schema } } : new { type = "json_object" }
            }, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var choice = json.GetProperty("choices")[0];
            long? Count(string key) => json.TryGetProperty("usage", out var usage) &&
                usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty(key,out var n) &&
                n.ValueKind == JsonValueKind.Number && n.TryGetInt64(out var count) ? count : null;
            return new ChatResponse(new ChatMessage(ChatRole.Assistant,
                choice.GetProperty("message").GetProperty("content").GetString()!)) {
                ModelId = Environment.GetEnvironmentVariable("CSWEET_REVIEW_MODEL"),
                Usage = new() { InputTokenCount = Count("prompt_tokens"), OutputTokenCount = Count("completion_tokens") },
                FinishReason = choice.TryGetProperty("finish_reason",out var finish) && finish.GetString() is string reason
                    ? new ChatFinishReason(reason) : null
            };
        }
    }
}
