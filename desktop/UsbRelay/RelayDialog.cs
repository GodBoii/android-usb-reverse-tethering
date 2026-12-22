using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace UsbRelayDesktop;

internal static class RelayDialog
{
    internal static bool Confirm(Window owner, string title, string message, string accept, bool destructive = false)
    {
        var dialog = new Window
        {
            Owner = owner,
            Title = title,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent
        };
        dialog.Content = Build(title, message, accept, destructive, () => dialog.DialogResult = true);
        var main = owner as MainWindow;
        main?.SetDialogBackdrop(true);
        try
        {
            return dialog.ShowDialog() == true;
        }
        finally { main?.SetDialogBackdrop(false); }
    }

    internal static Border Build(string title, string message, string accept, bool destructive, System.Action confirm)
    {
        var frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Outline");
        frame.SetResourceReference(Border.BackgroundProperty, "Surface");
        var panel = new StackPanel();
        frame.Child = panel;
        var copy = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
        var heading = DesktopLayout.Text(title, 20, heading: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        copy.Children.Add(heading);
        var body = DesktopLayout.Text(message, 14, "Muted");
        body.Margin = new Thickness(0, 7, 0, 0);
        copy.Children.Add(body);
        panel.Children.Add(copy);
        panel.Children.Add(DesktopLayout.Divider(new Thickness(0)));
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(28, 19, 28, 20)
        };
        actions.Children.Add(new Button { Content = UiText.Get("Cancel"), IsCancel = true, IsDefault = destructive });
        var button = DesktopLayout.Button(accept, (_, _) => confirm(), destructive ? null : "Primary");
        button.IsDefault = !destructive;
        button.Margin = new Thickness(8, 0, 0, 0);
        if (destructive)
            button.SetResourceReference(Control.ForegroundProperty, "Error");
        actions.Children.Add(button);
        panel.Children.Add(actions);
        return frame;
    }
}

