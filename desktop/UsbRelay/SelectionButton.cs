using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace UsbRelayDesktop;

public sealed class SelectionButton : Button
{
    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected), typeof(bool), typeof(SelectionButton),
        new PropertyMetadata(false, SelectionChanged));

    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SelectionPeer(this);

    private static void SelectionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (UIElementAutomationPeer.FromElement((SelectionButton)sender) is not { } peer)
            return;
        peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, e.OldValue, e.NewValue);
        peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.ItemStatusProperty,
            ItemStatus((bool)e.OldValue), ItemStatus((bool)e.NewValue));
    }

    private static string ItemStatus(bool selected) => selected ? UiText.Get("Selected") : "";

    private sealed class SelectionPeer(SelectionButton owner) : ButtonAutomationPeer(owner), ISelectionItemProvider
    {
        protected override string GetItemStatusCore() => ItemStatus(owner.IsSelected);

        public override object GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.SelectionItem ? this : base.GetPattern(patternInterface);

        bool ISelectionItemProvider.IsSelected => owner.IsSelected;

        IRawElementProviderSimple? ISelectionItemProvider.SelectionContainer => null;

        void ISelectionItemProvider.AddToSelection() => Select();

        void ISelectionItemProvider.Select() => Select();

        void ISelectionItemProvider.RemoveFromSelection()
        {
            if (owner.IsSelected)
                throw new InvalidOperationException();
        }

        private void Select()
        {
            if (!owner.IsSelected)
                ((IInvokeProvider)this).Invoke();
        }
    }
}
