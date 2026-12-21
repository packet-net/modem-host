namespace Packet.ModemHost;

/// <summary>
/// The modem as a packet host sees it: requests from the host and events from the modem.
/// The contract a modem keeps is in docs/contract.md.
/// </summary>
/// <remarks>
/// A modem accepts <see cref="SetIdentity"/>, <see cref="Send"/>, <see cref="Cancel(HostTag)"/>, <see cref="Cancel(LinkAddress)"/> and <see cref="Snapshot"/> from any thread, outside its own event handlers, and serialises them itself.
/// <see cref="NowSeconds"/> may also be read from inside a handler. A modem may raise an event on its own thread with its own lock held. A handler returns promptly, copies any memory it keeps,
/// and calls nothing on the modem except <see cref="NowSeconds"/> and <see cref="IModemLifetime.IsClosed"/> when available. Handlers of one event run in subscription order.
/// Every datagram that <see cref="Send"/> accepts ends in exactly one <see cref="Transmitted"/> or one <see cref="Dropped"/> event.
/// </remarks>
public interface IPacketModem
{
    /// <summary>What this modem can do. A host branches on the fields it needs, not on a whole statement. Every field is false unless the modem sets it.</summary>
    ModemCapabilities Capabilities { get; }

    /// <summary>
    /// The modem's clock, in seconds. Every time in an event is on this clock (for example <see cref="ReceivingEvent.ExpectedEndSeconds"/>).
    /// This is the one modem member an event handler may call: it reads the clock while the modem's lock may be held and raises nothing.
    /// </summary>
    double NowSeconds { get; }

    /// <summary>
    /// Gives the modem the callsign its transmitter identifies with. Until it has one the modem does not transmit and <see cref="Send"/> returns <see cref="SendResult.NoIdentity"/>.
    /// The callsign is 1 to 16 characters of upper-case A to Z, digits 0 to 9, '/' and '-'. Giving the same callsign again is accepted and changes nothing; a different one is refused:
    /// to change callsign, make a new modem. It is not a link address, and several modems may use the same one.
    /// </summary>
    IdentityResult SetIdentity(string callsign);

    /// <summary>
    /// Queues a datagram for a link address, or for <see cref="LinkAddress.Everyone"/>, and says whether it was taken. The datagram's bytes are copied.
    /// An accepted datagram ends in exactly one <see cref="Transmitted"/> or one <see cref="Dropped"/> event. A refused send queues nothing and raises nothing for the datagram.
    /// The identity is checked first: with no identity the answer is <see cref="SendResult.NoIdentity"/>, even when the datagram is too large or the queue is full. Then the size and the queue are checked.
    /// A modem may raise events before this returns.
    /// </summary>
    /// <param name="datagram">The datagram, 1 to 65535 bytes.</param>
    /// <param name="to">The link address it is for, or <see cref="LinkAddress.Everyone"/>. A key-only address reaches the same queue as the full address with its key.</param>
    /// <param name="from">The link address it is sent from: one of the host's own, not <see cref="LinkAddress.Everyone"/>.</param>
    /// <param name="protocol">The protocol byte (see <see cref="LinkProtocol"/>), carried unchanged. The modem does not filter on it.</param>
    /// <param name="tag">The host's tag, returned in <see cref="Transmitted"/> and <see cref="Dropped"/> and used by <see cref="Cancel(HostTag)"/>. Several datagrams may share one.</param>
    /// <param name="reportWanted">Ask for a report on the path. Carried only when <see cref="ModemCapabilities.PathReport"/> is true; otherwise ignored.</param>
    /// <param name="priority">Expedited for an acknowledgement or response.</param>
    /// <exception cref="ArgumentException">The datagram is empty or over 65535 bytes, <paramref name="to"/> is empty, or <paramref name="from"/> is empty or <see cref="LinkAddress.Everyone"/>.</exception>
    SendResult Send(ReadOnlyMemory<byte> datagram, LinkAddress to, LinkAddress from, byte protocol, HostTag tag, bool reportWanted = false, SendPriority priority = SendPriority.Ordinary);

    /// <summary>
    /// Drops every queued datagram with this tag that has not gone into a burst and raises <see cref="Dropped"/> with <see cref="DropReason.Cancelled"/> for each; returns how many were removed.
    /// A datagram already in a burst cannot be recalled. A modem with <see cref="ModemCapabilities.Cancel"/> false returns 0, removes nothing and raises nothing.
    /// </summary>
    int Cancel(HostTag tag);

    /// <summary>
    /// Drops every queued datagram for a link address that has not gone into a burst and raises <see cref="Dropped"/> with <see cref="DropReason.Cancelled"/> for each; returns how many were removed.
    /// A key-only address reaches the same queue as the full address with its key. A datagram already in a burst cannot be recalled.
    /// A modem with <see cref="ModemCapabilities.Cancel"/> false returns 0, removes nothing and raises nothing.
    /// </summary>
    int Cancel(LinkAddress address);

    /// <summary>
    /// What the modem knows of every link address the host has sent to, taken now, in the order they were first sent to. <see cref="LinkAddress.Everyone"/> has no entry.
    /// A modem with <see cref="ModemCapabilities.Adaptive"/> false gives one fixed answer from configuration per address, marked <see cref="LinkKnowledge.Configured"/>: the same answer as the <see cref="LinkState"/> it raised when the host first sent to that address.
    /// </summary>
    IReadOnlyList<LinkStateEvent> Snapshot();

    /// <summary>Raised for each datagram received. The datagram's memory is valid only during the call: copy it to keep it. With <see cref="ModemCapabilities.SenderAddress"/> false, <see cref="ReceivedEvent.From"/> and <see cref="ReceivedEvent.For"/> are null and <see cref="ReceivedEvent.Addressing"/> is <see cref="Addressing.Unknown"/>; with <see cref="ModemCapabilities.Quality"/> false, <see cref="ReceivedEvent.QualityDb"/> is null.</summary>
    event Action<ReceivedEvent>? Received;

    /// <summary>Raised when the header of a burst from another modem has been read, before any of its datagrams, only when <see cref="ModemCapabilities.ReceivingBracket"/> is true. Every one is closed by exactly one <see cref="BurstFinished"/> with the same <see cref="ReceivingEvent.From"/>.</summary>
    event Action<ReceivingEvent>? Receiving;

    /// <summary>Raised after the last datagram of a burst opened by <see cref="Receiving"/>, or when it carried nothing, only when <see cref="ModemCapabilities.ReceivingBracket"/> is true.</summary>
    event Action<BurstFinishedEvent>? BurstFinished;

    /// <summary>Raised when a datagram's burst has left the transmitter (<see cref="ModemCapabilities.ExactTransmitted"/> true), or on write and approximate when false. With <see cref="ModemCapabilities.ReplyWait"/> false its reply wait figures are zero and not to be used.</summary>
    event Action<TransmittedEvent>? Transmitted;

    /// <summary>Raised for a datagram that will not go out. Every accepted datagram gets exactly one of this or <see cref="Transmitted"/>.</summary>
    event Action<DroppedEvent>? Dropped;

    /// <summary>Raised when what the modem knows of a link changes: with <see cref="ModemCapabilities.Adaptive"/> true, when a measured path changes; with it false, once per address with <see cref="LinkKnowledge.Configured"/> the first time the host sends to it. <see cref="Snapshot"/> gives the same answer.</summary>
    event Action<LinkStateEvent>? LinkState;

    /// <summary>Raised when the channel becomes busy or clear, only when <see cref="ModemCapabilities.ChannelBusy"/> is true.</summary>
    event Action<ChannelBusyEvent>? ChannelBusy;

    /// <summary>Raised when a report came back about the path, only when <see cref="ModemCapabilities.PathReport"/> is true.</summary>
    event Action<PathReportEvent>? PathReport;

    /// <summary>Raised when another modem heard a burst from this one and could not decode it, only when <see cref="ModemCapabilities.BurstNotDecoded"/> is true.</summary>
    event Action<BurstNotDecodedEvent>? BurstNotDecoded;

    /// <summary>Raised when a queue fills or drains, only when <see cref="ModemCapabilities.Congestion"/> is true.</summary>
    event Action<CongestionEvent>? Congestion;

    /// <summary>Raised at the occupancy reporting interval, only when <see cref="ModemCapabilities.Occupancy"/> is true.</summary>
    event Action<ChannelOccupancyEvent>? ChannelOccupancyReported;
}
