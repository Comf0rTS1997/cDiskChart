namespace cDiskChart.Controls;

/// <summary>Holds the opening unfold while a host keeps the chart hidden, so a staged reveal still unfolds exactly once.</summary>
internal sealed class SunburstRevealGate
{
    private bool hasScene;

    private bool hasShownScene;

    /// <summary>Returns whether a transition may start from the previous scene; until one was shown only an unfold fits.</summary>
    public bool OnSceneBuilt(bool hasScene, bool isOnScreen)
    {
        bool hadShownScene = hasShownScene;
        this.hasScene = hasScene;
        hasShownScene = hasScene && (hadShownScene || isOnScreen);
        return hadShownScene;
    }

    /// <summary>True only the first time a scene that was built off screen comes on screen.</summary>
    public bool OnScreenChanged(bool isOnScreen)
    {
        if (!hasScene || !isOnScreen || hasShownScene)
        {
            return false;
        }

        hasShownScene = true;
        return true;
    }
}
