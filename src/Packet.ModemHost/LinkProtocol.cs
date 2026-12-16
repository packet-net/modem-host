namespace Packet.ModemHost;

/// <summary>
/// The protocol byte of a datagram, which says what it is so that hosts of different protocols can share a channel. The modem does nothing with it but carry it: no filtering. The values are borrowed from AX.25's PID field, with 0x00 added.
/// A host may use any other value.
/// </summary>
public static class LinkProtocol
{
    /// <summary>A whole AX.25 frame (AX.25's PID field has no value for this; 0x00 is added).</summary>
    public const byte Ax25Frame = 0x00;

    /// <summary>Internet Protocol (AX.25 PID 0xCC).</summary>
    public const byte Ip = 0xCC;

    /// <summary>Address Resolution Protocol (AX.25 PID 0xCD).</summary>
    public const byte Arp = 0xCD;

    /// <summary>NET/ROM (AX.25 PID 0xCF).</summary>
    public const byte NetRom = 0xCF;

    /// <summary>No layer 3 protocol (AX.25 PID 0xF0).</summary>
    public const byte NoLayer3 = 0xF0;
}
