using System.Threading.Tasks;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Business;
using Xunit;

namespace VK.Blocks.Validation.Business.UnitTests.Business;

public sealed class StateTransitionRuleTests : VKUnitTestBase<StateTransitionRuleTests>
{
    private enum DocumentState : byte { Draft = 0, Submitted = 1, Published = 2, Archived = 3 }

    private sealed record Document(DocumentState Current, DocumentState Target);

    [Fact]
    public async Task ValidateAsync_WithValidTransition_ShouldSucceed()
    {
        var rule = new StateTransitionRule<Document, DocumentState>(
            d => d.Current,
            d => d.Target,
            (curr, next) => curr == DocumentState.Draft && next == DocumentState.Submitted);

        var context = new VKValidationContext<Document>(new Document(DocumentState.Draft, DocumentState.Submitted));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeValid();
    }

    [Fact]
    public async Task ValidateAsync_WithInvalidTransition_ShouldFail()
    {
        var rule = new StateTransitionRule<Document, DocumentState>(
            d => d.Current,
            d => d.Target,
            (curr, next) => curr == DocumentState.Draft && next == DocumentState.Submitted);

        var context = new VKValidationContext<Document>(new Document(DocumentState.Draft, DocumentState.Archived));
        var result = await rule.ValidateAsync(context);

        result.ShouldBeInvalid();
        result.ShouldHaveErrorCode(VKValidationCodes.State);
    }
}
