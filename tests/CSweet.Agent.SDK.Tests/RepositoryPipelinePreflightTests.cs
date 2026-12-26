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
    public void Managed_recipe_requires_the_offer_and_the_exact_locked_project()
    {
        var env = new ProjectEnvironment("linux", "x64", new(2, 2048, 20480)) { TemplateId = "office-test" };
        var proposal = new ProjectDeclaration(1, [], [new("web","static-site","dist")]) {
            Environment = env, ManagedBuild = RepositoryPipelineRules.OfficeNodeStatic
        };
        var guest = new PipelineGuest(env, []) { ManagedBuild = proposal.ManagedBuild };
        var package = """{"scripts":{"build":"vite build"}}"""u8.ToArray();
        var pins = JsonSerializer.SerializeToUtf8Bytes(new { lockfileVersion = 3, packages = new Dictionary<string,object> {
            ["node_modules/a"] = new { version="1.0.0", resolved="https://registry.npmjs.org/a/-/a-1.0.0.tgz",
                integrity = "sha512-" + Convert.ToBase64String(new byte[64]) }
        } });
        string? Inspect(PipelineGuest[]? offers) => RepositoryPipelinePreflight.Check(
            JsonSerializer.SerializeToUtf8Bytes(proposal, JsonSerializerOptions.Web), ".", ["package-lock.json"],
            path => path switch { "package.json" => package, "package-lock.json" => pins, _ => null }, offers);
        Assert.Null(Inspect([guest]));
        Assert.NotNull(Inspect(null));
        Assert.NotNull(Inspect([guest with { ManagedBuild = null }]));
        Assert.NotNull(Inspect([guest with { Environment = env with { Architecture = "arm64" } }]));
        Assert.NotNull(Check(Plan with { Environment = env }, [guest with { Software = [Tool] }]));
        pins = "{}"u8.ToArray();
        Assert.NotNull(Inspect([guest]));
    }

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
