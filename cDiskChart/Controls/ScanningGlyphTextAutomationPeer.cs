using System.Windows.Automation.Peers;

namespace cDiskChart.Controls;

/// <summary>Glyphs carry no text for screen readers, so the peer reads it out like a TextBlock's.</summary>
internal sealed class ScanningGlyphTextAutomationPeer : FrameworkElementAutomationPeer
{
    public ScanningGlyphTextAutomationPeer(ScanningGlyphText owner)
        : base(owner)
    {
    }

    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        return AutomationControlType.Text;
    }

    protected override string GetClassNameCore()
    {
        return nameof(ScanningGlyphText);
    }

    protected override string GetNameCore()
    {
        return ((ScanningGlyphText)Owner).Text;
    }

    // The inner TextBlock is an implementation detail and would read the text twice.
    protected override List<AutomationPeer>? GetChildrenCore()
    {
        return null;
    }
}
