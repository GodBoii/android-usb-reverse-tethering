using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace UsbRelayDesktop;

public partial class App
{
    private static string? TestArgument(string[] args, string name) =>
        args.SkipWhile(value => value != name).Skip(1).FirstOrDefault();

    private async Task SelfTest(string[] args)
    {
        string output = TestArgument(args, "--output") ?? Path.Combine(Path.GetTempPath(), "usb-relay-preview.png");
        string? previewFolder = TestArgument(args, "--preview-folder");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        var result = new Dictionary<string, bool>();
        try
        {
            foreach (var check in PlatformTools.SelfTest(TestArgument(args, "--platform-tools-archive")))
                result[check.Key] = check.Value;
            result["startup_registry_roundtrip"] = StartupRegistration.SelfTest();
            Backend.VerifyAssets(AppContext.BaseDirectory);
            result["asset_hashes_verified"] = true;
            result["tampered_assets_rejected"] = TamperedAssetsAreRejected();
            result["turkish_resources_complete"] = UiText.TurkishResourcesComplete();
            result["unsupported_language_uses_english"] = UiText.UnsupportedLanguageUsesEnglish();
            result["manager_message_lookup"] =
                UiText.ManagerMessage("Your phone is using this computer's Internet") == UiText.Get("ManagerPhoneUsingPcInternet")
                && UiText.ManagerMessage("Synthetic unknown manager text") == "Synthetic unknown manager text";
            result["light_dark_palette_keys_match"] = DesktopTheme.PalettesMatch();
            DesktopTheme.Apply(dark: true, highContrast: true);
            result["high_contrast_wins"] = Equals(FindResource("Surface"), SystemColors.WindowBrush) &&
                Equals(FindResource("Text"), SystemColors.WindowTextBrush) &&
                Equals(FindResource("Accent"), SystemColors.HighlightBrush);
            DesktopTheme.Refresh();

            var view = new MainWindow(null) { Title = UiText.Get("PreviewTitle") };
            window = view;
            MainWindow = view;
            trayTip = true;
            ConfigureTrayAndWindow();
            PresentStartup(new Settings { StartMinimized = true, MinimizeToTray = false }, false);
            result["start_minimized_without_window"] = !view.IsVisible && tray!.Visible;
            var trayOpen = tray!.ContextMenuStrip!.Items.OfType<Forms.ToolStripMenuItem>()
                .Single(item => item.Text == UiText.Get("TrayOpen"));
            trayOpen.PerformClick();
            result["restore_after_minimized_start"] = view.IsVisible && view.WindowState == WindowState.Normal;
            view.Hide();
            PresentStartup(new Settings(), true);
            result["explicit_background_without_window"] = !view.IsVisible && tray.Visible;
            PresentStartup(new Settings(), false);
            result["normal_start_shows_window"] = view.IsVisible;

            await CheckViewsAsync(view, result);
            AddPreviewTraffic(view);
            await Task.Delay(300);
            view.RenderPreview(output);
            view.WindowState = WindowState.Minimized;
            await Task.Delay(100);
            result["minimize_to_tray"] = !view.IsVisible && tray.Visible;
            trayOpen.PerformClick();
            result["restore_window"] = view.IsVisible && view.WindowState == WindowState.Normal;
            result["preview_created"] = File.Exists(output) && new FileInfo(output).Length > 10000;

            if (previewFolder != null)
            {
                view.Hide();
                result["all_previews_created"] = RenderPreviews(previewFolder);
            }
            exiting = true;
            tray.Visible = false;
            tray.Dispose();
            trayImage?.Dispose();
            trayImage = null;
            tray = null;
            view.Close();
            File.WriteAllText(Path.ChangeExtension(output, "json"), JsonSerializer.Serialize(result));
            Shutdown(result.Values.All(value => value) ? 0 : 1);
        }
        catch (Exception error)
        {
            tray?.Dispose();
            File.WriteAllText(Path.ChangeExtension(output, "error.txt"), error.ToString());
            Shutdown(1);
        }
    }

    private async Task<bool> CheckAndRenderPreviewsAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var result = new Dictionary<string, bool>
        {
            ["turkish_resources_complete"] = UiText.TurkishResourcesComplete(),
            ["light_dark_palette_keys_match"] = DesktopTheme.PalettesMatch()
        };
        DesktopTheme.Apply(dark: true, highContrast: true);
        result["high_contrast_wins"] = Equals(FindResource("Surface"), SystemColors.WindowBrush) &&
            Equals(FindResource("Text"), SystemColors.WindowTextBrush);
        DesktopTheme.Apply(dark: false, highContrast: false);
        var view = new MainWindow(null);
        await CheckViewsAsync(view, result);
        view.Close();
        result["all_previews_created"] = RenderPreviews(folder);
        File.WriteAllText(Path.Combine(folder, "preview-checks.json"), JsonSerializer.Serialize(result));
        return result.Values.All(value => value);
    }

    private static void CheckPhoneTraffic(MainWindow view, Dictionary<string, bool> result)
    {
        static Device Phone(string serial, Traffic? traffic) => new()
        {
            Serial = serial,
            State = "device",
            Trusted = true,
            PhoneSharingMessage = "USB tethering is on",
            Traffic = traffic
        };
        static string Rate(double value) => value.ToString("F1", CultureInfo.CurrentCulture);
        var first = new Traffic(42.5, 3.5, 120);
        var second = new Traffic(7.5, 1.5, 60);
        var both = new Snapshot { State = "disconnected", Devices = new() { Phone("sharing-phone", first), Phone("other-phone", second) } };
        view.PhoneList.SelectedIndex = 0;
        view.Apply(both);
        view.Apply(both);
        result["phone_traffic_is_shown"] = view.TrafficPanel.Visibility == Visibility.Visible && view.ChartSamples == 2 &&
            view.DownloadText.Text == Rate(42.5) && view.UploadText.Text == Rate(3.5) && view.UptimeText.Text == UiText.Format("Minutes", 2);
        view.PhoneList.SelectedIndex = 1;
        result["phone_traffic_follows_selection"] = view.ChartSamples == 0 && view.DownloadText.Text == Rate(7.5);
        view.Apply(new Snapshot { State = "disconnected", Devices = new() { Phone("sharing-phone", first), Phone("other-phone", null) } });
        result["missing_phone_traffic_is_not_zero"] = view.TrafficPanel.Visibility == Visibility.Visible && view.ChartSamples == 0 &&
            view.DownloadText.Text == "—" && view.UploadText.Text == "—" && view.UptimeText.Text == "—";
        // Leave the state the following checks expect: an unpaired phone ready to connect.
        view.Apply(new Snapshot { State = "disconnected", Devices = new() { Phone("sharing-phone", first), new Device { Serial = "other-phone", State = "device" } } });
    }

    private async Task CheckViewsAsync(MainWindow view, Dictionary<string, bool> result)
    {
        var sharingPhone = new Device { Serial = "sharing-phone", State = "device", Trusted = true, PhoneSharingMessage = "USB tethering is on" };
        var otherPhone = new Device { Serial = "other-phone", State = "device" };
        view.Apply(new Snapshot { State = "disconnected", Devices = new() { sharingPhone, otherPhone } });
        result["sharing_phone_uses_its_own_mode"] = !view.ConnectButton.IsEnabled && view.CurrentScreen == "phone_sharing" &&
            view.PcSource.IsEnabled && !view.PhoneSource.IsEnabled;
        view.PhoneList.SelectedIndex = 1;
        result["other_phone_can_connect"] = view.ConnectButton.IsEnabled && view.CurrentScreen == "ready" &&
            !view.PhoneSource.IsEnabled && !view.PcSource.IsEnabled;
        CheckPhoneTraffic(view, result);

        var probeInk = Color.FromRgb(1, 2, 3);
        view.ConnectButton.Foreground = new SolidColorBrush(probeInk);
        if (!view.IsVisible)
            ArrangePreview((FrameworkElement)view.Content);
        view.UpdateLayout();
        var buttonLabelInk = FindTextBlock(view.ConnectButton)?.Foreground as SolidColorBrush;
        result["primary_text_uses_button_color"] = view.ConnectButton.IsEnabled &&
            buttonLabelInk != null && buttonLabelInk.Color == probeInk;
        view.ConnectButton.ClearValue(Control.ForegroundProperty);

        bool errorStatesShowGuidance = true;
        foreach (string state in new[] { "adb_unavailable", "security_error", "approval_required", "error", "connecting" })
        {
            view.Apply(new Snapshot { State = state, Message = "Synthetic state check" });
            errorStatesShowGuidance &= view.GuidancePanel.Visibility == Visibility.Visible &&
                view.HeroGuidance.Text.Length > 0 && !view.HeroGuidance.Text.Contains('{');
        }
        result["error_states_show_guidance"] = errorStatesShowGuidance;

        var stable = PreviewSnapshot("connected");
        view.Apply(stable);
        var source = view.PhoneList.ItemsSource;
        var selection = view.PhoneList.SelectedItem;
        view.Apply(PreviewSnapshot("connected"));
        result["unchanged_lists_preserve_items_source"] = ReferenceEquals(view.PhoneList.ItemsSource, source) &&
            ReferenceEquals(view.PhoneList.SelectedItem, selection);
        var rows = view.PhoneList.Items.OfType<PhoneRow>().ToArray();
        result["merged_phone_list"] = rows.Length == 2 && rows[0].Device != null && rows[0].Trust != null &&
            rows[1].Device == null && rows[1].Trust != null && rows[1].Status == UiText.Get("NotPluggedIn");
        CheckSelection(view, result);
        stable.Devices.Clear();
        view.Apply(stable);
        result["selection_survives_unplug"] = ReferenceEquals(view.PhoneList.SelectedItem, selection);
        CheckActivePhoneSelection(view, result);
        view.Apply(PreviewSnapshot("usb-permission"));
        result["unauthorized_phone_shows_guidance"] = view.GuidancePanel.Visibility == Visibility.Visible &&
            view.HeroGuidance.Text == UiText.Get("DeviceNotReadyGuidance");
        var setup = new SetupWindow(previewStep: 0);
        result["setup_window_uses_palette_resources"] = Equals(setup.Background, FindResource("Surface")) &&
            Equals(setup.Foreground, FindResource("Text"));
        setup.Close();

        var settings = await view.CheckSettingsAsync();
        result["failed_settings_save_rolls_back"] = settings.Rollback;
        result["invalid_dns_is_not_sent"] = settings.InvalidDns;
        result["snapshot_preserves_dns_edit"] = settings.PreservesEdit;

        bool mapped = true;
        bool uniqueCopy = true;
        foreach (var (name, screen) in PreviewScreens)
        {
            view.Apply(PreviewSnapshot(name));
            mapped &= view.CurrentScreen == screen;
            var copy = new[] { view.HeroTitle.Text, view.HeroMessage.Text, view.HeroGuidance.Text, view.ExtraGuidance.Text }
                .Where(text => text.Length > 0).ToArray();
            uniqueCopy &= copy.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == copy.Length;
            if (name is "ready-new" or "ready-trusted")
                mapped &= view.ConnectButton.IsEnabled && Equals(view.ConnectButton.Content,
                    UiText.Get(name == "ready-new" ? "TrustAndConnect" : "ConnectSecurely"));
        }
        result["all_states_map_to_screen"] = mapped;
        view.Apply(PreviewSnapshot("phone_sharing"));
        var switching = PreviewSnapshot("switching");
        switching.Devices[0].PhoneSharingMessage = "Internet verified through the phone's USB connection";
        view.Apply(switching);
        var switchingRow = (PhoneRow)view.PhoneList.Items[0];
        var otherRow = (PhoneRow)view.PhoneList.Items[1];
        bool rowShowsSwitching = switching.Serial == "" && view.CurrentScreen == "switching" &&
            switchingRow.Status == UiText.Get("StateSwitching") && otherRow.Status == UiText.Get("NotPluggedIn");
        view.Apply(PreviewSnapshot("connected"));
        result["phone_row_tracks_switching_without_active_serial"] = rowShowsSwitching &&
            switchingRow.Status == UiText.Get("StateConnected");
        result["connection_copy_does_not_repeat"] = uniqueCopy;
        view.Apply(PreviewSnapshot("adb_unavailable"));
        bool hidesRepeatedDetail = view.HeroMessage.Text == UiText.Get("AdbUnavailableGuidance") &&
            view.HeroGuidance.Visibility == Visibility.Collapsed && view.GuidanceButton.Visibility == Visibility.Visible;
        var adbError = PreviewSnapshot("adb_unavailable");
        adbError.Message = "Synthetic ADB error";
        view.Apply(adbError);
        result["adb_guidance_keeps_distinct_detail"] = hidesRepeatedDetail &&
            view.HeroMessage.Text == UiText.Get("AdbUnavailableGuidance") && view.HeroGuidance.Text == adbError.Message &&
            view.HeroGuidance.Visibility == Visibility.Visible;
        result["connection_status_announcements"] = await CheckConnectionAnnouncementsAsync(view);
    }

    private static async Task<bool> CheckConnectionAnnouncementsAsync(MainWindow view)
    {
        await view.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        var announcements = new List<(string Name, AutomationLiveSetting Setting)>();
        void Capture(AutomationPeer peer) => announcements.Add((peer.GetName(), peer.GetLiveSetting()));

        view.ConnectionAnnouncement += Capture;
        try
        {
            async Task<bool> Announces(string snapshot, params string[] keys)
            {
                announcements.Clear();
                view.Apply(PreviewSnapshot(snapshot));
                await view.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                return announcements.SequenceEqual(keys.Select(key => (UiText.Get(key), AutomationLiveSetting.Polite)));
            }

            bool connected = await Announces("connected", "HeroConnected");
            bool sharing = await Announces("phone_sharing", "HeroPhoneSharing");
            bool unchanged = await Announces("phone_sharing");
            bool titleAndGuidance = await Announces("connecting", "HeroConnecting", "ConnectingGuidance");
            return connected && sharing && unchanged && titleAndGuidance;
        }
        finally
        {
            view.ConnectionAnnouncement -= Capture;
        }
    }

    private static void CheckActivePhoneSelection(MainWindow view, Dictionary<string, bool> result)
    {
        static Device Phone(string serial) => new()
        {
            Serial = serial,
            State = "device",
            Trusted = true
        };
        static Trusted Trust(string serial) => new()
        {
            Serial = serial,
            Model = serial,
            Pin = serial
        };
        static Snapshot TwoPhones(string active) => new()
        {
            Serial = active,
            Devices = new() { Phone("first-phone"), Phone("second-phone") }
        };
        string? SelectedSerial() => (view.PhoneList.SelectedItem as PhoneRow)?.Serial;
        void Pick(string serial) => view.PhoneList.SelectedItem =
            view.PhoneList.Items.OfType<PhoneRow>().Single(phone => phone.Serial == serial);

        view.Apply(new Snapshot());
        view.Apply(TwoPhones(""));
        view.Apply(TwoPhones("second-phone"));
        result["active_phone_is_selected"] = SelectedSerial() == "second-phone";
        Pick("first-phone");
        view.Apply(TwoPhones("second-phone"));
        result["manual_selection_is_kept"] = SelectedSerial() == "first-phone";
        view.Apply(TwoPhones(""));
        view.Apply(TwoPhones("second-phone"));
        result["retry_keeps_manual_selection"] = SelectedSerial() == "first-phone";
        Pick("second-phone");
        view.Apply(TwoPhones("first-phone"));
        result["newly_active_phone_replaces_manual_selection"] = SelectedSerial() == "first-phone";
        view.Apply(new Snapshot { Devices = new() { Phone("second-phone") } });
        view.Apply(TwoPhones(""));
        view.Apply(TwoPhones("first-phone"));
        result["returning_active_phone_is_selected"] = SelectedSerial() == "first-phone";

        static Snapshot OneUnplugged() => new()
        {
            Serial = "first-phone",
            Devices = new() { Phone("first-phone") },
            Trusted = new() { Trust("first-phone"), Trust("away-phone") }
        };
        view.Apply(OneUnplugged());
        Pick("away-phone");
        view.Apply(OneUnplugged());
        result["unplugged_phone_stays_selected"] = SelectedSerial() == "away-phone";
        view.Apply(new Snapshot());
    }

    private static void CheckSelection(MainWindow view, Dictionary<string, bool> result)
    {
        void Layout()
        {
            if (!view.IsVisible)
                ArrangePreview((FrameworkElement)view.Content);
            view.UpdateLayout();
        }

        static ISelectionItemProvider? Selection(AutomationPeer? peer) =>
            peer?.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider;

        static bool ReportsSelection(SelectionButton button, bool selected)
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(button);
            return Selection(peer)?.IsSelected == selected &&
                peer?.GetItemStatus() == (selected ? UiText.Get("Selected") : "");
        }

        static bool HasOutline(Control control, bool selected)
        {
            control.ApplyTemplate();
            return control.Template.FindName("SelectionOutline", control) is Border outline &&
                outline.Visibility == (selected ? Visibility.Visible : Visibility.Collapsed) &&
                (!selected || outline.BorderThickness == new Thickness(2) &&
                    Equals(outline.BorderBrush, SystemColors.WindowTextBrush));
        }

        Layout();
        var listPeer = UIElementAutomationPeer.CreatePeerForElement(view.PhoneList);
        var items = listPeer?.GetChildren() ?? new List<AutomationPeer>();
        result["phone_items_expose_model_and_status"] = items.Count == 2 &&
            items[0].GetName() == UiText.Format("PhoneRowName", "Pixel 8", UiText.Get("StateConnected")) &&
            items[1].GetName() == UiText.Format("PhoneRowName", "Galaxy S23", UiText.Get("NotPluggedIn"));
        result["phone_items_expose_selection"] = items.Count == 2 && Selection(items[0])?.IsSelected == true &&
            Selection(items[1])?.IsSelected == false;
        result["internet_selector_exposes_selection"] = ReportsSelection(view.PcSource, true) &&
            ReportsSelection(view.PhoneSource, false);

        DesktopTheme.Apply(dark: true, highContrast: true);
        try
        {
            Layout();
            bool outlined = HasOutline(view.PcSource, true) && HasOutline(view.PhoneSource, false);
            view.Apply(PreviewSnapshot("phone_sharing"));
            Layout();
            outlined &= HasOutline(view.PcSource, false) && HasOutline(view.PhoneSource, true);
            result["internet_selector_exposes_selection"] &= ReportsSelection(view.PcSource, false) &&
                ReportsSelection(view.PhoneSource, true);
            view.Apply(PreviewSnapshot("switching"));
            result["internet_selector_exposes_selection"] &= ReportsSelection(view.PcSource, false) &&
                ReportsSelection(view.PhoneSource, false);

            view.Page("Settings");
            Layout();
            bool settingsSelected = ReportsSelection(view.SettingsNav, true) && ReportsSelection(view.HelpNav, false);
            bool tabsSelected = ReportsSelection(view.GeneralTab, true) && ReportsSelection(view.SecurityTab, false);
            outlined &= HasOutline(view.SettingsNav, true) && HasOutline(view.HelpNav, false) &&
                HasOutline(view.GeneralTab, true) && HasOutline(view.SecurityTab, false) &&
                view.PhoneList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem active && HasOutline(active, true) &&
                view.PhoneList.ItemContainerGenerator.ContainerFromIndex(1) is ListBoxItem idle && HasOutline(idle, false);

            view.SecurityTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            tabsSelected &= ReportsSelection(view.GeneralTab, false) && ReportsSelection(view.SecurityTab, true);
            outlined &= HasOutline(view.GeneralTab, false) && HasOutline(view.SecurityTab, true);
            bool helpSelected = false;
            view.PresentHelp(() =>
            {
                helpSelected = ReportsSelection(view.SettingsNav, false) && ReportsSelection(view.HelpNav, true);
                outlined &= HasOutline(view.SettingsNav, false) && HasOutline(view.HelpNav, true);
            });
            result["sidebar_pages_expose_selection"] = settingsSelected && helpSelected &&
                ReportsSelection(view.SettingsNav, true) && ReportsSelection(view.HelpNav, false);
            result["settings_selector_exposes_selection"] = tabsSelected;
            result["selected_controls_have_high_contrast_outlines"] = outlined;
        }
        finally
        {
            view.GeneralTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Page("Connection");
            view.Apply(PreviewSnapshot("connected"));
            DesktopTheme.Refresh();
        }
    }

    private static readonly (string Name, string Screen)[] PreviewScreens =
    [
        ("starting", "waiting"), ("no-phone", "no-phone"), ("usb-permission", "usb-permission"),
        ("offline", "offline"), ("ready-new", "ready"), ("ready-trusted", "ready"),
        ("connecting", "waiting"), ("waiting_for_phone", "waiting"), ("approval_required", "waiting"),
        ("connected", "connected"), ("switching", "switching"), ("phone_sharing", "phone_sharing"),
        ("reconnecting", "reconnecting"), ("security_error", "identity-changed"), ("adb_unavailable", "attention"),
        ("error", "attention"), ("backend_failure", "attention")
    ];

    private static Snapshot PreviewSnapshot(string name)
    {
        bool untrusted = name is "ready-new" or "usb-permission" or "offline";
        var snapshot = new Snapshot
        {
            State = name is "no-phone" or "ready-new" or "ready-trusted" or "usb-permission" or "offline" ? "disconnected" : name,
            Settings = new Settings { StartWithWindows = true },
            PhoneSwitching = name == "switching",
            HostPin = "8D217A4C09EE51B6C3F01D926E8B44A751D0B3F82A97C46EF1830BD57C2E9A64",
            Serial = name is "connecting" or "waiting_for_phone" or "connected" ? "preview-phone" : "",
            Message = name switch
            {
                "starting" => UiText.Get("SnapshotStartingMessage"),
                "connecting" => "Preparing the encrypted USB connection",
                "waiting_for_phone" => "Approve the VPN on your phone if prompted",
                "approval_required" => "Phone did not connect. Open USB Relay on the phone and approve the VPN, then connect again.",
                "switching" => "Switching Windows to the phone's USB connection",
                "reconnecting" => "USB disconnected; waiting for the trusted phone",
                "adb_unavailable" => UiText.Get("AdbUnavailableGuidance"),
                "backend_failure" => "The connection manager is unavailable.",
                "error" => "Phone did not connect. Open USB Relay on the phone and approve the VPN if prompted.",
                _ => "Connect a phone over USB to begin"
            }
        };
        if (name is not ("no-phone" or "starting" or "adb_unavailable" or "backend_failure" or "reconnecting"))
            snapshot.Devices.Add(new Device
            {
                Serial = "preview-phone",
                Model = "Pixel 8",
                State = name == "usb-permission" ? "unauthorized" : name == "offline" ? "offline" : "device",
                Trusted = !untrusted,
                PhoneSharingMessage = name == "phone_sharing" ? "Internet verified through the phone's USB connection" : "",
                Traffic = name == "phone_sharing" ? new Traffic(48.6, 5.2, 720) : null
            });
        if (!untrusted && name is not ("no-phone" or "starting" or "adb_unavailable"))
            snapshot.Trusted.Add(new Trusted { Serial = "preview-phone", Model = "Pixel 8", Pin = "4F1A9C27871A64C6ED829A017A4827654587E940DA3AC3AF0D73F158B803E65D", PairedAt = new DateTime(2026, 12, 12) });
        if (name is not ("no-phone" or "starting" or "adb_unavailable"))
            snapshot.Trusted.Add(new Trusted { Serial = "away-phone", Model = "Galaxy S23", PairedAt = new DateTime(2026, 12, 1) });
        return snapshot;
    }

    private static void AddPreviewTraffic(MainWindow view)
    {
        var snapshot = PreviewSnapshot("connected");
        snapshot.UptimeSeconds = 720;
        for (int i = 0; i < 30; i++)
        {
            snapshot.DownloadMbps = 46 + Math.Min(i, 9) * 3.8 + Math.Sin(i * .88) * 6;
            snapshot.UploadMbps = 7 + Math.Min(i, 10) * .22 + Math.Cos(i * .67) * 1.15;
            if (i == 29)
            {
                snapshot.DownloadMbps = 80.2;
                snapshot.UploadMbps = 9.7;
            }
            view.Apply(snapshot);
        }
    }

    private static void ArrangePreview(FrameworkElement element)
    {
        element.Measure(new Size(958, 640));
        element.Arrange(new Rect(0, 0, 958, 640));
    }

    private static bool RenderPreviews(string folder)
    {
        Directory.CreateDirectory(folder);
        var originalUi = CultureInfo.CurrentUICulture;
        var originalCulture = CultureInfo.CurrentCulture;
        var files = new List<string>();
        try
        {
            foreach (string language in new[] { "en", "tr" })
                foreach (bool dark in new[] { false, true })
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                    CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;
                    DesktopTheme.Apply(dark, highContrast: false);
                    string suffix = (dark ? "dark" : "light") + "-" + language;
                    void Save(FrameworkElement element, string name, string? variant = null)
                    {
                        element.Measure(new Size(958, 640));
                        element.Arrange(new Rect(0, 0, 958, 640));
                        string path = Path.Combine(folder, name + "-" + (variant ?? suffix) + ".png");
                        UsbRelayDesktop.MainWindow.RenderElement(element, path);
                        files.Add(path);
                    }

                    var view = new MainWindow(null) { ShowInTaskbar = false };
                    foreach (var (name, _) in PreviewScreens)
                    {
                        if (name == "connected")
                            AddPreviewTraffic(view);
                        else
                            view.Apply(PreviewSnapshot(name));
                        Save((FrameworkElement)view.Content, name);
                    }
                    AddPreviewTraffic(view);
                    view.DetailsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Save((FrameworkElement)view.Content, "phone-details");
                    view.Page("Settings");
                    Save((FrameworkElement)view.Content, "settings");
                    view.ShowSecurityForPreview();
                    Save((FrameworkElement)view.Content, "security-about");
                    if (dark)
                    {
                        DesktopTheme.Apply(dark, highContrast: true);
                        view.Page("Connection");
                        Save((FrameworkElement)view.Content, "connected", "contrast-" + language);
                        view.Page("Settings");
                        Save((FrameworkElement)view.Content, "security-about", "contrast-" + language);
                        view.PresentHelp(() => Save((FrameworkElement)view.Content, "help-selected", "contrast-" + language));
                        DesktopTheme.Apply(dark, highContrast: false);
                    }
                    view.Close();

                    for (int step = 0; step < 3; step++)
                    {
                        var setup = new SetupWindow(previewStep: step);
                        Save((FrameworkElement)setup.Content, $"setup-{step + 1}");
                        setup.Close();
                    }

                    var dialog = RelayDialog.Build(UiText.Format("PairTitle", "Pixel 8"), UiText.Format("PairPrompt", "Pixel 8"),
                        UiText.Get("TrustAndConnect"), false, () => { });
                    dialog.Measure(new Size(460, double.PositiveInfinity));
                    dialog.Arrange(new Rect(0, 0, 460, dialog.DesiredSize.Height));
                    string dialogPath = Path.Combine(folder, "trust-dialog-" + suffix + ".png");
                    UsbRelayDesktop.MainWindow.RenderElement(dialog, dialogPath);
                    files.Add(dialogPath);
                }
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalUi;
            CultureInfo.CurrentCulture = originalCulture;
            DesktopTheme.Refresh();
        }
        return files.Count == (PreviewScreens.Length + 7) * 4 + 6 && files.All(path => new FileInfo(path).Length > 1000);
    }
}

