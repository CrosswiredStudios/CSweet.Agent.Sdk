using CSweet.Agent.SDK;
using Xunit;

public sealed class DocumentOutputTests
{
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
