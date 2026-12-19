using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace VisionaryRouter.Desktop;

// The Route page: pick a source, pick destinations, press Route.
public sealed partial class RouterWindow
{
    FrameworkElement BuildRoutePage()
    {
        var layout = new DockPanel { Margin = PageMargin };
        routing = layout;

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

        // Top: the preset buttons, then search and paging.
        var quick = BuildPresetBar();
        DockPanel.SetDock(quick, Dock.Top);
        layout.Children.Add(quick);
        var tools = finder;
        tools.Margin = new Thickness(0, 0, 0, 10);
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
        checkInputs = Ui.Button("Check inputs", async () => await CheckInputs(), "Ghost");
        checkInputs.MinHeight = 24;
        checkInputs.ToolTip = "Try HDMI 1, HDMI 2 and USB-C on the picked source, or on every source when none is picked, to see which have a signal";
        var sourceHeading = StepHeading("1", "Source", Ui.Muted("Pick one"), checkInputs);
        DockPanel.SetDock(sourceHeading, Dock.Top);
        left.Children.Add(sourceHeading);
        left.Children.Add(new ScrollViewer { Content = sources, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        columns.Children.Add(left);

        var right = new DockPanel();
        selectAll = Ui.Button("Select all", () =>
        {
            if (busy) return;
            if (AllPicked()) selected.Clear();
            else foreach (var d in Filtered().Where(d => d.IsDecoder)) selected.Add(d.Id);
            Render();
        }, "Ghost");
        selectAll.MinHeight = 24;
        var destinationHeading = StepHeading("2", "Destinations", destinationCount, selectAll);
        DockPanel.SetDock(destinationHeading, Dock.Top);
        right.Children.Add(destinationHeading);
        destinationScroll.Content = destinations;
        destinationScroll.ScrollChanged += (_, e) => { if (e.ViewportWidthChange != 0) FitDestinations(); };
        right.Children.Add(destinationScroll);
        Grid.SetColumn(right, 2);
        columns.Children.Add(right);

        layout.SizeChanged += (_, e) =>
        {
            columns.ColumnDefinitions[0].Width = new GridLength(Math.Clamp(e.NewSize.Width * 0.32, 212, 320));
            var before = (Roomy, Narrow);
            routeSize = e.NewSize;
            if (drag == null && before != (Roomy, Narrow)) Render();
        };
        layout.Children.Add(columns);

        welcome = BuildWelcome();
        var either = new Grid();
        either.Children.Add(layout);
        either.Children.Add(welcome);
        return either;
    }

    /// <summary>Shown instead of an empty Route page until there is a device: one box that finds them.</summary>
    FrameworkElement BuildWelcome()
    {
        var words = new StackPanel { Width = 430 };
        var icon = Ui.AppIcon(56);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(0, 0, 0, 14);
        words.Children.Add(icon);
        words.Children.Add(Ui.Text("Find your encoders and decoders", 20, bold: true));
        var text = Ui.Muted("RouteDeck sends video from Visionary AV-over-IP encoders to the screens on your decoders. Scan the network they are on to add them all at once.", 13);
        text.LineHeight = 19;
        text.Margin = new Thickness(0, 6, 0, 16);
        words.Children.Add(text);
        words.Children.Add(Ui.FieldLabel("Network to scan"));
        var subnet = new TextBox { Tag = "192.168.0.0/24" };
        var scan = Ui.Button("Scan network", async () => await ScanNetwork(subnet.Text), "Primary");
        scan.MinWidth = 130;
        scan.Margin = new Thickness(8, 0, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(scan, Dock.Right);
        row.Children.Add(scan);
        row.Children.Add(subnet);
        words.Children.Add(row);
        var byHand = Ui.Button("Add a device by its IP address", () => DeviceDialog(null), "Ghost");
        byHand.HorizontalAlignment = HorizontalAlignment.Left;
        byHand.Margin = new Thickness(-8, 12, 0, 0);
        words.Children.Add(byHand);
        welcomeSubnet = subnet;

        var card = Ui.Card(words, 28);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        card.Visibility = Visibility.Collapsed;
        return card;
    }

    /// <summary>Every card fits without scrolling at the larger size, whatever the window and the system.</summary>
    bool Roomy
    {
        get
        {
            if (routeSize.Width < 760) return false;
            var height = routeSize.Height - 150 - (finder.Visibility == Visibility.Visible ? 40 : 0); // presets, headings and the Route bar
            var columns = Math.Max(1, (int)((routeSize.Width - 334) / 218));
            int encoders = devices.Count(d => d.Enabled && d.IsEncoder), decoders = devices.Count(d => d.Enabled && d.IsDecoder);
            return encoders <= PageSize && decoders <= PageSize && encoders * 99 <= height && (decoders + columns - 1) / columns * 79 <= height;
        }
    }

    /// <summary>The source column is at its narrowest, where three input names only just fit.</summary>
    bool Narrow => routeSize.Width < 760;

    bool AllPicked()
    {
        var shown = Filtered().Where(d => d.IsDecoder).ToList();
        return shown.Count > 0 && shown.All(d => selected.Contains(d.Id));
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

    void FitDestinations() => Ui.FitTiles(destinations, destinationScroll.ViewportWidth > 0 ? destinationScroll.ViewportWidth : destinationScroll.ActualWidth, Roomy ? 210 : 160, Roomy ? 8 : 6);

    /// <summary>Redraws the Route page from the current state, then lets the open page follow.</summary>
    void Render()
    {
        UpdatePages();
        var none = connected && devices.Count == 0;
        if (none && welcome.Visibility != Visibility.Visible) _ = SuggestSubnet(welcomeSubnet);
        welcome.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        routing.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        // With a handful of devices there is nothing to search for.
        finder.Visibility = query.Length > 0 || devices.Count(d => d.Enabled) > 8 ? Visibility.Visible : Visibility.Collapsed;
        sources.Children.Clear();
        destinations.Children.Clear();
        foreach (var device in VisibleDevices())
        {
            if (device.IsEncoder) sources.Children.Add(SourceCard(device));
            else if (device.IsDecoder) destinations.Children.Add(DestinationCard(device));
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
        if (checkInputs != null) checkInputs.IsEnabled = connected && !busy && devices.Any(d => d.Enabled && d.HasInputSwitch && d.IsOnline);
        if (selectAll != null) selectAll.Content = AllPicked() ? "Select none" : query.Length > 0 ? "Select all found" : "Select all";

        UpdateConnection();
        DrawPresetBar();
        pageRefresh?.Invoke();
    }

    FrameworkElement EmptyState(string role, string kind)
    {
        var box = new StackPanel { Margin = new Thickness(2, 4, 0, 0) };
        if (!connected)
        {
            if (role != "source") return box;
            box.Children.Add(Ui.Text(needsSignIn ? "Sign in to see your devices" : "Not connected to the routing engine", 13, bold: true));
            var waiting = Ui.Muted(needsSignIn ? "This routing engine is protected by an administrator password." : "Devices appear here once the engine on this PC answers.", 12);
            waiting.Margin = new Thickness(0, 2, 0, 8);
            box.Children.Add(waiting);
            var reconnect = Ui.Button(needsSignIn ? "Sign in" : "Reconnect", async () => await Reconnect(), needsSignIn ? "Primary" : null);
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
        if (role != "source" && !devices.Any(d => d.Enabled && d.IsEncoder)) return box;
        var open = Ui.Button("Open Devices", async () => await Navigate("devices"));
        open.HorizontalAlignment = HorizontalAlignment.Left;
        box.Children.Add(open);
        return box;
    }

    /// <summary>
    /// Part of a route that is up: a decoder that reports following one of our sources, or a
    /// source with such a decoder. Both are drawn in the source's colour, so they read as a set.
    /// </summary>
    bool IsRouted(Device device)
    {
        static bool Follows(Device screen, Device from) => screen.Enabled && screen.IsDecoder && screen.IsOnline && screen.CurrentEncoderIp == from.IpAddress;
        return device.IsEncoder ? devices.Any(d => Follows(d, device)) : devices.Any(d => d.IsEncoder && Follows(device, d));
    }

    Button SourceCard(Device device)
    {
        // The input switch acts on the live encoder at once; it does not wait for Route.
        var roomy = Roomy;
        var inputs = new DockPanel { Margin = new Thickness(0, roomy ? 10 : 5, 0, 0) };
        var names = device.Inputs ?? [];
        var (segments, options) = Ui.Segments(names.Select(i => i.Replace("HDMI", "HDMI ")).ToArray(), names.IndexOf(device.VideoInput ?? (names.Count == 1 ? names[0] : "")), async index => await Switch(device, names[index]), stretch: names.Count > 1);
        foreach (var option in options)
        {
            option.IsEnabled = connected && !busy && !device.IsOffline;
            // With one input there is nothing to switch: it only shows the light.
            option.IsHitTestVisible = option.Focusable = device.HasInputSwitch;
            if (roomy) option.MinHeight = 30;
            if (Narrow) option.FontSize = 11;
        }
        segments.ToolTip = device.HasInputSwitch ? "Switches this encoder's live input immediately" : "This encoder has one input";
        for (var i = 0; i < names.Count; i++)
            if (device.LightFor(names[i]) is { } light) Ui.AddLight(options[i], light.Brush, light.Meaning, light.Live);
        inputs.Children.Add(segments);

        var card = Ui.DeviceTile(device, source == device.Id, IsRouted(device), roomy, () => { if (busy) return; source = source == device.Id ? null : device.Id; Render(); }, inputs);
        card.Margin = new Thickness(0, 0, 0, roomy ? 8 : 6);
        Arrange(card, device.Id, sources, order => SaveDeviceOrder(device.Type, order));
        System.Windows.Automation.AutomationProperties.SetName(card, device.Name + (source == device.Id ? " selected source" : " source"));
        return card;
    }

    Button DestinationCard(Device device)
    {
        var card = Ui.DeviceTile(device, selected.Contains(device.Id), IsRouted(device), Roomy, () =>
        {
            if (busy) return;
            if (!selected.Add(device.Id)) selected.Remove(device.Id);
            Render();
        });
        System.Windows.Automation.AutomationProperties.SetName(card, device.Name + (selected.Contains(device.Id) ? " selected destination" : " destination"));
        Arrange(card, device.Id, destinations, order => SaveDeviceOrder(device.Type, order));
        return card;
    }

    async Task Switch(Device device, string input)
    {
        if (!connected) return;
        await Run(async () =>
        {
            var result = await Post($"/api/devices/{device.Id}/video-input", new { input });
            var label = input.Replace("HDMI", "HDMI ");
            if (result.GetProperty("verified").GetBoolean()) SetStatus($"{device.Name} is now on {label}. Routes were not changed.", "Good");
            else SetStatus($"{device.Name} did not switch to {label}: {Value(result, "error") ?? "no confirmation from the device"}", "Bad");
        }, quiet: true);
    }

    /// <summary>Has the engine try every input on the picked source, or on all of them, after asking.</summary>
    async Task CheckInputs()
    {
        if (!connected || busy) return;
        if (devices.Find(d => d.Id == source) is { HasInputSwitch: false } single) { SetStatus($"{single.Name} has only one input. Its light is always live."); return; }
        var targets = devices.Where(d => d.Enabled && d.HasInputSwitch && d.IsOnline && (source == null || d.Id == source)).ToList();
        if (targets.Count == 0) { SetStatus("That source is offline, so its inputs cannot be checked.", "Warn"); return; }

        var who = targets.Count == 1 ? targets[0].Name : $"All {targets.Count} online sources";
        var screens = devices.Count(d => d.Enabled && d.IsDecoder && targets.Any(t => t.IpAddress == d.CurrentEncoderIp));
        var message = $"{who} will switch to each input in turn and then back. This takes about 20 seconds." +
            (screens == 0 ? "" : $" {Ui.Plural(screens, "destination")} will lose the picture until it finishes.");
        if (!Ui.Confirm(this, "Check every input?", message, "Check inputs")) return;

        checkingInputs = true;
        try
        {
            await Run(async () =>
            {
                SetStatus("Checking inputs. Please keep the app open…");
                var answers = await Task.WhenAll(targets.Select(async target =>
                {
                    try { return DescribeInputs(target.Name, await Post($"/api/devices/{target.Id}/check-inputs", new { })); }
                    catch (Exception e) { return (Text: $"{target.Name}: {e.Message}", Good: false); }
                }));
                SetStatus(string.Join(" ", answers.Select(a => a.Text)), answers.All(a => a.Good) ? "Good" : "Bad");
            }, quiet: true);
        }
        finally { checkingInputs = false; }
    }

    /// <summary>"Encoder-1: signal on HDMI 1. Nothing on HDMI 2, USB-C."</summary>
    static (string Text, bool Good) DescribeInputs(string name, JsonElement result)
    {
        var parts = new List<string>();
        if (result.TryGetProperty("readings", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0)
        {
            var readings = list.EnumerateArray().Select(r => (Input: (Value(r, "input") ?? "").Replace("HDMI", "HDMI "), Present: Value(r, "present"))).ToList();
            string Join(string? present) => string.Join(", ", readings.Where(r => string.Equals(r.Present, present, StringComparison.OrdinalIgnoreCase)).Select(r => r.Input));
            if (Join("true") is { Length: > 0 } yes) parts.Add($"{name}: signal on {yes}.");
            else parts.Add($"{name}: no signal found.");
            if (Join("false") is { Length: > 0 } no && Join("true").Length > 0) parts.Add($"Nothing on {no}.");
            if (Join(null) is { Length: > 0 } unknown) parts.Add($"Could not check {unknown}.");
        }
        var error = Value(result, "error");
        if (error != null) parts.Add(error);
        return (string.Join(" ", parts), error == null);
    }

    async Task Route()
    {
        if (source == null || !connected) return;
        var sourceName = devices.Find(d => d.Id == source)?.Name ?? "Source";
        await Run(async () =>
        {
            var result = await Post("/api/routes", new { encoderId = source, decoderIds = selected.ToArray() });
            var (text, tone) = DescribeRoutes(result, $"{sourceName} routed to");
            SetStatus(text, tone);
            selected.Clear();
        }, quiet: true);
    }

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
        // The engine's warning replaces "All confirmed": the switch worked, but there may be nothing to see.
        var warning = Value(result, "warning");
        if (failed == 0 && problems.Count == 0)
            return warning is null ? ($"{verb} {Ui.Plural(ok, "destination")}. All confirmed.", "Good") : ($"{verb} {Ui.Plural(ok, "destination")}. {warning}", "Warn");
        var text = $"{verb} {ok} of {ok + failed}. ";
        if (problems.Count > 0) text += "Not confirmed: " + string.Join("; ", problems) + ".";
        return ($"{text.TrimEnd()} {warning}".TrimEnd(), failed > 0 ? "Bad" : "Warn");
    }
}
