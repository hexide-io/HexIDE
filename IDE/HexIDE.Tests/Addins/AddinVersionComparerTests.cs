using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

/// <summary>The order of add-ins' versions, which decides which of two copies runs (#8605).</summary>
public sealed class AddinVersionComparerTests
{
    [Theory]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0", "1.0.1")]
    [InlineData("1.0.0", "1.0.0.1")]
    [InlineData("1", "2")]
    [InlineData("1.0+99", "1.1+1")]
    [InlineData("0.4.1-alpha", "0.4.1")]
    [InlineData("0.4.1", "0.4.2-alpha")]
    // SemVer 2.0's own example, in its order.
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
    [InlineData("1.0.0-beta", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
    [InlineData("1.0.0-20261226235959", "1.0.0-20261227000000")]
    // Not a version, so older than any that is one.
    [InlineData("", "0.0-a")]
    [InlineData("latest", "0.0.1")]
    [InlineData("v2.0", "1.0")]
    [InlineData("99.0.0.0.0", "1.0")]
    [InlineData("99.-1", "1.0")]
    [InlineData("99. 1", "1.0")]
    [InlineData("99..1", "1.0")]
    [InlineData("99.0-", "1.0")]
    [InlineData("99.0-b..1", "1.0")]
    [InlineData("99.0-b\n", "1.0")]
    [InlineData("99999999999999999999999.0", "1.0")]
    [InlineData("99.0-99999999999999999999999", "1.0")]
    [InlineData("٩٩.0", "1.0")]
    public void The_second_is_newer(string older, string newer)
    {
        AddinVersionComparer.Instance.Compare(older, newer).Should().BeNegative();
        AddinVersionComparer.Instance.Compare(newer, older).Should().BePositive();
    }

    [Theory]
    [InlineData("1.0", "1.0.0.0")]
    [InlineData("1.0.0+one", "1.0.0+two")]
    [InlineData("1.0-rc.1", "1.0-rc.1")]
    [InlineData("latest", "")]
    [InlineData(null, "newest")]
    public void Neither_is_newer(string? one, string? other)
    {
        AddinVersionComparer.Instance.Compare(one, other).Should().Be(0);
        AddinVersionComparer.Instance.Compare(other, one).Should().Be(0);
    }
}
