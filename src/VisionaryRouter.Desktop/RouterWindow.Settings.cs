using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace VisionaryRouter.Desktop;

// The Settings page: the engine, network access, and stop all video.
public sealed partial class RouterWindow
{
    async Task<FrameworkElement> BuildSettingsPage()
    {
        var info = await http.GetFromJsonAsync<JsonElement>("/api/system/status");
        var settings = await http.GetFromJsonAsync<JsonElement>("/api/network/settings");

        var stack = new StackPanel { MaxWidth = 1180, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 10, 14, 14) };
        stack.Children.Add(PageHeader("Settings", "Who else on the network may use this app, and the engine that does the routing."));

        // Engine.
        var engine = new StackPanel();
        CardHeading("Routing engine", "The part that talks to the encoders and decoders.", engine);
        engine.Children.Add(Facts(
            ("Version", Value(info, "version")),
            ("Address", $"http://localhost:{Value(info, "webPort")}"),
            ("Devices", $"{Count(info, "deviceCount")} saved · {Count(info, "onlineCount")} online"),
            ("Saved data", Value(info, "databasePath")),
            ("Last result", status.Text)));
        var engineRow = Ui.Row(
            Ui.Button("Reconnect", async () => await Reconnect()),
            Ui.Button("Restart engine", async () =>
            {
                if (!CanRestartEngine()) return;
                if (!Ui.Confirm(this, "Restart the routing engine?", "Routes already on the devices stay as they are.", "Restart")) return;
                await RestartEngine();
                if (connected) await Navigate("settings");
            }));
        engineRow.Margin = new Thickness(0, 10, 0, -6);
        engine.Children.Add(engineRow);
        var engineCard = Ui.Card(engine);

        // Network access.
        var network = new StackPanel();
        CardHeading("Network access", "Lets a browser or control system on the network use this router. Changes apply after the engine restarts.", network);
        if (settings.TryGetProperty("restartRequired", out var pending) && pending.ValueKind == JsonValueKind.True)
        {
            network.Children.Add(new Border
            {
                Background = Ui.Hex("#3A2E14"), BorderBrush = Ui.B("Warn"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 10),
                Child = Ui.Text("Saved changes are waiting. Restart the engine to apply them.", 12, "Warn")
            });
        }
        var port = Ui.Field(network, "Engine port", Value(settings, "webPort") ?? "8088");
        port.Width = 90;
        port.HorizontalAlignment = HorizontalAlignment.Left;
        network.Children.Add(Ui.FieldLabel("Allow access through these network adapters"));
        var adapters = new List<(string Id, CheckBox Box)>();
        foreach (var adapter in settings.GetProperty("interfaces").EnumerateArray())
        {
            var box = new CheckBox { Content = $"{Value(adapter, "name")}  ·  {Value(adapter, "address")}", IsChecked = adapter.GetProperty("selected").GetBoolean() };
            network.Children.Add(box);
            adapters.Add((adapter.GetProperty("id").GetString()!, box));
        }
        if (adapters.Count == 0) network.Children.Add(Ui.Muted("No network adapters were found."));
        var hasPassword = settings.TryGetProperty("passwordConfigured", out var configured) && configured.ValueKind == JsonValueKind.True;
        var passwordLabel = Ui.FieldLabel(hasPassword ? "New administrator password" : "Administrator password");
        passwordLabel.Margin = new Thickness(0, 10, 0, 4);
        network.Children.Add(passwordLabel);
        var password = new PasswordBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        network.Children.Add(password);
        var note = Ui.Muted((hasPassword
                ? "A password is set, so this app asks for it when it opens. Leave this empty to keep it. "
                : "Only needed to use the router from another device, such as a phone or a control system. Once set, this app asks for it too when it opens. ") +
            "It is not the password of the encoders and decoders. Network access uses HTTP Basic sign-in, so use it only on a trusted control network. Windows Firewall rules are managed separately.");
        note.Margin = new Thickness(0, 6, 0, 10);
        network.Children.Add(note);
        var save = Ui.Button("Save network settings", async () => await Run(async () =>
        {
            if (!int.TryParse(port.Text, out var number)) throw new Exception("Enter a port number, for example 8088.");
            await Post("/api/network/settings", new { webPort = number, interfaceIds = adapters.Where(a => a.Box.IsChecked == true).Select(a => a.Id).Distinct().ToArray(), newPassword = password.Password });
            Ui.Notice(this, "Saved", "Restart the routing engine to apply the changes.", "Good");
            await Navigate("settings");
        }), "Primary");
        var networkRow = hasPassword ? Ui.Row(save, Ui.Button("Clear password", async () => await ClearPassword())) : Ui.Row(save);
        networkRow.Margin = new Thickness(0, 0, 0, -6);
        network.Children.Add(networkRow);
        var networkCard = Ui.Card(network);


        // Stop everything.
        var stop = new StackPanel();
        CardHeading("Stop all video", "Clears the route on every enabled decoder, so every screen stops showing its source.", stop);
        var clearAll = Ui.Button("Stop video on all decoders", async () =>
        {
            if (!Ui.Confirm(this, "Stop video everywhere?", "Every enabled decoder stops showing its current source. This cannot be undone, but a preset can put the routes back.", "Stop all video", danger: true)) return;
            await Run(async () =>
            {
                var (text, tone) = DescribeRoutes(await Post("/api/routes/clear", new { }), "Video stopped on");
                Ui.Notice(this, "Stop all video", text, tone);
            });
        }, "Danger");
        clearAll.HorizontalAlignment = HorizontalAlignment.Left;
        stop.Children.Add(clearAll);
        var stopCard = Ui.Card(stop);
        stopCard.Margin = new Thickness(0, 10, 0, 0);

        // Start from scratch.
        var fresh = new StackPanel();
        CardHeading("Start from scratch", "Removes every device, preset and setting from this app, including the administrator password. The encoders and decoders themselves are not changed, and keep showing what they show.", fresh);
        var clearEverything = Ui.Button("Clear everything", async () => await ClearEverything(), "Danger");
        clearEverything.HorizontalAlignment = HorizontalAlignment.Left;
        fresh.Children.Add(clearEverything);
        var freshCard = Ui.Card(fresh);
        freshCard.Margin = new Thickness(0, 10, 0, 0);

        // Side by side when there is room, one under the other when there is not.
        var other = new StackPanel();
        foreach (var card in new[] { engineCard, stopCard, freshCard }) other.Children.Add(card);
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        networkCard.VerticalAlignment = VerticalAlignment.Top;
        columns.Children.Add(networkCard);
        columns.Children.Add(other);
        void Arrange(double width)
        {
            var wide = width >= 820;
            Grid.SetColumnSpan(networkCard, wide ? 1 : 2);
            Grid.SetColumnSpan(other, wide ? 1 : 2);
            Grid.SetColumn(other, wide ? 1 : 0);
            Grid.SetRow(other, wide ? 0 : 1);
            other.Margin = wide ? new Thickness(10, 0, 0, 0) : new Thickness(0, 10, 0, 0);
        }
        Arrange(ActualWidth);
        stack.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        stack.Children.Add(columns);

        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    /// <summary>Only an engine this window started can be restarted by it. Says so when it cannot.</summary>
    bool CanRestartEngine()
    {
        if (owned != null) return true;
        Ui.Notice(this, "Engine started separately", "This engine was not started by this window, so it cannot be restarted from here. Close that engine, then open RouteDeck again.", "Warn");
        return false;
    }

    /// <param name="signOut">Forget the password that was typed, because the engine no longer has one.</param>
    Task RestartEngine(bool signOut = false) => Reconnect(async () =>
    {
        owned!.Kill(true);
        await owned.WaitForExitAsync();
        owned.Dispose();
        owned = null;
        if (signOut) http.DefaultRequestHeaders.Authorization = null;
    });

    async Task ClearPassword()
    {
        if (!CanRestartEngine()) return;
        if (!Ui.Confirm(this, "Clear the administrator password?", "This app will open without asking for a password. Access from other devices is switched off too, because it needs one. The routing engine restarts; routes stay as they are.", "Clear password")) return;
        var cleared = false;
        await Run(async () => { await Send(HttpMethod.Delete, "/api/network/password"); cleared = true; });
        if (!cleared) return;
        await RestartEngine(signOut: true);
        if (!connected) return;
        await Navigate("settings");
        Ui.Notice(this, "Password cleared", "This app now opens without a password. Access from other devices is off.", "Good");
    }

    async Task ClearEverything()
    {
        if (!CanRestartEngine()) return;
        if (!Ui.Confirm(this, "Clear everything?", $"This removes {Ui.Plural(devices.Count, "device")}, {Ui.Plural(presets.Count, "preset")} and every setting from this app, including the administrator password. The screens keep showing what they show. A backup copy is kept beside the saved data.", "Clear everything", danger: true)) return;
        string? backup = null;
        await Run(async () => backup = Value(await Post("/api/system/reset", new { }), "backup"));
        if (backup is null) return;
        source = null;
        selected.Clear();
        SetStatus(null);
        await RestartEngine(signOut: true);
        if (!connected) return;
        await Navigate("devices");
        Ui.Notice(this, "Everything is cleared", $"Scan the network or add a device to start again.\n\nThe backup copy is\n{backup}", "Good");
    }
}
