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
        output = Path.GetFullPath(args.Length > 0 ? args[0] : "preview");
        Directory.CreateDirectory(output);
        Ui.EnsureTheme();
        var app = Application.Current;
        var exit = 0;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try { if (live) exit = await Live.Run(output); else await RenderAll(); }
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

        await window.Navigate("saved");
        await Settle();
        foreach (var list in FindAll<System.Windows.Controls.ListBox>(window)) list.SelectedIndex = 0;
        await Settle();
        Capture(window, "08-groups-presets");

        await window.Navigate("settings");
        await Settle();
        Capture(window, "09-settings");

        window.DeviceDialog(null); await Dialogs("10-dialog-add-device");
        window.DeviceDialog(devices[1]); await Dialogs("11-dialog-edit-device");
        window.Login(); await Dialogs("12-dialog-sign-in");
        Ui.Confirm(window, "Stop video everywhere?", "Every enabled decoder stops showing its current source. This cannot be undone, but a preset can put the routes back.", "Stop all video", danger: true);
        await Dialogs("13-dialog-confirm");
        Ui.Notice(window, "Scan finished", "Scanned 254 addresses on 192.168.1.0/24.\n2 devices answered:\n•  Stage Left · Decoder · 192.168.1.61 — Added\n•  Camera 3 · Encoder · 192.168.1.23 — Already known", "Good");
        await Dialogs("14-dialog-notice");

        // Deck mode, sharing nothing with the window above.
        Guid? source = devices[1].Id;
        var targets = new HashSet<Guid>(devices.Where(d => d.Type == "Decoder").Skip(1).Take(2).Select(d => d.Id));
        DeckState State() => new(devices, source, targets, true, false, "");
        var deck = new DeckWindow(State, id => source = id, id => { if (!targets.Add(id)) targets.Remove(id); }, _ => { }, () => Task.CompletedTask);
        await Show(deck);
        Capture(deck, "15-deck");
        deck.Width = 300; deck.Height = 300;
        await Settle();
        Capture(deck, "16-deck-narrow");
        deck.Close();
        window.Close();

        // First run: no devices at all.
        var empty = new RouterWindow(new FakeEngine { Empty = true });
        await Show(empty);
        Capture(empty, "17-route-first-run");
        await empty.Navigate("devices");
        await Settle();
        Capture(empty, "18-devices-first-run");
        empty.Close();

        // Engine unreachable.
        var down = new RouterWindow(new FakeEngine { Down = true });
        await Show(down);
        Capture(down, "19-route-disconnected");
        down.Close();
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

    internal static void Capture(Window window, string name)
    {
        var content = (FrameworkElement)window.Content;
        var m = content.Margin;
        int width = (int)Math.Ceiling(content.ActualWidth + m.Left + m.Right), height = (int)Math.Ceiling(content.ActualHeight + m.Top + m.Bottom);
        var backdrop = new DrawingVisual();
        using (var context = backdrop.RenderOpen()) context.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(backdrop);
        bitmap.Render(content); // drawn at its own layout offset, so the window margin is kept
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output, name + ".png"));
        encoder.Save(file);
        Console.WriteLine($"{name}.png  {width}x{height}");
    }

    internal static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, Hidden)!.GetValue(target)!;
    static void Set(object target, string field, object? value) => target.GetType().GetField(field, Hidden)!.SetValue(target, value);
    internal static void Call(object target, string method, params object?[] arguments) => target.GetType().GetMethod(method, Hidden)!.Invoke(target, arguments);

    static T? Find<T>(DependencyObject root) where T : DependencyObject => FindAll<T>(root).FirstOrDefault();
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

    static readonly object[] Devices =
    [
        Encoder(1, "Camera 1", "192.168.1.21", "Online", "HDMI1", 0),
        Encoder(2, "Podium Laptop", "192.168.1.22", "Online", "USB-C", 1),
        Encoder(3, "Media Player", "192.168.1.23", "Offline", "HDMI2", 2),
        Decoder(11, "Lobby Left", "192.168.1.51", "Online", "Camera 1", "192.168.1.21", 0),
        Decoder(12, "Lobby Right", "192.168.1.52", "Online", "Camera 1", "192.168.1.21", 0),
        Decoder(13, "Main Hall Projector", "192.168.1.53", "Online", "Podium Laptop", "192.168.1.22", 1),
        Decoder(14, "Overflow Room", "192.168.1.54", "Online", "Podium Laptop", "192.168.1.22", 1),
        Decoder(15, "Green Room", "192.168.1.55", "Offline", "Media Player", "192.168.1.23", 2),
        Decoder(16, "Foyer Confidence Monitor With A Long Name", "192.168.1.56", "Online", null, "192.168.1.99", null),
        Decoder(17, "Cafe", "192.168.1.57", "Online", null, null, null),
    ];

    static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");
    static object Encoder(int n, string name, string ip, string state, string input, int colour) => new
    {
        id = Id(n), name, type = "Encoder", ipAddress = ip, controlPort = 8000, enabled = true, onlineState = state, sortOrder = n,
        model = "E4200", firmware = "5.6.0", videoInput = input, colorIndex = colour, lastError = state == "Offline" ? "No reply within 2 seconds" : null
    };
    static object Decoder(int n, string name, string ip, string state, string? showing, string? encoderIp, int? colour) => new
    {
        id = Id(n), name, type = "Decoder", ipAddress = ip, controlPort = 8000, enabled = true, onlineState = state, sortOrder = n,
        model = "D4200", firmware = "5.6.0", currentSourceName = showing, currentEncoderIp = encoderIp, routedSourceColorIndex = colour
    };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Down) throw new HttpRequestException("No connection could be made because the target machine actively refused it.");
        var devices = Empty ? [] : Devices;
        object body = request.RequestUri!.AbsolutePath switch
        {
            "/api/devices" => devices,
            "/api/system/status" => new
            {
                version = "1.2.0.0", webPort = 8088, databasePath = @"C:\ProgramData\VisionaryRouter\router.db",
                deviceCount = devices.Length, onlineCount = Empty ? 0 : 8,
                interfaces = new[] { new { id = "a", name = "Ethernet", address = "192.168.1.199" } }
            },
            "/api/groups" => Empty ? [] : new object[]
            {
                new { id = Id(101), name = "Lobby screens", decoderIds = new[] { Id(11), Id(12) } },
                new { id = Id(102), name = "Everything front of house", decoderIds = new[] { Id(11), Id(12), Id(16), Id(17) } },
            },
            "/api/presets" => Empty ? [] : new object[]
            {
                new { id = Id(201), name = "Doors open", routes = new[] { new { decoderId = Id(11), encoderId = Id(3) }, new { decoderId = Id(12), encoderId = Id(3) } } },
                new { id = Id(202), name = "Keynote", routes = new[] { new { decoderId = Id(11), encoderId = Id(1) }, new { decoderId = Id(13), encoderId = Id(2) }, new { decoderId = Id(14), encoderId = Id(2) } } },
            },
            "/api/network/settings" => new
            {
                webPort = 8088, restartRequired = true,
                interfaces = new[]
                {
                    new { id = "a", name = "Ethernet", address = "192.168.1.199", selected = true },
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
