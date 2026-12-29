using System.Text.Json;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Xunit;

namespace CSweet.Agent.SDK.Tests;

[Trait("Category", "AgentHarness")]
public sealed class CooperationTests
{
    private sealed class Requester : CSweetAgentBase
    {
        public override string AgentId => "example.independent";
        public override string Version => "1.0.0";
        protected override async Task<AgentWorkResult> ExecuteCapabilityCoreAsync(
            AgentCapabilityRequest request, AgentRuntimeContext context, CancellationToken token)
        {
            var scope = request.Arguments.Deserialize<TeamRosterV2Request>(JsonSerializerOptions.Web)!;
            var roster = await context.Platform.DiscoverAsync(scope, "consult.review.v2", token);
            var eligible = roster.Where(m => m.Eligible).ToArray();
            if (eligible.Length != 1) return AgentWorkResult.Failure("No unique eligible reviewer.");
            return AgentWorkResult.Success(eligible[0].Member.EmployeeId);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Discovery_requires_an_offer_on_the_current_revision_and_reads_later_pages(bool change)
    {
        var team = Guid.NewGuid();
        var peer = Guid.NewGuid().ToString();
        var scope = new TeamRosterV2Request(team, Guid.NewGuid(), PageSize: 1);
        var reads = 0;
        var runtime = new AgentTestRuntime().RegisterCapability<TeamRosterV2Request,TeamRosterV2Response>(
            PlatformCapabilities.TeamRosterReadV2, (r, _) =>
            {
                reads++;
                Assert.Equal(scope.WorkstreamId, r.WorkstreamId);
                Assert.Equal(scope.TeamId, r.TeamId);
                var employee = new AgentTeammate(r.Page == 1 ? "other" : peer, "Reviewer", "Agent", null, null,
                    "Teammate", "Active")
                {
                    RuntimeEligibility = "Eligible", AgentInstallationId = Guid.NewGuid(),
                    EffectiveCapabilities = ["consult.review.v2"],
                    Offers = [new(r.Page == 1 ? "consult.review.v1" : "consult.review.v2", "Review", "work-item")]
                };
                var page = new AgentTeamContext(team.ToString(), "a", "Team", change && reads > 1 ? 2 : 1,
                    "other", "Reviewer", [employee], [], 2, r.Page == 1);
                return Task.FromResult(new TeamRosterV2Response(page, scope.WorkstreamId));
            });
        var result = await new AgentTestHost(new Requester(), runtime).ExecuteCapabilityAsync("discover", scope);
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(peer, result.Value!.Value.GetString());
        Assert.Equal(change ? 4 : 2, reads);
    }

    [Fact]
    public async Task Falsely_advertised_handler_and_unsupported_input_are_detected()
    {
        var host = new AgentTestHost(new MissingHandler(), new AgentTestRuntime());
        var declaration = JsonSerializer.Deserialize<JsonElement>("""
            {"name":"consult.review.v2","inputSchema":{"type":"object"},"outputSchema":{"type":"object"}}
            """);
        Assert.Equal("value.type", (await CooperationProbe.CheckOfferAsync(host, declaration,
            JsonSerializer.SerializeToElement(1)))!.Code);
        Assert.Equal("offer.handler", (await CooperationProbe.CheckOfferAsync(host, declaration,
            JsonSerializer.SerializeToElement(new { })))!.Code);
    }

    private sealed class MissingHandler : CSweetAgentBase
    {
        public override string AgentId => "example.missing";
        public override string Version => "1.0.0";
    }
}
