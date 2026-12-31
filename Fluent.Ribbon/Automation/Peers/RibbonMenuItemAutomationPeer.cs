namespace Fluent.Automation.Peers;

using System;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Fluent.Internal.KnownBoxes;

internal sealed class RibbonMenuItemAutomationPeer : MenuItemAutomationPeer, IExpandCollapseProvider
{
    internal RibbonMenuItemAutomationPeer(MenuItem owner)
        : base(owner)
    {
    }

    private MenuItem OwnerMenuItem => (MenuItem)this.Owner;

    /// <inheritdoc />
    protected override List<AutomationPeer>? GetChildrenCore()
    {
        if (this.Owner is MenuItem { DropDownPopup: { IsOpen: true, Child: { } child } }
            && CreatePeerForElement(child) is RibbonMenuPopupAutomationPeer peer)
        {
            return new List<AutomationPeer> { peer };
        }

        return base.GetChildrenCore();
    }

    void IExpandCollapseProvider.Expand()
    {
        this.SetExpanded(true);
    }

    void IExpandCollapseProvider.Collapse()
    {
        this.SetExpanded(false);
    }

    ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState =>
        this.GetPattern(PatternInterface.ExpandCollapse) is null
            ? ExpandCollapseState.LeafNode
            : this.OwnerMenuItem.IsSubmenuOpen
                ? ExpandCollapseState.Expanded
                : ExpandCollapseState.Collapsed;

    private void SetExpanded(bool expanded)
    {
        if (this.IsEnabled() == false)
        {
            throw new ElementNotEnabledException();
        }

        if (this.GetPattern(PatternInterface.ExpandCollapse) is null)
        {
            throw new InvalidOperationException();
        }

        this.OwnerMenuItem.SetCurrentValue(System.Windows.Controls.MenuItem.IsSubmenuOpenProperty, BooleanBoxes.Box(expanded));
    }
}
