using Packet.ModemHost;
using Packet.ModemHost.Tests.Support;

namespace Packet.ModemHost.Tests;

/// <summary>Details of PlainFakeModem itself, not rules of the modem contract.</summary>
public class PlainFakeModemSelfTests
{
    private static readonly LinkAddress Alice = LinkAddress.FromAscii("M0LTE-1");
    private static readonly LinkAddress Bob = LinkAddress.FromAscii("G9XYZ");

    [Fact]
    public void Airtime_is_estimated_from_length_and_rate()
    {
        var modem = new PlainFakeModem(rateBitsPerSecond: 4800);
        modem.SetIdentity("M0LTE-1");
        modem.NowSeconds = 7.5;
        var transmitted = new List<TransmittedEvent>();
        modem.Transmitted += transmitted.Add;

        modem.Send(new byte[] { 1, 2, 3 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);

        transmitted.Should().ContainSingle();
        transmitted[0].AirtimeSeconds.Should().BeApproximately(3 * 8 / 4800.0, 1e-12);
        transmitted[0].TimeOutSeconds.Should().Be(7.5);
    }

    [Fact]
    public void Burst_numbers_increment_and_wrap_modulo_16()
    {
        var modem = new PlainFakeModem();
        modem.SetIdentity("M0LTE-1");
        var bursts = new List<int>();
        modem.Transmitted += e => bursts.Add(e.Burst);

        for (int i = 0; i < 17; i++)
        {
            modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(i)).Should().Be(SendResult.Accepted);
        }

        int[] expected = [.. Enumerable.Range(0, 16), 0];
        bursts.Should().Equal(expected);
    }

    [Fact]
    public void Written_lists_datagrams_in_write_order()
    {
        var modem = new PlainFakeModem { HoldWrites = true };
        modem.SetIdentity("M0LTE-1");

        modem.Send(new byte[] { 1 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(1)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 2 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(2)).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 3 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(3), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        modem.Send(new byte[] { 4 }, Bob, Alice, LinkProtocol.Ax25Frame, new HostTag(4), priority: SendPriority.Expedited).Should().Be(SendResult.Accepted);
        for (int i = 0; i < 4; i++)
        {
            modem.ReleaseNextWrite();
        }

        modem.Written.Select(datagram => datagram[0]).Should().Equal(1, 3, 4, 2);
    }
}
