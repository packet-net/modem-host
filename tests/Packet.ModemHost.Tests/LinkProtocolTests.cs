using Packet.ModemHost;

namespace Packet.ModemHost.Tests;

public class LinkProtocolTests
{
    [Fact]
    public void The_Protocol_Constants_Are_The_Values_The_Document_Lists()
    {
        LinkProtocol.Ax25Frame.Should().Be(0x00);
        LinkProtocol.Ip.Should().Be(0xCC);
        LinkProtocol.Arp.Should().Be(0xCD);
        LinkProtocol.NetRom.Should().Be(0xCF);
        LinkProtocol.NoLayer3.Should().Be(0xF0);
    }
}
