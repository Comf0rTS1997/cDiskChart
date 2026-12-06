using System.Windows.Automation.Peers;

namespace cDiskChart.Controls;

/// <summary>Frosted content is a backdrop, so screen readers skip it and meet only what sits in front of it.</summary>
internal sealed class AcrylicLayerAutomationPeer : FrameworkElementAutomationPeer
{
    public AcrylicLayerAutomationPeer(AcrylicLayer owner)
        : base(owner)
    {
    }

    protected override List<AutomationPeer>? GetChildrenCore()
    {
        return null;
    }

    protected override string GetClassNameCore()
    {
        return nameof(AcrylicLayer);
    }

    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        return AutomationControlType.Custom;
    }

    protected override bool IsControlElementCore()
    {
        return false;
    }

    protected override bool IsContentElementCore()
    {
        return false;
    }
}
