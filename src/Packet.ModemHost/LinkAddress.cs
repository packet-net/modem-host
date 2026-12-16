namespace Packet.ModemHost;

/// <summary>
/// A link address, as the host gives it: 1 to 32 opaque bytes that are compared and never interpreted (for AX.25, the bytes of a callsign and SSID in whatever form the host likes).
/// Equal when the bytes are equal. The bytes are copied in, so the value never changes. A modem may send an address on the air as its <see cref="Key"/>, a defined hash of the bytes.
/// </summary>
public readonly struct LinkAddress : IEquatable<LinkAddress>
{
    /// <summary>The most bytes an address has.</summary>
    public const int MaxBytes = 32;

    private readonly byte[]? _bytes;
    private readonly bool _everyone;
    private readonly bool _keyOnly;
    private readonly uint _key;

    /// <summary>Makes an address from a copy of <paramref name="bytes"/>.</summary>
    /// <exception cref="ArgumentException">There are no bytes, or more than <see cref="MaxBytes"/>.</exception>
    public LinkAddress(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes)
        {
            throw new ArgumentException($"A link address is 1 to {MaxBytes} bytes.", nameof(bytes));
        }

        _bytes = bytes.ToArray();
        _key = KeyOf(bytes);
    }

    private LinkAddress(uint key)
    {
        _keyOnly = true;
        _key = key;
        _bytes = [];
    }

    /// <summary>
    /// An address known only by its <see cref="Key"/>, as <see cref="ReceivedEvent.From"/> gives the sender of a datagram, so a host can answer it with that address as it stands. The modem's <c>Send</c> and <c>Cancel(LinkAddress)</c> take it
    /// in place of the full address: the modem keeps one queue for each key, so it reaches the same place. It has no bytes, and is equal only to another made from the same key (the events the modem raises carry the address
    /// that first made the queue, whichever form that was).
    /// </summary>
    public static LinkAddress FromKey(uint key) => new(key);

    /// <summary>True for an address made by <see cref="FromKey"/>.</summary>
    public bool IsKeyOnly => _keyOnly;

    private LinkAddress(bool everyone)
    {
        _everyone = everyone;
        _bytes = [];
    }

    /// <summary>
    /// The reserved address of everyone: a datagram sent to it goes to every station, with no addressee and no report, and events about it (<see cref="TransmittedEvent"/>, <see cref="CongestionEvent"/>)
    /// carry it. It is not equal to any address made from bytes, and has no key.
    /// </summary>
    public static LinkAddress Everyone { get; } = new(true);

    /// <summary>True for <see cref="Everyone"/>.</summary>
    public bool IsEveryone => _everyone;

    /// <summary>True for the value of <c>default</c>, which has no bytes and is no address; the modem's <c>Send</c> refuses it.</summary>
    public bool IsEmpty => !_everyone && !_keyOnly && Bytes.IsEmpty;

    /// <summary>The address's bytes (empty for a default value or <see cref="Everyone"/>).</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>Makes an address from the ASCII bytes of <paramref name="text"/>. A convenience for tests and simple hosts; the modem never reads an address as text.</summary>
    public static LinkAddress FromAscii(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new LinkAddress(System.Text.Encoding.ASCII.GetBytes(text));
    }

    /// <summary>
    /// A defined hash of the address that a modem may send in its place: a CRC-32 (polynomial 0x04C11DB7, started at all ones, most significant bit first, nothing reflected or inverted) run over the address's bytes,
    /// each byte most significant bit first, sent most significant byte first. OFDM-FM sends addresses this way. A host compares it with the key of a <see cref="ReceivedEvent"/>'s For address to tell whether a datagram was meant for one of its addresses.
    /// </summary>
    /// <exception cref="InvalidOperationException">The address is <see cref="Everyone"/> or empty: they have no key.</exception>
    public uint Key
    {
        get
        {
            if (_everyone || (!_keyOnly && Bytes.IsEmpty))
            {
                throw new InvalidOperationException("Everyone and the empty address have no key.");
            }

            return _key;
        }
    }

    /// <summary>The key of an address made of these bytes (see <see cref="Key"/>), without making the address. Allocates nothing.</summary>
    public static uint KeyOf(ReadOnlySpan<byte> bytes)
    {
        Span<byte> bits = stackalloc byte[bytes.Length * 8];
        for (int i = 0; i < bytes.Length; i++)
        {
            for (int j = 0; j < 8; j++)
            {
                bits[(i * 8) + j] = (byte)((bytes[i] >> (7 - j)) & 1);
            }
        }

        return BitCrc.Crc32(bits);
    }

    /// <inheritdoc />
    public bool Equals(LinkAddress other) => _everyone == other._everyone && _keyOnly == other._keyOnly && (_keyOnly ? _key == other._key : Bytes.SequenceEqual(other.Bytes));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is LinkAddress other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(_everyone);
        hash.Add(_keyOnly);
        if (_keyOnly)
        {
            hash.Add(_key);
        }
        else
        {
            hash.AddBytes(Bytes);
        }

        return hash.ToHashCode();
    }

    /// <summary>The bytes in hex, for logs ("everyone" for <see cref="Everyone"/>).</summary>
    public override string ToString() => _everyone ? "everyone" : _keyOnly ? "key " + _key.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(Bytes);

    /// <summary>Equal when the bytes are equal.</summary>
    public static bool operator ==(LinkAddress left, LinkAddress right) => left.Equals(right);

    /// <summary>Not equal when the bytes differ.</summary>
    public static bool operator !=(LinkAddress left, LinkAddress right) => !left.Equals(right);
}

/// <summary>
/// CRC-32 over bits held one to a byte (0 or 1), most significant bit first, nothing reflected and nothing inverted at the end:
/// polynomial 0x04C11DB7, started at all ones.
/// </summary>
internal static class BitCrc
{
    /// <summary>The CRC-32 of the bits, as a number whose top bit is the first check bit sent.</summary>
    public static uint Crc32(ReadOnlySpan<byte> bits) => Run(bits, 0x04C11DB7u, 0xFFFFFFFFu);

    private static uint Run(ReadOnlySpan<byte> bits, uint poly, uint init)
    {
        uint reg = init;
        foreach (byte b in bits)
        {
            uint top = (reg >> 31) & 1;
            reg <<= 1;
            if ((top ^ (uint)(b & 1)) != 0)
            {
                reg ^= poly;
            }
        }

        return reg;
    }
}
