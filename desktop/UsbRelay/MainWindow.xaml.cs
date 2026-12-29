using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UsbRelayDesktop;

public partial class MainWindow : Window
{
    private readonly Backend? backend;
    private readonly ObservableCollection<PhoneRow> phones = new();
    private readonly Queue<(double Down, double Up)> history = new();
    private Snapshot current = new();
    private bool restoringSelection;
    private string? switchRequestSerial;
    private string? switchingSerial;
    private string page = "Connection";
    private string chartSource = "";
    private string sessionSerial = "";
    private string lastActiveSerial = "";
    private string? manualSerial;
    private bool manualWasAttached;
    private string[] cableContent = Array.Empty<string>();

    public event Action<Snapshot>? SnapshotApplied;
    internal event Action<AutomationPeer>? ConnectionAnnouncement;

    public MainWindow(Backend? backend)
    {
        InitializeComponent();
        this.backend = backend;
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 16));
        SourceInitialized += (_, _) => DesktopTheme.ApplyCaption(this);
        PhoneList.ItemsSource = phones;
        PhoneList.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(PhoneList, element) is ListBoxItem)
                Page("Connection");
        };
        PhoneList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && SelectedPhone != null)
            {
                Page("Connection");
                e.Handled = true;
            }
        };
        SettingsNav.Content = DesktopLayout.IconLabel("settings_20_regular", UiText.Get("SettingsHeading"));
        HelpNav.Content = DesktopLayout.IconLabel("question_circle_20_regular", UiText.Get("Help"));
        AutomationProperties.SetName(SettingsNav, UiText.Get("SettingsHeading"));
        AutomationProperties.SetName(HelpNav, UiText.Get("Help"));
        InitializeSettings();
        Apply(current);
        if (backend != null)
        {
            backend.Changed += snapshot => Dispatcher.InvokeAsync(() => Apply(snapshot));
            backend.Failed += message => Dispatcher.InvokeAsync(() => ShowBackendFailure(message));
        }
    }

    public Settings CurrentSettings => savedSettings;
    private PhoneRow? SelectedPhone => PhoneList.SelectedItem as PhoneRow;

    public void ShowWindow()
    {
        if (!IsVisible)
            Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    internal void ShowBackendFailure(string message)
    {
        Apply(new Snapshot { State = "backend_failure", Message = message, Trusted = current.Trusted, Settings = CurrentSettings });
        Page("Connection");
        ShowWindow();
    }

    public void Apply(Snapshot snapshot)
    {
        // Switching snapshots can omit the active serial while USB changes modes.
        if (!snapshot.PhoneSwitching)
            switchingSerial = null;
        else if (snapshot.Serial != "")
            switchingSerial = snapshot.Serial;
        else
            switchingSerial = switchRequestSerial ?? switchingSerial ??
                (sessionSerial != "" ? sessionSerial : SelectedPhone?.Serial ?? snapshot.Devices.FirstOrDefault()?.Serial);
        if (snapshot.Serial != "")
            sessionSerial = snapshot.Serial;
        else if (snapshot.State is not ("security_error" or "approval_required" or "error" or "reconnecting" or "switching"))
            sessionSerial = "";
        current = snapshot;
        UpdatePhones(snapshot);
        ApplySettingsSnapshot(snapshot.Settings);
        RefreshConnection();
        RefreshTraffic(newSample: true);
        RefreshDetails();
        SnapshotApplied?.Invoke(snapshot);
    }

    private void UpdatePhones(Snapshot snapshot)
    {
        var usb = snapshot.Devices.GroupBy(phone => phone.Serial, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var trusted = snapshot.Trusted.GroupBy(phone => phone.Serial, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var previous = SelectedPhone;
        restoringSelection = true;
        foreach (var old in phones.Where(phone => !usb.ContainsKey(phone.Serial) && !trusted.ContainsKey(phone.Serial)).ToArray())
            phones.Remove(old);
        foreach (string serial in usb.Keys.Concat(trusted.Keys).Distinct(StringComparer.Ordinal))
        {
            var row = phones.FirstOrDefault(phone => phone.Serial == serial);
            bool newRow = row == null;
            row ??= new PhoneRow(serial);
            row.Update(usb.GetValueOrDefault(serial), trusted.GetValueOrDefault(serial), snapshot, sessionSerial, switchingSerial);
            if (newRow)
                phones.Add(row);
        }
        PhoneList.SelectedItem = PreferredPhone(snapshot.Serial, previous);
        restoringSelection = false;
        NoPhones.Visibility = Visible(phones.Count == 0);
        PhoneList.Visibility = Visible(phones.Count != 0);
    }

    // Follow the active phone until the user picks another one. That choice lasts while its phone
    // stays attached and no different phone becomes active, so retries do not undo it. A trusted
    // phone that was already unplugged when picked stays selected, so it can be viewed and forgotten.
    private PhoneRow? PreferredPhone(string activeSerial, PhoneRow? previous)
    {
        if (activeSerial != "" && activeSerial != lastActiveSerial)
        {
            lastActiveSerial = activeSerial;
            manualSerial = null;
        }
        var manual = phones.FirstOrDefault(phone => phone.Serial == manualSerial);
        if (manual == null || manualWasAttached && manual.Device == null)
        {
            manual = null;
            manualSerial = null;
        }
        else
            manualWasAttached = manual.Device != null;
        var kept = previous != null && phones.Contains(previous) ? previous : null;
        return manual
            ?? phones.FirstOrDefault(phone => phone.Serial == activeSerial)
            ?? (kept?.Device != null ? kept : null)
            ?? phones.FirstOrDefault(phone => phone.Device != null)
            ?? kept
            ?? phones.FirstOrDefault();
    }

    private void KeepSelection()
    {
        manualSerial = SelectedPhone?.Serial;
        manualWasAttached = SelectedPhone?.Device != null;
    }

    private void PhoneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!restoringSelection)
        {
            KeepSelection();
            RefreshConnection();
            RefreshTraffic(newSample: false);
            Page("Connection");
        }
    }

    // A sharing phone has its own counters; otherwise the readout follows the relay session.
    private void RefreshTraffic(bool newSample)
    {
        bool sharing = CurrentScreen == "phone_sharing";
        bool connected = !sharing && current.State == "connected";
        var traffic = sharing ? SelectedPhone?.Device?.Traffic
            : connected ? new Traffic(current.DownloadMbps, current.UploadMbps, current.UptimeSeconds) : null;
        string source = sharing ? "phone:" + SelectedPhone?.Serial : connected ? "pc:" + current.Serial : "";
        if (source != chartSource || traffic == null)
            history.Clear();
        chartSource = source;
        if (newSample && traffic != null)
        {
            history.Enqueue((traffic.DownloadMbps, traffic.UploadMbps));
            while (history.Count > 30)
                history.Dequeue();
        }
        Chart.Update(history);
        DownloadText.Text = traffic?.DownloadMbps.ToString("F1", CultureInfo.CurrentCulture) ?? "—";
        UploadText.Text = traffic?.UploadMbps.ToString("F1", CultureInfo.CurrentCulture) ?? "—";
        long minutes = Math.Max(0, traffic?.UptimeSeconds ?? 0) / 60;
        UptimeText.Text = traffic == null ? "—"
            : minutes < 60 ? UiText.Format("Minutes", minutes) : UiText.Format("HoursMinutes", minutes / 60, minutes % 60);
    }

    internal static string ScreenFor(string state, Device? device, bool showSession = true)
    {
        if (state is "backend_failure" or "adb_unavailable")
            return "attention";
        if (state == "switching")
            return "switching";
        if (!string.IsNullOrEmpty(device?.PhoneSharingMessage) || state == "phone_sharing" && showSession)
            return "phone_sharing";
        if (showSession)
        {
            switch (state)
            {
                case "error":
                    return "attention";
                case "security_error":
                    return "identity-changed";
                case "connected":
                    return "connected";
                case "reconnecting":
                    return "reconnecting";
                case "starting":
                case "connecting":
                case "waiting_for_phone":
                case "approval_required":
                    return "waiting";
            }
        }
        return device?.State switch
        {
            null => "no-phone",
            "unauthorized" => "usb-permission",
            "device" => "ready",
            _ => "offline"
        };
    }

    internal int ChartSamples => history.Count;
    internal string CurrentScreen { get; private set; } = "";
    internal bool CanSwitchSource
    {
        get; private set;
    }

    private void RefreshConnection()
    {
        var phone = SelectedPhone;
        var device = phone?.Device;
        string name = phone?.Name ?? UiText.Get("YourPhone");
        bool active = !string.IsNullOrEmpty(current.Serial) && current.Serial == phone?.Serial;
        bool showSession = sessionSerial == "" || sessionSerial == phone?.Serial || phone == null;
        bool sharing = !string.IsNullOrEmpty(device?.PhoneSharingMessage);
        string screen = ScreenFor(current.State, device, showSession);
        CurrentScreen = screen;
        bool connected = screen == "connected";
        bool sharingScreen = screen == "phone_sharing";
        bool canConnect = !current.PhoneSwitching && !sharing && device?.State == "device" && current.Serial == "";
        CanSwitchSource = !current.PhoneSwitching && device?.State == "device" &&
            (sharing || device.Trusted && (current.Serial == "" || active));
        bool direction = connected || sharingScreen || screen == "switching" || screen == "ready" && CanSwitchSource;
        DetailsButton.Visibility = Visible(phone?.Trust != null);
        ConnectButton.IsEnabled = canConnect;
        ConnectButton.Visibility = Visible(canConnect && (screen is "ready" or "attention" || current.State == "approval_required"));
        ConnectButton.Content = UiText.Get(device?.Trusted == true ? "ConnectSecurely" : "TrustAndConnect");
        DisconnectButton.IsEnabled = !current.PhoneSwitching && current.Serial != "";
        DisconnectButton.Visibility = Visible(active && screen is "connected" or "waiting" or "reconnecting");
        DisconnectButton.Content = UiText.Get(screen == "connected" ? "Disconnect" : "Cancel");
        DirectionRow.Visibility = Visible(direction);
        ConfigureSource(PcSource, connected, CanSwitchSource && sharing, UiText.Get("ThisPc"));
        ConfigureSource(PhoneSource, sharingScreen, CanSwitchSource && !sharing, name);
        TrafficPanel.Visibility = Visible(connected || sharingScreen);
        CablePanel.SetResourceReference(Border.BackgroundProperty, screen switch
        {
            "connected" or "phone_sharing" => "AccentSoft",
            "identity-changed" => "ErrorSoft",
            "usb-permission" or "offline" or "attention" => "WarnSoft",
            _ => "Sidebar"
        });
        string[] nextCable = [screen, name];
        if (!cableContent.SequenceEqual(nextCable))
        {
            cableContent = nextCable;
            Cable.SetState(screen, name);
        }

        bool identityAttributed = sessionSerial != ""
            ? sessionSerial == phone?.Serial
            : phone?.Trust != null && current.Devices.Count == 1 && device != null;
        var copy = ConnectionCopy(screen, name, device?.Trusted == true, phone?.Trust != null, identityAttributed);
        string help = DistinctDetail(copy.Help, copy.Title, copy.Message);
        string more = DistinctDetail(copy.More, copy.Title, copy.Message, help);
        UpdateLiveRegion(HeroTitle, copy.Title);
        HeroMessage.Text = copy.Message;
        GuidanceTitle.Text = copy.HelpTitle;
        GuidanceTitle.Visibility = Visible(copy.HelpTitle.Length > 0 && help.Length > 0);
        ExtraTitle.Text = copy.MoreTitle;
        ExtraGuidance.Text = more;
        ExtraTitle.Visibility = Visible(copy.MoreTitle.Length > 0 && more.Length > 0);
        ExtraGuidance.Visibility = Visible(more.Length > 0);
        GuidanceButton.Content = copy.Action;
        GuidanceButton.Visibility = Visible(copy.Action.Length > 0);
        if (screen == "identity-changed")
            GuidanceButton.SetResourceReference(Control.ForegroundProperty, "Error");
        else
            GuidanceButton.ClearValue(Control.ForegroundProperty);
        GuidancePanel.Visibility = Visible(help.Length > 0 || more.Length > 0 || copy.Action.Length > 0);
        HeroGuidance.Visibility = Visible(help.Length > 0);
        UpdateLiveRegion(HeroGuidance, help);
    }

    private void UpdateLiveRegion(TextBlock region, string text)
    {
        if (region.Text == text)
            return;
        region.Text = text;
        if (text.Length == 0)
            return;
        Dispatcher.InvokeAsync(() =>
        {
            if (region.Text != text || UIElementAutomationPeer.CreatePeerForElement(region) is not { } peer)
                return;
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            ConnectionAnnouncement?.Invoke(peer);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static string DistinctDetail(string detail, params string[] previous) =>
        previous.Any(text => string.Equals(text.Trim(), detail.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? "" : detail.Trim();

    private sealed record ScreenCopy(string Title, string Message, string HelpTitle = "", string Help = "",
        string MoreTitle = "", string More = "", string Action = "");

    private ScreenCopy ConnectionCopy(string screen, string name, bool trusted, bool hasDetails, bool identityAttributed)
    {
        string detail = UiText.ManagerMessage(current.Message);
        string sharingDetail = UiText.ManagerMessage(SelectedPhone?.Device?.PhoneSharingMessage);
        return screen switch
        {
            "no-phone" => new(UiText.Get("PlugPhone"), UiText.Get("PlugPhoneLead"),
                UiText.Get("OnlyCharges"), UiText.Get("OnlyChargesHelp"), UiText.Get("StillMissing"), UiText.Get("StillMissingHelp"), UiText.Get("OpenSetup")),
            "usb-permission" => new(UiText.Get("AllowUsb"), UiText.Format("AllowUsbLead", name),
                UiText.Get("NothingOnPhone"), UiText.Get("DeviceNotReadyGuidance")),
            "offline" => new(UiText.Get("PhoneOffline"), UiText.Get("OfflineLead"),
                UiText.Get("NothingOnPhone"), UiText.Get("DeviceNotReadyGuidance")),
            "ready" => new(UiText.Get("HeroReady"), UiText.Format(trusted ? "ReadyTrusted" : "ReadyNew", name),
                "", current.Message is "Connect a phone over USB to begin" or "Select a USB phone to connect" or
                    "Select a phone to connect" or "Disconnected" or "Disconnected from the phone" or "" ? "" : detail),
            "connected" => new(UiText.Get("HeroConnected"), UiText.Format("ConnectedLead", name)),
            "phone_sharing" => new(UiText.Get("HeroPhoneSharing"),
                SelectedPhone?.Device?.PhoneSharingMessage == "Internet verified through the phone's USB connection"
                    ? UiText.Format("PhoneSharingLead", name)
                    : sharingDetail.Length > 0 ? sharingDetail : detail),
            "switching" => new(UiText.Get("HeroSwitching"), detail, "", UiText.Get("SwitchingGuidance")),
            "reconnecting" => new(UiText.Get("HeroReconnecting"), detail, "", UiText.Get("ReconnectingGuidance")),
            "waiting" => current.State switch
            {
                "starting" => new(UiText.Get("StateStarting"), detail, "", UiText.Get("ConnectingGuidance")),
                "connecting" => new(UiText.Get("HeroConnecting"), detail, "", UiText.Get("ConnectingGuidance")),
                "approval_required" => new(UiText.Get("HeroWaitingForPhone"), detail, UiText.Get("WhyVpn"), UiText.Get("ApprovalRequiredGuidance"), "", UiText.Get("WhyVpnHelp")),
                _ => new(UiText.Get("HeroWaitingForPhone"), UiText.Format("WaitingLead", name), UiText.Get("WhyVpn"),
                    UiText.Get("WhyVpnHelp"), "", current.Message == "Approve the VPN on your phone if prompted" ? "" : detail)
            },
            "identity-changed" => new(UiText.Get("HeroSecurityError"), identityAttributed ? UiText.Format("IdentityLead", name) : detail,
                UiText.Get("PhoneWasReset"), UiText.Get("PhoneWasResetHelp"), UiText.Get("PhoneWasNotReset"), UiText.Get("PhoneWasNotResetHelp"),
                hasDetails && identityAttributed ? UiText.Format("ForgetFormat", name) : ""),
            _ => current.State switch
            {
                "backend_failure" => new(UiText.Get("HeroAttention"), detail, "", UiText.Get("AttentionGuidance")),
                "adb_unavailable" => new(UiText.Get("HeroAdbUnavailable"), UiText.Get("AdbUnavailableGuidance"), "", detail, "", "", UiText.Get("PlatformToolsHeading")),
                _ => new(UiText.Get("HeroError"), detail, "", UiText.Get("ErrorGuidance"))
            }
        };
    }

    private void ConfigureSource(SelectionButton button, bool selected, bool canChange, string name)
    {
        button.Content = new TextBlock { Text = name, MaxWidth = 136, TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetHelpText(button, selected ? UiText.Get("CurrentSource") : UiText.Get("InternetSource"));
        button.IsEnabled = canChange && switchRequestSerial == null;
        button.IsSelected = selected;
    }

    private static Visibility Visible(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void Page(string target)
    {
        page = target;
        ConnectionPage.Visibility = Visible(page == "Connection");
        DetailsPage.Visibility = Visible(page == "Details");
        SettingsPage.Visibility = Visible(page == "Settings");
        PhoneList.Tag = page;
        SettingsNav.IsSelected = !HelpNav.IsSelected && page == "Settings";
        if (SettingsPage.Parent is Grid { Parent: ScrollViewer scroll })
            scroll.ScrollToTop();
    }

    private async Task Invoke(string method, string? serial = null, bool remember = false)
    {
        if (backend == null)
            return;
        try
        {
            await backend.Send(method, serial, remember);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, UiText.ManagerMessage(error.Message), UiText.Get("AppTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void Connect(object sender, RoutedEventArgs e)
    {
        if (SelectedPhone?.Device is not { } device || !ConnectButton.IsEnabled)
            return;
        if (!device.Trusted && !RelayDialog.Confirm(this, UiText.Format("PairTitle", SelectedPhone.Name),
            UiText.Format("PairPrompt", SelectedPhone.Name), UiText.Get("TrustAndConnect")))
            return;
        await Invoke("connect", device.Serial, true);
    }

    private async void SwitchSharing(object sender, RoutedEventArgs e)
    {
        if (SelectedPhone?.Device is not { } device || !CanSwitchSource || switchRequestSerial != null ||
            (sender == PcSource) != (device.PhoneSharingMessage != ""))
            return;
        switchRequestSerial = device.Serial;
        RefreshConnection();
        try
        {
            await Invoke(sender == PcSource ? "usePCInternet" : "usePhoneInternet", device.Serial);
        }
        finally
        {
            switchRequestSerial = null;
            RefreshConnection();
        }
    }

    public Task DisconnectAsync() => Invoke("disconnect");

    private async void Disconnect(object sender, RoutedEventArgs e) => await DisconnectAsync();

    private void ShowDetails(object sender, RoutedEventArgs e)
    {
        if (SelectedPhone?.Trust == null)
            return;
        KeepSelection();
        RefreshDetails();
        Page("Details");
    }

    private (string Serial, string Name, string Pin, DateTime PairedAt)? detailsKey;

    private void RefreshDetails()
    {
        if (SelectedPhone is not { Trust: { } trust } phone)
        {
            detailsKey = null;
            if (page == "Details")
                Page("Connection");
            return;
        }
        var key = (phone.Serial, phone.Name, trust.Pin, trust.PairedAt);
        if (key == detailsKey)
            return;
        detailsKey = key;
        DetailsPage.Children.Clear();
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 25) };
        var back = DesktopLayout.Button(UiText.Get("Back"), (_, _) => Page("Connection"), "Quiet");
        back.Content = new FluentIcon { Glyph = "arrow_left_24_regular", Size = 20 };
        back.Padding = new Thickness(0, 0, 12, 0);
        AutomationProperties.SetName(back, UiText.Get("Back"));
        title.Children.Add(back);
        title.Children.Add(DesktopLayout.Text(phone.Name, 26, heading: true));
        DetailsPage.Children.Add(title);
        AddDetail("PairedOn", trust.PairedAt.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.CurrentCulture));
        AddDetail("SecurityKey", trust.ShortPin);
        AddDetail("Connection", UiText.Get("TlsConnection"));
        DetailsPage.Children.Add(DesktopLayout.Divider(new Thickness(0, 0, 0, 24)));
        var forget = DesktopLayout.Button(UiText.Get("Forget"), async (_, _) => await ForgetPhone(phone));
        forget.SetResourceReference(Control.ForegroundProperty, "Error");
        AddRow(DetailsPage, "ForgetThisPhone", "ForgetHelp", forget, 0, false);
    }

    private void AddDetail(string label, string value)
    {
        DetailsPage.Children.Add(DesktopLayout.Divider(new Thickness(0)));
        var line = new DockPanel { MinHeight = 55, LastChildFill = true };
        var content = DesktopLayout.Text(value, 14, "Muted");
        content.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(content, Dock.Right);
        line.Children.Add(content);
        var title = DesktopLayout.Text(UiText.Get(label), heading: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(title);
        DetailsPage.Children.Add(line);
    }

    private async Task ForgetPhone(PhoneRow phone)
    {
        if (RelayDialog.Confirm(this, UiText.Format("ForgetFormat", phone.Name), UiText.Get("ForgetPrompt"), UiText.Get("Forget"), destructive: true))
            await Invoke("forget", phone.Serial);
    }

    private async void GuidanceAction(object sender, RoutedEventArgs e)
    {
        if (CurrentScreen == "identity-changed" && SelectedPhone is { } phone)
            await ForgetPhone(phone);
        else if (current.State == "adb_unavailable")
            OpenGeneralSettings(focusAdb: true);
        else
            Help(sender, e);
    }

    private void Help(object sender, RoutedEventArgs e) => PresentHelp(() =>
        new SetupWindow(CurrentSettings.ADBPath, SaveAdbFromSetupAsync) { Owner = this }.ShowDialog());

    internal void PresentHelp(Action show)
    {
        HelpNav.IsSelected = true;
        SettingsNav.IsSelected = false;
        try
        {
            show();
        }
        finally
        {
            HelpNav.IsSelected = false;
            SettingsNav.IsSelected = page == "Settings";
        }
    }

    internal void SetDialogBackdrop(bool shown) => DialogBackdrop.Visibility = Visible(shown && !SystemParameters.HighContrast);

    internal static void RenderElement(FrameworkElement visual, string path)
    {
        visual.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var output = File.Create(path);
        encoder.Save(output);
    }

    public void RenderPreview(string path) => RenderElement((FrameworkElement)Content, path);
}

internal sealed class PhoneRow(string serial) : INotifyPropertyChanged
{
    public string Serial { get; } = serial;
    public string Name { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string AccessibleName => UiText.Format("PhoneRowName", Name, Status);
    public Device? Device
    {
        get; private set;
    }
    public Trusted? Trust
    {
        get; private set;
    }
    public event PropertyChangedEventHandler? PropertyChanged;

    public string StatusTone { get; private set; } = "";

    internal void Update(Device? device, Trusted? trust, Snapshot snapshot, string sessionSerial, string? switchingSerial)
    {
        Device = device;
        Trust = trust;
        string name = UiText.DisplayModel(device?.Model ?? trust?.Model ?? UiText.Get("DeviceDefaultModel"));
        string state = device?.State switch
        {
            _ when Serial == switchingSerial => "StateSwitching",
            null => "NotPluggedIn",
            "unauthorized" => "DeviceUnauthorized",
            "offline" => "DeviceOffline",
            _ when device.PhoneSharingMessage != "" => "StatePhoneSharing",
            _ when snapshot.Serial == Serial && snapshot.State == "connected" => "StateConnected",
            _ when snapshot.Serial == Serial && snapshot.State is "connecting" or "waiting_for_phone" => "StateConnecting",
            _ when snapshot.State == "security_error" && (sessionSerial == Serial ||
                sessionSerial == "" && trust != null && snapshot.Devices.Count == 1) => "StateSecurityError",
            _ when device.Trusted => "DevicePaired",
            _ => "DeviceNotPaired"
        };
        string status = UiText.Get(state);
        string tone = state switch
        {
            "StateConnected" or "StatePhoneSharing" or "StateConnecting" or "StateSwitching" => "Accent",
            "DeviceUnauthorized" or "DeviceOffline" => "Warn",
            "StateSecurityError" => "Error",
            _ => "Muted"
        };
        if (name == Name && status == Status && tone == StatusTone)
            return;
        Name = name;
        Status = status;
        StatusTone = tone;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
