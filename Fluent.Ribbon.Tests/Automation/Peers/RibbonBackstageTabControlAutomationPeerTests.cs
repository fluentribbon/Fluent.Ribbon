namespace Fluent.Tests.Automation.Peers;

using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Interop;
using Fluent.Tests.Helper;
using Fluent.Tests.TestClasses;
using NUnit.Framework;

[TestFixture]
public class RibbonBackstageTabControlAutomationPeerTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void TabsShouldSupportSelection(bool useDataItem)
    {
        var firstItem = new BackstageTabItem { Header = "First" };
        var secondItem = useDataItem ? (object)"Second" : new NonSelectingBackstageTabItem { Header = "Second" };
        var control = new BackstageTabControl { ItemsSource = new[] { firstItem, secondItem } };

        using (var window = new TestRibbonWindow(control))
        {
            control.SelectedItem = firstItem;

            // Native providers require a connected UI Automation tree.
            var handle = new WindowInteropHelper(window).Handle;
            var connection = Task.Run(() => AutomationElement.FromHandle(handle));
            AutomationEventRecorder.WaitFor(() => connection.IsCompleted);
            _ = connection.GetAwaiter().GetResult();

            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            var children = peer.GetChildren().OfType<ItemAutomationPeer>().ToList();
            var firstPeer = children.Single(x => x.Item == firstItem);
            var secondPeer = children.Single(x => x.Item == secondItem);
            var selection = (ISelectionProvider)peer.GetPattern(PatternInterface.Selection);
            var firstPattern = firstPeer.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider;
            var secondPattern = secondPeer.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider;

            Assert.That(firstPeer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.TabItem));
            Assert.That(secondPeer.GetAutomationControlType(), Is.EqualTo(AutomationControlType.TabItem));
            Assert.That(firstPattern, Is.Not.Null);
            Assert.That(secondPattern, Is.Not.Null);
            Assert.That(firstPattern.IsSelected, Is.True);
            Assert.That(secondPattern.IsSelected, Is.False);
            Assert.That(secondPattern.SelectionContainer, Is.Not.Null);
            Assert.That(selection.GetSelection(), Has.Length.EqualTo(1));

            secondPattern.Select();

            Assert.That(firstPattern.IsSelected, Is.False);
            Assert.That(secondPattern.IsSelected, Is.True);
            Assert.That(control.SelectedItem, Is.SameAs(secondItem));
            Assert.That(selection.GetSelection(), Has.Length.EqualTo(1));

            control.SelectedItem = firstItem;

            Assert.That(firstPattern.IsSelected, Is.True);
            Assert.That(secondPattern.IsSelected, Is.False);
        }
    }

    [Test]
    public void SelectionShouldRespectSingleSelection()
    {
        var firstItem = new BackstageTabItem { Header = "First" };
        var secondItem = new NonSelectingBackstageTabItem { Header = "Second" };
        var control = new BackstageTabControl();
        control.Items.Add(firstItem);
        control.Items.Add(secondItem);

        using (new TestRibbonWindow(control))
        {
            control.SelectedItem = firstItem;

            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            var itemPeer = peer.GetChildren().OfType<ItemAutomationPeer>().Single(x => x.Item == secondItem);
            var pattern = itemPeer.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider;
            var selection = (ISelectionProvider)peer.GetPattern(PatternInterface.Selection);

            Assert.That(pattern, Is.Not.Null);
            Assert.That(selection.IsSelectionRequired, Is.True);
            Assert.That(() => pattern.RemoveFromSelection(), Throws.Nothing);
            Assert.That(() => pattern.AddToSelection(), Throws.InvalidOperationException);
            Assert.That(control.SelectedItem, Is.SameAs(firstItem));

            pattern.Select();
            pattern.AddToSelection();

            Assert.That(control.SelectedItem, Is.SameAs(secondItem));

            Assert.That(() => pattern.RemoveFromSelection(), Throws.InvalidOperationException);
            Assert.That(pattern.IsSelected, Is.True);
            Assert.That(control.SelectedItem, Is.SameAs(secondItem));

            control.SelectedItem = null;
            pattern.AddToSelection();

            Assert.That(pattern.IsSelected, Is.True);
            Assert.That(control.SelectedItem, Is.SameAs(secondItem));
        }
    }

    [Test]
    public void SwitchingTabsShouldRaiseSelectionNotifications()
    {
        var firstItem = new BackstageTabItem { Header = "First" };
        var secondItem = new NonSelectingBackstageTabItem { Header = "Second" };
        var control = new BackstageTabControl { ItemsSource = new[] { firstItem, secondItem } };

        using (var window = new TestRibbonWindow(control))
        {
            control.SelectedItem = firstItem;
            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            var itemPeer = peer.GetChildren().OfType<ItemAutomationPeer>().Single(x => x.Item == secondItem);
            var pattern = (ISelectionItemProvider)itemPeer.GetPattern(PatternInterface.SelectionItem);

            using (var events = new AutomationEventRecorder(window,
                       SelectionItemPatternIdentifiers.ElementSelectedEvent,
                       SelectionItemPatternIdentifiers.ElementAddedToSelectionEvent,
                       SelectionItemPatternIdentifiers.ElementRemovedFromSelectionEvent))
            {
                pattern.Select();
                AutomationEventRecorder.WaitFor(() => events.GetEvents("Second").Length > 0
                                                     && events.GetPropertyChanges("First").Length > 0
                                                     && events.GetPropertyChanges("Second").Length > 0);

                Assert.That(events.GetEvents("First"), Is.Empty);
                Assert.That(events.GetEvents("Second"), Is.EqualTo(new[] { SelectionItemPatternIdentifiers.ElementSelectedEvent }));
                var firstChanges = events.GetPropertyChanges("First");
                var secondChanges = events.GetPropertyChanges("Second");
                Assert.That(firstChanges, Has.Length.EqualTo(1));
                Assert.That(firstChanges[0].OldValue, Is.True);
                Assert.That(firstChanges[0].NewValue, Is.False);
                Assert.That(secondChanges, Has.Length.EqualTo(1));
                Assert.That(secondChanges[0].OldValue, Is.False);
                Assert.That(secondChanges[0].NewValue, Is.True);
            }
        }
    }

    [Test]
    public void SelectionShouldThrowForDisabledTab()
    {
        var firstItem = new BackstageTabItem { Header = "First" };
        var secondItem = new BackstageTabItem { Header = "Second", IsEnabled = false };
        var control = new BackstageTabControl();
        control.Items.Add(firstItem);
        control.Items.Add(secondItem);

        using (new TestRibbonWindow(control))
        {
            control.SelectedItem = firstItem;

            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            var itemPeer = peer.GetChildren().OfType<ItemAutomationPeer>().Single(x => x.Item == secondItem);
            var pattern = itemPeer.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider;

            Assert.That(pattern, Is.Not.Null);
            Assert.That(() => pattern.Select(), Throws.InstanceOf<ElementNotEnabledException>());
            Assert.That(() => pattern.AddToSelection(), Throws.InstanceOf<ElementNotEnabledException>());
            Assert.That(() => pattern.RemoveFromSelection(), Throws.InstanceOf<ElementNotEnabledException>());
            Assert.That(control.SelectedItem, Is.SameAs(firstItem));
        }
    }

    [Test]
    public void ButtonsAndSeparatorsShouldKeepTheirExistingPeers()
    {
        var tab = new BackstageTabItem { Header = "Tab" };
        var button = new Button { Header = "Button" };
        var separatorTabItem = new SeparatorTabItem();
        var separator = new System.Windows.Controls.Separator();
        var control = new BackstageTabControl
        {
            ItemsSource = new object[] { tab, button, separatorTabItem, separator }
        };

        using (new TestRibbonWindow(control))
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(control);
            var children = peer.GetChildren().OfType<ItemAutomationPeer>().ToList();

            foreach (var item in new object[] { button, separatorTabItem, separator })
            {
                var itemPeer = children.Single(x => x.Item == item);

                Assert.That(itemPeer, Is.TypeOf<Fluent.Automation.Peers.RibbonControlDataAutomationPeer>());
                Assert.That(itemPeer.GetPattern(PatternInterface.SelectionItem), Is.Null);
            }

            var buttonPeer = children.Single(x => x.Item == button);

            Assert.That(buttonPeer.GetPattern(PatternInterface.Invoke), Is.InstanceOf<IInvokeProvider>());
        }
    }

    private sealed class NonSelectingBackstageTabItem : BackstageTabItem
    {
        protected override void OnGotFocus(RoutedEventArgs e)
        {
        }
    }
}
