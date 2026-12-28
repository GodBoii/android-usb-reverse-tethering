using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace UsbRelayDesktop;

public partial class MainWindow
{
    private readonly SemaphoreSlim settingsWrites = new(1);
    private readonly List<(CheckBox Control, Func<Settings, bool> Read)> switches = new();
    private readonly TextBox dns = new() { Width = 160 };
    private readonly TextBox adb = new() { MinWidth = 165 };
    private readonly TextBlock settingsError = DesktopLayout.Text("", 13, "Error");
    private readonly TextBlock hostKey = DesktopLayout.Text("");
    private readonly StackPanel general = new();
    private readonly StackPanel security = new();
    private Settings savedSettings = new();
    private bool applyingSettings;
    private bool editDns;
    private bool editAdb;
    private int pendingSettings;
    internal SelectionButton GeneralTab { get; private set; } = null!;
    internal SelectionButton SecurityTab { get; private set; } = null!;

    private void InitializeSettings()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var tabs = new SettingsTabStrip();
        GeneralTab = new SelectionButton { Content = UiText.Get("General") };
        SecurityTab = new SelectionButton { Content = UiText.Get("SecurityAbout") };
        GeneralTab.Click += (_, _) => ShowSettingsTab(false);
        SecurityTab.Click += (_, _) => ShowSettingsTab(true);
        tabs.Add(GeneralTab);
        tabs.Add(SecurityTab);
        DockPanel.SetDock(tabs, Dock.Right);
        header.Children.Add(tabs);
        header.Children.Add(DesktopLayout.Text(UiText.Get("SettingsHeading"), 26, heading: true));
        SettingsPage.Children.Add(header);
        AutomationProperties.SetLiveSetting(settingsError, AutomationLiveSetting.Polite);
        SettingsPage.Children.Add(settingsError);
        SettingsPage.Children.Add(general);
        SettingsPage.Children.Add(security);

        AddSection(general, "EverydayConvenience");
        AddSwitch("StartWithWindows", "StartWithWindowsHelp", s => s.StartWithWindows, (s, v) => s.StartWithWindows = v);
        AddSwitch("StartMinimized", "StartMinimizedHelp", s => s.StartMinimized, (s, v) => s.StartMinimized = v);
        AddSwitch("AutoConnect", "AutoConnectHelp", s => s.AutoConnect, (s, v) => s.AutoConnect = v);
        AddSwitch("MinimizeToTray", "MinimizeHelp", s => s.MinimizeToTray, (s, v) => s.MinimizeToTray = v);
        AddSwitch("CloseToTray", "CloseHelp", s => s.CloseToTray, (s, v) => s.CloseToTray = v);
        AddSection(general, "NetworkAccess", 14);
        AddSwitch("AllowLan", "AllowLanHelp", s => s.AllowLAN, (s, v) => s.AllowLAN = v);
        AddSwitch("AllowIPv6", "AllowIPv6Help", s => s.AllowIPv6, (s, v) => s.AllowIPv6 = v);
        AutomationProperties.SetName(dns, UiText.Get("DnsLabel"));
        ConfigureTextCommit(dns, CommitDnsAsync, () => editDns = true);
        AddRow(general, "DnsLabel", "DnsHelp", dns);
        var change = DesktopLayout.Button(UiText.Get("Change"), (_, _) => ShowAdbEditor(true));
        AddRow(general, "PlatformToolsHeading", "PlatformToolsHelp", change);

        var adbEditor = new DockPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        AdbEditor = adbEditor;
        var browse = DesktopLayout.Button(UiText.Get("Browse"), async (_, _) =>
        {
            string? file = BrowseForAdb(this);
            if (file != null)
            {
                adb.Text = file;
                await CommitAdbAsync();
            }
        });
        browse.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(browse, Dock.Right);
        adbEditor.Children.Add(browse);
        adbEditor.Children.Add(adb);
        AutomationProperties.SetName(adb, UiText.Get("AdbPathLabel"));
        AutomationProperties.SetHelpText(adb, UiText.Get("AdbPathHelp"));
        ConfigureTextCommit(adb, CommitAdbAsync, () => editAdb = true);
        general.Children.Add(adbEditor);

        AddSection(security, "SecurityHeading");
        var copy = DesktopLayout.Button(UiText.Get("CopyFingerprint"), (_, _) => Copy(current.HostPin));
        AddRow(security, "FingerprintLabel", "FingerprintHelp", copy, 8, false);
        var keyPanel = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(16), Child = hostKey, Margin = new Thickness(0, 14, 0, 18) };
        keyPanel.SetResourceReference(Border.BackgroundProperty, "Sidebar");
        security.Children.Add(keyPanel);
        security.Children.Add(DesktopLayout.Divider(new Thickness(0)));
        AddRow(security, "VpnSettings", "VpnSettingsHelp", null, 14);
        AddRow(security, "ProblemReport", "ProblemReportHelp",
            DesktopLayout.Button(UiText.Get("CopyDiagnostics"), (_, _) => Copy(UiText.Format("DiagnosticsFormat",
                UiText.Get("VersionLabel"), current.State, current.ActiveFlows, current.QueueRejections, current.Devices.Count))), 13, false);
        AddSection(security, "About", 26);
        var about = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 12) };
        using var icon = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/usb-relay.ico")).Stream;
        var iconFrames = new IconBitmapDecoder(icon, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
        about.Children.Add(new Image
        {
            Source = iconFrames.MinBy(frame => Math.Abs(frame.PixelWidth - 48)),
            Width = 44,
            Height = 44,
            Margin = new Thickness(0, 0, 16, 0)
        });
        var aboutCopy = new StackPanel();
        aboutCopy.Children.Add(DesktopLayout.Text(UiText.Get("VersionLabel"), heading: true));
        aboutCopy.Children.Add(DesktopLayout.Text(UiText.Get("Copyright"), 13, "Muted"));
        about.Children.Add(aboutCopy);
        security.Children.Add(about);
        var links = new StackPanel { Orientation = Orientation.Horizontal };
        links.Children.Add(DesktopLayout.Button(UiText.Get("ViewLicense"), (_, _) => SetupWindow.Open(Path.Combine(AppContext.BaseDirectory, "LICENSE.txt"))));
        var source = DesktopLayout.Button(UiText.Get("SourceCode"), (_, _) => SetupWindow.Open("https://github.com/enesoglu/android-usb-reverse-tethering"));
        source.Margin = new Thickness(12, 0, 0, 0);
        links.Children.Add(source);
        security.Children.Add(links);
        ShowSettingsTab(false);
        SetSettingsError("");
    }

    private DockPanel AdbEditor { get; set; } = null!;

    private sealed class SettingsTabStrip : Border
    {
        private readonly System.Windows.Controls.Primitives.UniformGrid buttons = new() { Columns = 2, MinWidth = 274 };

        internal SettingsTabStrip()
        {
            Child = buttons;
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(3);
            SetResourceReference(BackgroundProperty, "ButtonSurface");
        }

        internal void Add(SelectionButton button)
        {
            button.SetResourceReference(StyleProperty, "SelectionButton");
            button.MinHeight = 30;
            button.Padding = new Thickness(7, 3, 7, 3);
            buttons.Children.Add(button);
        }
    }

    internal void ShowSecurityForPreview() => ShowSettingsTab(true);

    private void ShowSettingsTab(bool showSecurity)
    {
        general.Visibility = Visible(!showSecurity);
        security.Visibility = Visible(showSecurity);
        GeneralTab.IsSelected = !showSecurity;
        SecurityTab.IsSelected = showSecurity;
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => OpenGeneralSettings();

    private void OpenGeneralSettings(bool focusAdb = false)
    {
        Page("Settings");
        ShowSettingsTab(false);
        if (focusAdb)
            ShowAdbEditor(true);
    }

    private void ShowAdbEditor(bool focus)
    {
        AdbEditor.Visibility = Visibility.Visible;
        if (focus)
        {
            adb.Focus();
            adb.BringIntoView();
        }
    }

    private static void AddSection(Panel section, string key, double top = 0)
    {
        var label = DesktopLayout.Text(UiText.Get(key), 13, "Muted", true);
        label.Margin = new Thickness(0, top, 0, 0);
        section.Children.Add(label);
    }

    private static void AddRow(Panel section, string label, string help, FrameworkElement? control, double vertical = 10, bool divider = true)
    {
        var row = new DockPanel { Margin = new Thickness(0, vertical, 0, vertical), LastChildFill = true };
        if (control != null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
        }
        var copy = new StackPanel();
        copy.Children.Add(DesktopLayout.Text(UiText.Get(label), heading: true));
        copy.Children.Add(DesktopLayout.Text(UiText.Get(help), 13, "Muted"));
        row.Children.Add(copy);
        section.Children.Add(row);
        if (divider)
            section.Children.Add(DesktopLayout.Divider(new Thickness(0)));
    }

    private void AddSwitch(string label, string help, Func<Settings, bool> read, Action<Settings, bool> write)
    {
        var toggle = new CheckBox();
        toggle.SetResourceReference(StyleProperty, "Switch");
        AutomationProperties.SetName(toggle, UiText.Get(label));
        AutomationProperties.SetHelpText(toggle, UiText.Get(help));
        switches.Add((toggle, read));
        // Narrator toggles a check box without raising Click, so follow the state itself.
        async void Changed(object sender, RoutedEventArgs e)
        {
            if (applyingSettings)
                return;
            bool on = toggle.IsChecked == true;
            await SaveSettingAsync(settings => write(settings, on));
        }
        toggle.Checked += Changed;
        toggle.Unchecked += Changed;
        AddRow(general, label, help, toggle);
    }

    private void ConfigureTextCommit(TextBox field, Func<Task> commit, Action markDirty)
    {
        field.TextChanged += (_, _) =>
        {
            if (!applyingSettings)
                markDirty();
        };
        field.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await commit();
            }
        };
        field.LostKeyboardFocus += async (_, _) => await commit();
    }

    private void ApplySettingsSnapshot(Settings settings)
    {
        hostKey.Text = current.HostPin == "" ? UiText.Get("TrustedKeyUnavailable") :
            string.Join(" ", current.HostPin.Chunk(8).Select(part => new string(part).ToUpperInvariant()));
        if (pendingSettings != 0)
            return;
        savedSettings = settings;
        RefreshSettings();
    }

    private void RefreshSettings()
    {
        applyingSettings = true;
        foreach (var (control, read) in switches)
        {
            if (pendingSettings == 0)
                control.IsChecked = read(savedSettings);
        }
        if (!editDns && pendingSettings == 0)
            dns.Text = savedSettings.DNS;
        if (!editAdb && pendingSettings == 0)
            adb.Text = savedSettings.ADBPath;
        applyingSettings = false;
    }

    private async Task CommitDnsAsync()
    {
        if (!editDns)
            return;
        string value = dns.Text.Trim();
        editDns = false;
        if (value == savedSettings.DNS && pendingSettings == 0)
            return;
        await SaveSettingAsync(settings => settings.DNS = value);
    }

    private async Task CommitAdbAsync()
    {
        if (!editAdb)
            return;
        string value = adb.Text.Trim();
        editAdb = false;
        if (value == savedSettings.ADBPath && pendingSettings == 0)
            return;
        await SaveSettingAsync(settings => settings.ADBPath = value);
    }

    internal Task<bool> SaveAdbFromSetupAsync(string path) => SaveSettingAsync(settings => settings.ADBPath = path);

    internal static string? BrowseForAdb(Window owner)
    {
        var dialog = new OpenFileDialog { Filter = UiText.Get("AdbFilter"), Title = UiText.Get("AdbDialogTitle") };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    private void SetSettingsError(string message)
    {
        settingsError.Text = message;
        settingsError.Visibility = Visible(message.Length > 0);
        if (message.Length > 0)
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(settingsError)?
                .RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
    }

    private async Task<bool> SaveSettingAsync(Action<Settings> change)
    {
        pendingSettings++;
        await settingsWrites.WaitAsync();
        try
        {
            var next = savedSettings.Copy();
            change(next);
            var send = TestSettingsSend;
            if (send == null && backend != null)
                send = settings => backend.Send("settings", settings: settings);
            if (send == null)
                return false;
            await PersistSettingsAsync(savedSettings, next, send,
                TestCaptureStartup ?? StartupRegistration.Capture,
                TestSetStartup ?? (enabled => StartupRegistration.Set(enabled, Environment.ProcessPath!)),
                TestRestoreStartup ?? StartupRegistration.Restore);
            savedSettings = next;
            SetSettingsError("");
            return true;
        }
        catch (Exception error)
        {
            SetSettingsError(UiText.Format("PreferencesError", UiText.ManagerMessage(error.Message)));
            return false;
        }
        finally
        {
            pendingSettings--;
            RefreshSettings();
            settingsWrites.Release();
        }
    }

    private Func<Settings, Task>? TestSettingsSend
    {
        get; set;
    }
    private Func<string?>? TestCaptureStartup
    {
        get; set;
    }
    private Action<bool>? TestSetStartup
    {
        get; set;
    }
    private Action<string?>? TestRestoreStartup
    {
        get; set;
    }

    internal async Task<(bool Rollback, bool InvalidDns, bool PreservesEdit)> CheckSettingsAsync()
    {
        string? registry = "synthetic startup command";
        int requests = 0;
        TestSettingsSend = _ => { requests++; throw new IOException("Synthetic save failure"); };
        TestCaptureStartup = () => registry;
        TestSetStartup = enabled => registry = enabled ? "synthetic new command" : null;
        TestRestoreStartup = previous => registry = previous;
        var toggle = switches[0].Control;
        // Narrator uses this pattern. It changes IsChecked without raising Click.
        ((IToggleProvider)new CheckBoxAutomationPeer(toggle)).Toggle();
        await settingsWrites.WaitAsync();
        settingsWrites.Release();
        bool rolledBack = toggle.IsChecked == savedSettings.StartWithWindows &&
            registry == "synthetic startup command" && requests == 1 && settingsError.Visibility == Visibility.Visible;
        dns.Text = "1.1.";
        ApplySettingsSnapshot(savedSettings);
        bool preserved = dns.Text == "1.1.";
        await CommitDnsAsync();
        bool invalid = requests == 1 && dns.Text == savedSettings.DNS && settingsError.Visibility == Visibility.Visible;
        TestSettingsSend = null;
        TestCaptureStartup = null;
        TestSetStartup = null;
        TestRestoreStartup = null;
        SetSettingsError("");
        return (rolledBack, invalid, preserved);
    }

    private static async Task PersistSettingsAsync(Settings previous, Settings next, Func<Settings, Task> send,
        Func<string?> capture, Action<bool> setStartup, Action<string?> restore)
    {
        if (!ValidDns(next.DNS, next.AllowLAN))
            throw new IOException(UiText.Get("InvalidDns"));
        if (next.ADBPath != "" && (!Path.IsPathFullyQualified(next.ADBPath) ||
            !string.Equals(Path.GetFileName(next.ADBPath), "adb.exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(next.ADBPath)))
            throw new IOException(UiText.Get("InvalidAdb"));

        bool startupChanged = previous.StartWithWindows != next.StartWithWindows;
        string? priorCommand = startupChanged ? capture() : null;
        try
        {
            if (startupChanged)
                setStartup(next.StartWithWindows);
            await send(next);
        }
        catch (Exception error)
        {
            if (startupChanged)
            {
                try
                {
                    restore(priorCommand);
                }
                catch (Exception restoreError)
                {
                    throw new IOException(UiText.Format("StartupRestoreError", error.Message, restoreError.Message), error);
                }
            }
            throw;
        }
    }

    private static bool ValidDns(string dns, bool allowLan)
    {
        string[] parts = dns.Split('.');
        if (parts.Length != 4 || parts.Any(p => p.Length == 0 || p.Any(c => c is < '0' or > '9') ||
            (p.Length > 1 && p[0] == '0') || !byte.TryParse(p, out _)))
            return false;
        byte first = byte.Parse(parts[0]);
        byte second = byte.Parse(parts[1]);
        if (dns == "0.0.0.0" || first is 127 or >= 224 and <= 239 || first == 169 && second == 254)
            return false;
        return allowLan || !(first == 10 || first == 172 && second is >= 16 and <= 31 ||
            first == 192 && second == 168 || first == 100 && second is >= 64 and <= 127);
    }

    private void Copy(string value)
    {
        if (value.Length == 0)
            return;
        try
        {
            Clipboard.SetText(value);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetSettingsError(UiText.Get("CopyFailed"));
        }
    }
}

