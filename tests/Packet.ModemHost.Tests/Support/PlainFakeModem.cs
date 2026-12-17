namespace Packet.ModemHost.Tests.Support;

/// <summary>
/// A plain modem for tests, behaving as a KISS TNC behind the interface can. Everything in its
/// capability statement is false except <c>ExactTransmitted</c> when it is built with ACKMODE.
/// It accepts and ignores addresses, ignores <c>reportWanted</c>, moves expedited datagrams ahead
/// of ordinary ones only in its own queue, never cancels, raises one configured <see cref="LinkState"/>
/// per address the first time the host sends to it and no other modem-originated events, settles
/// ACKMODE writes to <see cref="Transmitted"/> on the echo or to <see cref="Dropped"/> with
/// <see cref="DropReason.Expired"/> after an injectable timeout, and drops what is waiting with
/// <see cref="DropReason.LinkClosed"/> then raises <see cref="Closed"/> once when closed.
/// </summary>
internal sealed class PlainFakeModem : IPacketModem, IModemLifetime
{
    private readonly List<Pending> _expedited = [];
    private readonly List<Pending> _ordinary = [];
    private readonly List<Pending> _pendingAcks = [];
    private readonly List<LinkAddress> _sentTo = [];
    private readonly List<byte[]> _written = [];
    private readonly bool _ackMode;
    private readonly double _rateBitsPerSecond;
    private readonly int _format;
    private readonly int _datagramRoom;
    private readonly double _echoTimeoutSeconds;
    private string? _callsign;
    private Pending? _inFlight;
    private int _nextBurst;
    private bool _closed;

    public PlainFakeModem(bool ackMode = false, double rateBitsPerSecond = 1200, int format = 0, int datagramRoom = 2048, double echoTimeoutSeconds = 120)
    {
        if (!double.IsFinite(rateBitsPerSecond) || rateBitsPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rateBitsPerSecond));
        }

        if (format is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(format));
        }

        if (datagramRoom < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(datagramRoom));
        }

        if (!double.IsFinite(echoTimeoutSeconds) || echoTimeoutSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(echoTimeoutSeconds));
        }

        _ackMode = ackMode;
        _rateBitsPerSecond = rateBitsPerSecond;
        _format = format;
        _datagramRoom = datagramRoom;
        _echoTimeoutSeconds = echoTimeoutSeconds;
        Capabilities = ModemCapabilities.PlainModem with { ExactTransmitted = ackMode };
    }

    public ModemCapabilities Capabilities { get; }

    /// <summary>The injected clock, in seconds. The test sets it; nothing waits on real time.</summary>
    public double NowSeconds { get; set; }

    /// <summary>When true, a write waits until <see cref="ReleaseNextWrite"/>; the first send starts the held write at once.</summary>
    public bool HoldWrites { get; set; }

    public string? Callsign => _callsign;

    /// <summary>The datagrams written to the TNC, in write order.</summary>
    public IReadOnlyList<byte[]> Written => _written;

    public bool IsClosed => _closed;

    public event Action? Closed;

    public event Action<LinkStateEvent>? LinkState;

#pragma warning disable CS0067 // A plain modem declares the interface's events and never raises these.
    public event Action<ReceivedEvent>? Received;

    public event Action<ReceivingEvent>? Receiving;

    public event Action<BurstFinishedEvent>? BurstFinished;

    public event Action<TransmittedEvent>? Transmitted;

    public event Action<DroppedEvent>? Dropped;

    public event Action<ChannelBusyEvent>? ChannelBusy;

    public event Action<PathReportEvent>? PathReport;

    public event Action<BurstNotDecodedEvent>? BurstNotDecoded;

    public event Action<CongestionEvent>? Congestion;

    public event Action<ChannelOccupancyEvent>? ChannelOccupancyReported;
#pragma warning restore CS0067

    public IdentityResult SetIdentity(string callsign)
    {
        if (!IsValidCallsign(callsign))
        {
            return IdentityResult.Invalid;
        }

        if (_callsign is null)
        {
            _callsign = callsign;
            return IdentityResult.Accepted;
        }

        return _callsign == callsign ? IdentityResult.Accepted : IdentityResult.Different;
    }

    public SendResult Send(ReadOnlyMemory<byte> datagram, LinkAddress to, LinkAddress from, byte protocol, HostTag tag, bool reportWanted = false, SendPriority priority = SendPriority.Ordinary)
    {
        if (datagram.IsEmpty || datagram.Length > 65535)
        {
            throw new ArgumentException("A datagram is 1 to 65535 bytes.", nameof(datagram));
        }

        if (to.IsEmpty)
        {
            throw new ArgumentException("A datagram needs an address to go to.", nameof(to));
        }

        if (from.IsEmpty || from.IsEveryone)
        {
            throw new ArgumentException("A datagram needs one of the host's own addresses to be sent from.", nameof(from));
        }

        if (_closed)
        {
            throw new InvalidOperationException("The modem is closed.");
        }

        if (_callsign is null)
        {
            return SendResult.NoIdentity;
        }

        if (datagram.Length > _datagramRoom)
        {
            return SendResult.TooLarge;
        }

        if (!to.IsEveryone)
        {
            // One station per key: a key-only address reaches the station first sent to by its full address, and events carry that first address.
            int known = _sentTo.FindIndex(a => a.Key == to.Key);
            if (known < 0)
            {
                _sentTo.Add(to);
                LinkState?.Invoke(ConfiguredLinkState(to));
            }
            else
            {
                to = _sentTo[known];
            }
        }

        var item = new Pending(datagram.ToArray(), to, tag, priority == SendPriority.Expedited);
        (item.Expedited ? _expedited : _ordinary).Add(item);
        Drain();
        return SendResult.Accepted;
    }

    public int Cancel(HostTag tag) => 0;

    public int Cancel(LinkAddress address) => 0;

    public IReadOnlyList<LinkStateEvent> Snapshot()
    {
        var snapshot = new List<LinkStateEvent>(_sentTo.Count);
        foreach (LinkAddress address in _sentTo)
        {
            snapshot.Add(ConfiguredLinkState(address));
        }

        return snapshot;
    }

    /// <summary>Raises a frame from the TNC as a plain modem's <see cref="Received"/> event.</summary>
    public void ReceiveKissFrame(ReadOnlyMemory<byte> frame)
    {
        Received?.Invoke(new ReceivedEvent(
            frame.ToArray(),
            From: null,
            Protocol: LinkProtocol.Ax25Frame,
            Addressing: Addressing.Unknown,
            For: null,
            QualityDb: null));
    }

    /// <summary>Completes the held write at the head of the queue and starts the next one if writes are held.</summary>
    public void ReleaseNextWrite()
    {
        if (_inFlight is null)
        {
            return;
        }

        Pending item = _inFlight;
        _inFlight = null;
        Write(item);
        if (HoldWrites)
        {
            _inFlight = Dequeue();
        }
        else
        {
            Drain();
        }
    }

    /// <summary>Delivers the TNC's ACKMODE echo for an id: completes the oldest pending tag with those low 16 bits. Unknown and duplicate echoes are ignored.</summary>
    public void EchoAck(ushort id)
    {
        for (int i = 0; i < _pendingAcks.Count; i++)
        {
            Pending item = _pendingAcks[i];
            if ((ushort)(item.Tag.Value & 0xFFFF) == id)
            {
                _pendingAcks.RemoveAt(i);
                Transmit(item);
                return;
            }
        }
    }

    /// <summary>Drops every datagram still waiting for its ACKMODE echo that has waited at least the timeout on <see cref="NowSeconds"/>, with <see cref="DropReason.Expired"/>.</summary>
    public void ExpireEchoTimeouts()
    {
        if (_closed)
        {
            return;
        }

        for (int i = 0; i < _pendingAcks.Count;)
        {
            Pending item = _pendingAcks[i];
            if (NowSeconds - item.WrittenAtSeconds >= _echoTimeoutSeconds)
            {
                _pendingAcks.RemoveAt(i);
                Dropped?.Invoke(new DroppedEvent(item.Tag, DropReason.Expired));
            }
            else
            {
                i++;
            }
        }
    }

    /// <summary>
    /// Closes the link to the modem: every datagram still waiting, in a held write, in the queue or for an ACKMODE echo,
    /// ends in <see cref="DroppedEvent"/> with <see cref="DropReason.LinkClosed"/>. Idempotent; a <see cref="Send"/> after close throws.
    /// </summary>
    public void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        List<Pending> waiting = [];
        if (_inFlight is not null)
        {
            waiting.Add(_inFlight);
            _inFlight = null;
        }

        waiting.AddRange(_pendingAcks);
        waiting.AddRange(_expedited);
        waiting.AddRange(_ordinary);
        _pendingAcks.Clear();
        _expedited.Clear();
        _ordinary.Clear();
        foreach (Pending item in waiting)
        {
            Dropped?.Invoke(new DroppedEvent(item.Tag, DropReason.LinkClosed));
        }

        Closed?.Invoke();
    }

    private void Drain()
    {
        while (!HoldWrites)
        {
            _inFlight ??= Dequeue();
            if (_inFlight is null)
            {
                return;
            }

            Pending item = _inFlight;
            _inFlight = null;
            Write(item);
        }

        _inFlight ??= Dequeue();
    }

    private Pending? Dequeue()
    {
        if (_expedited.Count > 0)
        {
            Pending item = _expedited[0];
            _expedited.RemoveAt(0);
            return item;
        }

        if (_ordinary.Count > 0)
        {
            Pending item = _ordinary[0];
            _ordinary.RemoveAt(0);
            return item;
        }

        return null;
    }

    private void Write(Pending item)
    {
        _written.Add(item.Datagram);
        if (_ackMode)
        {
            item.WrittenAtSeconds = NowSeconds;
            _pendingAcks.Add(item);
            return;
        }

        Transmit(item);
    }

    private void Transmit(Pending item)
    {
        int burst = _nextBurst;
        _nextBurst = (_nextBurst + 1) & 0x0F;
        Transmitted?.Invoke(new TransmittedEvent(
            item.Tag,
            item.To,
            burst,
            _format,
            _rateBitsPerSecond,
            item.Datagram.Length * 8.0 / _rateBitsPerSecond,
            NowSeconds,
            0,
            0));
    }

    private LinkStateEvent ConfiguredLinkState(LinkAddress address) => new(
        Address: address,
        Located: true,
        Format: _format,
        RateBitsPerSecond: _rateBitsPerSecond,
        RecommendedRateBitsPerSecond: null,
        DatagramRoom: _datagramRoom,
        Knowledge: LinkKnowledge.Configured,
        AgeSeconds: 0,
        Gone: false,
        BurstRoom: _datagramRoom,
        ReplyWaitTypicalSeconds: null,
        ReplyWaitUpperSeconds: null,
        PathState: null);

    private static bool IsValidCallsign(string? callsign)
    {
        if (string.IsNullOrEmpty(callsign) || callsign.Length > 16)
        {
            return false;
        }

        foreach (char c in callsign)
        {
            if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '/' || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class Pending(byte[] datagram, LinkAddress to, HostTag tag, bool expedited)
    {
        public byte[] Datagram { get; } = datagram;

        public LinkAddress To { get; } = to;

        public HostTag Tag { get; } = tag;

        public bool Expedited { get; } = expedited;

        public double WrittenAtSeconds { get; set; }
    }
}
