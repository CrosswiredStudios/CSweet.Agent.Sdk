using System.Runtime.Loader;
using System.Text.Json;
using CSweet.Agent.SDK;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;
using Xunit;

namespace FirstContact;

[Trait("Category", "AgentHarness")]
public sealed class FirstContactTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("grant_required")]
    [InlineData("runtime_unavailable")]
    public async Task Independent_requester_discovers_only_authorized_offers_and_delivers_the_actual_question(string? gap)
    {
        // Load an independently compiled fixture only in the harness, never in the requester.
        var path = Environment.GetEnvironmentVariable("CSWEET_TEST_SPECIALIST") ??
            throw new InvalidOperationException("Set CSWEET_TEST_SPECIALIST to a generated agent DLL.");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(path));
        var type = assembly.ExportedTypes.Single(t => !t.IsAbstract && typeof(CSweetAgentBase).IsAssignableFrom(t));
        CSweetAgentBase Create() => (CSweetAgentBase)Activator.CreateInstance(type)!;
        var plugin = JsonSerializer.Deserialize<JsonElement>(
            File.ReadAllText(Environment.GetEnvironmentVariable("CSWEET_TEST_MANIFEST")!));
        Assert.Equal(plugin.GetProperty("id").GetString(), Create().AgentId);
        Assert.Equal(plugin.GetProperty("version").GetString(), Create().Version);
        var declaration = plugin.GetProperty("provides").EnumerateArray().First();
        var skill = declaration.GetProperty("name").GetString()!;
        var team = Guid.NewGuid();
        var principal = new AgentCoordinationParticipant(Guid.NewGuid(), Guid.NewGuid(), "Asker", "Consultant");
        var peer = new AgentCoordinationParticipant(Guid.NewGuid(), Guid.NewGuid(), "Observer", "Consultant");
        var question = new Consultation(new(team, Guid.NewGuid(), PageSize: 1), skill,
            "¿Qué información falta para comparar las observaciones?", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var sessionId = Guid.NewGuid();
        var starts = 0;
        var pages = 0;
        var runtime = new AgentTestRuntime()
            .RegisterCapability<TeamRosterV2Request, TeamRosterV2Response>(PlatformCapabilities.TeamRosterReadV2,
                (scope, _) =>
                {
                    pages++;
                    Assert.Equal(team, scope.TeamId);
                    Assert.Equal(question.Scope.WorkstreamId, scope.WorkstreamId);
                    var second = scope.Page == 2;
                    var member = new AgentTeammate(second ? peer.OrganizationUserId.ToString() : Guid.NewGuid().ToString(),
                        "Observer", "Agent", null, null, "Teammate", "Active")
                    {
                        AgentInstallationId = second ? peer.AgentInstallationId : Guid.NewGuid(),
                        RuntimeEligibility = second && gap == "runtime_unavailable" ? "Unavailable" : "Eligible",
                        Offers = [new(second ? skill : skill + ".unsupported", "Observation", "work-item",
                            second && gap == "grant_required" ? gap : null)]
                    };
                    var roster = new AgentTeamContext(team.ToString(), "team", "Team", 1, principal.OrganizationUserId.ToString(),
                        "Asker", [member], [], 2, !second);
                    return Task.FromResult(new TeamRosterV2Response(roster, scope.WorkstreamId));
                })
            .RegisterCapability<StartAgentCoordinationRequest, AgentCoordinationSession>(CommunicationCapabilities.CoordinationStart,
                async (start, ct) =>
                {
                    starts++;
                    Assert.Equal(peer.OrganizationUserId, start.TargetOrganizationUserId);
                    Assert.Equal(question.Question, start.InitialMessage);
                    Assert.Equal(question.Message, start.SourceMessageId);
                    var now = DateTimeOffset.UtcNow;
                    AgentCoordinationTurn[] transcript = [new(start.SourceMessageId, 1, principal.OrganizationUserId,
                        AgentCoordinationDispositions.Continue, start.InitialMessage, now)];
                    var turn = new AgentCoordinationTurnRequest(sessionId, 1, 2, start.Subject, start.Objective,
                        start.SuccessCriteria, peer, principal, false, transcript);
                    var reply = await CooperationProbe.ReplayTurnAsync(Create, turn, token: ct);
                    Assert.Equal(AgentCoordinationDispositions.Continue, reply.Disposition);
                    Assert.Contains(skill, reply.Content);
                    return new AgentCoordinationSession(sessionId, Guid.NewGuid(), start.SourceConversationId,
                        start.SourceChatTurnId, start.SourceMessageId, principal, peer, start.Subject, start.Objective,
                        start.SuccessCriteria, "Active", 1, 2, peer.OrganizationUserId, false, null, now, now, transcript);
                });
        var result = await new AgentTestHost(new Requester(), runtime, installationId: principal.AgentInstallationId.ToString())
            .ExecuteCapabilityAsync("example.consult.v1", question);
        Assert.Equal(2, pages);
        if (gap != null)
        {
            Assert.False(result.Succeeded);
            Assert.Contains(gap, result.Error);
            Assert.Equal(0, starts);
            return;
        }
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(sessionId, result.Value!.Value.GetGuid());
        Assert.Equal(1, starts);
    }
}
