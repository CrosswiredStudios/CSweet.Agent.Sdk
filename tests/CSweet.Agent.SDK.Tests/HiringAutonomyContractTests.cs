using System.Text.Json;
using Xunit;

namespace CSweet.Agent.SDK.Tests;

public sealed class HiringAutonomyContractTests
{
    [Theory]
    [InlineData("platform.hiring-policy.read.v1")]
    [InlineData("platform.hiring-policy.capture-decision.v1")]
    [InlineData("platform.hiring-candidate.select.v1")]
    [InlineData("platform.hiring-delegation.submit.v1")]
    public void HiringCapabilitiesAreRegisteredInPlatformCatalog(string capability)
    {
        Assert.Contains(capability, CapabilityCatalog.ByService["platform"]);
        Assert.Contains(capability, CapabilityCatalog.All);
    }

    [Fact]
    public void RiskChoicesRoundTripWithoutReinterpretingLegacyAuthority()
    {
        Assert.Equal(4, HiringRiskChoice.Options.Select(x => x.Id).Distinct().Count());
        Assert.Equal(new AgentAccessRisk?[] { AgentAccessRisk.Minimal, AgentAccessRisk.Low, AgentAccessRisk.Medium, AgentAccessRisk.High },
            HiringRiskChoice.Options.Select(x => HiringRiskChoice.Ceiling(JsonSerializer.Deserialize<HiringPolicySettings>(
                JsonSerializer.Serialize(new HiringPolicySettings(HiringSelectionMode.Automatic, x.Level)))!.AutomaticLevel)));
        foreach (var level in new[] { (AutomaticHiringLevel)0, (AutomaticHiringLevel)1, (AutomaticHiringLevel)2, (AutomaticHiringLevel)999 })
            Assert.Null(HiringRiskChoice.Ceiling(level));
    }

    [Fact]
    public void DefaultsRequireHumanHireConfirmationAndPreferFirstParty()
    {
        var settings = new HiringPolicySettings();
        Assert.Equal(HiringSelectionMode.RecommendCandidates, settings.Mode);
        Assert.Equal(HiringPublisherPreference.PreferFirstParty, settings.Publishers);
        Assert.Null(settings.MaximumHireCost);
        Assert.Null(settings.AllowedCapabilities);
    }

    [Fact]
    public void BoundedPermissionListsPreserveExplicitEmptyAuthorityAcrossSerialization()
    {
        var settings = new HiringPolicySettings(HiringSelectionMode.Automatic, AutomaticHiringLevel.WithinLimits,
            MaximumHireCost: 0, MaximumTotalCost: 0, Currency: "USD", AllowedCapabilities: [], AllowedNetworkAccess: []);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var result = JsonSerializer.Deserialize<HiringPolicySettings>(JsonSerializer.Serialize(settings, options), options)!;
        Assert.Empty(result.AllowedCapabilities!);
        Assert.Empty(result.AllowedNetworkAccess!);
        Assert.Equal(AutomaticHiringLevel.WithinLimits, result.AutomaticLevel);
    }
}
