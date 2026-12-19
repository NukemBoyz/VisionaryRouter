using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VisionaryRouter.Desktop;

// Renders every page and dialog of the desktop app to PNG files from made-up devices.
// Nothing here reaches the routing engine, the network or any hardware: the HTTP layer is
// replaced by FakeEngine. Usage: VisionaryRouter.DesktopPreview [output folder]
static class Preview
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
    static string output = "";

    [STAThread]
    static int Main(string[] args)
    {
        var store = args.Length > 0 && args[0] == "--store";
        if (store) args = args[1..];
        if (args.Length > 0 && args[0] == "--msix-assets")
        {
            Icon.WriteMsixAssets(Path.GetFullPath(args.Length > 1 ? args[1] : "Assets"));
            return 0;
        }
        if (args.Length > 0 && args[0] == "--icon")
        {
            var folder = Path.GetFullPath(args.Length > 1 ? args[1] : "icon");
            Directory.CreateDirectory(folder);
            Icon.Write(folder);
            return 0;
        }
        var live = args.Length > 0 && args[0] == "--live";
        if (live) args = args[1..];
        var signIn = args.Length > 0 && args[0] == "--sign-in";
        if (signIn) args = args[1..];
        var presets = args.Length > 0 && args[0] == "--presets";
        if (presets) args = args[1..];
        var reset = args.Length > 0 && args[0] == "--reset";
        if (reset) args = args[1..];
        output = Path.GetFullPath(args.Length > 0 ? args[0] : "preview");
        Directory.CreateDirectory(output);
        Ui.EnsureTheme();
        var app = Application.Current;
        var exit = 0;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try { if (live) exit = await Live.Run(output); else if (signIn) exit = await SignIn.Run(); else if (presets) exit = await PresetChecks.Run(); else if (reset) exit = await ResetChecks.Run(); else if (store) await StoreShots.Run(); else await RenderAll(); }
            catch (Exception e) { Console.Error.WriteLine(e); exit = 1; }
            app.Shutdown();
        });
        app.Run();
        return exit;
    }

    static async Task RenderAll()
    {
        var dialogs = new List<Window>();
        Ui.DialogHook = dialogs.Add;
        async Task Dialogs(string name)
        {
            foreach (var dialog in dialogs.ToArray())
            {
                await Show(dialog);
                Capture(dialog, name);
                dialog.Close();
            }
            dialogs.Clear();
        }

        // Main window with devices.
        var engine = new FakeEngine();
        var window = new RouterWindow(engine);
        await Show(window);
        Capture(window, "01-route");

        var devices = Get<List<Device>>(window, "devices");
        Set(window, "source", (Guid?)devices[0].Id);
        var selected = Get<HashSet<Guid>>(window, "selected");
        foreach (var d in devices.Where(d => d.Type == "Decoder").Take(3)) selected.Add(d.Id);
        Call(window, "Render");
        await Settle();
        Capture(window, "02-route-selected");

        Call(window, "SetStatus", "Camera 1 routed to 3 destinations. All confirmed.", "Good");
        selected.Clear();
        Call(window, "Render");
        await Settle();
        Capture(window, "03-route-result");

        Call(window, "SetStatus", "Camera 1 routed to 2 of 3. Not confirmed: Green Room: no reply from the device.", "Bad");
        await Settle();
        Capture(window, "04-route-failure");

        window.Width = 620; window.Height = 420;
        await Settle();
        Capture(window, "05-route-smallest");
        window.Width = 980; window.Height = 640;
        Call(window, "SetStatus", null, "Muted");

        await window.Navigate("devices");
        await Settle();
        Capture(window, "06-devices");
        var table = Find<System.Windows.Controls.DataGrid>(window)!;
        table.SelectedIndex = 4;
        await Settle();
        Capture(window, "07-devices-selected");

        await window.Navigate("presets");
        await Settle();
        foreach (var list in FindAll<System.Windows.Controls.ListBox>(window)) list.SelectedIndex = 0;
        await Settle();
        Capture(window, "08-presets");

        await window.Navigate("settings");
        await Settle();
        Capture(window, "09-settings");

        window.DeviceDialog(null); await Dialogs("10-dialog-add-device");
        window.DeviceDialog(devices[1]); await Dialogs("11-dialog-edit-device");
        window.Login(); await Dialogs("12-dialog-sign-in");
        window.PresetDialog(Get<List<Preset>>(window, "presets")[0]); await Dialogs("15-dialog-preset");
        Ui.Confirm(window, "Stop video everywhere?", "Every enabled decoder stops showing its current source. This cannot be undone, but a preset can put the routes back.", "Stop all video", danger: true);
        await Dialogs("13-dialog-confirm");
        Ui.Notice(window, "Scan finished", "Scanned 254 addresses on 192.168.1.0/24.\n2 devices answered:\n•  Stage Left · Decoder · 192.168.1.61 — Added\n•  Camera 3 · Encoder · 192.168.1.23 — Already known", "Good");
        await Dialogs("14-dialog-notice");

        window.Close();

        // First run: no devices at all.
        var empty = new RouterWindow(new FakeEngine { Empty = true });
        await Show(empty);
        Capture(empty, "17-route-first-run");
        await empty.Navigate("devices");
        await Settle();
        Capture(empty, "18-devices-first-run");
        empty.Close();

        // A small system, like most: larger cards and no search box.
        var small = new RouterWindow(new FakeEngine { Small = true });
        await Show(small);
        Capture(small, "22-route-small-system");
        small.Width = 1366; small.Height = 768;
        await Settle();
        Capture(small, "23-route-small-system-large");
        await small.Navigate("settings");
        await Settle();
        Capture(small, "24-settings-wide");
        small.Close();

        // Engine unreachable.
        var down = new RouterWindow(new FakeEngine { Down = true });
        await Show(down);
        Capture(down, "19-route-disconnected");
        down.Close();

        // A source with no video signal: marked on its card, and said after routing it.
        var dark = new RouterWindow(new FakeEngine { NoSignal = true });
        await Show(dark);
        var rack = Get<List<Device>>(dark, "devices");
        Set(dark, "source", (Guid?)rack[1].Id);
        foreach (var d in rack.Where(d => d.Type == "Decoder").Take(2)) Get<HashSet<Guid>>(dark, "selected").Add(d.Id);
        Call(dark, "Render");
        Get<System.Windows.Controls.Button>(dark, "route").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Settle();
        Capture(dark, "20-route-no-signal");
        dark.Close();
    }

    internal static async Task Show(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000; window.Top = 0;
        window.ShowActivated = false; window.ShowInTaskbar = false;
        window.Show();
        await Settle();
    }

    internal static async Task Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(60);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    internal static void Capture(Window window, string name) => Save(Snap(window), name);

    /// <summary>The window's content as an image, without the Windows title bar and frame.</summary>
    internal static BitmapSource Snap(Window window)
    {
        var content = (FrameworkElement)window.Content;
        var m = content.Margin;
        int width = (int)Math.Ceiling(content.ActualWidth + m.Left + m.Right), height = (int)Math.Ceiling(content.ActualHeight + m.Top + m.Bottom);
        var backdrop = new DrawingVisual();
        using (var context = backdrop.RenderOpen()) context.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(backdrop);
        bitmap.Render(content); // drawn at its own layout offset, so the window margin is kept
        return bitmap;
    }

    internal static void Save(BitmapSource bitmap, string name)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output, name + ".png"));
        encoder.Save(file);
        Console.WriteLine($"{name}.png  {bitmap.PixelWidth}x{bitmap.PixelHeight}");
    }

    internal static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, Hidden)!.GetValue(target)!;
    internal static void Set(object target, string field, object? value) => target.GetType().GetField(field, Hidden)!.SetValue(target, value);
    internal static void Call(object target, string method, params object?[] arguments) => target.GetType().GetMethod(method, Hidden)!.Invoke(target, arguments);

    internal static T? Find<T>(DependencyObject root) where T : DependencyObject => FindAll<T>(root).FirstOrDefault();
    internal static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in FindAll<T>(child)) yield return nested;
        }
    }
}

/// <summary>Answers the desktop app's HTTP calls from fixed, made-up data.</summary>
sealed class FakeEngine : HttpMessageHandler
{
    public bool Empty, Down;
    /// <summary>Two sources and two destinations.</summary>
    public bool Small;
    /// <summary>The second source has no video signal, and routing it says so.</summary>
    public bool NoSignal;
    /// <summary>When set, every call without this administrator password is refused, as the real engine does.</summary>
    public string? Password;
    /// <summary>Keep the presets that are saved, starting with none, instead of showing fixed ones.</summary>
    public bool Remembers;
    readonly Dictionary<string, List<Dictionary<string, object>>> remembered = new() { ["presets"] = [] };

    object? Remember(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries); // api, groups, id, recall
        if (!Remembers || path.Length < 2 || !remembered.TryGetValue(path[1], out var items)) return null;
        if (path.Length == 3 && path[2] == "order")
        {
            var order = JsonSerializer.Deserialize<JsonElement>(request.Content!.ReadAsStringAsync().Result).GetProperty("presetIds").EnumerateArray().Select(i => i.GetGuid().ToString()).ToList();
            items.Sort((a, b) => order.IndexOf(a["id"].ToString()!).CompareTo(order.IndexOf(b["id"].ToString()!)));
            return items;
        }
        if (path.Length == 4) foreach (var each in items) each["active"] = each["id"].ToString() == path[2];
        if (path.Length == 4) return new { successCount = ((JsonElement)items.Single(i => i["id"].ToString() == path[2])["routes"]).GetArrayLength(), failureCount = 0 };
        if (request.Method == HttpMethod.Delete) return new { removed = items.RemoveAll(i => i["id"].ToString() == path[2]) };
        if (request.Method != HttpMethod.Post && request.Method != HttpMethod.Put) return items;
        var item = JsonSerializer.Deserialize<Dictionary<string, object>>(request.Content!.ReadAsStringAsync().Result)!;
        if (request.Method == HttpMethod.Put)
        {
            item["id"] = path[2];
            items[items.FindIndex(i => i["id"].ToString() == path[2])] = item;
            return item;
        }
        item["id"] = Guid.NewGuid();
        items.Add(item);
        return item;
    }
    /// <summary>Use the fuller set of devices and a settled engine, for the Store screenshots.</summary>
    public bool Store;

    static readonly object[] Devices =
    [
        Encoder(1, "Camera 1", "192.168.1.21", "Online", "HDMI1", 0),
        Encoder(2, "Podium Laptop", "192.168.1.22", "Online", "USB-C", 1),
        Encoder(3, "Media Player", "192.168.1.23", "Offline", "HDMI1", 2),
        Decoder(11, "Lobby Left", "192.168.1.51", "Online", "Camera 1", "192.168.1.21", 0),
        Decoder(12, "Lobby Right", "192.168.1.52", "Online", "Camera 1", "192.168.1.21", 0),
        Decoder(13, "Main Hall Projector", "192.168.1.53", "Online", "Podium Laptop", "192.168.1.22", 1),
        Decoder(14, "Overflow Room", "192.168.1.54", "Online", "Podium Laptop", "192.168.1.22", 1),
        Decoder(15, "Green Room", "192.168.1.55", "Offline", "Media Player", "192.168.1.23", 2),
        Decoder(16, "Foyer Confidence Monitor With A Long Name", "192.168.1.56", "Online", null, "192.168.1.99", null),
        Decoder(17, "Cafe", "192.168.1.57", "Online", null, null, null),
    ];

    static readonly object[] NoSignalDevices = [Devices[0], Encoder(2, "Podium Laptop", "192.168.1.22", "Online", "USB-C", 1, signal: false), .. Devices[2..]];

    /// <summary>A fuller venue for the Store screenshots: five sources and twelve screens (one page), with realistic names.</summary>
    static readonly object[] StoreDevices =
    [
        Encoder(1, "Lectern PC", "10.10.1.21", "Online", "HDMI1", 0),
        Encoder(2, "Camera 1", "10.10.1.22", "Online", "HDMI1", 1),
        Encoder(3, "Teams PC", "10.10.1.23", "Online", "USB-C", 2),
        Encoder(4, "Media Player", "10.10.1.24", "Online", "HDMI2", 3),
        Encoder(5, "Signage Player", "10.10.1.25", "Online", "HDMI1", 4),
        Decoder(11, "Main Hall Left", "10.10.1.51", "Online", "Lectern PC", "10.10.1.21", 0),
        Decoder(12, "Main Hall Right", "10.10.1.52", "Online", "Lectern PC", "10.10.1.21", 0),
        Decoder(13, "Confidence Monitor", "10.10.1.53", "Online", "Camera 1", "10.10.1.22", 1),
        Decoder(14, "Overflow Room", "10.10.1.54", "Online", "Lectern PC", "10.10.1.21", 0),
        Decoder(15, "Lobby Left", "10.10.1.55", "Online", "Signage Player", "10.10.1.25", 4),
        Decoder(16, "Lobby Right", "10.10.1.56", "Online", "Signage Player", "10.10.1.25", 4),
        Decoder(17, "Training Room North", "10.10.1.57", "Online", "Teams PC", "10.10.1.23", 2),
        Decoder(18, "Training Room South", "10.10.1.58", "Online", "Teams PC", "10.10.1.23", 2),
        Decoder(19, "Green Room", "10.10.1.59", "Offline", "Camera 1", "10.10.1.22", 1),
        Decoder(20, "Cafe", "10.10.1.60", "Online", "Signage Player", "10.10.1.25", 4),
        Decoder(21, "Video Wall 1", "10.10.1.61", "Online", "Media Player", "10.10.1.24", 3),
        Decoder(22, "Video Wall 2", "10.10.1.62", "Online", "Media Player", "10.10.1.24", 3),
    ];

    /// <summary>The product version, as the real engine reports it.</summary>
    static readonly string Version = (typeof(RouterWindow).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "dev").Split('+')[0];

    const string Advice = "Visionary lists 2.3.169 for the 4-Series. A unit updated to it cannot go back to an older version.";

    static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");
    static object Encoder(int n, string name, string ip, string state, string input, int colour, bool signal = true) => new
    {
        inputs = n == 3 ? ["HDMI1"] : new[] { "HDMI1", "HDMI2", "USB-C" },
        otherInputs = n == 3 ? [] : new[] { new { input = input == "HDMI2" ? "HDMI1" : "HDMI2", present = n == 1, timing = n == 1 ? "1920×1080 60Hz" : null, checkedUtc = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) } },
        videoSignalPresent = signal, videoTiming = signal ? "3840×2160 30Hz" : "No signal",
        id = Id(n), name, type = "Encoder", ipAddress = ip, controlPort = 8000, enabled = true, onlineState = state, sortOrder = n,
        model = n == 3 ? "E4100" : "E4200", firmware = "2.3.152", videoInput = input, colorIndex = colour, lastError = state == "Offline" ? "No reply within 2 seconds" : null
    };
    static object Decoder(int n, string name, string ip, string state, string? showing, string? encoderIp, int? colour) => new
    {
        id = Id(n), name, type = "Decoder", ipAddress = ip, controlPort = 8000, enabled = true, onlineState = state, sortOrder = n,
        model = "D4200", firmware = "2.3.152", firmwareAdvice = Advice, currentSourceName = showing, currentEncoderIp = encoderIp, routedSourceColorIndex = colour
    };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Down) throw new HttpRequestException("No connection could be made because the target machine actively refused it.");
        if (Password != null && request.Headers.Authorization?.Parameter != Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + Password)))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("Authentication required") });
        var devices = Empty ? [] : Store ? StoreDevices : NoSignal ? NoSignalDevices : Small ? [Devices[0], Devices[1], Devices[3], Devices[5]] : Devices;
        object body = Remember(request) ?? request.RequestUri!.AbsolutePath switch
        {
            "/api/devices" => devices,
            "/api/routes" => new
            {
                successCount = 2, failureCount = 0, results = Array.Empty<object>(),
                warning = NoSignal ? "Podium Laptop has no video signal on USB-C. Check that its source is on and plugged in, or try another input." : null
            },
            "/api/system/status" => new
            {
                version = Version, webPort = 8088, databasePath = @"C:\ProgramData\VisionaryRouter\router.db",
                deviceCount = devices.Length, onlineCount = Empty ? 0 : Store ? 16 : 8,
                interfaces = new[] { new { id = "a", name = "Ethernet", address = Store ? "10.10.1.199" : "192.168.1.199" } }
            },
            "/api/groups" => Empty ? [] : Store ? new object[]
            {
                new { id = Id(101), name = "Main hall", decoderIds = new[] { Id(11), Id(12), Id(13), Id(14) } },
                new { id = Id(102), name = "Lobby and cafe", decoderIds = new[] { Id(15), Id(16), Id(20) } },
                new { id = Id(103), name = "Training rooms", decoderIds = new[] { Id(17), Id(18) } },
                new { id = Id(104), name = "Video wall", decoderIds = new[] { Id(21), Id(22) } },
            } : new object[]
            {
                new { id = Id(101), name = "Lobby screens", decoderIds = new[] { Id(11), Id(12) } },
                new { id = Id(102), name = "Everything front of house", decoderIds = new[] { Id(11), Id(12), Id(16), Id(17) } },
            },
            "/api/presets" => Empty ? [] : Store ? new object[]
            {
                new { id = Id(201), name = "Doors open", routes = new[] { 11, 12, 14, 15, 16, 20 }.Select(d => new { decoderId = Id(d), encoderId = Id(5) }).ToArray() },
                new { id = Id(202), name = "Keynote", routes = new[] { 11, 12, 14 }.Select(d => new { decoderId = Id(d), encoderId = Id(1) }).Append(new { decoderId = Id(13), encoderId = Id(2) }).ToArray() },
                new { id = Id(203), name = "Training day", routes = new[] { 17, 18 }.Select(d => new { decoderId = Id(d), encoderId = Id(3) }).ToArray() },
            } : new object[]
            {
                new { id = Id(201), name = "Doors open", active = true, routes = new[] { 11, 12 }.Select(d => new { decoderId = Id(d), encoderId = Id(1) }).ToArray() },
                new { id = Id(202), name = "Keynote", routes = new[] { 11, 12, 13, 14 }.Select(d => new { decoderId = Id(d), encoderId = Id(2) }).ToArray() },
                new { id = Id(203), name = "Cafe", routes = new[] { new { decoderId = Id(17), encoderId = Id(1) } } },
            },
            "/api/network/settings" => new
            {
                webPort = 8088, restartRequired = !Store, passwordConfigured = !Store,
                interfaces = new[]
                {
                    new { id = "a", name = "Ethernet", address = Store ? "10.10.1.199" : "192.168.1.199", selected = true },
                    new { id = "b", name = "Wi-Fi", address = "10.20.4.17", selected = false },
                }
            },
            _ => new { }
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        });
    }
}
