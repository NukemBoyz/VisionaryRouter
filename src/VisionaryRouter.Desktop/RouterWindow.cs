using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;

namespace VisionaryRouter.Desktop;

/// <summary>
/// The main window: a top bar with four pages (Route, Devices, Groups &amp; presets, Settings).
/// This file holds the shell, the connection to the routing engine and the Route page; the
/// other pages are in Pages.cs. All routing goes through the engine's HTTP API.
/// </summary>
public sealed partial class RouterWindow : Window
{
    const int PageSize = 12;
    static readonly string[] Inputs = ["HDMI1", "HDMI2", "USB-C"];

    readonly HttpMessageHandler? handler;
    HttpClient http;
    Process? owned;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };

    // State shared with Deck mode.
    List<Device> devices = [];
    readonly HashSet<Guid> selected = new();
    Guid? source;
    bool busy, refreshing, connected;
    int page;
    string query = "", lastSnapshot = "";

    // Shell.
    readonly ContentControl host = new();
    readonly Dictionary<string, RadioButton> tabs = new();
    readonly TextBlock connection = Ui.Text("Connecting…", 12, "Muted");
    readonly Ellipse connectionDot = new() { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) };
    Action? pageRefresh;

    // Route page.
    readonly FrameworkElement routePage;
    readonly StackPanel sources = new() { Margin = new Thickness(0, 0, 6, 0) };
    readonly WrapPanel destinations = new();
    readonly ScrollViewer destinationScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly TextBlock summary = Ui.Text("", 13.5, bold: true);
    readonly TextBlock status = Ui.Text("", 12, "Muted");
    readonly TextBlock pageLabel = Ui.Text("", 12, "Muted");
    readonly TextBlock destinationCount = Ui.Text("", 12, "Muted");
    readonly StackPanel pager = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly Button route = new() { Content = "Route" };
    readonly Button previousPage = new() { Content = "‹" }, nextPage = new() { Content = "›" };
    Button? clearSelection, selectAll;

    public RouterWindow() : this(null) { }

    /// <param name="handler">A stand-in for the engine, used by the offline preview. Null talks to the real engine.</param>
    internal RouterWindow(HttpMessageHandler? handler)
    {
        this.handler = handler;
        http = NewClient(null);
        Ui.Prepare(this);
        Title = "Visionary Router";
        Width = 980; Height = 640; MinWidth = 620; MinHeight = 420;

        var root = new DockPanel();
        Content = root;
        var bar = BuildTopBar();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(host);

        routePage = BuildRoutePage();
        host.Content = routePage;
        Render();

        Loaded += async (_, _) =>
        {
            try { await Connect(); await Refresh(); timer.Start(); }
            catch (Exception e) { SetStatus("Cannot connect to the routing engine: " + e.Message, "Bad"); UpdateConnection(); }
        };
        timer.Tick += async (_, _) => await Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            http.Dispose();
            if (owned is { HasExited: false }) owned.Kill(true);
        };
    }

    // ----- Shell -----------------------------------------------------------------------------

    FrameworkElement BuildTopBar()
    {
        var layout = new DockPanel { LastChildFill = true };

        var title = Ui.Text("Visionary Router", 14, bold: true);
        SizeChanged += (_, e) => title.Visibility = e.NewSize.Width < 780 ? Visibility.Collapsed : Visibility.Visible;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 14, 0);
        title.TextWrapping = TextWrapping.NoWrap;
        DockPanel.SetDock(title, Dock.Left);
        layout.Children.Add(title);

        var deckButton = Ui.Button("Deck mode", OpenDeck);
        deckButton.VerticalAlignment = VerticalAlignment.Center;
        deckButton.ToolTip = "Open the large-button routing deck in its own window";
        DockPanel.SetDock(deckButton, Dock.Right);
        layout.Children.Add(deckButton);

        var pill = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        connection.TextWrapping = TextWrapping.NoWrap;
        pill.Children.Add(connectionDot);
        pill.Children.Add(connection);
        DockPanel.SetDock(pill, Dock.Right);
        layout.Children.Add(pill);

        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, label) in new[] { ("route", "Route"), ("devices", "Devices"), ("saved", "Groups & presets"), ("settings", "Settings") })
        {
            var name = key;
            var tab = new RadioButton { Content = label, Style = Ui.S("Tab"), GroupName = "pages", IsChecked = key == "route" };
            tab.Click += async (_, _) => await Navigate(name);
            tabs[key] = tab;
            strip.Children.Add(tab);
        }
        layout.Children.Add(strip);

        return new Border
        {
            Background = Ui.B("Surface"), BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 0, 14, 0), Height = 40, Child = layout
        };
    }

    /// <summary>Shows one of the pages: "route", "devices", "saved" or "settings".</summary>
    internal async Task Navigate(string name)
    {
        pageRefresh = null;
        tabs[name].IsChecked = true;
        try
        {
            host.Content = name switch
            {
                "devices" => BuildDevicesPage(),
                "saved" => await BuildSavedPage(),
                "settings" => await BuildSettingsPage(),
                _ => routePage
            };
        }
        catch (Exception e)
        {
            var message = Ui.Text("This page could not be loaded: " + e.Message, 15, "Bad");
            message.Margin = new Thickness(24);
            host.Content = message;
        }
    }

    void UpdateConnection()
    {
        var online = devices.Count(d => d.Enabled && d.OnlineState == "Online");
        var enabled = devices.Count(d => d.Enabled);
        connectionDot.Fill = Ui.B(!connected ? "Bad" : busy ? "Warn" : "Good");
        connection.Text = !connected ? "Engine not connected" : busy ? "Working…" : enabled == 0 ? "No devices yet" : $"{online} of {enabled} online";
        connection.ToolTip = connected ? "Connected to the routing engine on this PC" : "The routing engine on this PC is not answering";
    }

    void SetStatus(string? text, string tone = "Muted")
    {
        status.Text = text ?? "";
        status.Foreground = Ui.B(tone);
        status.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // ----- Engine ----------------------------------------------------------------------------

    HttpClient NewClient(Uri? address)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = address;
        client.Timeout = TimeSpan.FromMinutes(10);
        return client;
    }

    void SetPort()
    {
        var uri = new Uri($"http://localhost:{(handler is null ? ReadPort() : 8088)}");
        if (http.BaseAddress == uri) return;
        var authorization = http.DefaultRequestHeaders.Authorization;
        http.Dispose();
        http = NewClient(uri);
        http.DefaultRequestHeaders.Authorization = authorization;
    }

    /// <summary>The port the engine last started on, read from its database; 8088 when unknown.</summary>
    static int ReadPort()
    {
        foreach (var root in new[] { Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            var file = System.IO.Path.Combine(Environment.GetFolderPath(root), "VisionaryRouter", "router.db");
            if (!File.Exists(file)) continue;
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly }.ToString());
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT Value FROM Settings WHERE Key='ActiveWebPort'";
                if (int.TryParse(command.ExecuteScalar()?.ToString(), out var port) && port >= 1024 && port <= 65535) return port;
            }
            catch (SqliteException) { }
        }
        return 8088;
    }

    /// <summary>Uses an engine that is already running, or starts the bundled one.</summary>
    async Task Connect()
    {
        try
        {
            SetPort();
            using var response = await http.GetAsync("/api/system/status");
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { Login(); return; }
            response.EnsureSuccessStatusCode();
            using var identity = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!identity.RootElement.TryGetProperty("deviceCount", out _)) throw new IOException("The configured port is used by another application.");
            return;
        }
        catch (HttpRequestException) { }

        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "server", "VisionaryRouter.exe");
        if (!File.Exists(path)) throw new IOException("The routing engine is missing from the server folder.");
        owned = Process.Start(new ProcessStartInfo(path, "--Router:OpenBrowserOnStart=false --Router:DesktopOnly=true")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = System.IO.Path.GetDirectoryName(path)!
        });
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(250);
            try
            {
                SetPort();
                using var response = await http.GetAsync("/api/system/status");
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { Login(); return; }
                if (response.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { }
        }
        throw new IOException("The routing engine did not start on localhost:8088. Check the port in Settings, then reconnect.");
    }

    async Task Refresh()
    {
        if (refreshing || busy) return;
        refreshing = true;
        try
        {
            var next = await http.GetFromJsonAsync<List<Device>>("/api/devices") ?? [];
            var signature = JsonSerializer.Serialize(next);
            if (signature == lastSnapshot && connected) return;
            lastSnapshot = signature;
            if (!connected && status.Text.StartsWith("Connection lost", StringComparison.Ordinal)) SetStatus(null);
            connected = true;
            devices = next;
            foreach (var decoder in devices.Where(d => d.Type == "Decoder" && !string.IsNullOrWhiteSpace(d.AssignedEncoderIp)))
                decoder.AssignedSourceName = devices.FirstOrDefault(e => e.Type == "Encoder" && e.IpAddress == decoder.AssignedEncoderIp)?.Name;
            selected.RemoveWhere(id => !devices.Any(d => d.Id == id && d.Enabled));
            if (!devices.Any(d => d.Id == source && d.Enabled)) source = null;
            Render();
        }
        catch (Exception e)
        {
            connected = false;
            SetStatus("Connection lost: " + e.Message, "Bad");
            Render();
        }
        finally { refreshing = false; }
    }

    static string ErrorText(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                return error.GetString()!;
        }
        catch (JsonException) { }
        return string.IsNullOrWhiteSpace(body) ? "The routing engine refused the request." : body;
    }

    async Task<JsonElement> Post(string path, object value)
    {
        using var response = await http.PostAsJsonAsync(path, value);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new Exception(ErrorText(text));
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    async Task Send(HttpMethod method, string path, object? body = null)
    {
        using var message = new HttpRequestMessage(method, path);
        if (body != null) message.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(message);
        if (!response.IsSuccessStatusCode) throw new Exception(ErrorText(await response.Content.ReadAsStringAsync()));
    }

    /// <summary>Runs one engine operation with the UI locked, and reports a failure in a dialog.</summary>
    async Task Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        Render();
        try { await action(); }
        catch (Exception e) { Ui.Notice(this, "That did not work", e.Message, "Bad"); }
        finally
        {
            busy = false;
            lastSnapshot = "";
            await Refresh();
            Render();
        }
    }

    // ----- Route page ------------------------------------------------------------------------

    FrameworkElement BuildRoutePage()
    {
        var layout = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };

        // Bottom: what will happen, and the one button that does it.
        route.Style = Ui.S("Primary");
        route.FontSize = 14;
        route.MinHeight = 36;
        route.MinWidth = 170;
        route.Click += async (_, _) => await Route();
        clearSelection = Ui.Button("Clear", () => { if (busy) return; source = null; selected.Clear(); Render(); }, "Ghost");
        clearSelection.Margin = new Thickness(0, 0, 6, 0);
        clearSelection.ToolTip = "Clear what is picked here. Live routes are not changed.";
        var actionRow = new DockPanel();
        DockPanel.SetDock(route, Dock.Right);
        actionRow.Children.Add(route);
        DockPanel.SetDock(clearSelection, Dock.Right);
        actionRow.Children.Add(clearSelection);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 10, 0) };
        status.Margin = new Thickness(0, 2, 0, 0);
        SetStatus(null);
        words.Children.Add(summary);
        words.Children.Add(new ScrollViewer { Content = status, MaxHeight = 34, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        actionRow.Children.Add(words);
        var bottom = Ui.Card(actionRow, 9);
        bottom.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(bottom, Dock.Bottom);
        layout.Children.Add(bottom);

        // Top: search and paging.
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var search = new TextBox { Width = 220, Tag = "Search by name or IP address" };
        search.TextChanged += (_, _) => { query = search.Text.Trim(); page = 0; Render(); };
        DockPanel.SetDock(search, Dock.Left);
        tools.Children.Add(search);
        foreach (var button in new[] { previousPage, nextPage }) { button.MinWidth = 28; button.MinHeight = 26; button.Padding = new Thickness(0); button.FontSize = 15; }
        previousPage.ToolTip = "Previous page";
        nextPage.ToolTip = "Next page";
        previousPage.Click += (_, _) => { page = Math.Max(0, page - 1); Render(); };
        nextPage.Click += (_, _) => { page++; Render(); };
        pageLabel.VerticalAlignment = VerticalAlignment.Center;
        pageLabel.Margin = new Thickness(8, 0, 8, 0);
        pager.Children.Add(previousPage);
        pager.Children.Add(pageLabel);
        pager.Children.Add(nextPage);
        pager.HorizontalAlignment = HorizontalAlignment.Right;
        tools.Children.Add(pager);
        DockPanel.SetDock(tools, Dock.Top);
        layout.Children.Add(tools);

        // Middle: 1 Source on the left, 2 Destinations on the right.
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());

        var left = new DockPanel();
        var sourceHeading = StepHeading("1", "Source", Ui.Muted("Pick one"));
        DockPanel.SetDock(sourceHeading, Dock.Top);
        left.Children.Add(sourceHeading);
        left.Children.Add(new ScrollViewer { Content = sources, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        columns.Children.Add(left);

        var right = new DockPanel();
        selectAll = Ui.Button("Select all", () =>
        {
            if (busy) return;
            foreach (var d in Filtered().Where(d => d.Type == "Decoder")) selected.Add(d.Id);
            Render();
        }, "Ghost");
        selectAll.MinHeight = 24;
        var selectNone = Ui.Button("Select none", () => { if (busy) return; selected.Clear(); Render(); }, "Ghost");
        selectNone.MinHeight = 24;
        var destinationHeading = StepHeading("2", "Destinations", destinationCount, selectAll, selectNone);
        DockPanel.SetDock(destinationHeading, Dock.Top);
        right.Children.Add(destinationHeading);
        destinationScroll.Content = destinations;
        destinationScroll.ScrollChanged += (_, e) => { if (e.ViewportWidthChange != 0) FitDestinations(); };
        right.Children.Add(destinationScroll);
        Grid.SetColumn(right, 2);
        columns.Children.Add(right);

        layout.SizeChanged += (_, e) => columns.ColumnDefinitions[0].Width = new GridLength(Math.Clamp(e.NewSize.Width * 0.32, 212, 290));
        layout.Children.Add(columns);
        return layout;
    }

    /// <summary>"① Source  Pick one ……… [actions]": the numbered heading above a column.</summary>
    internal static FrameworkElement StepHeading(string number, string title, UIElement hint, params Button[] actions)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6), MinHeight = 24 };
        foreach (var action in actions.Reverse())
        {
            action.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        var badge = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.B("Raised"), BorderBrush = Ui.B("LineStrong"), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0),
            Child = new TextBlock { Text = number, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);
        var heading = Ui.Text(title, 14, bold: true);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(heading, Dock.Left);
        row.Children.Add(heading);
        if (hint is FrameworkElement element) element.VerticalAlignment = VerticalAlignment.Center;
        if (hint is TextBlock words) { words.TextWrapping = TextWrapping.NoWrap; words.TextTrimming = TextTrimming.CharacterEllipsis; }
        row.Children.Add(hint);
        return row;
    }

    IEnumerable<Device> Filtered() => devices
        .Where(d => d.Enabled && (d.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || d.IpAddress.Contains(query, StringComparison.OrdinalIgnoreCase)))
        .OrderBy(d => d.SortOrder);

    /// <summary>At most one page (12) of each device type, so a huge system stays quick to draw.</summary>
    IEnumerable<Device> VisibleDevices() => Filtered().GroupBy(d => d.Type).SelectMany(g => g.Skip(page * PageSize).Take(PageSize));

    void UpdatePages()
    {
        var largest = Filtered().GroupBy(d => d.Type).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        var pages = Math.Max(1, (largest + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        previousPage.IsEnabled = page > 0;
        nextPage.IsEnabled = page < pages - 1;
        pageLabel.Text = $"Page {page + 1} of {pages}";
        pager.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void FitDestinations() => Ui.FitTiles(destinations, destinationScroll.ViewportWidth > 0 ? destinationScroll.ViewportWidth : destinationScroll.ActualWidth, 160);

    /// <summary>Redraws the Route page from the current state, then lets Deck mode and the open page follow.</summary>
    void Render()
    {
        UpdatePages();
        sources.Children.Clear();
        destinations.Children.Clear();
        foreach (var device in VisibleDevices())
        {
            if (device.Type == "Encoder") sources.Children.Add(SourceCard(device));
            else if (device.Type == "Decoder") destinations.Children.Add(DestinationCard(device));
        }
        if (sources.Children.Count == 0) sources.Children.Add(EmptyState("source", "an encoder"));
        if (destinations.Children.Count == 0) destinations.Children.Add(EmptyState("destination", "a decoder"));
        FitDestinations();

        var name = devices.Find(d => d.Id == source)?.Name;
        summary.Text = name is null ? "Pick a source, then the destinations to send it to."
            : selected.Count == 0 ? $"{name}  →  pick one or more destinations"
            : $"{name}  →  {Ui.Plural(selected.Count, "destination")}";
        summary.Foreground = Ui.B(name is null ? "Muted" : "Text");
        route.Content = busy ? "Working…" : selected.Count == 0 ? "Route" : $"Route to {Ui.Plural(selected.Count, "destination")}";
        route.IsEnabled = connected && !busy && source != null && selected.Count > 0;
        destinationCount.Text = selected.Count == 0 ? "Pick one or more" : $"{selected.Count} selected";
        if (clearSelection != null) clearSelection.IsEnabled = !busy && (source != null || selected.Count > 0);
        if (selectAll != null) selectAll.Content = query.Length > 0 ? "Select all found" : "Select all";

        UpdateConnection();
        deck?.UpdateState();
        pageRefresh?.Invoke();
    }

    FrameworkElement EmptyState(string role, string kind)
    {
        var box = new StackPanel { Margin = new Thickness(2, 4, 0, 0) };
        if (!connected)
        {
            if (role != "source") return box;
            box.Children.Add(Ui.Text("Not connected to the routing engine", 13, bold: true));
            var waiting = Ui.Muted("Devices appear here once the engine on this PC answers.", 12);
            waiting.Margin = new Thickness(0, 2, 0, 8);
            box.Children.Add(waiting);
            var reconnect = Ui.Button("Reconnect", async () => await Run(Connect));
            reconnect.HorizontalAlignment = HorizontalAlignment.Left;
            box.Children.Add(reconnect);
            return box;
        }
        if (devices.Any(d => d.Enabled && d.Type == (role == "source" ? "Encoder" : "Decoder")))
        {
            box.Children.Add(Ui.Muted($"No {role}s match “{query}”.", 12.5));
            return box;
        }
        box.Children.Add(Ui.Text($"No {role}s yet", 13, bold: true));
        var hint = Ui.Muted($"Add {kind} on the Devices page, or scan the network for devices there.", 12);
        hint.Margin = new Thickness(0, 2, 0, 8);
        box.Children.Add(hint);
        if (role != "source" && !devices.Any(d => d.Enabled && d.Type == "Encoder")) return box;
        var open = Ui.Button("Open Devices", async () => await Navigate("devices"));
        open.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(open);
        return box;
    }

    Button SourceCard(Device device)
    {
        // The input switch acts on the live encoder at once; it does not wait for Route.
        var inputs = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        var (segments, options) = Ui.Segments(Inputs.Select(i => i.Replace("HDMI", "HDMI ")).ToArray(), Array.IndexOf(Inputs, device.VideoInput), async index => await Switch(device, Inputs[index]));
        foreach (var option in options) option.IsEnabled = connected && !busy && device.OnlineState != "Offline";
        segments.ToolTip = "Input: switches this encoder's live input immediately";
        inputs.Children.Add(segments);

        var card = Ui.DeviceTile(device, source == device.Id, () => { if (busy) return; source = source == device.Id ? null : device.Id; Render(); }, inputs);
        card.Margin = new Thickness(0, 0, 0, 6);
        System.Windows.Automation.AutomationProperties.SetName(card, device.Name + (source == device.Id ? " selected source" : " source"));
        return card;
    }

    Button DestinationCard(Device device)
    {
        var card = Ui.DeviceTile(device, selected.Contains(device.Id), () =>
        {
            if (busy) return;
            if (!selected.Add(device.Id)) selected.Remove(device.Id);
            Render();
        });
        System.Windows.Automation.AutomationProperties.SetName(card, device.Name + (selected.Contains(device.Id) ? " selected destination" : " destination"));
        return card;
    }

    async Task Switch(Device device, string input)
    {
        if (busy || !connected) return;
        busy = true;
        Render();
        try
        {
            var result = await Post($"/api/devices/{device.Id}/video-input", new { input });
            var label = input.Replace("HDMI", "HDMI ");
            if (result.GetProperty("verified").GetBoolean()) SetStatus($"{device.Name} is now on {label}. Routes were not changed.", "Good");
            else SetStatus($"{device.Name} did not switch to {label}: {Value(result, "error") ?? "no confirmation from the device"}", "Bad");
        }
        catch (Exception e) { SetStatus(e.Message, "Bad"); }
        finally { busy = false; lastSnapshot = ""; await Refresh(); Render(); }
    }

    async Task Route()
    {
        if (source == null || busy || !connected) return;
        var sourceName = devices.Find(d => d.Id == source)?.Name ?? "Source";
        busy = true;
        Render();
        try
        {
            var result = await Post("/api/routes", new { encoderId = source, decoderIds = selected.ToArray() });
            var (text, tone) = DescribeRoutes(result, $"{sourceName} routed to");
            if (Value(result, "warning") is { } warning) { text += " " + warning; if (tone == "Good") tone = "Warn"; }
            SetStatus(text, tone);
            selected.Clear();
        }
        catch (Exception e) { SetStatus(e.Message, "Bad"); }
        finally { busy = false; lastSnapshot = ""; await Refresh(); Render(); }
    }

    static string? Value(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString()
            : null;

    static int Count(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt32(out var count) ? count : 0;

    /// <summary>One sentence for a route or clear result, plus each destination that failed and why.</summary>
    static (string Text, string Tone) DescribeRoutes(JsonElement result, string verb)
    {
        int ok = Count(result, "successCount"), failed = Count(result, "failureCount");
        var problems = new List<string>();
        if (result.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            foreach (var item in results.EnumerateArray())
            {
                var verified = item.TryGetProperty("verified", out var v) && v.ValueKind == JsonValueKind.True;
                var success = item.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True;
                if (verified || success) continue;
                var name = Value(item, "decoder") ?? Value(item, "decoderName") ?? "Destination";
                problems.Add($"{name}: {Value(item, "error") ?? "not confirmed by the device"}");
            }
        if (failed == 0 && problems.Count == 0) return ($"{verb} {Ui.Plural(ok, "destination")}. All confirmed.", "Good");
        var text = $"{verb} {ok} of {ok + failed}. ";
        if (problems.Count > 0) text += "Not confirmed: " + string.Join("; ", problems) + ".";
        return (text.TrimEnd(), failed > 0 ? "Bad" : "Warn");
    }
}
