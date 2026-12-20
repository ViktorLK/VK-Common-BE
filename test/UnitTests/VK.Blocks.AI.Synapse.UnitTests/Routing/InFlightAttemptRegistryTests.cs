using VK.Blocks.AI.Synapse.Routing.Internal;

namespace VK.Blocks.AI.Synapse.UnitTests.Routing;

public sealed class InFlightAttemptRegistryTests
{
    [Fact]
    public void Register_And_MarkObserved_InvokesCallbackOnce()
    {
        var registry = new InFlightAttemptRegistry();
        int count = 0;

        registry.Register("res-1", () => count++);
        registry.MarkObserved("res-1");
        registry.MarkObserved("res-1");

        count.Should().Be(1);
    }

    [Fact]
    public void Unregister_PreventsCallbackInvocation()
    {
        var registry = new InFlightAttemptRegistry();
        int count = 0;

        registry.Register("res-2", () => count++);
        registry.Unregister("res-2");
        registry.MarkObserved("res-2");

        count.Should().Be(0);
    }

    [Fact]
    public void BlankReservationIds_AreIgnored()
    {
        var registry = new InFlightAttemptRegistry();
        int count = 0;

        registry.Register("   ", () => count++);
        registry.MarkObserved(null);
        registry.MarkObserved("   ");
        registry.Unregister(null);
        registry.Unregister("");

        count.Should().Be(0);
    }
}
