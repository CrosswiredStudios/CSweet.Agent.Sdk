using System.Text.Json;
using System.Text.RegularExpressions;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Agent.SDK;

/// <summary>Verified image inventory for an assignment. A null environment denotes its bound guest.
/// Facts guide authoring and never grant approval or access.</summary>
public sealed record PipelineGuest(ProjectEnvironment? Environment, SoftwareItem[] Software);

/// <summary>Source-only validation for a browser pipeline. Never executes a proposed command.</summary>
public static class RepositoryPipelinePreflight
{
    public const string Receipt = "repository pipeline preflight";
    public const string InventoryEvidence = "repository-pipeline-inventory";
    public const string Guide = """
        Inspect the tracked source, scripts, previous failures and required checks. Preserve working setup.
        Choose a reproducible strategy from the project. Supply the approved declaration as tracked JSON.
        Pipeline v1 permits only version (1), steps, outputs, software and environment. Each step has
        id, argv and optional timeoutSeconds (1-30). Every executable needs a matching tool in the
        top-level software array. Use verified kind, name, exact version, source, integrity and purpose.
        Only tool and library are valid kinds. Copy the supplied guest records exactly. Never invent
        identities, a declaration step, or an image. For an unbound guest include its environment record.
        A guest binding is not software approval. If required inventory or access is missing, ask the build owner.
        Each output has id, kind and path. Declare one static-site directory containing index.html after the
        steps. "." means repository root. An approved web root of "." lets you select the actual directory.
        Already runnable source needs no command (steps can be []). Keep required generation and checks.
        Workstation checks cannot certify a build guest. Exclude runtime files and secrets.
        """;

    public static string? Check(byte[] declaration, string webRoot, IEnumerable<string> paths,
        Func<string, byte[]?> read, IReadOnlyList<PipelineGuest>? guests = null)
    {
        ProjectDeclaration plan;
        try { plan = RepositoryPipelineRules.Parse(declaration); }
        catch (JsonException ex)
        {
            var path = ex.Path is { Length: > 0 and <= 100 } field &&
                Regex.IsMatch(field, @"^\$[a-zA-Z0-9_.\[\]-]*\z") ? " at " + field : "";
            return $"Invalid pipeline v1 JSON{path}. Check field names, types and duplicate properties against the reference.";
        }
        catch (ArgumentException ex) { return ex.Message; }
        catch (InvalidDataException ex) { return ex.Message; }
        if (plan.Outputs.Where(x => x.Kind == "static-site").ToArray() is not [var site] ||
            webRoot != "." && site.Path != webRoot)
            return "Declare one static-site directory matching the approved web root.";
        try { RepositoryPipelineRules.Inventory(plan, paths, read); }
        catch (JsonException) { return "Correct the malformed repository lockfile before approval."; }
        catch (ArgumentException ex) { return ex.Message; }
        catch (InvalidDataException ex) { return ex.Message; }
        if (plan.Steps.Length == 0)
        {
            var path = site.Path == "." ? "index.html" : site.Path + "/index.html";
            return read(path) is { Length: > 0 } ? null :
                "A command-free pipeline needs a tracked, non-empty index.html in the declared site directory.";
        }
        foreach (var item in plan.Software)
            if (!(item.Source.StartsWith("guest:/", StringComparison.Ordinal) ||
                  item.Source.StartsWith("repo:", StringComparison.Ordinal)) ||
                item.Integrity.Length != 64 || item.Integrity.Any(char.IsAsciiLetterUpper))
                return "Build steps require pinned guest:/ or repo: files with verified lowercase SHA256 digests.";
        // Older hosts supply no inventory evidence. Keep their existing build-time authority checks.
        if (guests == null) return null;
        var available = guests.Where(g => g.Environment == null ||
            plan.Environment is { Os: "linux" } env && env.TemplateId == g.Environment.TemplateId &&
            env.Architecture == g.Environment.Architecture).ToArray();
        if (available.Length == 0)
            return "No matching verified guest. Use the supplied Linux environment or ask the build owner for a guest and inventory.";
        if (!available.Any(g => plan.Software.Where(s => s.Source.StartsWith("guest:", StringComparison.Ordinal))
            .All(s => g.Software.Any(v => v.Kind == s.Kind && v.Name == s.Name && v.Version == s.Version &&
                v.Source == s.Source && v.Integrity == s.Integrity))))
            return "The software identity does not match the selected guest inventory. Use verified records or ask the build owner.";
        return null;
    }
}
