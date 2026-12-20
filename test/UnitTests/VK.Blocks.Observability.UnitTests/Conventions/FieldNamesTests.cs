using FluentAssertions;
using VK.Blocks.Observability;

namespace VK.Blocks.Observability.UnitTests.Conventions;

public sealed class FieldNamesTests
{
    [Fact]
    public void Constants_ShouldHaveCorrectValues()
    {
        // Assert
        FieldNames.TraceId.Should().Be("trace.id");
        FieldNames.SpanId.Should().Be("span.id");
        FieldNames.ParentSpanId.Should().Be("span.parent_id");
        FieldNames.UserId.Should().Be("vk.user.id");
        FieldNames.TenantId.Should().Be("vk.tenant.id");
        FieldNames.ResultSuccess.Should().Be("result.success");
        FieldNames.ResultFailure.Should().Be("result.failure");
    }
}





