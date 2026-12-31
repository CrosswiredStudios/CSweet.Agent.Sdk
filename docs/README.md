# Agent SDK documentation

See [incremental decisions and evidence](incremental-decisions.md) for recovery across callbacks, selective correction, evidence lookup and diagnostics.

Start with [Creating an agent](creating-an-agent.md) to take a .NET project from its first callback through testing and import. For the standalone repository layout and completion checklist, use the [agent authoring contract](../AGENT_AUTHORING.md).

## Define and test an agent

| Guide | Use it to |
| --- | --- |
| [Manifest reference](manifest-reference.md) and [JSON Schema](../schemas/csweet-plugin.v2.schema.json) | Describe the executable, capabilities, activation, configuration, and role. |
| [Capabilities and events](capabilities-and-events.md) and [grant catalog](../GRANTS.md) | Choose typed platform calls, request permissions, and subscribe to events. |
| [Operating contract](agent-operating-contract.md) | Set role policy, expose granted model tools, and retain operating assessments. |
| [Testing and release](testing-and-release.md) | Exercise callbacks in memory, replay a delivery, evaluate behavior, and verify an installed revision. |

## Coordinate work

| Guide | Use it to |
| --- | --- |
| [Durable agendas and interactions](durable-agendas-and-interactions.md) | Turn a chat request into owned work and resume when a dependency changes. |
| [Collaboration](collaboration.md) | Request documentation, share a revision, or ask another agent for clarification or review. |
| [Delegation and tracking](delegation-with-tracking.md) | Assign an outcome and keep its requester informed. |
| [Manager agents](manager-agents.md) and [staffing reviews](staffing-reviews.md) | Implement manager callbacks, assess blocked work, and review staffing decisions. |
| [Planning lifecycle](planning-lifecycle.md) and [hierarchical delivery](hierarchical-delivery.md) | Refine scope, staff tasks, and review a specific delivery candidate. |

## Use platform services

| Guide | Use it to |
| --- | --- |
| [Research and checkpoints](research-and-checkpoints.md) | Read public sources through approved tools and checkpoint private execution state. |
| [Model queue and deadlines](llm-queue.md) | Handle acknowledged inference waits and cancellation. |
| [Compute](compute.md) and [browser scenarios](browser-scenarios.md) | Run assigned work in a provisioned environment and collect evidence of browser behavior. |
| [Connectors](connectors.md) | Declare connector actions, account setup, discovery, and resource permissions. |

SDK contributors can find transport, lease, and recovery behavior in the [runtime maintainer guide](runtime-maintainers.md).
