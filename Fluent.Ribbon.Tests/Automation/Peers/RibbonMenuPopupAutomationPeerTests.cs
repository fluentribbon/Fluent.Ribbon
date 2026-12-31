namespace Fluent.Tests.Automation.Peers;

using System;
using System.Linq;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Fluent.Tests.Helper;
using Fluent.Tests.TestClasses;
using NUnit.Framework;

[TestFixture]
public class RibbonMenuPopupAutomationPeerTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void DropDownPopupShouldExposeNamedMenuAndInvokableItems(bool splitButton)
    {
        var control = splitButton ? new SplitButton() : new DropDownButton();
        control.Header = "New Script";
        var item = new MenuItem { Header = "NatVis" };
        var invoked = false;
        item.Click += (_, _) => invoked = true;
        control.Items.Add(item);

        using (new TestRibbonWindow(control))
        {
            var triggerPeer = UIElementAutomationPeer.CreatePeerForElement(control);
            _ = triggerPeer.GetChildren();
            control.IsDropDownOpen = true;
            UIHelper.DoEvents();

            var peer = UIElementAutomationPeer.CreatePeerForElement(control.DropDownPopup.Child);

            Assert.That(peer, Is.Not.Null);
            Assert.That(peer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.Menu));
            Assert.That(peer.GetName(), Is.EqualTo("New Script"));
            Assert.That(peer.IsControlElement(), Is.True);
            Assert.That(peer.IsContentElement(), Is.False);
            Assert.That(ContainsMenuItem(peer, "NatVis"), Is.True);
            Assert.That(triggerPeer.GetChildren(), Does.Contain(peer));

            var itemPeer = UIElementAutomationPeer.CreatePeerForElement(item);
            var invoke = (IInvokeProvider)itemPeer.GetPattern(PatternInterface.Invoke);
            invoke.Invoke();
            UIHelper.DoEvents();

            Assert.That(invoked, Is.True);
            Assert.That(control.IsDropDownOpen, Is.False);
            Assert.That(triggerPeer.GetChildren(), Does.Not.Contain(peer));
        }
    }

    [Test]
    public void SubmenuPopupShouldExposeNamedMenu()
    {
        var control = new DropDownButton { Header = "Scripting", DismissOnClickOutside = false };
        var submenu = new MenuItem { Header = "New Script" };
        submenu.Items.Add(new MenuItem { Header = "NatVis" });
        control.Items.Add(submenu);

        using (var window = new TestRibbonWindow(control))
        using (var events = new AutomationEventRecorder(window, AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent))
        {
            control.IsDropDownOpen = true;
            UIHelper.DoEvents();
            var triggerPeer = UIElementAutomationPeer.CreatePeerForElement(submenu);
            _ = triggerPeer.GetChildren();
            var expand = (IExpandCollapseProvider)triggerPeer.GetPattern(PatternInterface.ExpandCollapse);
            expand.Expand();
            UIHelper.DoEvents();

            Assert.That(submenu.IsSubmenuOpen, Is.True);
            Assert.That(expand.ExpandCollapseState, Is.EqualTo(ExpandCollapseState.Expanded));
            var peer = UIElementAutomationPeer.CreatePeerForElement(submenu.DropDownPopup.Child);

            Assert.That(peer, Is.Not.Null);
            Assert.That(peer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.Menu));
            Assert.That(peer.GetName(), Is.EqualTo("New Script"));
            Assert.That(ContainsMenuItem(peer, "NatVis"), Is.True);
            Assert.That(triggerPeer.GetChildren(), Does.Contain(peer));
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 0);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[] { AutomationElementIdentifiers.MenuOpenedEvent }));

            expand.Collapse();
            UIHelper.DoEvents();
            Assert.That(expand.ExpandCollapseState, Is.EqualTo(ExpandCollapseState.Collapsed));
            Assert.That(triggerPeer.GetChildren(), Does.Not.Contain(peer));
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 1);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[] { AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent }));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DropDownPopupShouldRaiseMenuNotifications(bool splitButton)
    {
        var control = splitButton ? new SplitButton() : new DropDownButton();
        control.Header = "New Script";
        control.DismissOnClickOutside = false;
        control.Items.Add(new MenuItem { Header = "NatVis" });

        using (var window = new TestRibbonWindow(control))
        using (var events = new AutomationEventRecorder(window, AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent))
        {
            control.IsDropDownOpen = true;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 0);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[] { AutomationElementIdentifiers.MenuOpenedEvent }),
                () => string.Join(", ", events.GetEvents("New Script").Select(x => x.ProgrammaticName)));

            control.IsDropDownOpen = false;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 1);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[] { AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent }));
        }
    }

    [Test]
    public void ClosingPopupBeforeDeferredNotificationShouldNotRaiseMenuOpened()
    {
        var control = new DropDownButton { Header = "New Script", DismissOnClickOutside = false };
        control.Items.Add(new MenuItem { Header = "NatVis" });

        using (var window = new TestRibbonWindow(control))
        using (var events = new AutomationEventRecorder(window, AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent))
        {
            EventHandler closeOnOpened = (_, _) => control.IsDropDownOpen = false;
            control.DropDownPopup.Opened += closeOnOpened;
            control.IsDropDownOpen = true;
            UIHelper.DoEvents();

            Assert.That(control.IsDropDownOpen, Is.False);
            Assert.That(events.GetEvents("New Script"), Does.Not.Contain(AutomationElementIdentifiers.MenuOpenedEvent));

            control.DropDownPopup.Opened -= closeOnOpened;
            control.IsDropDownOpen = true;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Contains(AutomationElementIdentifiers.MenuOpenedEvent));
            var closedCount = events.GetEvents("New Script").Count(x => x == AutomationElementIdentifiers.MenuClosedEvent);
            control.IsDropDownOpen = false;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Count(x => x == AutomationElementIdentifiers.MenuClosedEvent) > closedCount);

            Assert.That(events.GetEvents("New Script").Count(x => x == AutomationElementIdentifiers.MenuOpenedEvent), Is.EqualTo(1));
        }
    }

    [Test]
    public void DisabledSubmenuShouldRejectExpandCollapse()
    {
        var control = new MenuItem { Header = "New Script", IsEnabled = false };
        control.Items.Add(new MenuItem { Header = "NatVis" });
        var peer = UIElementAutomationPeer.CreatePeerForElement(control);
        var expand = (IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse);

        Assert.That(() => expand.Expand(), Throws.InstanceOf<ElementNotEnabledException>());
        Assert.That(() => expand.Collapse(), Throws.InstanceOf<ElementNotEnabledException>());
        Assert.That(control.IsSubmenuOpen, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LeafMenuItemShouldRetainInvokeAndTogglePatterns(bool checkable)
    {
        var control = new MenuItem { Header = "NatVis", IsCheckable = checkable };
        var peer = UIElementAutomationPeer.CreatePeerForElement(control);

        Assert.That(peer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.MenuItem));
        Assert.That(peer.GetPattern(PatternInterface.Invoke), Is.InstanceOf<IInvokeProvider>());
        Assert.That(peer.GetPattern(PatternInterface.ExpandCollapse), Is.Null);
        Assert.That(peer.GetPattern(PatternInterface.Toggle) is IToggleProvider, Is.EqualTo(checkable));
    }

    [Test]
    public void PopupMenuShouldSurviveTemplateReapplication()
    {
        var control = new DropDownButton { Header = "New Script", DismissOnClickOutside = false };
        control.Items.Add(new MenuItem { Header = "NatVis" });

        using (var window = new TestRibbonWindow(control))
        using (var events = new AutomationEventRecorder(window, AutomationElementIdentifiers.MenuOpenedEvent, AutomationElementIdentifiers.MenuClosedEvent))
        {
            control.IsDropDownOpen = true;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 0);
            var oldPopup = control.DropDownPopup;
            var oldPeer = UIElementAutomationPeer.CreatePeerForElement(oldPopup.Child);
            var template = control.Template;
            control.Template = null;
            control.ApplyTemplate();
            control.Template = template;
            control.ApplyTemplate();
            control.IsDropDownOpen = true;
            UIHelper.DoEvents();

            Assert.That(control.DropDownPopup, Is.Not.SameAs(oldPopup));
            var peer = UIElementAutomationPeer.CreatePeerForElement(control.DropDownPopup.Child);
            Assert.That(peer, Is.Not.Null);
            Assert.That(peer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.Menu));
            Assert.That(ContainsMenuItem(peer, "NatVis"), Is.True);
            Assert.That(UIElementAutomationPeer.CreatePeerForElement(control).GetChildren(), Does.Not.Contain(oldPeer));
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 2);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[]
            {
                AutomationElementIdentifiers.MenuOpenedEvent,
                AutomationElementIdentifiers.MenuClosedEvent,
                AutomationElementIdentifiers.MenuOpenedEvent
            }));

            control.IsDropDownOpen = false;
            AutomationEventRecorder.WaitFor(() => events.GetEvents("New Script").Length > 3);
            Assert.That(events.GetEvents("New Script"), Is.EqualTo(new[]
            {
                AutomationElementIdentifiers.MenuOpenedEvent,
                AutomationElementIdentifiers.MenuClosedEvent,
                AutomationElementIdentifiers.MenuOpenedEvent,
                AutomationElementIdentifiers.MenuClosedEvent
            }));
        }
    }

    [Test]
    public void StandaloneResizeableContentShouldNotExposeMenu()
    {
        var control = new ResizeableContentControl();

        Assert.That(UIElementAutomationPeer.CreatePeerForElement(control), Is.Null);
    }

    private static bool ContainsMenuItem(AutomationPeer peer, string name)
    {
        return (peer.GetAutomationControlType() == AutomationControlType.MenuItem && peer.GetName() == name)
               || peer.GetChildren()?.Any(child => ContainsMenuItem(child, name)) == true;
    }
}
