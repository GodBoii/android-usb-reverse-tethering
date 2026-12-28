using System;
using System.Collections.Generic;
namespace UsbRelayDesktop;

public sealed class Settings
{
    public string ADBPath { get; set; } = ""; public bool AutoConnect { get; set; } = true; public bool StartWithWindows
    {
        get; set;
    }
    public bool StartMinimized
    {
        get; set;
    }
    public bool MinimizeToTray { get; set; } = true; public bool CloseToTray { get; set; } = true; public bool AllowLAN
    {
        get; set;
    }
    public bool AllowIPv6
    {
        get; set;
    }
    public string DNS { get; set; } = "1.1.1.1";

    internal Settings Copy() => (Settings)MemberwiseClone();
}
public sealed class Device
{
    public string Serial { get; set; } = ""; public string Model { get; set; } = UiText.Get("DeviceDefaultModel"); public string State { get; set; } = ""; public bool Trusted
    {
        get; set;
    }
    public string PhoneSharingMessage { get; set; } = "";
    /// <summary>Null when the phone's USB adapter counters are unavailable.</summary>
    public Traffic? Traffic
    {
        get; set;
    }
    public string Pin { get; set; } = "";
}
public sealed record Traffic(double DownloadMbps, double UploadMbps, long UptimeSeconds);
public sealed class Trusted
{
    public string Serial { get; set; } = ""; public string Model { get; set; } = ""; public string Pin { get; set; } = ""; public DateTime PairedAt
    {
        get; set;
    }
    public string ShortPin => Pin.Length >= 16
        ? UiText.Format("TrustedKeyFormat", Pin[..8].ToUpperInvariant(), Pin[^8..].ToUpperInvariant())
        : UiText.Get("TrustedKeyUnavailable");
}
public sealed class Snapshot
{
    public bool PhoneSwitching
    {
        get; set;
    }
    public string State { get; set; } = "starting"; public string Message { get; set; } = UiText.Get("SnapshotStartingMessage"); public List<Device> Devices { get; set; } = new(); public List<Trusted> Trusted { get; set; } = new(); public Settings Settings { get; set; } = new(); public string Serial { get; set; } = ""; public string HostPin { get; set; } = ""; public double DownloadMbps
    {
        get; set;
    }
    public double UploadMbps
    {
        get; set;
    }
    public ulong DownloadBytes
    {
        get; set;
    }
    public ulong UploadBytes
    {
        get; set;
    }
    public ulong QueueRejections
    {
        get; set;
    }
    public long ActiveFlows
    {
        get; set;
    }
    public long UptimeSeconds
    {
        get; set;
    }
}
