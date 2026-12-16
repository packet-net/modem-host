namespace Packet.ModemHost;

/// <summary>
/// What a modem can do, so a host can tell an adaptive modem from a plain one. Every field is false by default, so a modem built before a field is added still compiles.
/// A host branches on the individual fields it needs, never on <see cref="Adaptive"/> alone. docs/contract.md says what a host may rely on when a field is false.
/// </summary>
public sealed record ModemCapabilities
{
    /// <summary>Rate, format and room change per address, and <see cref="LinkStateEvent"/> describes a real path. False: a fixed-rate modem whose link state is one configured answer, raised once for an address the first time the host sends to it and returned by <see cref="IPacketModem.Snapshot"/>.</summary>
    public bool Adaptive { get; init; }

    /// <summary><see cref="IPacketModem.Transmitted"/> is raised when the burst has left the transmitter, not on write. False: it is raised when the frame is written, and its time and airtime are estimates.</summary>
    public bool ExactTransmitted { get; init; }

    /// <summary><see cref="IPacketModem.Cancel(HostTag)"/> and <see cref="IPacketModem.Cancel(LinkAddress)"/> remove queued datagrams.</summary>
    public bool Cancel { get; init; }

    /// <summary><see cref="IPacketModem.ChannelBusy"/> is raised.</summary>
    public bool ChannelBusy { get; init; }

    /// <summary><see cref="IPacketModem.Receiving"/> and <see cref="IPacketModem.BurstFinished"/> bracket each received burst.</summary>
    public bool ReceivingBracket { get; init; }

    /// <summary>The reply wait figures on <see cref="TransmittedEvent"/> and <see cref="LinkStateEvent"/> are filled. False: the figures on <see cref="TransmittedEvent"/> are zero and not to be used.</summary>
    public bool ReplyWait { get; init; }

    /// <summary><c>reportWanted</c> is carried and <see cref="IPacketModem.PathReport"/> is raised.</summary>
    public bool PathReport { get; init; }

    /// <summary><see cref="IPacketModem.BurstNotDecoded"/> is raised.</summary>
    public bool BurstNotDecoded { get; init; }

    /// <summary><see cref="IPacketModem.Congestion"/> is raised.</summary>
    public bool Congestion { get; init; }

    /// <summary><see cref="IPacketModem.ChannelOccupancyReported"/> is raised.</summary>
    public bool Occupancy { get; init; }

    /// <summary>An expedited datagram can use the priority slot on air. False: expedited only moves ahead in the modem's own queue.</summary>
    public bool ExpeditedFirstSlot { get; init; }

    /// <summary><see cref="ReceivedEvent"/> says who sent the datagram and whom it was for. False: <see cref="ReceivedEvent.From"/> and <see cref="ReceivedEvent.For"/> are null and <see cref="ReceivedEvent.Addressing"/> is <see cref="Addressing.Unknown"/>.</summary>
    public bool SenderAddress { get; init; }

    /// <summary><see cref="ReceivedEvent"/> carries a quality figure in <see cref="ReceivedEvent.QualityDb"/>. False: it is null.</summary>
    public bool Quality { get; init; }

    /// <summary>Everything an adaptive modem provides.</summary>
    public static ModemCapabilities AdaptiveModem { get; } = new()
    {
        Adaptive = true,
        ExactTransmitted = true,
        Cancel = true,
        ChannelBusy = true,
        ReceivingBracket = true,
        ReplyWait = true,
        PathReport = true,
        BurstNotDecoded = true,
        Congestion = true,
        Occupancy = true,
        ExpeditedFirstSlot = true,
        SenderAddress = true,
        Quality = true,
    };

    /// <summary>A plain fixed-rate modem without ACKMODE: no cancel, no channel busy, no receiving bracket, no reply waits, approximate transmitted times, no modem-originated events.</summary>
    public static ModemCapabilities PlainModem { get; } = new();
}
