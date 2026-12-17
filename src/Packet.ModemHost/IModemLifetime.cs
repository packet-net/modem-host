namespace Packet.ModemHost;

/// <summary>
/// Optional: a modem whose link to its hardware can go away. A host looks for it with <c>is</c>; a modem without it never says it has closed.
/// </summary>
public interface IModemLifetime
{
    /// <summary>True once the modem has closed. It becomes true no later than <see cref="Closed"/> is raised.</summary>
    bool IsClosed { get; }

    /// <summary>Raised once, after every waiting datagram has dropped with <see cref="DropReason.LinkClosed"/>, on the modem's thread. Nothing follows it.</summary>
    event Action? Closed;
}
