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
        using var mutex = new Mutex(true, @"Local\VisionaryRouterDesktop", out var first);
        var app = new Application();
        Ui.EnsureTheme();
        if (!first)
        {
            Ui.Notice(null, "Already open", "Visionary Router is already running on this PC. Look for it on the taskbar.");
            return;
        }
        // The default waits for every window object, even one that was never shown, and so could leave
        // the process running unseen. It would still hold the mutex: reopening would say "Already open".
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        app.Run(new RouterWindow());
    }
}

/// <summary>What an input that is not selected showed when it was last used or checked.</summary>
public sealed class OtherInput
{
    public string Input { get; set; } = "";
    public bool Present { get; set; }
    public string? Timing { get; set; }
    public DateTime CheckedUtc { get; set; }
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
    public string? FirmwareAdvice { get; set; }
    public string? LastError { get; set; }

    /// <summary>The video inputs this encoder has; every one of them when the engine does not say.</summary>
    public List<string>? Inputs { get; set; } = ["HDMI1", "HDMI2", "USB-C"];
    [System.Text.Json.Serialization.JsonIgnore] public bool HasInputSwitch => IsEncoder && Inputs is { Count: > 1 };
    public string? VideoInput { get; set; }
    public bool? VideoSignalPresent { get; set; }
    public string? VideoTiming { get; set; }
    public string? CurrentEncoderIp { get; set; }
    public string? CurrentSourceName { get; set; }
    public int? ColorIndex { get; set; }
    public int? RoutedSourceColorIndex { get; set; }
    public string? AssignedEncoderIp { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool IsEncoder => Type == "Encoder";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsDecoder => Type == "Decoder";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsOnline => OnlineState == "Online";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsOffline => OnlineState == "Offline";

    /// <summary>An encoder that answers but has no video on its input, so routing it shows nothing.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool HasNoSignal => IsEncoder && IsOnline && VideoSignalPresent == false;

    /// <summary>
    /// The live light on an encoder's selected input: colour and meaning, or null when there is nothing to show.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public (string Brush, string Meaning)? SignalLight => !IsEncoder || !IsOnline ? null : VideoSignalPresent switch
    {
        true => ("Good", string.IsNullOrWhiteSpace(VideoTiming) ? "signal detected" : $"signal detected, {VideoTiming}"),
        false => ("Warn", "no signal"),
        null => ("Faint", "checking for a signal")
    };

    public List<OtherInput>? OtherInputs { get; set; }

    /// <summary>
    /// The light for any input. Encoders report a signal only for the input they are using, so the
    /// others show what was last seen there, and are not live.
    /// </summary>
    public (string Brush, string Meaning, bool Live)? LightFor(string input)
    {
        if (SignalLight is not { } selected) return null;
        if (input == VideoInput || !HasInputSwitch) return (selected.Brush, selected.Meaning, true);
        if (OtherInputs?.Find(i => i.Input == input) is not { } seen) return ("Faint", "not checked yet. Use Check inputs", false);
        var found = !seen.Present ? "no signal" : string.IsNullOrWhiteSpace(seen.Timing) ? "signal" : $"signal, {seen.Timing},";
        return (seen.Present ? "Good" : "Warn", $"{found} when last checked at {seen.CheckedUtc.ToLocalTime():t}", false);
    }

    /// <summary>Name of the source this router last sent here; filled in by the window, not by the engine.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? AssignedSourceName { get; set; }
}
