using Packet.ModemHost;

namespace Packet.ModemHost.Tests;

public class LinkAddressTests
{
    /// <summary>The key worked out the slow way, from the definition in the protocol document: CRC-32, polynomial 0x04C11DB7, started at all ones, each byte most significant bit first, nothing reflected, nothing inverted.</summary>
    private static uint Slow(byte[] bytes)
    {
        uint reg = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            for (int j = 7; j >= 0; j--)
            {
                uint top = reg >> 31;
                reg <<= 1;
                if ((top ^ (uint)((b >> j) & 1)) != 0)
                {
                    reg ^= 0x04C11DB7;
                }
            }
        }

        return reg;
    }

    [Fact]
    public void The_Worked_Example_In_The_Document_Is_What_The_Key_Is()
    {
        // M0LTE.OfdmFm's docs/adaptation-protocol.md, "Link address keys": the address M0LTE-1 (ASCII 4D 30 4C 54 45 2D 31) has the key 6EEC7110, sent as the four bytes 6E EC 71 10.
        LinkAddress address = LinkAddress.FromAscii("M0LTE-1");
        Convert.ToHexString(address.Bytes).Should().Be("4D304C54452D31");
        address.Key.Should().Be(0x6EEC7110u);
        LinkAddress.FromAscii("G9XYZ").Key.Should().Be(0xB97C7FB1u, "the document's second key");
    }

    [Theory]
    [InlineData("M0LTE-1")]
    [InlineData("G9XYZ")]
    [InlineData("A")]
    [InlineData("12345678901234567890123456789012")]
    public void The_Key_Is_The_Payloads_Own_Check_Run_Over_The_Bytes(string text)
    {
        byte[] bytes = System.Text.Encoding.ASCII.GetBytes(text);
        LinkAddress.FromAscii(text).Key.Should().Be(Slow(bytes));
        LinkAddress.KeyOf(bytes).Should().Be(Slow(bytes));
    }

    [Fact]
    public void KeyOf_Handles_Large_Input_Without_Stack_Storage_Proportional_To_Length()
    {
        byte[] bytes = new byte[1024 * 1024];
        bytes[0] = 0xA5;
        bytes[^1] = 0x7E;
        LinkAddress.KeyOf(bytes).Should().Be(Slow(bytes));
        LinkAddress.KeyOf([]).Should().Be(0xFFFFFFFFu);
    }

    [Fact]
    public void An_Address_Is_One_To_Thirty_Two_Opaque_Bytes_Compared_By_Value()
    {
        byte[] source = [1, 2, 3];
        var a = new LinkAddress(source);
        source[0] = 99;
        a.Bytes.ToArray().Should().Equal(1, 2, 3);
        a.Should().Be(new LinkAddress(new byte[] { 1, 2, 3 }));
        (a == new LinkAddress(new byte[] { 1, 2, 3 })).Should().BeTrue();
        a.GetHashCode().Should().Be(new LinkAddress(new byte[] { 1, 2, 3 }).GetHashCode());
        a.Should().NotBe(new LinkAddress(new byte[] { 1, 2 }));
        (a != new LinkAddress(new byte[] { 1, 2, 4 })).Should().BeTrue();
        new LinkAddress(new byte[32]).Bytes.Length.Should().Be(32);
        ((Action)(() => new LinkAddress(new byte[33]))).Should().Throw<ArgumentException>();
        ((Action)(() => new LinkAddress(ReadOnlySpan<byte>.Empty))).Should().Throw<ArgumentException>();
        LinkAddress.FromAscii("M0LTE").Should().Be(new LinkAddress("M0LTE"u8));
    }

    [Fact]
    public void Everyone_Is_A_Value_Of_Its_Own_That_No_Bytes_Equal_And_Has_No_Key()
    {
        LinkAddress.Everyone.IsEveryone.Should().BeTrue();
        LinkAddress.Everyone.Should().NotBe(default(LinkAddress));
        LinkAddress.Everyone.Should().NotBe(LinkAddress.FromAscii("everyone"));
        default(LinkAddress).IsEmpty.Should().BeTrue();
        LinkAddress.Everyone.IsEmpty.Should().BeFalse();
        LinkAddress.Everyone.ToString().Should().Be("everyone");
        ((Action)(() => _ = LinkAddress.Everyone.Key)).Should().Throw<InvalidOperationException>();
        ((Action)(() => _ = default(LinkAddress).Key)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void An_Address_Can_Be_Made_From_A_Key_Alone_And_Is_Equal_Only_To_Another_Made_The_Same_Way()
    {
        LinkAddress full = LinkAddress.FromAscii("M0LTE-1");
        LinkAddress byKey = LinkAddress.FromKey(full.Key);
        byKey.IsKeyOnly.Should().BeTrue();
        byKey.IsEmpty.Should().BeFalse();
        byKey.IsEveryone.Should().BeFalse();
        byKey.Key.Should().Be(0x6EEC7110u);
        byKey.Bytes.IsEmpty.Should().BeTrue();
        byKey.Should().Be(LinkAddress.FromKey(0x6EEC7110u));
        byKey.GetHashCode().Should().Be(LinkAddress.FromKey(0x6EEC7110u).GetHashCode());
        byKey.Should().NotBe(full, "the key says which address it is on the air; as a value it is not the bytes");
        byKey.Should().NotBe(LinkAddress.FromKey(1));
        byKey.ToString().Should().Be("key 6EEC7110");
    }
}
