using CSweet.Agent.SDK;
using Xunit;

public sealed class DocumentOutputTests
{
    [Fact]
    public void Single_file_transport_requires_the_exact_authorized_target()
    {
        const string reply = """{"pricing/renderer.json":"{\"divisor\":100}"}""";
        Assert.Equal("""{"divisor":100}""",DocumentOutput.ExactJsonFile(reply,"pricing/renderer.json"));
        Assert.Equal(reply,DocumentOutput.ExactJsonFile(reply,"other.json"));
        Assert.Equal(reply,DocumentOutput.ExactJsonFile(reply));
        const string several = """{"a.json":"{}","a.json":"[]"}""";
        Assert.Equal(several,DocumentOutput.ExactJsonFile(several,"a.json"));
        Assert.Null(DocumentOutput.ExactJsonFile("""{"a.json":"{broken"}""","a.json"));
    }

    [Theory]
    [InlineData("```json\n{}\n```", "{}")]
    [InlineData("```JSON\r\n[4]\r\n```", "[4]")]
    [InlineData("  {\"a\": 42}", "{\"a\": 42}")]
    [InlineData("```json\n{}\n```\ncomment", null)]
    [InlineData("```json\n{} {}\n```", null)]
    [InlineData("```text\n{}\n```", null)]
    [InlineData("{", null)]
    [InlineData("Explanation\n{}", null)]
    public void Assigned_json_must_be_one_complete_value(string response, string? expected) =>
        Assert.Equal(expected,DocumentOutput.ExactJsonFile(response));

    [Theory]
    [InlineData("Ordre de livraison approuvé. Aucune date fixée.")]
    [InlineData("Only the delivery sequence is requested. No deadline.")]
    [InlineData("Use placeholder art and reject `TODO` comments.")]
    public void A_short_answer_does_not_need_a_role_template(string answer) =>
        DocumentOutput.RequireCompleteDraft(answer);

    [Theory]
    [InlineData("  ")]
    [InlineData("## Schedule\nTODO: fill this in")]
    [InlineData("No dates.\n| Review | TBD |")]
    public void An_unfinished_draft_is_a_local_correctable_error(string answer) =>
        Assert.Throws<DocumentDraftException>(() => DocumentOutput.RequireCompleteDraft(answer));
}
