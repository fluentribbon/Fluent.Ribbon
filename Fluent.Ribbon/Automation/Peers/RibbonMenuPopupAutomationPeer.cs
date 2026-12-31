namespace Fluent.Automation.Peers;

using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

internal sealed class RibbonMenuPopupAutomationPeer : FrameworkElementAutomationPeer
{
    private readonly UIElement? menuOwner;

    private DispatcherOperation? menuOpenedOperation;

    private bool isMenuOpen;

    internal RibbonMenuPopupAutomationPeer(ResizeableContentControl owner)
        : base(owner)
    {
        this.menuOwner = owner.TemplatedParent as UIElement;
        this.isMenuOpen = owner.Parent is Popup { IsOpen: true };
    }

    /// <inheritdoc />
    protected override string GetClassNameCore()
    {
        return this.Owner.GetType().Name;
    }

    /// <inheritdoc />
    protected override AutomationControlType GetAutomationControlTypeCore()
    {
        return AutomationControlType.Menu;
    }

    /// <inheritdoc />
    protected override bool IsContentElementCore()
    {
        return false;
    }

    /// <inheritdoc />
    protected override string? GetNameCore()
    {
        var name = base.GetNameCore();

        if (string.IsNullOrEmpty(name)
            && this.menuOwner is not null)
        {
            name = CreatePeerForElement(this.menuOwner)?.GetName();
        }

        return name;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void RaiseMenuOpenedEvent(Popup popup)
    {
        ResetOwnerChildrenCache(popup);

        if (popup.Child is not { } child)
        {
            return;
        }

        var peer = FromElement(child) as RibbonMenuPopupAutomationPeer;
        if (peer is null
            && (ListenerExists(AutomationEvents.MenuOpened) || ListenerExists(AutomationEvents.MenuClosed)))
        {
            peer = CreatePeerForElement(child) as RibbonMenuPopupAutomationPeer;
        }

        if (peer is null)
        {
            return;
        }

        peer.isMenuOpen = true;
        peer.menuOpenedOperation?.Abort();

        if (ListenerExists(AutomationEvents.MenuOpened) == false)
        {
            return;
        }

        // Wait for the popup's HWND and automation root to be connected.
        peer.menuOpenedOperation = popup.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            peer.menuOpenedOperation = null;
            if (peer.isMenuOpen && popup.IsOpen && ReferenceEquals(popup.Child, child))
            {
                peer.RaiseAutomationEvent(AutomationEvents.MenuOpened);
            }
        }));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void RaiseMenuClosedEvent(Popup popup, UIElement? child = null)
    {
        child ??= popup.Child;

        if (child is not null
            && FromElement(child) is RibbonMenuPopupAutomationPeer peer)
        {
            peer.menuOpenedOperation?.Abort();
            peer.menuOpenedOperation = null;

            if (peer.isMenuOpen)
            {
                peer.isMenuOpen = false;
                if (ListenerExists(AutomationEvents.MenuClosed))
                {
                    peer.RaiseAutomationEvent(AutomationEvents.MenuClosed);
                }
            }
        }

        ResetOwnerChildrenCache(popup, child);
    }

    private static void ResetOwnerChildrenCache(Popup popup, UIElement? child = null)
    {
        child ??= popup.Child;
        var parent = (child is not null ? (FromElement(child) as RibbonMenuPopupAutomationPeer)?.menuOwner : null)
                     ?? popup.TemplatedParent as UIElement;

        if (parent is not null)
        {
            FromElement(parent)?.ResetChildrenCache();
        }
    }
}
