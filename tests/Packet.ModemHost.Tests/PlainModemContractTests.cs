using Packet.ModemHost;
using Packet.ModemHost.Tests.Support;

namespace Packet.ModemHost.Tests;

public class PlainModemContractTests
{
    private static readonly LinkAddress Alice = LinkAddress.FromAscii("M0LTE-1");
    private static readonly LinkAddress Bob = LinkAddress.FromAscii("G9XYZ");
    private static readonly LinkAddress Carol = LinkAddress.FromAscii("M0ABC");

    [Fact]
    public void Plain_capabilities_are_all_false_and_ackmode_only_adds_exact_transmitted()
    {
        new PlainFakeModem().Capabilities.Should().Be(ModemCapabilities.PlainModem);
        new PlainFakeModem(ackMode: true).Capabilities.Should()
            .Be(ModemCapabilities.PlainModem with { ExactTransmitted = true });
    }

    [Fact]
    public void SetIdentity_checks_and_keeps_the_callsign_and_no_identity_refuses_sends_first()
    {
        var modem = new PlainFakeModem(datagramRoom: 4);
        var outcomes = RecordOutcomes(modem);

        modem.SetIdentity("").Should().Be(IdentityResult.Invalid);
        modem.SetIdentity("M0LTE1234567890AB").Should().Be(IdentityResult.Invalid);
        modem.SetIdentity("m0lte-1").Should().Be(IdentityResult.Invalid);
        modem.Callsign.Should().BeNull();

        modem.Send(new byte[5], Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.NoIdentity);
        outcomes.All.Should().BeEmpty();

        modem.SetIdentity("M0LTE-1").Should().Be(IdentityResult.Accepted);
        modem.Callsign.Should().Be("M0LTE-1");
        modem.SetIdentity("M0LTE-1").Should().Be(IdentityResult.Accepted);
        modem.SetIdentity("M0LTE-2").Should().Be(IdentityResult.Different);
        modem.Callsign.Should().Be("M0LTE-1");

        modem.Send(new byte[5], Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.TooLarge);
        outcomes.All.Should().BeEmpty();
    }

    [Fact]
    public void Send_refuses_malformed_arguments_and_copies_the_datagram()
    {
        var modem = new PlainFakeModem();
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        ((Action)(() => modem.Send(ReadOnlyMemory<byte>.Empty, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => modem.Send(new byte[65536], Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => modem.Send(new byte[] { 1 }, default, Alice, LinkProtocol.Ax25Frame, new HostTag(1))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => modem.Send(new byte[] { 1 }, Bob, default, LinkProtocol.Ax25Frame, new HostTag(1))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => modem.Send(new byte[] { 1 }, Bob, LinkAddress.Everyone, LinkProtocol.Ax25Frame, new HostTag(1))))
            .Should().Throw<ArgumentException>();
        outcomes.All.Should().BeEmpty();

        byte[] datagram = [1, 2, 3];
        modem.Send(datagram, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        datagram[0] = 99;
        modem.Written.Should().HaveCount(1);
        modem.Written[0].Should().Equal(1, 2, 3);
        outcomes.Transmitted.Should().HaveCount(1);
        outcomes.Transmitted[0].Tag.Should().Be(new HostTag(2));
    }

    [Fact]
    public void Every_accepted_datagram_ends_in_exactly_one_transmitted_or_dropped_event()
    {
        var modem = new PlainFakeModem(datagramRoom: 4);
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        var sent = new (HostTag Tag, LinkAddress To)[]
        {
            (new HostTag(10), Bob),
            (new HostTag(11), Carol),
            (new HostTag(12), Bob),
            (new HostTag(13), LinkAddress.Everyone),
        };
        foreach ((HostTag tag, LinkAddress to) in sent)
        {
            modem.Send(new byte[] { 1, 2, 3, 4 }, to, Alice, LinkProtocol.Ax25Frame, tag).Should().Be(SendResult.Accepted);
        }

        modem.Send(new byte[] { 1, 2, 3, 4, 5 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(14)).Should().Be(SendResult.TooLarge);

        foreach ((HostTag tag, LinkAddress to) in sent)
        {
            int transmitted = outcomes.Transmitted.Count(e => e.Tag == tag);
            int dropped = outcomes.Dropped.Count(e => e.Tag == tag);
            (transmitted + dropped).Should().Be(1, "an accepted datagram has exactly one outcome");
            transmitted.Should().Be(1);
            outcomes.Transmitted.Single(e => e.Tag == tag).Address.Should().Be(to);
        }

        outcomes.All.Should().HaveCount(sent.Length);
        outcomes.Dropped.Should().BeEmpty();
    }

    [Fact]
    public void Transmitted_is_raised_on_write_with_configured_details_and_zero_reply_waits()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 4800, format: 3, datagramRoom: 300);
        modem.SetIdentity("M0LTE-1");
        modem.NowSeconds = 12.5;
        var outcomes = RecordOutcomes(modem);

        modem.Send(new byte[] { 1, 2, 3 }, Bob, Alice, LinkProtocol.Ip, new HostTag(7)).Should().Be(SendResult.Accepted);
        outcomes.Transmitted.Should().HaveCount(1, "without ACKMODE Transmitted is raised on write");
        TransmittedEvent first = outcomes.Transmitted[0];
        first.Tag.Should().Be(new HostTag(7));
        first.Address.Should().Be(Bob);
        first.Format.Should().Be(3);
        first.RateBitsPerSecond.Should().Be(4800);
        first.TimeOutSeconds.Should().Be(12.5);
        first.ReplyWaitTypicalSeconds.Should().Be(0);
        first.ReplyWaitUpperSeconds.Should().Be(0);

        modem.NowSeconds = 13.0;
        modem.Send(new byte[] { 4 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(8)).Should().Be(SendResult.Accepted);
        outcomes.Transmitted.Should().HaveCount(2);
        outcomes.Transmitted[1].TimeOutSeconds.Should().Be(13.0);
    }

    [Fact]
    public void With_ackmode_transmitted_waits_for_the_tnc_echo()
    {
        var modem = new PlainFakeModem(ackMode: true);
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        modem.Send(new byte[] { 1, 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(0x1_2345)).Should().Be(SendResult.Accepted);
        outcomes.All.Should().BeEmpty("a write is not the burst leaving the transmitter");

        modem.EchoAck(0x9999);
        outcomes.All.Should().BeEmpty();

        modem.EchoAck(0x2345);
        outcomes.Transmitted.Should().HaveCount(1);
        outcomes.Transmitted[0].Tag.Should().Be(new HostTag(0x1_2345));

        modem.EchoAck(0x2345);
        outcomes.All.Should().HaveCount(1, "a duplicate echo is ignored");
    }

    [Fact]
    public void Ackmode_echo_timeout_drops_an_unechoed_datagram_with_expired()
    {
        var modem = new PlainFakeModem(ackMode: true, echoTimeoutSeconds: 30);
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        modem.NowSeconds = 100;
        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(0x1001)).Should().Be(SendResult.Accepted);
        modem.NowSeconds = 115;
        modem.Send(new byte[] { 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(0x1002)).Should().Be(SendResult.Accepted);
        outcomes.All.Should().BeEmpty();

        modem.NowSeconds = 129.9;
        modem.ExpireEchoTimeouts();
        outcomes.All.Should().BeEmpty("neither echo has waited the timeout");

        modem.NowSeconds = 130;
        modem.ExpireEchoTimeouts();
        outcomes.Dropped.Should().Equal(new DroppedEvent(new HostTag(0x1001), DropReason.Expired));
        outcomes.Transmitted.Should().BeEmpty();

        modem.EchoAck(0x1002);
        outcomes.Transmitted.Should().HaveCount(1);
        outcomes.Transmitted[0].Tag.Should().Be(new HostTag(0x1002));

        modem.EchoAck(0x1001);
        outcomes.All.Should().HaveCount(2, "an echo after the timeout is ignored");
    }

    [Fact]
    public void Expedited_moves_ahead_only_in_the_queue_and_cancel_removes_nothing()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 1200) { HoldWrites = true };
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 3 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(3), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 4 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(4), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        outcomes.All.Should().BeEmpty();

        modem.Cancel(new HostTag(2)).Should().Be(0);
        modem.Cancel(Bob).Should().Be(0);
        outcomes.All.Should().BeEmpty();
        modem.Snapshot().Should().HaveCount(1);

        for (int i = 0; i < 4; i++)
        {
            modem.ReleaseNextWrite();
        }

        outcomes.Transmitted.Select(e => e.Tag).Should().Equal(
            new HostTag(1), new HostTag(3), new HostTag(4), new HostTag(2));
        outcomes.Dropped.Should().BeEmpty();
    }

    [Fact]
    public void Close_drops_every_waiting_datagram_with_link_closed()
    {
        var modem = new PlainFakeModem(ackMode: true) { HoldWrites = true };
        modem.SetIdentity("M0LTE-1");
        var outcomes = RecordOutcomes(modem);

        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        modem.ReleaseNextWrite();
        modem.Send(new byte[] { 3 }, Carol, Alice, LinkProtocol.Ax25Frame, new HostTag(3)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 4 }, Carol, Alice, LinkProtocol.Ax25Frame, new HostTag(4), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        outcomes.All.Should().BeEmpty();

        modem.Close();

        outcomes.Transmitted.Should().BeEmpty();
        outcomes.Dropped.Should().OnlyContain(dropped => dropped.Reason == DropReason.LinkClosed);
        outcomes.Dropped.Select(dropped => dropped.Tag).OrderBy(tag => tag.Value)
            .Should().Equal(new HostTag(1), new HostTag(2), new HostTag(3), new HostTag(4));
        outcomes.All.Should().HaveCount(4, "each waiting datagram has exactly one outcome");

        modem.Close();
        modem.EchoAck(1);
        outcomes.All.Should().HaveCount(4, "closing twice and a late echo raise nothing more");

        ((Action)(() => modem.Send(new byte[] { 5 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(5))))
            .Should().Throw<InvalidOperationException>();
        outcomes.All.Should().HaveCount(4);
    }

    [Fact]
    public void Closed_is_raised_once_after_every_link_closed_drop_and_nothing_follows_it()
    {
        var modem = new PlainFakeModem(ackMode: true) { HoldWrites = true };
        modem.SetIdentity("M0LTE-1");
        var sequence = new List<string>();
        var closedSeenAsClosed = new List<bool>();
        modem.Dropped += e => sequence.Add($"Dropped:{e.Tag.Value}:{e.Reason}");
        modem.Transmitted += e => sequence.Add($"Transmitted:{e.Tag.Value}");
        modem.Closed += () =>
        {
            sequence.Add("Closed");
            closedSeenAsClosed.Add(modem.IsClosed);
        };
        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        modem.ReleaseNextWrite();
        modem.IsClosed.Should().BeFalse();
        sequence.Should().BeEmpty();

        modem.Close();

        sequence.Should().HaveCount(3);
        sequence.Take(2).Should().OnlyContain(s => s.EndsWith(":LinkClosed") && s.StartsWith("Dropped:"));
        sequence[2].Should().Be("Closed", "Closed follows every LinkClosed drop");
        closedSeenAsClosed.Should().Equal(true);
        modem.IsClosed.Should().BeTrue();

        modem.Close();
        modem.EchoAck(1);
        modem.ExpireEchoTimeouts();
        sequence.Should().HaveCount(3, "nothing follows Closed, and it is not raised twice");
    }

    [Fact]
    public void A_closed_modem_with_nothing_waiting_still_raises_closed()
    {
        var modem = new PlainFakeModem();
        IModemLifetime lifetime = modem;
        int closed = 0;
        int dropped = 0;
        modem.Dropped += _ => dropped++;
        lifetime.Closed += () => closed++;
        lifetime.IsClosed.Should().BeFalse();

        modem.Close();

        closed.Should().Be(1);
        dropped.Should().Be(0);
        lifetime.IsClosed.Should().BeTrue();
        (modem is IModemLifetime).Should().BeTrue("a host finds the interface with is");
    }

    [Fact]
    public void Received_for_a_kiss_frame_has_no_sender_no_addressee_no_quality_and_protocol_0x00()
    {
        var modem = new PlainFakeModem();
        var received = new List<ReceivedEvent>();
        modem.Received += received.Add;
        var silent = RecordNeverRaisedEvents(modem);
        var outcomes = RecordOutcomes(modem);

        modem.ReceiveKissFrame(new byte[] { 0xAA, 0xBB, 0xCC, 0x00 });

        received.Should().HaveCount(1);
        ReceivedEvent e = received[0];
        e.Datagram.ToArray().Should().Equal(0xAA, 0xBB, 0xCC, 0x00);
        e.From.Should().BeNull();
        e.For.Should().BeNull();
        e.QualityDb.Should().BeNull();
        e.Protocol.Should().Be(0x00);
        e.Protocol.Should().Be(LinkProtocol.Ax25Frame);
        e.Addressing.Should().Be(Addressing.Unknown);
        silent.Should().BeEmpty();
        outcomes.All.Should().BeEmpty();
    }

    [Fact]
    public void Plain_modem_raises_one_configured_link_state_on_first_send_and_no_other_adaptive_events()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 4800, format: 3, datagramRoom: 300);
        modem.SetIdentity("M0LTE-1");
        var linkStates = new List<LinkStateEvent>();
        modem.LinkState += linkStates.Add;
        var silent = RecordNeverRaisedEvents(modem);
        var outcomes = RecordOutcomes(modem);

        modem.ReceiveKissFrame(new byte[] { 5, 6 });
        linkStates.Should().BeEmpty();

        modem.Send(new byte[] { 1, 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1), reportWanted: true).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 3 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 4 }, LinkAddress.Everyone, Alice, LinkProtocol.Ax25Frame, new HostTag(3)).Should().Be(SendResult.Accepted);
        modem.Cancel(new HostTag(1)).Should().Be(0);
        modem.Cancel(Bob).Should().Be(0);
        modem.ReceiveKissFrame(new byte[] { 7 });

        linkStates.Should().HaveCount(1, "one configured answer for Bob on the first send, and none for a second send, everyone or a received frame");
        LinkStateEvent link = linkStates[0];
        link.Address.Should().Be(Bob);
        link.Located.Should().BeTrue();
        link.Format.Should().Be(3);
        link.RateBitsPerSecond.Should().Be(4800);
        link.RecommendedRateBitsPerSecond.Should().BeNull("a plain modem recommends nothing to anyone");
        link.DatagramRoom.Should().Be(300);
        link.BurstRoom.Should().Be(300);
        link.Knowledge.Should().Be(LinkKnowledge.Configured);
        link.AgeSeconds.Should().Be(0);
        link.Gone.Should().BeFalse();
        link.PathState.Should().BeNull();
        link.ReplyWaitTypicalSeconds.Should().BeNull();
        link.ReplyWaitUpperSeconds.Should().BeNull();
        silent.Should().BeEmpty();
        outcomes.Transmitted.Should().HaveCount(3);
        outcomes.Dropped.Should().BeEmpty();
    }

    [Fact]
    public void Snapshot_gives_one_fixed_configured_answer_per_address_sent_to()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 9600, format: 4, datagramRoom: 300);
        modem.SetIdentity("M0LTE-1");
        var linkStates = new List<LinkStateEvent>();
        modem.LinkState += linkStates.Add;
        var silent = RecordNeverRaisedEvents(modem);

        modem.Snapshot().Should().BeEmpty();

        modem.Send(new byte[] { 42 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 42 }, Carol, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 42 }, LinkAddress.Everyone, Alice, LinkProtocol.Ax25Frame, new HostTag(3)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 42 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(4)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[301], LinkAddress.FromAscii("M0XYZ"), Alice, LinkProtocol.Ax25Frame, new HostTag(5)).Should().Be(SendResult.TooLarge);

        IReadOnlyList<LinkStateEvent> snapshot = modem.Snapshot();
        snapshot.Select(e => e.Address).Should().Equal(Bob, Carol);
        snapshot.Should().Equal(linkStates, "Snapshot gives the same answer as the LinkState raised on the first send");
        foreach (LinkStateEvent link in snapshot)
        {
            link.Located.Should().BeTrue();
            link.Format.Should().Be(4);
            link.RateBitsPerSecond.Should().Be(9600);
            link.RecommendedRateBitsPerSecond.Should().BeNull("a plain modem recommends nothing to anyone");
            link.DatagramRoom.Should().Be(300);
            link.BurstRoom.Should().Be(300);
            link.Knowledge.Should().Be(LinkKnowledge.Configured);
            link.AgeSeconds.Should().Be(0);
            link.Gone.Should().BeFalse();
            link.PathState.Should().BeNull();
            link.ReplyWaitTypicalSeconds.Should().BeNull();
            link.ReplyWaitUpperSeconds.Should().BeNull();
        }

        silent.Should().BeEmpty();
    }

    [Fact]
    public void Key_only_and_everyone_addresses_are_accepted_and_transmitted_carries_the_address_given()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 1200);
        modem.SetIdentity("M0LTE-1");
        var linkStates = new List<LinkStateEvent>();
        modem.LinkState += linkStates.Add;
        var outcomes = RecordOutcomes(modem);
        LinkAddress keyOnlyBob = LinkAddress.FromKey(Bob.Key);
        LinkAddress keyOnlyAlice = LinkAddress.FromKey(Alice.Key);

        modem.Send(new byte[] { 7, 8, 9 }, keyOnlyBob, keyOnlyAlice, LinkProtocol.Ax25Frame, new HostTag(0x1234)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 0 }, LinkAddress.Everyone, Alice, LinkProtocol.Ax25Frame, new HostTag(0x1235)).Should().Be(SendResult.Accepted);

        outcomes.Transmitted.Should().HaveCount(2);
        outcomes.Transmitted[0].Address.Should().Be(keyOnlyBob);
        outcomes.Transmitted[0].Tag.Should().Be(new HostTag(0x1234));
        outcomes.Transmitted[1].Address.Should().Be(LinkAddress.Everyone);
        linkStates.Select(e => e.Address).Should().Equal(keyOnlyBob);
        modem.Snapshot().Select(e => e.Address).Should().Equal(keyOnlyBob);
    }

    [Fact]
    public void An_address_and_its_key_only_form_are_one_station_and_events_carry_the_first_address_given()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 1200);
        modem.SetIdentity("M0LTE-1");
        var linkStates = new List<LinkStateEvent>();
        modem.LinkState += linkStates.Add;
        var outcomes = RecordOutcomes(modem);

        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 2 }, LinkAddress.FromKey(Bob.Key), Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);

        linkStates.Select(e => e.Address).Should().Equal(Bob);
        modem.Snapshot().Select(e => e.Address).Should().Equal(Bob);
        outcomes.Transmitted.Select(e => e.Address).Should().Equal(Bob, Bob);
    }

    private static Outcomes RecordOutcomes(PlainFakeModem modem)
    {
        var outcomes = new Outcomes();
        modem.Transmitted += outcomes.Transmitted.Add;
        modem.Dropped += outcomes.Dropped.Add;
        return outcomes;
    }

    private static List<string> RecordNeverRaisedEvents(PlainFakeModem modem)
    {
        var raised = new List<string>();
        modem.Receiving += _ => raised.Add("Receiving");
        modem.BurstFinished += _ => raised.Add("BurstFinished");
        modem.ChannelBusy += _ => raised.Add("ChannelBusy");
        modem.PathReport += _ => raised.Add("PathReport");
        modem.BurstNotDecoded += _ => raised.Add("BurstNotDecoded");
        modem.Congestion += _ => raised.Add("Congestion");
        modem.ChannelOccupancyReported += _ => raised.Add("ChannelOccupancyReported");
        return raised;
    }

    private sealed class Outcomes
    {
        public List<TransmittedEvent> Transmitted { get; } = [];

        public List<DroppedEvent> Dropped { get; } = [];

        public List<HostTag> All => [.. Transmitted.Select(e => e.Tag), .. Dropped.Select(e => e.Tag)];
    }
}
