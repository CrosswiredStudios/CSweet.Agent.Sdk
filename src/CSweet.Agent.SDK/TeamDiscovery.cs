using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>A versioned offer as seen on the caller's authorized roster. It conveys no execution rights.</summary>
public sealed record TeamOffer(string Capability, string Purpose, string Replay, string? Gap = null);

public sealed record TeamCandidate(AgentTeammate Member, TeamOffer? Offer, string? Gap)
{
    public bool Eligible => Gap is null;
}

public static class TeamDiscovery
{
    public static TeamCandidate Assess(AgentTeammate member, string capability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        var match = member.Offers?.FirstOrDefault(o => o.Capability == capability);
        var reason = member.RelationshipToCaller == "Self" ? "self" :
            member.AgentInstallationId == null ? "no_installation" :
            member.Offers == null ? "legacy_roster" :
            match == null ? "capability_or_version_missing" :
            match.Gap != null ? match.Gap :
            member.RuntimeEligibility != "Eligible" ? "runtime_unavailable" :
            !member.IsAvailable ? "outside_assignment" : null;
        return new(member, match, reason);
    }

    /// <summary>Read every page from one authorized roster revision, including unavailable peers and their gaps.</summary>
    public static async Task<IReadOnlyList<TeamCandidate>> DiscoverAsync(this PlatformCapabilityClient platform,
        TeamRosterV2Request scope, string capability, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        if (scope.PageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(scope));
        for (var pass = 0; pass < 2; pass++)
        {
            var members = new Dictionary<string, TeamCandidate>(StringComparer.Ordinal);
            AgentTeamContext? first = null;
            for (var page = 1; page <= 10000; page++)
            {
                token.ThrowIfCancellationRequested();
                var result = await platform.ReadTeamRosterAsync(scope with { Page = page }, token);
                if (result.Team is not { } team || result.WorkstreamId != scope.WorkstreamId ||
                    scope.TeamId is { } expected && (!Guid.TryParse(team.TeamId, out var id) || id != expected))
                    throw new InvalidOperationException("The requested roster is not available in this scope.");
                first ??= team;
                if (team.TeamId != first.TeamId || team.Revision != first.Revision ||
                    team.TotalMemberCount != first.TotalMemberCount || team.Members.Count > scope.PageSize ||
                    team.Members.Any(m => !members.TryAdd(m.EmployeeId, Assess(m, capability)))) break;
                if (!team.HasMore && members.Count == first.TotalMemberCount) return members.Values.ToArray();
                if (!team.HasMore || team.Members.Count == 0 || members.Count >= first.TotalMemberCount) break;
            }
        }
        throw new PlatformCapabilityException(PlatformCapabilities.TeamRosterReadV2, PlatformCapabilityErrorCode.Conflict,
            "The roster changed or a page could not be verified. Recheck the team before requesting work.");
    }
}
