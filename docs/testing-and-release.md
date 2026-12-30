# Testing, importing, and releasing an agent

## First contact with a generated specialist

Run these commands from the SDK repository using a feed containing SDK and Testing 5.79.1
and WorkManagement.Contracts 5.34.0. Use a disposable output folder outside the repository.

```powershell
dotnet new install ./templates/CSweet.Agent.Template
$peer = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
dotnet new csweet-agent --name Observer --output $peer --AgentId com.example.observer --DisplayName Observer --PublisherId com.example --PublisherName Example --PrimaryCapability sample.observation.v1
dotnet test $peer -c Release
dotnet run --project "$peer/src/Observer" -c Release --no-build -- --self-test
$env:CSWEET_TEST_SPECIALIST = "$peer/src/Observer/bin/Release/net10.0/Observer.dll"
$env:CSWEET_TEST_MANIFEST = "$peer/csweet-plugin.json"
dotnet test ./samples/FirstContact -c Release --filter Category=AgentHarness
```

The requester uses only public packages. The test host loads the generated assembly after
compilation. A simulated roster offers an incompatible version first. The requester sends its
actual question to the eligible specialist on page two. Two fresh receivers handle the same
turn and produce one distinct response. Missing permission and unavailable runtime cases must
produce zero starts. The generated handler also runs against its declared schemas via
`CooperationProbe.CheckOfferAsync`. Use disposable inputs for this probe because it executes code.
Use `CooperationProbe.ReplayTurnAsync` to verify correlation and replay on a new host.
These deterministic checks use a simulated broker. Test real grants, work leases and live
judgment separately before enabling a production workflow.

## Local verification

The generated repository makes this the primary gate:

```powershell
dotnet test
```

The suite must cover:

- successful typed capability execution;
- malformed and unsupported work;
- callback cancellation;
- ordered, bounded progress;
- each requested platform/provider capability;
- denial for unregistered test capabilities;
- every subscribed event;
- stable idempotency behavior for external effects;
- state-only interaction routing separately from action requests;
- empty, invalid, and budget-exhausted model responses;
- stage-local retries that do not repeat completed model calls or mutations;
- manifest loading, root location, runtime project path, and identity/version parity.

`AgentTestRuntime` intentionally has no network, credentials, MCP, sessions, or lease state. Do not
mock private transport. Runtime security and failure semantics belong to the SDK and C-Sweet test
suites.

## Self-test

The template includes `--self-test` for a quick callback smoke test:

```powershell
dotnet run --project src/<AgentName> -- --self-test
```

It does not prove installation grants, provider bindings, or container operation. Those are tested
after C-Sweet previews and installs the package.

## Installed-runtime acceptance

Before treating an agent as production-ready, run one acceptance pass through the same installation
path users will run. This is the boundary where source-only tests cannot prove effective grants,
resource scope, model/provider behavior, packaging, or deployed version selection.

Record evidence that:

1. C-Sweet imported the intended immutable revision and the active installation reports the expected
   agent and SDK versions.
2. Required configuration selects an approved provider and model without exposing credentials.
3. Each requested capability is both approved and effective for one representative authorized
   target; a representative out-of-scope target is denied safely.
4. A state-only onboarding or preference turn persists its choice without starting unrelated work.
5. A representative model call produces non-empty, structurally complete final content within the
   configured timeout and token budget.
6. One real downstream artifact, work, communication, or provider mutation succeeds and a replay
   with the same domain idempotency key does not duplicate it.
7. Injecting or simulating a downstream denial/failure preserves completed earlier stages and does
   not repeat model generation.
8. User-visible progress, completion, and blocked messages accurately match durable platform state.

Automate this pass where the deployment environment supports isolated fixtures. Otherwise keep a
short, repeatable manual smoke script with the release evidence. A successful local model request is
useful diagnostics but is not a substitute for the brokered installed path.

## Local catalog

Clone the standalone repository as one immediate child of C-Sweet's configured local agent
catalog, normally `Plugins/Agents/<agent-folder>`. Do not use a symbolic link or a project path
outside the agent directory. Refresh the catalog, review the immutable source snapshot, approve
grants, install, and then hire/assign the installation.

## GitHub import

Use a public repository with `csweet-plugin.json` at its root. Commit all source required by
`runtime.projectPath`. C-Sweet resolves and previews an exact commit, displays manifest warnings,
builds an isolated image, and requires installation/grant approval. A later source change is a new
reviewed revision.

## Release checklist

- `dotnet test` and `dotnet run ... -- --self-test` pass from a clean checkout.
- Agent, manifest, package reference, README, and release tag versions are intentional.
- JSON Schemas match the typed contracts and reject unexpected fields where practical.
- Requested grants, events, credentials, network rules, and activation mode are still necessary.
- Timeouts and concurrency match tested behavior.
- Model reasoning, temperature, output limits, validation, and retry budgets are intentional for
  each operation.
- The installed-runtime acceptance pass used the exact revision and configured provider/model.
- Logs, progress, results, and errors contain no secrets or sensitive prompts.
- External mutations use stable domain idempotency keys.
- Retried downstream failures resume their stage without repeating completed model generation.
- README explains purpose, configuration, provided work, required authority, side effects, and
  limitations.

## Testing SDK deliveries in a standalone checkout

Reference `CSweet.Agent.Testing` 5.79.1 from the test project. Create an `AgentTestRuntime`, register the platform capabilities the scenario expects, and pass it with a real agent instance to `AgentTestHost`. Use `DeliverEventAsync` for work notifications or `DeliverCoordinationTurnAsync` for a turn with a known session revision. The host routes through the same dispatcher as the worker, including personal-work claiming, retry resolution and result submission. Inspect the requests accepted by your fixtures. Supply the same event ID to test redelivery. To simulate restart, construct a new agent and host over the retained fixture state.

For stateful scenarios, construct `new OperatingStateFixture(runtime)` before creating the host. Use `fixture.Seed("pitch", new { stage = "review" }, revision: 7)` for a payload or `fixture.Seed(checkpoint)` to preserve the metadata in an `AgentOperatingStateResponse`. The SDK client reads missing keys as null and submits updates against the expected revision. A retry of the same mutation returns its original result even after a newer write. Reusing its key with different content raises a conflict. Read the final value through `context.Platform.ReadOperatingStateAsync<T>("pitch")`.

Each fixture represents one installation. Give each simulated installation its own runtime. Keep the runtime when restarting an agent in the same scenario. A seeded checkpoint carries the current row and revision. Historical mutation receipts accumulate only for writes made through the fixture.

A missing capability fails the delivery even if a callback recovers from the denial. Register a handler that throws a specific `PlatformCapabilityException` to exercise an intentional platform rejection. The host has no lease broker, reconnect loop or model endpoint. Existing `AgentTestRuntime.DeliverEventAsync` keeps its callback-level behavior for existing tests.

## Evaluating agent behavior

`CSweet.Agent.Testing` 5.79.1 builds on Microsoft Agent Framework evaluation. Keep deterministic state assertions first, and use these tools for what only a call record or a model can judge.

**Record what the agent tried.** `AgentTestRuntime.Calls` lists every capability call in order, with its arguments and either the fixture's result or the error raised. Calls to unregistered capabilities and failing fixtures are included.

**Check expected platform calls without a model.** `AgentEvaluation.ToEvalItem(runtime, query, reply, expected)` turns the journal into a framework `EvalItem`. Each call becomes a tool call named after its capability. Describe expected calls with `AgentEvaluation.Expect(capability, new { action = "retry" })`, which checks only the properties you give. Expected and recorded arguments go through the same conversion: numbers become `int`, `long` or `double`, and nested objects compare as JSON text.

```csharp
var item = AgentEvaluation.ToEvalItem(runtime, "Blocked ticket review", reply,
    [AgentEvaluation.Expect(CommunicationCapabilities.CoordinationRespond, new { action = "retry" })]);
var result = await new LocalEvaluator(EvalChecks.ToolCalledCheck(CommunicationCapabilities.CoordinationRespond),
    EvalChecks.ToolCallArgsMatch()).EvaluateAsync([item]);
Assert.True(result.AllPassed);
```

**Judge plain-language criteria with a separate model.** `CriterionEvaluator` is a Microsoft.Extensions.AI.Evaluation `IEvaluator`. Give it criteria as sentences and a `ChatConfiguration` whose client is the judge. For each criterion the judge must quote the reply.

- A quote that isn't in the reply goes back to the judge once with the exact problem.
- A judge that still fabricates evidence is reported as a judge error, never a pass.
- Each criterion becomes a `BooleanMetric` named `Criterion 1`, `Criterion 2` and so on. Its `outcome` metadata is `met`, `not-met`, `not-addressed` (the reply says nothing about it) or `judge-error`.
- Judge requests use prompt-only JSON, so any OpenAI-compatible provider can judge.

```csharp
var evaluation = await new CriterionEvaluator("Names the blocked ticket", "Asks the CEO to decide")
    .EvaluateAsync(reply, new ChatConfiguration(judge));
```

The evaluator also works with the framework's `AIAgent.EvaluateAsync` overloads that take an `IEvaluator` and a `ChatConfiguration`. To cache verdicts across runs, take the `ChatConfiguration` from a Microsoft.Extensions.AI.Evaluation.Reporting configuration with response caching. The judge prompt carries `CriterionEvaluator.Version`, so a cached verdict is reused only while the reply, criteria, context, evaluator version and judge settings are unchanged.

**Configure live models by environment.** `TestModelEndpoint.FromEnvironment(prefix)` reads `{prefix}_URL` (the OpenAI-compatible base URL, including `/v1`) and `{prefix}_MODEL`. Optional variables are `{prefix}_API_KEY_VARIABLE` (the name of the variable that holds the key, never the key itself), `{prefix}_TEMPERATURE` and `{prefix}_MAX_OUTPUT_TOKENS`. It returns null when the URL or model is unset, so a live test can skip itself. Use `CSWEET_TEST_MODEL` for the model under test and `CSWEET_JUDGE_MODEL` for the judge. The existing `CSWEET_REVIEW_MODEL` variables also work. Create clients with `endpoint.CreateChatClient()`.

**Repeat live trials deliberately.** Run one live trial by default. To measure a model, use `EvaluationTrials.RunAsync(count, trial)`, where each trial starts from fresh state and returns its evaluation. The summary counts passes, behavioral failures, provider errors (the trial threw) and judge errors separately, and `ToString()` reports every trial that did not pass.
