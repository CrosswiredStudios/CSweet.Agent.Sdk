using System.Text.Json;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK.Tests;

public class RepositoryPipelinePreflightTests
{
    private static readonly SoftwareItem Tool = new("tool", "make-site", "1.0", "guest:/bin/make-site", new('a', 64), "Generate site");
    private static readonly ProjectDeclaration Plan = new(1, [new("build", ["make-site"])],
        [new("web", "static-site", "web")]) { Software = [Tool] };
    private static string? Check(ProjectDeclaration plan, PipelineGuest[] guests, byte[]? index = null) =>
        RepositoryPipelinePreflight.Check(JsonSerializer.SerializeToUtf8Bytes(plan, JsonSerializerOptions.Web),
            ".", [], path => path == "web/index.html" ? index : null, guests);

    [Fact]
    public void Generated_output_uses_one_verified_guest()
    {
        PipelineGuest[] guests = [new(null, [Tool])];
        Assert.Null(Check(Plan, guests));
        Assert.Contains("Declare make-site", Check(Plan with { Software = [] }, guests));
        Assert.Contains("inventory", Check(Plan with { Software = [Tool with { Integrity = new('b', 64) }] }, guests));
        Assert.Contains("guest", Check(Plan, []));
    }

    [Fact]
    public void Source_site_requires_the_real_entry_point()
    {
        var site = Plan with { Software = [], Steps = [] };
        Assert.Contains("index.html", Check(site, []));
        Assert.Null(Check(site, [], [42]));
    }

    [Fact]
    public void Unsupported_step_names_the_field()
    {
        var error = RepositoryPipelinePreflight.Check(
            """{"version":1,"steps":[{"id":"declare","kind":"declare-software"}],"outputs":[]}"""u8.ToArray(),
            ".", [], _ => null);
        Assert.Contains("$.steps[0].kind", error);
    }
}
