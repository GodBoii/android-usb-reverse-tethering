using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
namespace UsbRelayDesktop;

public partial class App : System.Windows.Application
{
    private Mutex? mutex; private EventWaitHandle? show, disconnectEvent, exitEvent; private RegisteredWaitHandle? registration, disconnectRegistration, exitRegistration; private Forms.NotifyIcon? tray;
    private Drawing.Icon? trayImage; private Backend? backend; private MainWindow? window; private bool exiting, trayTip;
    protected override async void OnStartup(StartupEventArgs e)
    {
        DesktopTheme.Refresh();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnThemeChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        base.OnStartup(e);
        if (e.Args.Contains("--self-test"))
        {
            await SelfTest(e.Args);
            return;
        }
        if (TestArgument(e.Args, "--preview-folder") is { } previewFolder)
        {
            try
            {
                Shutdown(await CheckAndRenderPreviewsAsync(previewFolder) ? 0 : 1);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(previewFolder, "preview-error.txt"), error.ToString());
                Shutdown(1);
            }
            return;
        }
        string scope = "Local\\UsbReverseTether." + WindowsIdentity.GetCurrent().User!.Value;
        mutex = new Mutex(false, scope);
        bool owns;
        try
        {
            owns = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException) { owns = true; }
        if (!owns)
        {
            string action = e.Args.Contains("--disconnect") ? ".Disconnect" : e.Args.Contains("--exit") ? ".Exit" : ".Show";
            bool waitForExit = action == ".Exit" && e.Args.Contains("--wait");
            int exitCode = 0;
            try
            {
                // Keep an early exit signal alive until the primary registers its handler.
                using var wake = action == ".Exit"
                    ? new EventWaitHandle(false, EventResetMode.AutoReset, scope + action)
                    : EventWaitHandle.OpenExisting(scope + action);
                wake.Set();
                if (waitForExit)
                {
                    try
                    {
                        if (mutex.WaitOne(TimeSpan.FromSeconds(20)))
                            mutex.ReleaseMutex();
                        else
                            exitCode = 1;
                    }
                    catch (AbandonedMutexException) { mutex.ReleaseMutex(); }
                }
            }
            catch (Exception) { if (waitForExit) exitCode = 1; }
            Shutdown(exitCode);
            return;
        }
        if (e.Args.Contains("--disconnect") || e.Args.Contains("--exit"))
        {
            mutex.ReleaseMutex();
            Shutdown();
            return;
        }
        show = new EventWaitHandle(false, EventResetMode.AutoReset, scope + ".Show");
        registration = ThreadPool.RegisterWaitForSingleObject(show, (s, t) => Dispatcher.InvokeAsync(() => window?.ShowWindow()), null, Timeout.Infinite, false);
        disconnectEvent = new EventWaitHandle(false, EventResetMode.AutoReset, scope + ".Disconnect");
        exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, scope + ".Exit");
        disconnectRegistration = ThreadPool.RegisterWaitForSingleObject(disconnectEvent, (s, t) => Dispatcher.InvokeAsync(async () => { if (window != null) await window.DisconnectAsync(); }), null, Timeout.Infinite, false);
        exitRegistration = ThreadPool.RegisterWaitForSingleObject(exitEvent, (s, t) => Dispatcher.InvokeAsync(async () => await ExitAsync()), null, Timeout.Infinite, false);
        backend = new Backend();
        window = new MainWindow(backend);
        MainWindow = window;
        ConfigureTrayAndWindow();
        var initialSnapshot = new TaskCompletionSource<Snapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnInitialSnapshot(Snapshot snapshot) => initialSnapshot.TrySetResult(snapshot);
        backend.Changed += OnInitialSnapshot;
        try
        {
            backend.Start();
            var snapshot = await initialSnapshot.Task.WaitAsync(TimeSpan.FromSeconds(12));
            PresentStartup(snapshot.Settings, e.Args.Contains("--background"));
            if (window.IsVisible && !PlatformTools.SetupCompleted)
                new SetupWindow(window.CurrentSettings.ADBPath, window.SaveAdbFromSetupAsync) { Owner = window }.ShowDialog();
        }
        catch (Exception error) { window.ShowBackendFailure(error.Message); }
        finally { backend.Changed -= OnInitialSnapshot; }
    }
    private void PresentStartup(Settings settings, bool background)
    {
        if (!background && !settings.StartMinimized)
            window?.ShowWindow();
    }
    private void OnThemeChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e) =>
        Dispatcher.InvokeAsync(DesktopTheme.Refresh);

    private void OnSystemParametersChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
            Dispatcher.InvokeAsync(DesktopTheme.Refresh);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnThemeChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        base.OnExit(e);
    }

    private void ConfigureTrayAndWindow()
    {
        var view = window ?? throw new InvalidOperationException("Window is not initialized");
        using (var iconData = GetResourceStream(new Uri("pack://application:,,,/Assets/usb-relay.ico")).Stream)
        using (var source = new Drawing.Icon(iconData))
        {
            trayImage = (Drawing.Icon)source.Clone();
        }
        tray = new Forms.NotifyIcon { Text = UiText.Get("TrayTitle"), Icon = trayImage, Visible = true };
        var menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            AutoSize = true,
            Padding = new Forms.Padding(0, 5, 0, 5),
            MinimumSize = new Drawing.Size(260, 0)
        };
        var status = new Forms.ToolStripLabel(UiText.Get("StateStarting")) { TextAlign = Drawing.ContentAlignment.MiddleLeft };
        var detail = new Forms.ToolStripLabel { TextAlign = Drawing.ContentAlignment.MiddleLeft, Visible = false };
        menu.Items.Add(status);
        menu.Items.Add(detail);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(UiText.Get("TrayOpen"), null, (s, a) => view.ShowWindow());
        var disconnectItem = menu.Items.Add(UiText.Get("Disconnect"), null, async (s, a) => await view.DisconnectAsync());
        disconnectItem.Enabled = false;
        menu.Items.Add(UiText.Get("SettingsHeading"), null, (s, a) => { view.ShowWindow(); view.Page("Settings"); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(UiText.Get("TrayExit"), null, async (s, a) => await ExitAsync());
        foreach (Forms.ToolStripItem item in menu.Items)
        {
            if (item is Forms.ToolStripMenuItem)
                item.Padding = new Forms.Padding(14, 7, 14, 7);
            else if (item is Forms.ToolStripLabel)
                item.Padding = new Forms.Padding(14, 3, 14, 3);
        }
        menu.Opening += (_, _) =>
        {
            if (SystemParameters.HighContrast)
            {
                menu.RenderMode = Forms.ToolStripRenderMode.System;
                menu.ForeColor = Drawing.SystemColors.WindowText;
                menu.BackColor = Drawing.SystemColors.Window;
                detail.ForeColor = Drawing.SystemColors.WindowText;
            }
            else
            {
                var colors = new TrayColors(TrayColor("Surface"), TrayColor("ButtonSurface"), TrayColor("Outline"));
                menu.Renderer = new Forms.ToolStripProfessionalRenderer(colors) { RoundedEdges = false };
                menu.BackColor = colors.ToolStripDropDownBackground;
                menu.ForeColor = TrayColor("Text");
                detail.ForeColor = TrayColor("Muted");
            }
        };
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s, a) => view.ShowWindow();
        view.Closing += (s, a) => { if (!exiting && view.CurrentSettings.CloseToTray) { a.Cancel = true; HideToTray(); } else if (!exiting) { a.Cancel = true; _ = ExitAsync(); } };
        view.StateChanged += (s, a) => { if (view.WindowState == WindowState.Minimized && view.CurrentSettings.MinimizeToTray) HideToTray(); };
        view.SnapshotApplied += snapshot =>
        {
            disconnectItem.Enabled = !snapshot.PhoneSwitching && snapshot.Serial != "";
            var active = snapshot.Devices.FirstOrDefault(d => d.Serial == snapshot.Serial);
            var sharing = snapshot.Devices.FirstOrDefault(d => d.PhoneSharingMessage != "");
            bool connected = snapshot.State == "connected";
            bool phoneInternet = !connected && !snapshot.PhoneSwitching && sharing != null;
            string phase = phoneInternet ? "phone_sharing" : snapshot.State;
            status.Text = connected && active != null
                ? UiText.Format("TrayConnected", UiText.DisplayModel(active.Model))
                : UiText.GetTrayState(phase);
            detail.Text = phoneInternet ? UiText.Get("TrayPhoneInternet") : connected ? UiText.Get("TrayPcInternet") : "";
            detail.Visible = detail.Text.Length > 0;
            if (tray != null)
            {
                string label = string.Format(CultureInfo.CurrentCulture, UiText.Get("TrayStateFormat"), UiText.GetTrayState(phase));
                tray.Text = label[..Math.Min(63, label.Length)];
            }
        };
    }
    private Drawing.Color TrayColor(string key)
    {
        var color = ((SolidColorBrush)FindResource(key)).Color;
        return Drawing.Color.FromArgb(color.R, color.G, color.B);
    }
    private sealed class TrayColors(Drawing.Color surface, Drawing.Color control, Drawing.Color outline) : Forms.ProfessionalColorTable
    {
        public override Drawing.Color ToolStripDropDownBackground => surface;
        public override Drawing.Color MenuBorder => outline;
        public override Drawing.Color MenuItemBorder => control;
        public override Drawing.Color MenuItemSelected => control;
        public override Drawing.Color SeparatorLight => outline;
        public override Drawing.Color SeparatorDark => outline;
    }
    private void HideToTray()
    {
        window?.Hide();
        if (!trayTip && tray != null)
        {
            trayTip = true;
            tray.ShowBalloonTip(2500, UiText.Get("TrayBalloonTitle"), UiText.Get("TrayBalloonBody"), Forms.ToolTipIcon.Info);
        }
    }
    private async Task ExitAsync()
    {
        if (exiting)
            return;
        exiting = true;
        if (tray != null)
        {
            tray.Visible = false;
            tray.Dispose();
            trayImage?.Dispose();
            trayImage = null;
            tray = null;
        }
        if (backend != null)
            await backend.DisposeAsync();
        registration?.Unregister(null);
        disconnectRegistration?.Unregister(null);
        exitRegistration?.Unregister(null);
        show?.Dispose();
        disconnectEvent?.Dispose();
        exitEvent?.Dispose();
        // The waiting helper acquires the mutex when this UI thread exits.
        window?.Close();
        Shutdown();
    }
    private static bool TamperedAssetsAreRejected()
    {
        string folder = Path.Combine(Path.GetTempPath(), "UsbRelayAssetTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (string name in new[] { "usb-relayd.exe", "usb-transfer-lab.apk" })
                File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(folder, name));
            using (var file = new FileStream(Path.Combine(folder, "usb-relayd.exe"), FileMode.Open, FileAccess.ReadWrite))
            {
                int first = file.ReadByte();
                file.Position = 0;
                file.WriteByte((byte)(first ^ 1));
            }
            try
            {
                Backend.VerifyAssets(folder);
                return false;
            }
            catch (IOException) { return true; }
        }
        finally
        {
            File.Delete(Path.Combine(folder, "usb-relayd.exe"));
            File.Delete(Path.Combine(folder, "usb-transfer-lab.apk"));
            Directory.Delete(folder);
        }
    }
    private static System.Windows.Controls.TextBlock? FindTextBlock(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is System.Windows.Controls.TextBlock text)
                return text;
            var nested = FindTextBlock(child);
            if (nested != null)
                return nested;
        }
        return null;
    }

}

public static class UiText
{
    private static readonly System.Resources.ResourceManager Resources = new(
        typeof(UiText).Assembly.GetManifestResourceNames()
            .First(name => name.EndsWith(".Strings.resources", StringComparison.Ordinal))
            .Replace(".resources", "", StringComparison.Ordinal),
        typeof(UiText).Assembly);

    // Reverse table built once: exact English text -> Manager* (daemon) or BackendError* (desktop) key.
    private static readonly System.Collections.Generic.Dictionary<string, string> ManagerKeysByEnglishText = BuildManagerKeysByEnglishText();

    private static System.Collections.Generic.Dictionary<string, string> BuildManagerKeysByEnglishText()
    {
        var table = new System.Collections.Generic.Dictionary<string, string>();
        var neutral = Resources.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, true);
        if (neutral != null)
        {
            foreach (DictionaryEntry entry in neutral)
            {
                if (entry.Key is string key && (key.StartsWith("Manager", StringComparison.Ordinal) || key.StartsWith("BackendError", StringComparison.Ordinal))
                    && entry.Value is string text)
                    table[text] = key;
            }
        }
        return table;
    }

    public static string Get(string key) =>
        Resources.GetString(key) ?? throw new InvalidOperationException("Missing UI string: " + key);

    // The manager sends fixed English texts; show the localized resource for a
    // known text and leave every other text (including errors built elsewhere) unchanged.
    // Update the old selector label after lookup so the wire messages still match.
    public static string ManagerMessage(string? text) =>
        text is null ? "" : ManagerKeysByEnglishText.TryGetValue(text, out var key)
            ? (Resources.GetString(key) ?? text).Replace("Use PC internet", Get("ThisPc"), StringComparison.Ordinal)
            : text;

    // The manager's fallback model name is the neutral DeviceDefaultModel text.
    public static string DisplayModel(string model) =>
        string.Equals(model, Resources.GetString("DeviceDefaultModel", CultureInfo.GetCultureInfo("en")), StringComparison.Ordinal)
            ? Get("DeviceDefaultModel")
            : model;

    public static string Format(string key, params object[] values) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), values);

    public static string GetTrayState(string state) =>
        StateKey(state) is string key ? Get(key) : Get("StateError");

    public static bool TurkishResourcesComplete()
    {
        // The resource sets are cached by the ResourceManager; disposing them would close the shared sets.
        // createIfNotExists loads the set; for tr, parents are not tried, so a missing Turkish set fails here.
        var neutral = Resources.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, true);
        var turkish = Resources.GetResourceSet(CultureInfo.GetCultureInfo("tr"), true, false);
        if (neutral == null || turkish == null)
            return false;
        foreach (DictionaryEntry entry in neutral)
        {
            if (entry.Key is not string key || entry.Value is not string neutralText)
                continue;
            if (turkish.GetObject(key) is not string turkishText)
                return false;
            // The version must not go stale in one language after a release bump.
            if (key == "VersionLabel" && turkishText != neutralText)
                return false;
            if (!Placeholders(neutralText).SetEquals(Placeholders(turkishText)))
                return false;
        }
        return true;
    }

    public static bool UnsupportedLanguageUsesEnglish() =>
        Resources.GetString("Disconnect", CultureInfo.GetCultureInfo("fi"))
            == Resources.GetString("Disconnect", CultureInfo.GetCultureInfo("en"));

    private static HashSet<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+(?:,[^}:]+)?(?::[^}]+)?)\}").Select(m => m.Groups[1].Value).ToHashSet();

    private static string? StateKey(string state) => state switch
    {
        "starting" => "StateStarting",
        "disconnected" => "StateDisconnected",
        "connecting" => "StateConnecting",
        "waiting_for_phone" => "StateWaitingForPhone",
        "connected" => "StateConnected",
        "reconnecting" => "StateReconnecting",
        "switching" => "StateSwitching",
        "phone_sharing" => "StatePhoneSharing",
        "approval_required" => "StateApprovalRequired",
        "security_error" => "StateSecurityError",
        "adb_unavailable" => "StateAdbUnavailable",
        "error" or "backend_failure" => "StateError",
        _ => null
    };
}

public sealed class StringExtension : MarkupExtension
{
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => UiText.Get(Key);
}
