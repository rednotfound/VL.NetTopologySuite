using Xunit;

namespace VL.NetTopologySuite.Tests;

// FromWKT, FromWKB and FromWKB (Hex) say WHY a text did not read (docs/REVIEW-NODES.md A1,
// 2026-12-12): Success then Error Message, the family's pair. Empty input is the starting state,
// not an error: no geometry (Success false) but nothing to report either.
public class ErrorMessageTests
{
    [Fact]
    public void FromWKT_says_nothing_when_it_reads()
    {
        IONodes.FromWKT("POINT (1 2)", null, out var success, out var message);
        Assert.True(success);
        Assert.Equal("", message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FromWKT_says_nothing_before_anything_is_typed(string? wkt)
    {
        IONodes.FromWKT(wkt, null, out var success, out var message);
        Assert.False(success);
        Assert.Equal("", message);
    }

    [Theory]
    [InlineData("POINT (1")]
    [InlineData("LINESTRING (0 0, 1 x)")]
    [InlineData("CIRCLE (0 0, 1)")]
    public void FromWKT_says_why_a_text_does_not_read(string wkt)
    {
        IONodes.FromWKT(wkt, null, out var success, out var message);
        Assert.False(success);
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.DoesNotContain('\n', message);
        Assert.False(message.EndsWith('.'), message);
    }

    [Fact]
    public void FromWKB_says_why_bytes_do_not_read()
    {
        IONodes.FromWKB(new byte[] { 1, 1, 0 }, null, out var success, out var message);
        Assert.False(success);
        Assert.NotEqual("", message);

        IONodes.FromWKB(IONodes.ToWKB(IONodes.FromWKT("POINT (1 2)", null, out _, out _)), null, out success, out message);
        Assert.True(success);
        Assert.Equal("", message);
    }

    [Fact]
    public void FromWKB_Hex_tells_text_that_is_not_hex_from_hex_that_does_not_read()
    {
        IONodes.FromWKBHex("hello", null, out var success, out var message);
        Assert.False(success);
        Assert.Equal("not hex text", message);

        IONodes.FromWKBHex("010100", null, out success, out message);
        Assert.False(success);
        Assert.NotEqual("", message);
        Assert.NotEqual("not hex text", message);

        IONodes.FromWKBHex("", null, out success, out message);
        Assert.False(success);
        Assert.Equal("", message);
    }
}
