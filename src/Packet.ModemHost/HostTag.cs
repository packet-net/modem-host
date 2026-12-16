namespace Packet.ModemHost;

/// <summary>An opaque tag the host puts on a datagram so that it can recognise the datagram in events and cancel it. The modem compares it and never interprets it.</summary>
public readonly record struct HostTag(long Value);
