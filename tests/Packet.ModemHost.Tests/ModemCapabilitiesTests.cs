using System.Reflection;
using Packet.ModemHost;

namespace Packet.ModemHost.Tests;

public class ModemCapabilitiesTests
{
    private static readonly bool[] AllFalse =
    [
        false, false, false, false, false, false, false, false, false, false, false, false, false,
    ];

    private static readonly bool[] AllTrue =
    [
        true, true, true, true, true, true, true, true, true, true, true, true, true,
    ];

    private static bool[] Values(ModemCapabilities capabilities) =>
    [
        capabilities.Adaptive,
        capabilities.ExactTransmitted,
        capabilities.Cancel,
        capabilities.ChannelBusy,
        capabilities.ReceivingBracket,
        capabilities.ReplyWait,
        capabilities.PathReport,
        capabilities.BurstNotDecoded,
        capabilities.Congestion,
        capabilities.Occupancy,
        capabilities.ExpeditedFirstSlot,
        capabilities.SenderAddress,
        capabilities.Quality,
    ];

    [Fact]
    public void A_new_statement_has_every_capability_false()
    {
        Values(new ModemCapabilities()).Should().Equal(AllFalse);
        typeof(ModemCapabilities).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType == typeof(bool))
            .Should().HaveCount(13);
    }

    [Fact]
    public void AdaptiveModem_has_every_capability_true()
    {
        Values(ModemCapabilities.AdaptiveModem).Should().Equal(AllTrue);
        ModemCapabilities.AdaptiveModem.Should().NotBe(new ModemCapabilities());
    }

    [Fact]
    public void PlainModem_has_every_capability_false()
    {
        Values(ModemCapabilities.PlainModem).Should().Equal(AllFalse);
        ModemCapabilities.PlainModem.Should().Be(new ModemCapabilities());
    }

    [Fact]
    public void A_field_can_be_changed_in_a_copy_without_touching_the_presets()
    {
        ModemCapabilities withAckMode = ModemCapabilities.PlainModem with { ExactTransmitted = true };
        Values(withAckMode).Count(value => value).Should().Be(1);
        withAckMode.ExactTransmitted.Should().BeTrue();
        ModemCapabilities.PlainModem.ExactTransmitted.Should().BeFalse();
    }
}
