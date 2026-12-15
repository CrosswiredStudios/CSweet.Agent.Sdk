# C-Sweet Agent SDK

Build .NET 10 agents and service plugins for C-Sweet. Your agent implements typed callbacks for work and events. The SDK authenticates the runtime, receives work, reports progress, and calls platform services under the installation’s current grants.

[Authoring guide](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/creating-an-agent.md) · [Documentation index](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/README.md) · [Release notes](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/tree/main/releases)

## Try the greeting agent

From the root of an SDK checkout, run the sample with the .NET 10 SDK. The self-test calls `hello.say.v1` in memory, so it works without a running C-Sweet instance or credentials.

```powershell
dotnet run --project samples/HelloAgent/src/HelloAgent -- --self-test
```

The result contains `"message": "Hello, C-Sweet!"`. The [handler](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/samples/HelloAgent/src/HelloAgent/HelloAgent.cs) validates the name and reports progress. Its [test](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/samples/HelloAgent/tests/HelloAgent.Tests/HelloAgentTests.cs) checks both the greeting and the progress update.

## Create your own agent

Install the template from the SDK checkout, then generate a standalone project. The template pins `CSweet.Agent.SDK` 5.62.0 and creates the executable, tests, and root `csweet-plugin.json` for import.

```powershell
dotnet new install ./templates/CSweet.Agent.Template
dotnet new csweet-agent --name ResearchAgent --output ../ResearchAgent `
  --AgentId com.example.research-agent --DisplayName "Research Agent" `
  --PublisherId com.example --PublisherName "Example" `
  --PrimaryCapability research.answer.v1
cd ../ResearchAgent
dotnet test
```

Implement the capability in the generated agent class and describe its input and output in the manifest. To add the SDK to an existing .NET 10 project, run `dotnet add package CSweet.Agent.SDK --version 5.62.0` in its project directory. Follow the [authoring guide](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/creating-an-agent.md) for host registration, callbacks, and import.

## Working with the platform

| Task | Where to start |
| --- | --- |
| Declare the work your agent provides and the permissions it needs | [Manifest reference](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/manifest-reference.md) and [capabilities and events](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/capabilities-and-events.md) |
| Keep work moving across turns, restarts, and redelivery | [Durable agendas and interactions](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/durable-agendas-and-interactions.md) |
| Test a handoff and inspect the calls an agent attempted | [Testing and evaluation](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/testing-and-release.md#testing-sdk-deliveries-in-a-standalone-checkout) |
| Find guidance for managers, research, compute, or connectors | [Documentation by task](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/docs/README.md) |

## Contributing

Run `dotnet test CSweetAgentSdk.slnx` from the checkout root. See the [contributor instructions](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/AGENTS.md) for package checks and the [security policy](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/SECURITY.md) for private reporting. The SDK is released under the [MIT license](https://github.com/CrosswiredStudios/CSweet.Agent.Sdk/blob/main/LICENSE).

## Structured attachment requests

`AgentAttachmentRequest` lets an agent request one image or document and extract a typed proposal using its granted model profile. After authenticating the conversation and checking user intent, send `Prompt` when a file is needed and call `ExtractAsync<T>` on the new broker event. Provide a schema and a validator. Confirm the proposed values with the user before applying consequential changes. See `AgentAttachmentRequestTests` for an inventory example.

The host resolves the opaque reference for the selected model. The agent receives neither the storage location nor raw bytes. Treat original uploads as retained conversation records and disclose provider processing before requesting sensitive material. Only request `platform.llm.chat-stream.v1` when needed.

