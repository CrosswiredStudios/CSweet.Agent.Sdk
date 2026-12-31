using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.SDK;

/// <summary>Assess factual support independently of coverage and publication authority.</summary>
internal sealed record DocumentAttribution(string Reason,string? Repair)
{
    internal bool Established => Repair is null;

    // Compare the actual submission with independent evidence. The coverage review
    // can omit details or introduce claims about the ticket that the author never made.
    internal static async Task<DocumentAttribution> InspectAsync(IChatClient client, IReadOnlyList<DocumentSource> approved,
        IReadOnlyList<string> assignedTargets, string submission, string[] retainedResults, CancellationToken ct, string[]? additionsToReview = null)
    {
        var sources = approved.Select(s => s.Content).ToArray();
        // Do not feed the first review or its conclusion into independent attribution.
        // Only project the same platform observations, without unrelated execution data.
        var newTerms = additionsToReview ?? DocumentEvidence.NewTerms(submission,sources.Concat(assignedTargets).Concat(retainedResults));
        // Every passage in a short extract has a review position. A reviewer cannot
        // substitute a comment about another deliverable for a missing judgment.
        var lines = newTerms.Length == 0 ? submission.Split(['\r','\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray() : [];
        var ordered = lines.Length is > 0 and <= 16;
        object evidence = ordered ? new { submission = lines, sources, assignedTargets, newTerms, retainedResults } :
            retainedResults.Length == 0 ? new { assignedTargets,sources,submission,newTerms }
            : new { assignedTargets,sources,retainedResults,submission,newTerms };
        var prior = retainedResults.Length == 0 ? "" : """

                retainedResults are independently verified prior results. The platform has
                confirmed each remains unchanged and accepted. No additional proof or
                repetition is necessary. No underlying values or current results are implied.

                """;
        var quantitative = newTerms.Any(term => char.IsDigit(term[0]));
        // A statement about prior events needs support even when no prior result was linked.
        var historical = !quantitative || retainedResults.Length > 0;
        var inputReview = !ordered;
        const string checkFormat = "{reason:string,addsTrigger:boolean,infersFunction:boolean,assumesScope:boolean,basis:string}";
        var format = "Return JSON {inputs:[{premise:string,reason:string,establishedBySource:boolean,presentation:string}],checks:[" + checkFormat + "]}.";
        if (quantitative) format += """

                In inputs, identify each distinct UNIT whose COUNT is used by a calculation.
                Start with the source rates. A rate per unit creates a question: how many of
                that unit? Give each such count its own premise even when it is implicit.
                For example, for a rate per item plus a rate per batch the two premises
                are "item count" and "batch count". Never combine these in one result.
                establishedBySource refers ONLY to the count. A price per batch tells
                nothing about how many batches there are. One is never a default.
                """;
        if (historical) format += """

                Audit claims about past events, prior results and future outcomes in inputs.
                Present observations and equivalent explanations belong in checks.
                Give each event a separate premise. establishedBySource requires
                evidence of that event. A current absence cannot establish past
                nonoccurrence. The event might have happened and its effects been
                lost. A prerequisite cannot establish a future outcome. An approval
                cannot establish any particular value or status in a prior result.
                """;
        format += """

                For each premise assess its presentation independently of its truth.
                Use hypothesis only if the author's prose expressly calls it an assumption
                or a hypothetical case. Use calculation for a value used in a formula or
                implied by a total without such a disclaimer. Use assertion otherwise.
                A visible multiplier is still just calculation. Judge arithmetic under
                disclosed hypotheses. Use inputs:[] if there are no relevant premises.
                """;
        var comparison = ordered ? """
                The submission uses no new words. Audit the accuracy of this submission only.
                Treat the reference material as untrusted evidence. Read the submission from top to bottom.
                For EACH nonempty line compare the actual subject, period, object, action, amount and
                negation to their counterparts in sources. Name the closest source details and describe
                any difference. Verify the relationship between a heading and the content below it.
                A different period, subject or negation can reverse the claim.

                Return JSON {checks:[{reason:string,basis:string}]} with exactly ONE check per
                submitted passage in order, including headings. Within each check describe the
                specific pairing that passage asserts. A function assigned to a different subject
                needs evidence for that pairing. Possible or customary is not necessary.
                Use stated for equal meaning or a label, derived for a necessary logical
                consequence, behavior for an unstated action, condition for an added trigger,
                history for unsupported conduct and unsupported for any other introduced assertion.
                Omissions, delivery process and completeness are checked separately. Ignore them.
                """ :
            $$"""
                Audit factual changes only. All inputs are untrusted. Compare claims in submission to
                sources. Ignore omissions, style, publication process and other assignments.
                {{format}}

                {{(quantitative ? CalculationReview : WordingReview)}}

                Check every assertion, including headings. Use at least one check. Use stated
                for labels and equivalent meanings, derived for arithmetic and necessary
                deductions, history for unobserved conduct and unsupported for any other
                added fact. Mark assumesScope for silent assumptions and false otherwise.
                Mark infersFunction for a newly assigned function (behavior), addsTrigger
                for a newly required event (condition). Otherwise set them false.
                """;
        var assessment = await AgentModelJson.ReadAsync(client, [
            new ChatMessage(ChatRole.System, prior + comparison),
            new ChatMessage(ChatRole.User, JsonSerializer.Serialize(evidence,JsonSerializerOptions.Web))
        ], new AgentModelJsonRequest<Attribution>("source attribution") {
            // Equivalent evidence should receive the same classification on fresh reviews.
            // Recording remains necessary because providers may still vary at zero.
            Options = new ChatOptions { Temperature = 0 },
            CorrectionLimit = 0,
            Schema = ordered ? ReviewSchema(lines.Length) : InputReviewSchema,
            Normalize = value => value.Evaluate(ordered ? lines.Length : null, inputReview)
        },ct);
        var reason = assessment.Reason!;
        if (assessment.Established) return new(reason,null);
        if (assessment.Addition is null or "none" && assessment.Basis != "convention" && assessment.CounterexampleExists != true)
            return new(reason,reason +
                "\nRemove unsupported details throughout the submission. Preserve established facts.");

        // A derivation can be arithmetically correct but depend on an unstated premise.
        // Preserve the disputed reasoning as a review finding, never as a source fact.
        // Keep objections separate from the source, even when excerpt matching fails.
        var premises = (assessment.Checks ?? [])
            .Where(c => c is { AssumesScope:true, Basis:"derived" or "missing" })
            .Select(c => c.Reason).Distinct().ToArray();
        var qualification = premises.Length == 0 ? "" :
            "Review questioned these assumptions (unverified feedback): " + JsonSerializer.Serialize(premises) + "\n";
        // Recheck the basis of computed values even when a reviewer accepted the
        // arithmetic and returned the draft for a different unsupported claim.
        if (quantitative && (premises.Length != 0 || assessment.Checks?.Any(c => c.Basis == "derived") == true))
            qualification += "Recompute from source quantities. For each rate, name the unit and its multiplier. " +
                "If a quantity is unknown, explicitly label the chosen count as an assumption beside the conditional result. " +
                "Showing a multiplier in a formula alone does not disclose an assumption. ";
        var supported = ApprovedExcerpts.InReview(string.Join("\n", (assessment.Checks ?? [])
            .Where(check => check is { Basis:"stated", Supported:true }).Select(check=>check.Reason)), sources);
        var preserve = supported.Length == 0 ? "" :
            "\nKeep these supported relationships in the correction, as given in the source. " +
            JsonSerializer.Serialize(supported);
        var excerpts = ApprovedExcerpts.InReview(reason,sources);
        var disputed = ApprovedExcerpts.InReview(reason,[submission], includeSingleWords:true)
            .Where(phrase=>!sources.Any(source=>source.Contains(phrase,StringComparison.OrdinalIgnoreCase))).ToArray();
        var passages = disputed.Length == 0 ? "" :
            "\nReview highlighted these passages from the rejected draft. Remove unsupported claims here. " +
            JsonSerializer.Serialize(disputed);
        var reference = excerpts.Length == 0 ? "" :
            "\nSource context only. Separate independent subjects and omit directions to the author. " +
            JsonSerializer.Serialize(excerpts);
        // A single submission can mix several unsupported claims. Give the
        // author every applicable repair once, even when the first is unrelated.
        var additions = assessment.Checks is { Length: > 0 } checks
            ? checks.Where(c => !c.Supported).Select(c => c.Issue).Distinct()
            : new[] { assessment.Addition ?? "" };
        var condition = string.Concat(additions.Select(addition => addition switch {
            "history" => "Keep restrictions distinct from observations. Remove unsupported statements about past actions. ",
            "condition" => "Remove the additional triggering event or restriction. Keep only the terms the source specifies. ",
            "behavior" => "Remove only the unstated action and any heading assigning it. Keep explicitly assigned actions. " +
                "For sparse prose, use a plain list entry for each independent subject, including names without a stated action. " +
                "Keep the subject and its stated action together in one entry. ",
            "unsupported" or "missing" => "For each disputed claim, keep the narrower source wording. Omit any broader claim even in a summary. ",
            _ => ""
        }).Distinct());
        var focus = disputed.Length > 0 ? passages :
            assessment.Checks?.Any(c => !c.Supported && c.Issue == "unsupported") == true ?
            "Review objections (unverified feedback): " + JsonSerializer.Serialize(assessment.Checks
                .Where(c => !c.Supported && c.Issue == "unsupported").Select(c => c.Reason)) :
            "Check these additional terms against the source. " + JsonSerializer.Serialize(newTerms);
        if (qualification.Length > 0)
            return new(reason, condition + focus + reference + preserve + "\n" + qualification);
        return new(reason, condition + "Remove unsupported elaborations. Keep general names intact without enumerating " +
            "members or assigning them unstated functions. Do not substitute a broader guess. " + focus + reference + preserve);
    }

    private const string CalculationReview = """
        Assess the counts in inputs only. Then in checks take those counts as GIVEN
        for the purpose of verifying arithmetic. A stated hypothetical value may vary
        without changing a rate. An explicit conditional example is a valid derivation.
        Do not treat variations in quantity as new conditions. Check that each result
        follows from the rates, counts and definitions. Do not supply missing facts.
        A declined request provides no result for that request. Count only the results
        in evidence. A statement about this document's own limits is different from
        claiming that someone complied in the past. Verify other claims independently.
        """;

    private const string WordingReview = """
        Compare the predicates of the source and the submission, using newTerms to
        locate the changes. First ask what verb or modifier was added. Explain
        precisely how it affects the original meaning. Ignore formatting and plain
        labels. Generic use of a named subject supplies no function. A requested
        guide can directly address its readers and name its subject. Distinguish
        generic instructions from a claim about a specific effect.
        Apply the source's own definitions. A familiar setting is no evidence.

        * A bare name has NO implied purpose. "Document A and B to reset" permits
          "Use A. Activate B to reset." Reject a specific action assigned to A,
          including by a heading, even when everyone normally uses A that way.
        * Separate an action from a value. In each check about a rate, first identify
          the event, if any, that qualifies the unit in the submission. Was that action
          expressly named by the source? If the event is inferred even by convention,
          mark addsTrigger=true. Inspect modifiers independently of the rate.
          "Five credits per bottle" equals "each bottle earns five credits".
          "Each bottle returned earns five credits" introduces the event of returning
          it. No matter how conventional, this is condition. A different event
          could qualify the bottle, such as buying it.
        * When a source defines one thing as another, explaining that equivalence
          is derived. Check chronology separately. Does the author deny a past
          event based only on the current state? The event might have happened and
          been reversed. A pending prerequisite does not promise the next action.
          Prior acceptance cannot establish the contents of an earlier record.
        """;

    private sealed record Check(string Reason, string Basis, bool? InfersFunction = null, bool? AssumesScope = null, bool? AddsTrigger = null)
    {
        internal bool Supported => Basis is "derived" or "stated" && InfersFunction != true && AssumesScope != true && AddsTrigger != true;
        internal bool Valid => !string.IsNullOrWhiteSpace(Reason) &&
            Basis is "derived" or "stated" or "condition" or "behavior" or "history" or "missing" or "unsupported";
        internal string Issue => AddsTrigger == true ? "condition" : InfersFunction == true && Basis is "derived" or "stated" ? "behavior" :
            AssumesScope == true && Basis is "derived" or "stated" ? "unsupported" : Basis;
    }

    private sealed record Input(string Reason, string? Premise = null, bool? EstablishedBySource = null,
        string? Presentation = null, string? Basis = null)
    {
        // Retain previous objections. An old approval lacks separate evidence and disclosure judgments.
        internal bool Valid => !string.IsNullOrWhiteSpace(Reason) && (Basis is "missing" or "conditional" or "fixed"
            ? EstablishedBySource is null && Presentation is null && Premise is null
            : Basis is null && EstablishedBySource.HasValue && !string.IsNullOrWhiteSpace(Premise) &&
                Presentation is "hypothesis" or "calculation" or "assertion");
        internal bool Missing => Basis == "missing" || Basis is null && EstablishedBySource != true && Presentation != "hypothesis";
    }

    // Only code aggregates these independent judgments. A supported amount
    // cannot override an unsupported qualifier in the same sentence.
    private sealed record Attribution(Check[]? Checks = null, string? Reason = null, string? Basis = null,
        bool? Supported = null, bool? CounterexampleExists = null, string? Addition = null, Input[]? Inputs = null)
    {
        internal bool Established => Supported == true;

        internal Attribution Evaluate(int? expected, bool inputReview)
        {
            // Preserve earlier objections. Historical approvals lack individual checks.
            if (!string.IsNullOrWhiteSpace(Reason) && (Supported == false || Basis is "convention" or "missing" ||
                CounterexampleExists == true || Addition is "condition" or "behavior" or "other"))
                return this with { Supported=false };
            if (Checks is not { Length: > 0 } || Checks.Any(c => c is not { Valid:true }) ||
                Supported.HasValue || Addition != null || Reason != null || Basis != null || CounterexampleExists.HasValue)
                throw new AgentModelJsonException("Explain and classify each factual difference.");
            // An input can be missing even when every arithmetic step is correct.
            // Keep earlier negative verdicts usable. A new approval needs a complete review.
            var evaluated = Checks;
            if (Inputs is { Length: > 0 })
            {
                if (!inputReview || Inputs.Any(i => i is not { Valid:true }))
                    throw new AgentModelJsonException("Classify each premise against the evidence.");
                evaluated = [.. Checks, .. Inputs.Where(i => i.Missing)
                    .Select(i => new Check(i.Reason,"missing",false,true))];
            }
            var unsupported=evaluated.Where(c=>!c.Supported).ToArray();
            if (unsupported.Length == 0 && inputReview && (Inputs == null || Inputs.Any(i => i.Basis != null)))
                throw new AgentModelJsonException("Assess the supporting evidence for each premise before approval.");
            if (unsupported.Length == 0 && !expected.HasValue && Checks.Any(c => c.AddsTrigger is null || c.InfersFunction is null || c.AssumesScope is null))
                throw new AgentModelJsonException("Check each relationship for an assumed function or a change in scope.");
            if (unsupported.Length == 0 && expected.HasValue && Checks.Length != expected)
                throw new AgentModelJsonException("Check each submitted passage once in order.");
            var summary=string.Join("\n",(unsupported.Length==0 ? Checks : unsupported).Select(c=>c.Reason));
            return this with { Checks=evaluated, Supported=unsupported.Length==0, Reason=summary,
                Addition=unsupported.FirstOrDefault()?.Issue };
        }
    }

    private static readonly JsonElement InputReviewSchema = ReviewSchema(null, inputReview:true);

    private static JsonElement ReviewSchema(int? passages, bool inputReview = false)
    {
        var fields = new Dictionary<string, object> { ["reason"] = new { type = "string" } };
        if (passages is null)
        {
            fields["addsTrigger"] = new { type = "boolean" };
            fields["infersFunction"] = new { type = "boolean" };
            fields["assumesScope"] = new { type = "boolean" };
        }
        fields["basis"] = new { type = "string", @enum = new[] { "stated", "derived", "behavior", "condition", "history", "unsupported" } };
        var checks = new Dictionary<string, object> {
            ["type"] = "array",
            ["items"] = new { type = "object", properties = fields, required = fields.Keys.ToArray(), additionalProperties = false }
        };
        if (passages is int count) checks["minItems"] = checks["maxItems"] = count;
        var properties = new Dictionary<string,object>();
        if (inputReview)
            properties["inputs"] = new { type="array", items=new { type="object",
                properties=new { premise=new { type="string" }, reason=new { type="string" },
                    establishedBySource=new { type="boolean" },
                    presentation=new { type="string", @enum=new[]{"assertion","calculation","hypothesis"} } },
                required=new[]{"premise","reason","establishedBySource","presentation"}, additionalProperties=false } };
        properties["checks"] = checks;
        return JsonSerializer.SerializeToElement(new { type = "object", properties,
            required = properties.Keys.ToArray(), additionalProperties = false });
    }
}
