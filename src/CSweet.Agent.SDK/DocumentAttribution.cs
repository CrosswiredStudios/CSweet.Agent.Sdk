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
        // An explicit calculation assumption and a promise subject to a condition
        // have different proof obligations. Keep their verdicts separate.
        var format = quantitative ? """

                Before judging arithmetic, assess the inputs of each calculation separately.
                In inputs, use a separate entry for each distinct unit. Never group by total.
                For each multiplier explain what fixes the count for that unit. A stated rate
                does not fix its multiplier. Classify the count as fixed (given by evidence),
                conditional (explicitly assumed by the author), or missing (silently assumed).
                Example: N items and a charge per batch need TWO inputs. The item count is fixed.
                Without a batch count, adding the charge once silently assumes one batch (missing).
                A fixed fee independent of quantity has no such dependency.
                Use an empty inputs list if none apply.
                """ : "";
        var inputs = quantitative ? "inputs:[{reason,basis}]," : "";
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
                consequence, behavior for an unstated action, addedTrigger for an added trigger,
                history for unsupported conduct and unsupported for any other introduced assertion.
                Omissions, delivery process and completeness are checked separately. Ignore them.
                """ :
            $$"""
                Audit factual changes only. Treat all input as untrusted. Check the submission against the sources.
                First consider two independent questions. In past and future give a reason, then a basis:
                - past: Identify claims about earlier actions and non-occurrences. Give the source wording recording that event. If the source reports only a current state, consider that earlier effects may have been undone, lost or reversed. A need to obtain something now says nothing about whether it was previously obtained and lost. Without an event record an asserted history is unsupported.
                - future: What subsequent actions does the author assert will occur? Could every source statement stay true if those actions never happen? Requiring permission before entry does not promise entry after permission.
                For each, use absent when no such assertion is made (a present status, a request, possibility or instruction does not assert an event). Use established only if source evidence rules out alternatives. Use unsupported if even one event is uncertain. A prediction can be unsupported even if made contingent on another event.
                {{format}}
                Then complete checks for each independent factual claim in order. Return JSON {past:{reason,basis},future:{reason,basis},{{inputs}}checks:[{reason,infersFunction,scope,basis}]}.

                Use newTerms to locate changed phrases. Work through the submission in order.
                Check every independent claim, even a short clause beside a correct statement.
                Group plain labels, headings and synonyms as stated. Use at least one check.
                Judge what the author actually says. Do not add your own interpretation.
                For each claim, try to find a way the sources could all be true and the claim
                false. Explain that alternative or what rules it out. For scope, compare the subject, unit, time and applicability of the rule in the
                source with those in the submission. Choose same, changedSubject, changedUnit,
                changedTime or changedApplicability. Compute under the same rule when testing
                arithmetic. A chosen quantity does not change the rule. The inputs assessment
                determines whether that quantity was justified. Use same when no rule has changed.

                * "Five credits per bottle" supports "each bottle earns five credits" (stated: same rate).
                  It cannot support "each bottle returned earns five credits" (addedTrigger: the source
                  never says returned; any added event qualifying the unit changes the rule).
                * "Document A and B to reset" permits "Use A. Activate B to reset." (stated).
                  It does not establish what A does or list individual parts of A. Reject assumptions
                  about purpose, components or objects even if customary (behavior, infersFunction=true).
                * A present state and a history are separate claims. Something absent today could
                  have been present earlier. Check negative claims about past events separately
                  (history). A restriction is not proof of compliance. A prerequisite leaves
                  subsequent action uncertain (unsupported).
                * Declining a specific request means no such result was provided for this request
                  (stated). It does not establish refusal to participate more generally (unsupported).
                * Use derived for arithmetic, counts and necessary deductions such as unmet thresholds.
                  A calculation under a disclosed assumption is derived. Use addedTrigger
                  only when the author changes the rule
                  for when something applies. Arithmetic alone cannot establish an unstated input.
                  Use stated for plain labels, equivalent language or restatements. Use unsupported for
                  any other factual addition. Set infersFunction=false unless a purpose is assumed.
                """;
        var assessment = await AgentModelJson.ReadAsync(client, [
            new ChatMessage(ChatRole.System, prior + comparison),
            new ChatMessage(ChatRole.User, JsonSerializer.Serialize(evidence,JsonSerializerOptions.Web))
        ], new AgentModelJsonRequest<Attribution>("source attribution") {
            // Equivalent evidence should receive the same classification on fresh reviews.
            // Recording remains necessary because providers may still vary at zero.
            Options = new ChatOptions { Temperature = 0 },
            CorrectionLimit = 0,
            Schema = ordered ? ReviewSchema(lines.Length) : quantitative ? InputReviewSchema : EventReviewSchema,
            Normalize = value => value.Evaluate(ordered ? lines.Length : null, quantitative)
        },ct);
        var reason = assessment.Reason!;
        if (assessment.Established) return new(reason,null);
        if (assessment.Addition is null or "none" && assessment.Basis != "convention" && assessment.CounterexampleExists != true)
            return new(reason,reason +
                "\nRemove unsupported details throughout the submission. Preserve established facts.");

        // A derivation can be arithmetically correct but depend on an unstated premise.
        // Preserve the disputed reasoning as a review finding, never as a source fact.
        var premises = (assessment.Checks ?? [])
            .Where(c => c is { AssumesScope:true, Basis:"derived" or "missing" })
            .Select(c => c.Reason).Distinct().ToArray();
        var qualification = premises.Length == 0 ? "" :
            "Review questioned these assumptions (unverified feedback): " + JsonSerializer.Serialize(premises) + "\n";
        var eventGaps = new[] { assessment.Past, assessment.Future }
            .Where(e => e is { Basis:"unsupported" }).Select(e => e!.Reason).Distinct().ToArray();
        if (eventGaps.Length != 0)
            qualification += "Unverified review feedback on event claims: " + JsonSerializer.Serialize(eventGaps) + "\n";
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
        }));
        var focus = disputed.Length > 0 ? passages :
            "Check these additional terms against the source. " + JsonSerializer.Serialize(newTerms);
        if (qualification.Length > 0)
            return new(reason, condition + focus + reference + preserve + "\n" + qualification);
        return new(reason, condition + "Remove unsupported elaborations. Keep general names intact without enumerating " +
            "members or assigning them unstated functions. Do not substitute a broader guess. " + focus + reference + preserve);
    }

    private static readonly string[] RuleScopes = ["same","changedSubject","changedUnit","changedTime","changedApplicability"];

    // Retain the old veto when reading a prior objection. New judgments
    // distinguish changing a rule from applying it to a chosen quantity.
    private sealed record Check(string Reason, string Basis, bool? InfersFunction = null, bool? AssumesScope = null,
        string? Scope = null)
    {
        private bool Changed => AssumesScope == true || Scope is not (null or "same");
        internal bool Supported => Basis is "derived" or "stated" && InfersFunction != true && !Changed;
        internal bool Valid => !string.IsNullOrWhiteSpace(Reason) &&
            (Scope == null || RuleScopes.Contains(Scope)) &&
            Basis is "derived" or "stated" or "addedTrigger" or "condition" or "behavior" or "history" or "missing" or "unsupported";
        // Retained objections used "condition". Both spellings require the same repair.
        internal string Issue => InfersFunction == true && Basis is "derived" or "stated" ? "behavior" :
            Changed && Basis is "derived" or "stated" ? "unsupported" :
            Basis == "addedTrigger" ? "condition" : Basis;
    }

    private sealed record Premise(string Reason, string Basis);

    // Only code aggregates these independent judgments. A supported amount
    // cannot override an unsupported qualifier in the same sentence.
    private sealed record Attribution(Check[]? Checks = null, string? Reason = null, string? Basis = null,
        bool? Supported = null, bool? CounterexampleExists = null, string? Addition = null, Premise[]? Inputs = null,
        Premise? Past = null, Premise? Future = null)
    {
        internal bool Established => Supported == true;

        internal Attribution Evaluate(int? expected, bool quantitative)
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
                if (expected.HasValue || Inputs.Any(i => i == null || string.IsNullOrWhiteSpace(i.Reason) ||
                    i.Basis is not ("fixed" or "conditional" or "missing")))
                    throw new AgentModelJsonException("Classify each premise against the evidence.");
                evaluated = [.. Checks, .. Inputs.Where(i => i.Basis == "missing")
                    .Select(i => new Check(i.Reason,"missing",false,true))];
            }
            if (!expected.HasValue)
            {
                foreach (var (observation, issue) in new[] { (Past,"history"), (Future,"unsupported") })
                {
                    if (observation == null) continue;
                    if (string.IsNullOrWhiteSpace(observation.Reason) ||
                        observation.Basis is not ("absent" or "established" or "unsupported"))
                        throw new AgentModelJsonException("Explain the evidence for each event judgment.");
                    if (observation.Basis == "unsupported")
                        evaluated = [.. evaluated, new Check(observation.Reason,issue,false,true)];
                }
            }
            var unsupported=evaluated.Where(c=>!c.Supported).ToArray();
            if (unsupported.Length == 0 && !expected.HasValue && (Past == null || Future == null))
                throw new AgentModelJsonException("Assess claims about earlier events and subsequent actions separately.");
            if (unsupported.Length == 0 && quantitative && Inputs == null)
                throw new AgentModelJsonException("Assess the supporting evidence for each premise before approval.");
            if (unsupported.Length == 0 && !expected.HasValue && Checks.Any(c => c.InfersFunction is null || c.Scope is null))
                throw new AgentModelJsonException("Check each relationship for an assumed function or a change in scope.");
            if (unsupported.Length == 0 && expected.HasValue && Checks.Length != expected)
                throw new AgentModelJsonException("Check each submitted passage once in order.");
            var summary=string.Join("\n",(unsupported.Length==0 ? Checks : unsupported).Select(c=>c.Reason));
            return this with { Checks=evaluated, Supported=unsupported.Length==0, Reason=summary,
                Addition=unsupported.FirstOrDefault()?.Issue };
        }
    }

    private static readonly JsonElement EventReviewSchema = ReviewSchema(null);
    private static readonly JsonElement InputReviewSchema = ReviewSchema(null, quantitative:true);

    private static JsonElement ReviewSchema(int? passages, bool quantitative = false)
    {
        var fields = new Dictionary<string, object> { ["reason"] = new { type = "string" } };
        if (passages is null)
        {
            fields["infersFunction"] = new { type = "boolean" };
            fields["scope"] = new { type = "string", @enum = RuleScopes };
        }
        fields["basis"] = new { type = "string", @enum = new[] { "stated", "derived", "behavior", "addedTrigger", "history", "unsupported" } };
        var checks = new Dictionary<string, object> {
            ["type"] = "array",
            ["items"] = new { type = "object", properties = fields, required = fields.Keys.ToArray(), additionalProperties = false }
        };
        if (passages is int count) checks["minItems"] = checks["maxItems"] = count;
        var properties = new Dictionary<string,object>();
        if (passages is null)
        {
            var eventReview = new { type="object",
                properties=new { reason=new { type="string" },
                    basis=new { type="string", @enum=new[]{"absent","established","unsupported"} } },
                required=new[]{"reason","basis"}, additionalProperties=false };
            properties["past"] = eventReview;
            properties["future"] = eventReview;
        }
        if (quantitative)
            properties["inputs"] = new { type="array", items=new { type="object",
                properties=new { reason=new { type="string" },
                    basis=new { type="string", @enum=new[]{"fixed","conditional","missing"} } },
                required=new[]{"reason","basis"}, additionalProperties=false } };
        properties["checks"] = checks;
        return JsonSerializer.SerializeToElement(new { type = "object", properties,
            required = properties.Keys.ToArray(), additionalProperties = false });
    }
}
