using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace UsbRelayDesktop;

internal sealed class SetupWindow : Window
{
    private readonly StackPanel steps = new();
    private readonly StackPanel content = new();
    private readonly ScrollViewer scroll;
    private readonly Func<string, Task<bool>>? saveAdb;
    private bool toolsReady;
    private int step;
    private CancellationTokenSource? downloadCancellation;
    private bool closed;

    internal SetupWindow(string adbPath = "", Func<string, Task<bool>>? saveAdb = null, int? previewStep = null)
    {
        this.saveAdb = saveAdb;
        toolsReady = previewStep.HasValue ? previewStep.Value != 0 : File.Exists(adbPath) || PlatformTools.FindExisting() != "";
        Title = UiText.Get("AppTitle");
        Width = 960;
        Height = 680;
        MinWidth = 860;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/usb-relay.ico"));
        SetResourceReference(BackgroundProperty, "Surface");
        SetResourceReference(ForegroundProperty, "Text");
        SetResourceReference(FontFamilyProperty, "AppFont");
        SourceInitialized += (_, _) => DesktopTheme.ApplyCaption(this);
        Closed += (_, _) =>
        {
            closed = true;
            downloadCancellation?.Cancel();
        };

        var grid = new Grid();
        grid.SetResourceReference(Panel.BackgroundProperty, "Surface");
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var sidebar = new DockPanel { Margin = new Thickness(80, 44, 36, 40) };
        var guide = DesktopLayout.Button(UiText.Get("SetupOpenGuide"),
            (_, _) => Open(Path.Combine(AppContext.BaseDirectory, "START-HERE.html")), "Quiet");
        guide.HorizontalAlignment = HorizontalAlignment.Left;
        guide.Padding = new Thickness(0);
        guide.SetResourceReference(ForegroundProperty, "Accent");
        DockPanel.SetDock(guide, Dock.Bottom);
        sidebar.Children.Add(guide);

        var intro = new StackPanel();
        var title = DesktopLayout.Text(UiText.Get("SetupHeading"), 32, heading: true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        intro.Children.Add(title);
        var lead = DesktopLayout.Text(UiText.Get("SetupIntro"), 15, "Muted");
        lead.Margin = new Thickness(0, 8, 0, 0);
        intro.Children.Add(lead);
        steps.Margin = new Thickness(0, 67, 0, 0);
        intro.Children.Add(steps);
        sidebar.Children.Add(intro);
        grid.Children.Add(sidebar);

        content.Margin = new Thickness(48, 44, 47, 34);
        scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.SetResourceReference(BackgroundProperty, "Sidebar");
        Grid.SetColumn(scroll, 1);
        grid.Children.Add(scroll);
        Content = grid;
        ShowStep(previewStep ?? (toolsReady ? 1 : 0));
    }

    private void ShowStep(int index)
    {
        step = index;
        steps.Children.Clear();
        content.Children.Clear();
        string[] headings = ["SetupStep1Heading", "SetupStep2Heading", "PlugPhone"];
        for (int i = 0; i < headings.Length; i++)
            AddStepLabel(i, UiText.Get(headings[i]));

        var heading = DesktopLayout.Text(UiText.Get(headings[index]), 22, heading: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        content.Children.Add(heading);
        if (index == 0)
            BuildToolsStep();
        else if (index == 1)
            BuildDebuggingStep();
        else
            BuildPlugStep();
        scroll.ScrollToTop();
    }

    private void AddStepLabel(int index, string title)
    {
        var row = new DockPanel { MinHeight = 28 };
        var circle = new Border { Height = 28, Width = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, 0) };
        circle.SetResourceReference(Border.BackgroundProperty, index == step ? "Accent" : index < step ? "AccentSoft" : "Surface");
        circle.SetResourceReference(Border.BorderBrushProperty, index <= step ? "Accent" : "Outline");
        circle.Child = index < step
            ? new FluentIcon { Glyph = "checkmark_20_regular", Size = 20 }
            : DesktopLayout.Text((index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), 14, index == step ? "AccentForeground" : "Muted", true);
        if (circle.Child is FrameworkElement circleContent)
        {
            circleContent.HorizontalAlignment = HorizontalAlignment.Center;
            circleContent.VerticalAlignment = VerticalAlignment.Center;
        }
        row.Children.Add(circle);
        var label = DesktopLayout.Text(title, 15, index == step ? "Text" : "Muted", index == step);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        steps.Children.Add(row);
        if (index < 2)
        {
            var line = new Border { Width = 1, Height = 18, Margin = new Thickness(13, 5, 0, 5), HorizontalAlignment = HorizontalAlignment.Left };
            line.SetResourceReference(Border.BackgroundProperty, "Outline");
            steps.Children.Add(line);
        }
    }

    private void BuildToolsStep()
    {
        AddLead(toolsReady ? "SetupToolsDetected" : "SetupToolsNeeded");
        if (toolsReady)
        {
            AddActions(DesktopLayout.Button(UiText.Get("Continue"), (_, _) => ShowStep(1), "Primary"), null);
            return;
        }

        var consentPanel = new StackPanel();
        var consent = new CheckBox
        {
            IsChecked = false,
            Content = DesktopLayout.Text(UiText.Get("SetupConsent"))
        };
        consent.SetResourceReference(StyleProperty, "SetupConsent");
        AutomationProperties.SetName(consent, UiText.Get("SetupConsent"));
        consentPanel.Children.Add(consent);
        var terms = DesktopLayout.Button(UiText.Get("SetupReadTerms"), (_, _) => Open(PlatformTools.Config.TermsUrl), "Quiet");
        terms.HorizontalAlignment = HorizontalAlignment.Left;
        terms.Padding = new Thickness(0);
        terms.MinHeight = 26;
        terms.Margin = new Thickness(28, 0, 0, 0);
        terms.SetResourceReference(ForegroundProperty, "Accent");
        consentPanel.Children.Add(terms);
        var frame = new Border
        {
            Child = consentPanel,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 24, 0, 0),
            Padding = new Thickness(15)
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "Outline");
        frame.SetResourceReference(Border.BackgroundProperty, "Surface");
        content.Children.Add(frame);
        var progress = new ProgressBar { Height = 7, Maximum = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        var status = DesktopLayout.Text("", 13, "Muted");
        status.Margin = new Thickness(0, 6, 0, 0);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var download = new Button { Content = UiText.Get("SetupDownloadTools"), IsEnabled = false };
        download.SetResourceReference(StyleProperty, "Primary");
        // Narrator toggles a check box without raising Click.
        consent.Checked += (_, _) => download.IsEnabled = true;
        consent.Unchecked += (_, _) => download.IsEnabled = false;
        var cancel = DesktopLayout.Button(UiText.Get("Cancel"), (_, _) => downloadCancellation?.Cancel());
        cancel.Visibility = Visibility.Collapsed;
        AddActions(download, cancel);
        content.Children.Add(progress);
        content.Children.Add(status);
        content.Children.Add(DesktopLayout.Divider(new Thickness(0, 23, 0, 17)));
        var existing = new DockPanel();
        var browse = DesktopLayout.Button(UiText.Get("Browse"), async (_, _) =>
        {
            string? path = MainWindow.BrowseForAdb(this);
            if (path == null)
                return;
            existing.IsEnabled = false;
            try
            {
                if (saveAdb == null || !await saveAdb(path))
                {
                    status.Text = UiText.Get("SetupAdbSaveFailed");
                    return;
                }
                toolsReady = true;
                ShowStep(1);
            }
            finally { existing.IsEnabled = true; }
        });
        DockPanel.SetDock(browse, Dock.Right);
        existing.Children.Add(browse);
        var existingCopy = new StackPanel();
        existingCopy.Children.Add(DesktopLayout.Text(UiText.Get("SetupExistingAdb"), heading: true));
        existingCopy.Children.Add(DesktopLayout.Text(UiText.Get("SetupExistingAdbHelp"), 13, "Muted"));
        existing.Children.Add(existingCopy);
        content.Children.Add(existing);
        download.Click += async (_, _) =>
        {
            if (consent.IsChecked != true)
                return;
            using var cancellation = new CancellationTokenSource();
            downloadCancellation = cancellation;
            consent.IsEnabled = download.IsEnabled = browse.IsEnabled = false;
            cancel.Visibility = progress.Visibility = Visibility.Visible;
            progress.Value = 0;
            status.Text = UiText.Get("SetupDownloading");
            try
            {
                await PlatformTools.DownloadAsync(new Progress<double>(value => progress.Value = value), cancellation.Token);
                toolsReady = true;
                if (!closed)
                    ShowStep(1);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                status.Text = UiText.Get("SetupDownloadCancelled");
            }
            catch (Exception error)
            {
                status.Text = UiText.Format("SetupDownloadError", UiText.ManagerMessage(error.Message));
            }
            finally
            {
                downloadCancellation = null;
                consent.IsEnabled = browse.IsEnabled = true;
                download.IsEnabled = consent.IsChecked == true;
                cancel.Visibility = progress.Visibility = Visibility.Collapsed;
            }
        };
    }

    private void BuildDebuggingStep()
    {
        AddLead("SetupDebugLead");
        AddInstruction("SetupDebugAbout", "SetupDebugAboutHelp");
        AddInstruction("SetupDebugBuild", "SetupDebugBuildHelp");
        AddInstruction("SetupDebugOptions", "SetupDebugOptionsHelp");
        AddInstruction("SetupDebugEnable", "SetupDebugEnableHelp", divider: false);
        AddActions(DesktopLayout.Button(UiText.Get("Continue"), (_, _) => ShowStep(2), "Primary"),
            DesktopLayout.Button(UiText.Get("Back"), (_, _) => ShowStep(0)));
    }

    private void BuildPlugStep()
    {
        AddLead("PlugPhoneLead");
        AddInstruction("AllowUsb", "SetupPlugAuthorize");
        AddInstruction("SetupVpnTitle", "SetupPlugVpn", divider: false);
        AddActions(DesktopLayout.Button(UiText.Get("SetupDone"), (_, _) =>
        {
            try
            {
                PlatformTools.CompleteSetup();
                Close();
            }
            catch (Exception error)
            {
                content.Children.Add(DesktopLayout.Text(UiText.Format("SetupFinishError", error.Message), 13, "Error"));
            }
        }, "Primary"), DesktopLayout.Button(UiText.Get("Back"), (_, _) => ShowStep(1)));
    }

    private void AddLead(string key)
    {
        var lead = DesktopLayout.Text(UiText.Get(key), 15, "Muted");
        lead.Margin = new Thickness(0, 7, 0, 2);
        content.Children.Add(lead);
    }

    private void AddInstruction(string key, string help, bool divider = true)
    {
        var title = DesktopLayout.Text(UiText.Get(key), 16, heading: true);
        title.Margin = new Thickness(0, 10, 0, 2);
        content.Children.Add(title);
        content.Children.Add(DesktopLayout.Text(UiText.Get(help), 13, "Muted"));
        if (divider)
            content.Children.Add(DesktopLayout.Divider(new Thickness(0, 12, 0, 3)));
    }

    private void AddActions(Button primary, Button? secondary)
    {
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
        actions.Children.Add(primary);
        if (secondary != null)
        {
            secondary.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(secondary);
        }
        content.Children.Add(actions);
    }

    internal static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception)
        {
            MessageBox.Show(UiText.Get("SetupOpenFailed"), UiText.Get("AppTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
