namespace Packet.ModemHost;

// The events of the host interface.
// Plain immutable values. Times are on the modem's clock, in seconds, unless a name says otherwise.

/// <summary>A datagram's burst has left the transmitter. The start point for the host's retry timer.</summary>
/// <param name="Tag">The host's tag on the datagram.</param>
/// <param name="Address">The link address it was for (<see cref="LinkAddress.Everyone"/> for a datagram sent to everyone).</param>
/// <param name="Burst">The burst number it went in.</param>
/// <param name="Format">The format it went at, an opaque number the modem chooses, or null if it has none.</param>
/// <param name="RateBitsPerSecond">That format's rate, bit/s.</param>
/// <param name="AirtimeSeconds">How long the burst was on air.</param>
/// <param name="TimeOutSeconds">When the burst left the transmitter, on the modem's clock.</param>
/// <param name="ReplyWaitTypicalSeconds">The typical reply wait for this burst: from <paramref name="TimeOutSeconds"/> to the start of a prompt reply, including the neighbour's decode of this burst. Once the neighbour's turn-round has been measured this is the median of the recent measured excess over the decode estimate, plus this burst's decode estimate, never below the modem's constant for a burst at this format; until then it is that constant.</param>
/// <param name="ReplyWaitUpperSeconds">The upper reply wait for this burst: the same with the longer notice time used when no carrier indication is supplied and the ordinary access wait a reply that misses the first slot pays, or the high of the recent measured excess plus this burst's decode estimate once one has been measured, never below the modem's upper constant for a burst at this format. A retry before an answer leaves the gap an upper bound, never a short one. Never below <paramref name="ReplyWaitTypicalSeconds"/>.</param>
public readonly record struct TransmittedEvent(HostTag Tag, LinkAddress Address, int Burst, int? Format, double RateBitsPerSecond, double AirtimeSeconds, double TimeOutSeconds,
    double ReplyWaitTypicalSeconds, double ReplyWaitUpperSeconds);

/// <summary>A datagram that will not go out.</summary>
/// <param name="Tag">The host's tag on the datagram.</param>
/// <param name="Reason">Why.</param>
public readonly record struct DroppedEvent(HostTag Tag, DropReason Reason);

/// <summary>How a burst that carried a datagram was addressed.</summary>
public enum Addressing
{
    /// <summary>To this modem: the sender located one of the host's addresses here.</summary>
    ToThisStation = 0,

    /// <summary>To everyone, for no address in particular: a broadcast.</summary>
    ToEveryone = 1,

    /// <summary>To everyone, for one address the sender had not located (<see cref="ReceivedEvent.For"/> is that address, known only by its key). The modem does not filter on it: the datagram may be for one of the host's addresses or for another modem's.</summary>
    ForAddressNotYetLocated = 2,

    /// <summary>The modem cannot tell how the burst was addressed, as a plain KISS modem that sees only opaque frame bytes.</summary>
    Unknown = 3,
}

/// <summary>A datagram arrived.</summary>
/// <param name="Datagram">The datagram.</param>
/// <param name="From">The link address it was sent from, key-only when only its key is known, or null when the modem does not know one.</param>
/// <param name="Protocol">Its protocol byte (see <see cref="LinkProtocol"/>). The modem does nothing with it but carry it: a host ignores datagrams of a protocol it does not speak.</param>
/// <param name="Addressing">How its burst was addressed.</param>
/// <param name="For">The address a burst for an address not yet located is for, key-only when only its key is known, else null.</param>
/// <param name="QualityDb">How well the burst was received, dB, or null when the modem does not measure it.</param>
public readonly record struct ReceivedEvent(ReadOnlyMemory<byte> Datagram, LinkAddress? From, byte Protocol, Addressing Addressing, LinkAddress? For, double? QualityDb);

/// <summary>
/// The header of a burst from another modem has been read: the modem is receiving from that neighbour until the stated end of the burst's transmission. Raised when the header is read, on the modem's thread,
/// before any of the burst's datagrams are handed up. Every one is closed by exactly one <see cref="BurstFinishedEvent"/>, whatever becomes of the burst.
/// </summary>
/// <param name="From">
/// The link address the sender is known by: an address the host has sent to that lives at it, else one learned from its traffic, else <c>default</c> (empty) when no address is known. When the sender has several,
/// the lowest key names it. The same value is carried by the <see cref="BurstFinishedEvent"/> that closes the bracket, whatever is learned while the burst is decoded.
/// </param>
/// <param name="ExpectedEndSeconds">The end of the burst's transmission, on the modem's clock. The header states it, but a short burst's header is read after the burst has ended, so this can be in the past when the event is raised.</param>
public readonly record struct ReceivingEvent(LinkAddress From, double ExpectedEndSeconds);

/// <summary>
/// Everything a burst carried has been handed up, or it can carry nothing: it failed to decode, it was dropped from the decode queue, or it was lost before it could be received.
/// Raised once for each <see cref="ReceivingEvent"/>, after that burst's last datagram (if any), on the modem's thread. A host holding a retry timer for the neighbour may let it run from here.
/// </summary>
/// <param name="From">The address the bracket was opened with, the same value as the <see cref="ReceivingEvent.From"/> that it closes.</param>
/// <param name="Decoded">True when the burst's payload was decoded (a burst with no coded payload counts as decoded when its header was read); false when it failed to decode, was dropped from the decode queue, or was lost.</param>
public readonly record struct BurstFinishedEvent(LinkAddress From, bool Decoded);

/// <summary>A report came back about the path to a modem.</summary>
/// <param name="Address">The link address the host sent to that lives at the modem that sent it.</param>
/// <param name="RecommendedFormat">The format it recommends, or null if none.</param>
/// <param name="Failed">True if it heard a burst from this modem and could not decode it.</param>
public readonly record struct PathReportEvent(LinkAddress Address, int? RecommendedFormat, bool Failed);

/// <summary>Another modem heard a burst from this one and could not decode it. A hint: the modem resends nothing.</summary>
/// <param name="Address">The link address the burst was sent to.</param>
/// <param name="Tags">The tags of the datagrams in that burst.</param>
public readonly record struct BurstNotDecodedEvent(LinkAddress Address, IReadOnlyList<HostTag> Tags);

/// <summary>Where the modem's idea of a link's rate came from.</summary>
public enum LinkKnowledge
{
    /// <summary>First contact: nothing known yet.</summary>
    FirstContact = 0,

    /// <summary>The modem's own estimate from listening.</summary>
    OwnEstimate = 1,

    /// <summary>A report from another modem.</summary>
    Report = 2,

    /// <summary>A fixed value from configuration, as a plain modem gives.</summary>
    Configured = 3,
}

/// <summary>What the modem knows of the link to a link address the host has sent to changed.</summary>
/// <param name="Address">The address.</param>
/// <param name="Located">True when the modem knows where the address lives; the other fields then describe the link to that modem. False when it does not: datagrams for it go to everyone, marked for that address,
/// the format and rate are null, <paramref name="Knowledge"/> is <see cref="LinkKnowledge.FirstContact"/>, and <paramref name="DatagramRoom"/> is the room in a burst to everyone for one address.</param>
/// <param name="Format">The format now used to it, or null if none yet.</param>
/// <param name="RateBitsPerSecond">That format's rate, bit/s, or null: the rate the modem sends to the address at.</param>
/// <param name="RecommendedRateBitsPerSecond">The rate, bit/s, of the format the modem has recommended to the modem the address lives at (what it has told them the path from them supports), or null when it has recommended nothing yet, and for an address not located: the rate in the other direction.</param>
/// <param name="DatagramRoom">The largest datagram, in bytes, one burst to it now carries.</param>
/// <param name="Knowledge">Where the format came from.</param>
/// <param name="AgeSeconds">How old that knowledge is.</param>
/// <param name="Gone">True when the address was located and the modem forgot it: for example, the modem it lived at went unheard. It is then not located.</param>
/// <param name="BurstRoom">The bytes one burst to the address carries within the modem's airtime ceiling, at the format now used, less the modem's own overhead in the burst; a datagram takes its own two-byte length as well.
/// Control items that carry no datagram are not counted, as the modem leaves them out when a datagram would not otherwise fit. For an address not located, the burst is one to everyone for the address, at
/// the modem's first-contact rate. It is the figure a link layer divides by its frame size to get frames per burst.</param>
/// <param name="ReplyWaitTypicalSeconds">The typical reply wait for the path, for a full burst at the current format (the burst room's burst): seconds from <see cref="TransmittedEvent.TimeOutSeconds"/> to the start of a prompt reply. Until the neighbour's turn-round has been measured this is the modem's constant for a full burst at this format; afterwards it is the median of the recent measured excess over the decode plus the full burst's decode estimate, never below that constant. Null for an address not located, where no path is known.</param>
/// <param name="ReplyWaitUpperSeconds">The upper reply wait for the same full burst: the same with the longer notice time used when no carrier indication is supplied and the ordinary access wait a reply that misses the first slot pays, or the high of the recent measured excess plus the full burst's decode estimate once one has been measured, never below the modem's upper constant at this format. It is never below <see cref="LinkStateEvent.ReplyWaitTypicalSeconds"/>. Null for an address not located.
/// A retry timer started at a burst's end takes <see cref="TransmittedEvent.ReplyWaitUpperSeconds"/> for that burst, not this full-burst figure. The measured figures count no time the channel was busy with another modem.</param>
/// <param name="PathState">The path's state: up, being queried, or gone from a query given up until the modem is heard again. Null for an address that has never been located, where there is no path to describe.</param>
public readonly record struct LinkStateEvent(LinkAddress Address, bool Located, int? Format, double? RateBitsPerSecond, double? RecommendedRateBitsPerSecond, int DatagramRoom, LinkKnowledge Knowledge, double AgeSeconds, bool Gone,
    int BurstRoom, double? ReplyWaitTypicalSeconds, double? ReplyWaitUpperSeconds, LinkPathState? PathState);

/// <summary>What the modem knows of the path to a link address.</summary>
public enum LinkPathState
{
    /// <summary>The modem knows where the address lives and is not asking whether the path is still there.</summary>
    Up = 0,

    /// <summary>A burst that asked for a report went unanswered, and the modem is asking with a query until it hears a report or gives up.</summary>
    BeingQueried = 1,

    /// <summary>A query gave up and nothing has been heard since, or the address was located and the modem has forgotten it: for example, the modem it lived at
    /// went unheard. It is not located in the forgetful case; after a give-up the address stays located and its traffic goes again, but the path is not called up until the modem is heard.</summary>
    Gone = 2,
}

/// <summary>The share of a window the channel was busy, split by what held it. Each share is 0 to 1; <see cref="Busy"/> is their sum.</summary>
/// <param name="Busy">The share of the window the channel was busy.</param>
/// <param name="Own">The share held by this modem's own transmissions.</param>
/// <param name="OthersRead">The share held by other modems' bursts that were found and read.</param>
/// <param name="Unreadable">The rest: a signal that could not be read, or the host's carrier indication with nothing decodable under it.</param>
public readonly record struct ChannelOccupancyShare(double Busy, double Own, double OthersRead, double Unreadable);

/// <summary>The channel occupancy is reported at the fixed interval, with the modem's clock on the figures.</summary>
/// <param name="TimeSeconds">The modem's clock when the figures were taken, seconds.</param>
/// <param name="LastMinute">The share of the last minute, split three ways.</param>
/// <param name="LastTenMinutes">The share of the last ten minutes, split three ways.</param>
public readonly record struct ChannelOccupancyEvent(double TimeSeconds, ChannelOccupancyShare LastMinute, ChannelOccupancyShare LastTenMinutes);

/// <summary>The channel became busy or clear.</summary>
/// <param name="Busy">True when busy.</param>
public readonly record struct ChannelBusyEvent(bool Busy);

/// <summary>Push-back for a slow link.</summary>
/// <param name="Address">The address the queue is for.</param>
/// <param name="Writable">False when its queue is full and a send would be refused; true when it has drained.</param>
public readonly record struct CongestionEvent(LinkAddress Address, bool Writable);
