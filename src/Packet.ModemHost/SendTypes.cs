namespace Packet.ModemHost;

/// <summary>How urgent a datagram is: ordinary ones wait their turn for the channel; an expedited one (an acknowledgement or response) may use the first slot after a burst.</summary>
public enum SendPriority
{
    /// <summary>Waits for the channel to be clear for the priority window plus a random slot delay.</summary>
    Ordinary = 0,

    /// <summary>Goes in the first slot after a burst.</summary>
    Expedited = 1,
}

/// <summary>Why a datagram never went out.</summary>
public enum DropReason
{
    /// <summary>The host cancelled it.</summary>
    Cancelled = 0,

    /// <summary>It waited too long, for example a KISS TNC that never acknowledged it.</summary>
    Expired = 1,

    /// <summary>The link's format fell after the datagram was accepted, and the datagram is now larger than one burst at the format carries. The host sees the new room in <see cref="LinkStateEvent"/>.</summary>
    NoLongerFits = 2,

    /// <summary>The link to the modem closed, for example a KISS TNC's connection, before the datagram went.</summary>
    LinkClosed = 3,
}

/// <summary>What the modem's <c>Send</c> did with a datagram.</summary>
public enum SendResult
{
    /// <summary>The datagram is queued. Its fate is told by the modem's <c>Transmitted</c> or <c>Dropped</c> event.</summary>
    Accepted = 0,

    /// <summary>The datagram is larger than one burst to that address carries at the format it would go at now (<see cref="LinkStateEvent.DatagramRoom"/>). The modem never splits a datagram.</summary>
    TooLarge = 1,

    /// <summary>The queue to that address holds its limit of airtime. The modem's <c>Congestion</c> event says when it is writable again.</summary>
    QueueFull = 2,

    /// <summary>The modem has no identity yet (<c>SetIdentity</c>) and does not transmit. Nothing is queued.</summary>
    NoIdentity = 3,
}

/// <summary>What the modem's <c>SetIdentity</c> did.</summary>
public enum IdentityResult
{
    /// <summary>The callsign is the modem's: it was set, or it was already this one. Nothing changes if it was.</summary>
    Accepted = 0,

    /// <summary>Not 1 to 16 characters of A to Z, 0 to 9, '/' and '-'. Nothing changes.</summary>
    Invalid = 1,

    /// <summary>The modem has a different callsign already. Nothing changes: to change callsign, make a new modem instance.</summary>
    Different = 2,
}
