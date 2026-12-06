using System.Windows.Automation.Peers;

namespace cDiskChart.Controls;

/// <summary>Hides a state that is gone or on its way out, so screen readers only meet the controls that can be used.</summary>
internal sealed class StateMorphHostAutomationPeer : FrameworkElementAutomationPeer
{
    public StateMorphHostAutomationPeer(StateMorphHost owner)
        : base(owner)
    {
    }

    protected override List<AutomationPeer>? GetChildrenCore()
    {
        return ((StateMorphHost)Owner).IsActive ? base.GetChildrenCore() : null;
    }

    protected override string GetClassNameCore()
    {
        return nameof(StateMorphHost);
    }

    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        return AutomationControlType.Custom;
    }

    // A layout wrapper only, so the control and content views see straight through to the state's own controls.
    protected override bool IsControlElementCore()
    {
        return false;
    }

    protected override bool IsContentElementCore()
    {
        return false;
    }
}
