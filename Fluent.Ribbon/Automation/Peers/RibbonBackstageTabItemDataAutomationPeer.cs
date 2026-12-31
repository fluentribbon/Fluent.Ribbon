namespace Fluent.Automation.Peers;

using System;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

/// <summary>
/// Automation peer for an item in a <see cref="BackstageTabControl"/>.
/// </summary>
internal sealed class RibbonBackstageTabItemDataAutomationPeer : SelectorItemAutomationPeer, ISelectionItemProvider
{
    internal RibbonBackstageTabItemDataAutomationPeer(object item, RibbonBackstageTabControlAutomationPeer tabControlAutomationPeer)
        : base(item, tabControlAutomationPeer)
    {
    }

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        return AutomationControlType.TabItem;
    }

    /// <inheritdoc />
    protected override string GetClassNameCore()
    {
        return nameof(BackstageTabItem);
    }

    void ISelectionItemProvider.RemoveFromSelection()
    {
        if (this.IsEnabled() == false)
        {
            throw new ElementNotEnabledException();
        }

        if (((ISelectionItemProvider)this).IsSelected)
        {
            throw new InvalidOperationException();
        }
    }
}
