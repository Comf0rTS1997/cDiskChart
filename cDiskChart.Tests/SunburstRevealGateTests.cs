using cDiskChart.Controls;

namespace cDiskChart.Tests;

public sealed class SunburstRevealGateTests
{
    [Fact]
    public void SceneBuiltOnScreen_UnfoldsThroughTheRebuildAndNeverAgainOnVisibility()
    {
        var gate = new SunburstRevealGate();

        Assert.False(gate.OnSceneBuilt(true, true));
        Assert.False(gate.OnScreenChanged(true));
        Assert.True(gate.OnSceneBuilt(true, true));
    }

    [Fact]
    public void StagedReveal_UnfoldsOnceWhenFirstOnScreenAndNotOnLaterToggles()
    {
        var gate = new SunburstRevealGate();

        Assert.False(gate.OnSceneBuilt(true, false));
        Assert.False(gate.OnScreenChanged(false));
        Assert.True(gate.OnScreenChanged(true));
        Assert.False(gate.OnScreenChanged(false));
        Assert.False(gate.OnScreenChanged(true));
    }

    [Fact]
    public void SeveralRebuildsBeforeTheFirstReveal_StillUnfoldExactlyOnce()
    {
        var gate = new SunburstRevealGate();

        Assert.False(gate.OnSceneBuilt(true, false));
        Assert.False(gate.OnSceneBuilt(true, false));
        Assert.True(gate.OnScreenChanged(true));
        Assert.False(gate.OnScreenChanged(true));
    }

    [Fact]
    public void RebuildWhileHiddenAfterASceneWasShown_KeepsThePreviousSceneAndDoesNotUnfold()
    {
        var gate = new SunburstRevealGate();
        gate.OnSceneBuilt(true, true);

        Assert.False(gate.OnScreenChanged(false));
        Assert.True(gate.OnSceneBuilt(true, false));
        Assert.False(gate.OnScreenChanged(true));
    }

    [Fact]
    public void NoScene_NeverUnfoldsAndTheNextSceneUnfoldsAgain()
    {
        var gate = new SunburstRevealGate();
        Assert.False(gate.OnScreenChanged(true));
        gate.OnSceneBuilt(true, true);

        Assert.True(gate.OnSceneBuilt(false, true));
        Assert.False(gate.OnScreenChanged(true));
        Assert.False(gate.OnSceneBuilt(true, false));
        Assert.True(gate.OnScreenChanged(true));
    }
}
