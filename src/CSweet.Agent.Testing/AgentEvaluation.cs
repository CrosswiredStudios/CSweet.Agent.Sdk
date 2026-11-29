using System.Globalization;
using System.Text.Json;
using CSweet.Agent.SDK;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace CSweet.Agent.Testing;

/// <summary>
/// Turns what an agent did in an <see cref="AgentTestRuntime"/> into a Microsoft Agent Framework <see cref="EvalItem"/>,
/// so scenario tests can use the framework's evaluators. Each journaled capability call becomes a tool call named after
/// the capability, followed by its result or error. <see cref="EvalChecks.ToolCalledCheck(string[])"/> and
/// <see cref="EvalChecks.ToolCallArgsMatch"/> then check platform calls without a model.
/// </summary>
public static class AgentEvaluation
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Builds an evaluation item from the runtime's call journal.
    /// </summary>
    /// <param name="runtime">The runtime the agent ran against.</param>
    /// <param name="query">What the scenario asked of the agent, for example the event or turn under test.</param>
    /// <param name="response">The agent's visible reply, if the scenario has one.</param>
    /// <param name="expectedCalls">Calls the agent should have made, built with <see cref="Expect"/>.</param>
    public static EvalItem ToEvalItem(AgentTestRuntime runtime, string query, string? response = null,
        IEnumerable<ExpectedToolCall>? expectedCalls = null)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var conversation = new List<ChatMessage> { new(ChatRole.User, query) };
        foreach (var call in runtime.Calls)
        {
            var id = "call-" + call.Sequence.ToString(CultureInfo.InvariantCulture);
            conversation.Add(new(ChatRole.Assistant, [new FunctionCallContent(id, call.Capability, Arguments(call.Arguments))]));
            conversation.Add(new(ChatRole.Tool, [new FunctionResultContent(id,
                call.Succeeded ? call.Result?.GetRawText() : "Error: " + call.Error)]));
        }
        var reply = response ?? "";
        conversation.Add(new(ChatRole.Assistant, reply));
        return new EvalItem(query, reply, conversation) { ExpectedToolCalls = expectedCalls?.ToList() };
    }

    /// <summary>
    /// Describes a capability call the agent should make. Arguments are an object, such as an anonymous type, and only
    /// the properties given are checked. They go through the same conversion as recorded calls: numbers become
    /// <see cref="int"/>, <see cref="long"/> or <see cref="double"/>, and nested objects and arrays compare as JSON text.
    /// </summary>
    public static ExpectedToolCall Expect(string capability, object? arguments = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        if (arguments is null) return new ExpectedToolCall(capability);
        var expected = Arguments(JsonSerializer.SerializeToElement(arguments, Web));
        return new ExpectedToolCall(capability, expected.ToDictionary(x => x.Key, x => x.Value!, StringComparer.OrdinalIgnoreCase));
    }

    // EvalChecks.ToolCallArgsMatch compares values with object.Equals, so recorded and expected arguments must use
    // identical plain types. Null values are omitted, as the framework ignores them.
    internal static Dictionary<string, object?> Arguments(JsonElement arguments)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (arguments.ValueKind != JsonValueKind.Object) return result;
        foreach (var property in arguments.EnumerateObject())
            if (Value(property.Value) is { } value) result[property.Name] = value;
        return result;
    }

    internal static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.Number when value.TryGetInt32(out var number) => number,
        JsonValueKind.Number when value.TryGetInt64(out var large) => large,
        JsonValueKind.Number => value.GetDouble(),
        _ => value.GetRawText()
    };
}
