using Driftlanders.Client;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Miller (0.3.3): double tapping Ctrl toggles crouch, so Ctrl can be let go and you stay crouched.</summary>
public class CrouchToggleTests
{
    [Fact]
    public void HoldingCtrlCrouchesOnlyWhileHeld()
    {
        var c = new CrouchToggle();
        Assert.True(c.Update(true, 0));
        Assert.True(c.Update(true, 1));
        Assert.False(c.Update(false, 1.1));
    }

    [Fact]
    public void ADoubleTapLocksTheCrouchAndAnotherLetsItOff()
    {
        var c = new CrouchToggle();
        c.Update(true, 0); c.Update(false, 0.1); c.Update(true, 0.2);
        Assert.True(c.Update(false, 0.3));
        Assert.True(c.Update(false, 5));
        Assert.True(c.Locked);
        c.Update(true, 6); Assert.True(c.Update(false, 6.1));     // one tap: still locked
        c.Update(true, 7.0); c.Update(false, 7.1); c.Update(true, 7.2);
        Assert.False(c.Update(false, 7.3));
    }

    [Fact]
    public void TwoSlowTapsDoNotLock()
    {
        var c = new CrouchToggle();
        c.Update(true, 0); c.Update(false, 0.1); c.Update(true, 0.6);
        Assert.False(c.Update(false, 0.7));
    }
}
