using System.ClientModel;
using System.Globalization;
using Microsoft.Extensions.AI;
using OpenAI;

namespace CSweet.Agent.Testing;

/// <summary>
/// An OpenAI-compatible model endpoint for live-model tests: either the model under test or the judge. Configure each
/// separately, so a small local model can be tested while a stronger model judges.
/// </summary>
/// <param name="BaseUrl">The API base URL, including <c>/v1</c>, for example <c>http://localhost:8000/v1</c>.</param>
/// <param name="Model">The served model ID.</param>
/// <param name="ApiKey">The API key, or null for endpoints that need none. Read it from an environment variable.</param>
/// <param name="Temperature">Sampling temperature applied when the caller sets none.</param>
/// <param name="MaxOutputTokens">Output budget applied when the caller sets none.</param>
public sealed record TestModelEndpoint(Uri BaseUrl, string Model, string? ApiKey = null, float? Temperature = null,
    int? MaxOutputTokens = null)
{
    /// <summary>Environment prefix for the model under test.</summary>
    public const string ModelUnderTestPrefix = "CSWEET_TEST_MODEL";

    /// <summary>Environment prefix for the judge model.</summary>
    public const string JudgePrefix = "CSWEET_JUDGE_MODEL";

    /// <summary>
    /// Reads <c>{prefix}_URL</c> and <c>{prefix}_MODEL</c>, plus the optional <c>{prefix}_API_KEY_VARIABLE</c> (the name
    /// of the environment variable that holds the key, never the key itself), <c>{prefix}_TEMPERATURE</c> and
    /// <c>{prefix}_MAX_OUTPUT_TOKENS</c>. Returns null when the URL or model is unset, so a test can skip itself.
    /// The existing <c>CSWEET_REVIEW_MODEL</c> variables work with this method too.
    /// </summary>
    public static TestModelEndpoint? FromEnvironment(string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var url = Environment.GetEnvironmentVariable(prefix + "_URL");
        var model = Environment.GetEnvironmentVariable(prefix + "_MODEL");
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(model)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUrl) || baseUrl.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"{prefix}_URL must be an absolute http or https URL.");
        var keyVariable = Environment.GetEnvironmentVariable(prefix + "_API_KEY_VARIABLE");
        string? key = null;
        if (!string.IsNullOrWhiteSpace(keyVariable))
        {
            key = Environment.GetEnvironmentVariable(keyVariable);
            if (string.IsNullOrEmpty(key))
                throw new InvalidOperationException($"{prefix}_API_KEY_VARIABLE names {keyVariable}, which is not set.");
        }
        return new TestModelEndpoint(baseUrl, model.Trim(), key,
            Number(prefix + "_TEMPERATURE", value => float.Parse(value, CultureInfo.InvariantCulture)),
            Number(prefix + "_MAX_OUTPUT_TOKENS", value => int.Parse(value, CultureInfo.InvariantCulture)));
    }

    /// <summary>Creates a chat client for this endpoint. Dispose it after the test.</summary>
    public IChatClient CreateChatClient()
    {
        var client = new OpenAIClient(new ApiKeyCredential(ApiKey ?? "not-required"), new OpenAIClientOptions { Endpoint = BaseUrl })
            .GetChatClient(Model).AsIChatClient();
        if (Temperature is null && MaxOutputTokens is null) return client;
        return client.AsBuilder().ConfigureOptions(options =>
        {
            options.Temperature ??= Temperature;
            options.MaxOutputTokens ??= MaxOutputTokens;
        }).Build();
    }

    /// <summary>The settings that identify this endpoint in a report, without the key.</summary>
    public override string ToString() =>
        $"{Model} at {BaseUrl} (temperature {Temperature?.ToString(CultureInfo.InvariantCulture) ?? "default"}, " +
        $"max output {MaxOutputTokens?.ToString(CultureInfo.InvariantCulture) ?? "default"})";

    private static T? Number<T>(string name, Func<string, T> parse) where T : struct
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return parse(value.Trim()); }
        catch (FormatException) { throw new InvalidOperationException($"{name} is not a valid number."); }
    }
}
