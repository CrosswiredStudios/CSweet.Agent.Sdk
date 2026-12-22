# Typed compute client

Run routine development in the agent runtime and checkpoint the authorized Git workspace. `GetProjectDefaultsAsync` discovers the Office's capabilities. An assigned deployment or test that needs an isolated VM calls `RequestProjectWorkspaceAsync(projectId)` and then `ProvisionAsync` with a stable task key. When capacity is pending, retain the task and re-read current state on a compute wake. To reuse a stopped VM for that task, read its current state and call `StartIfStoppedAsync` under a reviewed `compute.start.v1` grant. A stopped VM keeps its disk and its lease terms. A fresh runtime can recover checkpointed source independently of any VM.


Use `context.Platform.Compute` for typed environment and guest operations. This calls the same authorized broker as the platform's MCP compute tools; agent authors do not implement MCP, provisioning, UAC or credential handling.

Use `CSweet.Agent.SDK.Compute` for typed requests, results, `ComputeCapabilities` and `ComputeEvents`. Declare only the capabilities your agent uses in its manifest. Declarations do not grant permission. Provisioning, lifecycle changes, command execution and network publication remain separately authorized.

```csharp
using CSweet.Agent.SDK.Compute;

var environment = await context.Platform.Compute.ProvisionAsync(new(
    workstreamId, "hello-world", "hello-world:provision",
    new ComputeSpecification("linux", "x64", templateId,
        new ComputeResources(1, 1024, 20480), 3600)), cancellationToken);
```

Workstream and template selection are platform configuration, not technical details to request from the user. Linux is explicit here; Windows and other approved template identifiers use the same API. No Docker installation, network connection or public endpoint is implied.

Provisioning returns current state, not a ready-machine guarantee. Subscribe to `ComputeEvents.Changed` (`com.csweet.compute.changed.v1`), deserialize `ComputeChangedEvent`, then call `ReadAsync(change.EnvironmentId)`. Events may be duplicated, delayed or missed. Use durable task state and bounded reconnect recovery, not agent polling loops. `ListAsync(workstreamId, afterId, limit)` provides bounded discovery and returns `NextAfterId`.

Once ready, `ExecuteAsync(ExecuteComputeCommandRequest)` queues one guest command and returns a `ComputeOperation`. Call `ReadOperationAsync(operation.Id)` for its result after a wake. The current platform permits 30 seconds and 8192 output bytes per command. Executable and working directory are absolute guest paths. Arguments remain literal; the SDK does not construct a shell command. Long-running services must be started deliberately inside the guest. Output is available as exact bytes and UTF-8 text accessors.

`PublishPortAsync(PublishComputePortRequest)` is a separate operation requiring both inbound and publish-port grants. Its completed result supplies the health-checked URL and expiry. Current Hyper-V previews are reachable only on the provider machine. The SDK does not synthesize a URL or turn provisioning into network authority.

`StartAsync`, `StopAsync`, `RestartAsync` and `DestroyAsync` take `ComputeLifecycleRequest`. All mutation requests require stable idempotency keys and the expected generation where applicable. Persist those values across callbacks and restarts. Do not replace an uncertain command's key or automatically re-execute it. An operation status of `Completed` still requires checking its result, exit code, timeout, and error fields; `outcome-unknown` is not success.

No SDK method installs host components, enrolls a provider, supplies a host image path, changes grants, or chooses a caller installation identity. The application owns setup and any UAC prompt. SDK validation catches malformed inputs; the broker remains authoritative for current scope, policy, resource bounds and guest-OS validation.

Executable examples and compatibility are covered by `PlatformComputeClientTests`, Core's `ComputeSdkContractTests`, and Software Developer's Hello World workflow.

Call `context.Platform.Compute.GetDefaultsAsync()` to read the application's selected workstream and Linux template. `Pending` or `Running` means preparation continues; retain the task durably and re-read after `ComputeEvents.Available`. `Ready` supplies `WorkstreamId` and `TemplateId` for `ProvisionAsync`. Availability events are wake hints, not execution grants. The application owns setup, enrollment and administrator elevation. Never ask the user to enter IDs or run a script. Callers can still supply an explicitly approved workstream/template for advanced use.
## Personal development workspaces (3.46.1)

Inside a claimed personal-ticket callback, call `context.Platform.Git.PreparePersonalAsync(new(item.Id, stableKey), token)`.
Request `source-control.personal-work.prepare.v1` separately in the manifest. Core checks current installation approval,
ticket ownership, its retained conversation source, live claim, business repository policy and quota. It selects a private
C-Sweet repository and branch; the agent cannot select another repository or obtain credentials. Use the returned workspace
with the existing Git inspect/publish SDK methods. Personal queue completion and deferral remain SDK-owned.

Compute defaults grant no network access. Local test publication needs explicit inbound and publish-port grants for the
instance and guest port. Outbound access, private networking and public exposure are separate authorities; declaring a
capability does not grant it. The Hyper-V provider supports no-network VMs and explicitly approved `outboundOnly` VMs.
Docker inside a prepared guest image does not add host or outbound authority.

## Isolated source snapshots

Workspace archive size, expanded size, and file-count limits are supplied by the C-Sweet runtime
for each workload. Agent packages do not choose or compile these policy values. Operators can
adjust the matching C-Sweet workspace-sync configuration without rebuilding the SDK or agent.

`git.workspace.sync.v1` transfers an authorized workspace snapshot through Core. `context.Platform.Git.MaterializeAsync` creates a runtime-local writable copy and returns its local path; the platform path from Prepare is an opaque workspace location, not a shared filesystem mount. `UploadAsync` sends edited files back before inspection/publication. Existing edits are preserved on repeated materialization; after runtime loss, the latest uploaded snapshot is restored.

With a work branch and a Git-capable runtime, the workspace client can clone and push commits. See [runtime Git access](runtime-maintainers.md#runtime-git-access-5170) for how the SDK chooses the transfer mode.

Snapshot transfer requires the sync declaration plus existing preparation/publication authority for the exact assignment. No repository coordinates or credentials are accepted. Git metadata, redirected paths and traversal are rejected; local `.csweet` control files are excluded from uploads. An uploaded snapshot does not itself publish a commit.

### Requester-controlled lifetime

SDK 3.46.1 accepts `LifetimeSeconds: 0` for compute retained until the requester calls `DestroyAsync` with the current generation and a stable idempotency key. The broker must explicitly grant this lifetime. A positive duration continues to request timed expiry. `LeaseExpiresAt == DateTimeOffset.MaxValue` means until released. Compute retention grants do not imply network access; publishing still requires an explicit instance-specific grant. Do not destroy a delivered test instance merely because its build task completed: retain it until the user is done testing.

## Release source transfer (5.71.0)

`DeliveryComputeTest` uses the existing `browser-build-archive-v1` compute input. The SDK pages authorized evidence and checks the full ZIP digest. Each transfer operation stages up to 16 MiB as content-addressed 64 KiB parts. Larger candidates use additional operations. The provider stores segments as opaque bytes. Only an ordered list of verified digests goes into the assembly command. The guest checks each segment, the total length and SHA-256, then atomically replaces the source ZIP. Validation checks it again before extraction.

A retained transfer includes its expected environment generation, commit, segment digest, length, current offset and stable submission key. A lost response reuses the same operation. A missing feature causes a durable wait. Keep existing command receipts when upgrading an active run. The SDK still materializes the candidate ZIP in memory and extraction requires enough guest disk space.

## Compute test readiness (3.64.1)

DeliveryComputeTest supports compute-test release bindings without certified packaging. It discovers application-managed project compute options and selects a compatible Docker or static recipe from the immutable source archive. All commands execute inside owned guest compute through existing grants. Source hash, exact command, exit status, HTTP marker, environment generation and provider URL receipts are validated by the platform. Pending operations and authority/setup waits retain durable state; wake hints and five-minute bounded discovery resume progress. Unknown results never authorize replacement command keys. Independent QA and technical review remain required. No host shell, provider credential, automatic network grant or public deployment is added.

### Node development internet access (5.0.4)

Provisioning recovery waits for the platform's observed `destroyed` state before using another stable desired-environment key. The attempt count is saved before submission, bounded to three replacements and available only before any guest command/source upload. Pending cleanup remains a durable wait. Once guest execution begins, unexplained generation changes and unknown command outcomes still stop readiness.

New Node readiness runs select an `outboundOnly` VM and execute normal `npm ci --no-audit --no-fund` inside it. Compute provision/execute and `network.outbound.v1` grants must independently cover that specification; missing approval produces a durable wait. The SDK pins the exact source ZIP and lockfile without enumerating or transferring package tarballs. Existing saved requests retain their terms. The provider owns the development NAT connection and private/metadata destination guards. Local preview publication remains a separate instance-bound permission. Verbose npm tests/build logs remain in `validation.log`; failures return a bounded tail and successful runs preserve the final HTTP marker within the command-output limit.

## Resumable static build input (5.10.0)

`PlatformComputeClient.StageBuildAsync(sourceCommitSha, bytes, token)` retains a 1-byte through 16-MiB archive as installation-owned, hash-checked 64-KiB operating-state parts. It does not run compute or change a VM generation. `UploadBuildAsync(environmentId, expectedGeneration, sourceCommitSha, bytes, stableKey, token)` stages those parts and submits one `compute.execute` operation with `buildArchive` metadata. Persist the request key and operation ID before yielding; resume from durable operation state after a compute wake.

The completed build receipt (`ComputeWorkloadResult.BuildArchive`) must match the expected source, archive SHA-256 and byte length before browser testing. The trusted provider internally resumes matching partial bytes and rejects conflicting input. This data-only transfer neither extracts the archive nor executes application code. Unknown browser/application commands remain ineligible for automatic replay.

Request operating-state read/write and compute execute capabilities separately; current grants remain authoritative. The platform verifies the complete staged archive before admission. Provider input reads require the current node signature, operation and dispatch lease, generation, owning installation and execution grants. There are no public input URLs, arbitrary storage keys or caller-selected paths. Requires matching C-Sweet core and compute provider support; legacy agents remain compatible.

## Optional Node test scripts (5.10.1)

Node readiness runs `npm test --if-present` and the mandatory build, static artifact and exact-source HTTP checks. An absent test script is not a build failure. A declared test still runs and any failure stops readiness; independent QA remains responsible for the accepted criteria.

The older mandatory-test recipe can recover only its verified, completed missing-script failure on unchanged source with no declared test. It retains the failed operation, re-observes the existing successful restore job, then requires new adjacent validation and publication receipts. Unknown, truncated or changed results and defined failing tests do not qualify.
