using System.Runtime.CompilerServices;
using System.Windows;

[assembly: InternalsVisibleTo("VisionaryRouter.DesktopChecks")]
[assembly: InternalsVisibleTo("VisionaryRouter.DesktopPreview")]

namespace VisionaryRouter.Desktop;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        using var mutex = new Mutex(true, @"LocalVisionaryRouterDesktop", out var first);
        var app = new Application();
        Ui.EnsureTheme();
        if (!first)
        {
            Ui.Notice(null, "Already open", "Visionary Router is already running on this PC. Look for it on the taskbar.");
            return;
        }
        app.Run(new RouterWindow());
    }
}

/// <summary>A device as the routing engine reports it (see the engine's DeviceView).</summary>
public sealed class Device
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public int ControlPort { get; set; } = 8000;
    public bool Enabled { get; set; }
    public string OnlineState { get; set; } = "";
    public int SortOrder { get; set; }
    public string? Model { get; set; }
    public string? Firmware { get; set; }
    public string? LastError { get; set; }
    public string? VideoInput { get; set; }
    public string? CurrentEncoderIp { get; set; }
    public string? CurrentSourceName { get; set; }
    public int? ColorIndex { get; set; }
    public int? RoutedSourceColorIndex { get; set; }
    public string? AssignedEncoderIp { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool IsEncoder => Type == "Encoder";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsDecoder => Type == "Decoder";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsOnline => OnlineState == "Online";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsOffline => OnlineState == "Offline";

    /// <summary>Name of the source this router last sent here; filled in by the window, not by the engine.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? AssignedSourceName { get; set; }
}
