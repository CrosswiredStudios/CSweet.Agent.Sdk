# Incremental decisions and evidence

SDK 5.81 adds optional, role-independent helpers for long reviews. The platform still decides what a caller can read or change. A saved judgment never grants authority or guarantees that the platform applied a command.

## Link contributions to a reviewed finding

In 5.84, read a disposition with `FindingDisposition.Contributions()`. A legacy `next`
points to one executable item. A `contributions` disposition links several distinct executable
items through `ProposedIndexes`. The indexes address the accepted proposal, including its
containers. They have meaning only within that proposal. The planning model sees the shorter
list of executable increments. `RefinementRecovery` maps those selections to the expanded
proposal once and checks that every increment has support.

Use `ScopedWorkRefinement.PublishReviewedAsync` with the approved session and digest.
The current manager owns the resolution. `RefinementPublication.ItemKeys` binds the reviewed
positions to the published items, even if a retry encounters a partial publication. Look up the
key in item provenance. Never use the title, current board order or assigned employee as identity.
An existing task link retains its planning revision. An ambiguous reference remains with
the owner as `clarify` until the relationship can be supported.

`EvidenceWriteScope.ConflictsWith` compares resource reservations. It cannot authorize a second
writer. Headquarters separately checks shared finding links, group membership, ownership
and live reservations. Explicitly set `ReadOnly` with empty `PlannedEdits` for analysis without
an editing target. The result still needs review. No coverage entry, claim or accepted plan
grants permission to publish or spend.

Use shared contributions only after Headquarters and the reviewing participants support them.
An older validator rejects the unfamiliar disposition. Preserve the original register, its keys
and existing work when a peer needs upgrading. Keep legacy single-target records in their
original encoding to preserve digests.

## Split work by what can be checked independently

Use `DecisionBatches.ResolveAsync` for a set of choices that can be validated separately. First settle any shared decision, such as which changes belong together. Give the remaining items stable numbers. Build a scope with `AgentOperatingStateKey.Create` over the validated source revision, target, active assignment, ordered items, options, shared decisions and validator version. Include any context whose change should invalidate a retained answer. Use the same scope after redelivery.

The callback receives outstanding item numbers, previous validation problems and a cancellation token. Send only those items and enough context to decide. When using `AgentModelJson.ReadAsync` inside the callback, set its `CorrectionLimit` to zero so the batch owner controls the entire correction allowance. Validate choices against the options actually offered for each item. Return an explanation for an invalid choice. The SDK retains unique valid replies, revalidates on replay and returns decisions in input order. It saves failed attempts too. A missing, duplicated or invalid answer consumes the shared correction budget. A malformed whole response can require repeating the current batch. Transport errors and cancellation propagate.

Keep a single writer for the target. Check cross-item invariants on the assembled result, reread current authority and submit with a stable idempotency key. Save the platform receipt separately. After an uncertain response, reconcile accepted effects before sending another command. Ask an authorized owner for help if the same inputs exhaust the allowance.

## Read only the evidence needed for the decision

Resolve document access through the platform. Check the requested revision and content digest before creating `EvidenceSections` from its text. `Select(question, count)` ranks sections by matching terms and returns the chosen sections in source order. `Offsets` and `Read(offset)` support further inspection of the same source. Offsets are UTF-16 string positions. Retain the revision, digest and offsets with the observation. A missing keyword is inconclusive. Inspect adjacent sections or the original document before declaring required evidence absent.

## Track a future obligation without waiving it

Use `WorkObligation.Link(itemId, criterion)` on an authorized issue that already identifies the responsible work, required evidence and authority. Keep the exact criterion in the detail. `WorkObligation.Matches` checks work identity, criterion digest and detail together. Existing issues with an unqualified link can match the historical detail header. A changed criterion requires reassessment. The link alone cannot establish that a requirement is optional, fulfilled or approved.

## Inspect costs and failures

Listen to the `CSweet.Agent.SDK.Decisions` activity source for `decision.attempt`. Use a stable operation name free of user text. Attempts record character counts, correction allowance, model, termination reason and reported token usage when available. Validation problems are fingerprinted. An enclosing activity receives `decisions.checked` events with counts and replay status. Supply an activity listener to collect these diagnostics. An absent usage count is unknown. Request bytes and characters are different measures from tokens.

See `DecisionBatchTests` and `RefinementRecovery.PlanInPartsAsync` for replay, correction and integration examples. Agents must adopt the helpers in their own workflows. Existing binaries keep their prior behavior.
