using WinTempCleaner.Core.Safety;
using WinTempCleaner.Models;
using Xunit;

namespace Deltempo.Tests;

/// <summary>
/// WPF triggers bind to this string instead of a cross-assembly x:Static enum, which
/// design-time builds could not resolve. The label must stay in step with the safety tier.
/// </summary>
public class ForceDeleteGateTierLabelTests
{
    [Theory]
    [InlineData(ForceDeleteTier.Allowed, "Allowed")]
    [InlineData(ForceDeleteTier.OverrideRequired, "OverrideRequired")]
    [InlineData(ForceDeleteTier.AbsoluteBlock, "AbsoluteBlock")]
    public void GateTierLabel_MatchesEnum(ForceDeleteTier tier, string expected)
    {
        var item = new ForceDeleteTargetItem { GateTier = tier };

        Assert.Equal(expected, item.GateTierLabel);
    }
}
