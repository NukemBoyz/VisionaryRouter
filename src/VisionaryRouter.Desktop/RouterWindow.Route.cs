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
            foreach (var d in Filtered().Where(d => d.IsDecoder)) selected.Add(d.Id);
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
        if (role != "source" && !devices.Any(d => d.Enabled && d.IsEncoder)) return box;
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
        foreach (var option in options) option.IsEnabled = connected && !busy && !device.IsOffline;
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
        if (!connected) return;
        await Run(async () =>
        {
            var result = await Post($"/api/devices/{device.Id}/video-input", new { input });
            var label = input.Replace("HDMI", "HDMI ");
            if (result.GetProperty("verified").GetBoolean()) SetStatus($"{device.Name} is now on {label}. Routes were not changed.", "Good");
            else SetStatus($"{device.Name} did not switch to {label}: {Value(result, "error") ?? "no confirmation from the device"}", "Bad");
        }, quiet: true);
    }

    async Task Route()
    {
        if (source == null || !connected) return;
        var sourceName = devices.Find(d => d.Id == source)?.Name ?? "Source";
        await Run(async () =>
        {
            var result = await Post("/api/routes", new { encoderId = source, decoderIds = selected.ToArray() });
            var (text, tone) = DescribeRoutes(result, $"{sourceName} routed to");
            if (Value(result, "warning") is { } warning) { text += " " + warning; if (tone == "Good") tone = "Warn"; }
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
        if (failed == 0 && problems.Count == 0) return ($"{verb} {Ui.Plural(ok, "destination")}. All confirmed.", "Good");
        var text = $"{verb} {ok} of {ok + failed}. ";
        if (problems.Count > 0) text += "Not confirmed: " + string.Join("; ", problems) + ".";
        return (text.TrimEnd(), failed > 0 ? "Bad" : "Warn");
    }
}
