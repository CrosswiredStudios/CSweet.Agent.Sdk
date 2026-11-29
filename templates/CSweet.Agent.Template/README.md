# Example Agent

Processes a bounded request for C-Sweet.

| Setting | Value |
| --- | --- |
| Agent ID | `com.example.agent` |
| Agent version | `0.1.0` |
| Primary capability | `example.execute.v1` |
| Default activation | `OnDemand` |
| Web access | `None` |
| SDK | `CSweet.Agent.SDK` 5.47.1 |

The [manifest](csweet-plugin.json) lists the input and output schemas, requested permissions, and event subscriptions. Configure the employee’s reasoning provider and model to handle decision questions and clarification requests.

## Run locally

```powershell
dotnet test
dotnet run --project src/CSweet.Agent.Template -- --self-test
```

The tests and self-test run in memory without C-Sweet credentials.

## Install

Keep `csweet-plugin.json` at the repository root. Import a reviewed GitHub commit in C-Sweet, or place the repository directly under the configured local agent catalog. Review the source, grants, and activation mode before approving installation.
