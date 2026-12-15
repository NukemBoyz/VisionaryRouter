using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace VisionaryRouter.Desktop;

// The Devices, Groups & presets and Settings pages, and the dialogs they open.
public sealed partial class RouterWindow
{
    /// <summary>Page title, one line of explanation, and the page's main buttons on the right.</summary>
    static FrameworkElement PageHeader(string title, string explanation, params Button[] actions)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var action in actions.Reverse())
        {
            action.VerticalAlignment = VerticalAlignment.Center;
            action.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        var words = new StackPanel();
        words.Children.Add(Ui.Text(title, 16, bold: true));
        var hint = Ui.Muted(explanation, 12);
        hint.Margin = new Thickness(0, 1, 0, 0);
        words.Children.Add(hint);
        row.Children.Add(words);
        return row;
    }

    static TextBlock CardHeading(string title, string explanation, StackPanel? into = null)
    {
        var heading = Ui.Text(title, 13.5, bold: true);
        if (into != null)
        {
            into.Children.Add(heading);
            var hint = Ui.Muted(explanation);
            hint.Margin = new Thickness(0, 2, 0, 10);
            into.Children.Add(hint);
        }
        return heading;
    }

    // ----- Devices ---------------------------------------------------------------------------

    FrameworkElement BuildDevicesPage()
    {
        var layout = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };
        var table = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, EnableRowVirtualization = true, SelectionMode = DataGridSelectionMode.Single };
        var filter = new TextBox { Width = 220, Tag = "Filter by name or IP address", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        Device? Current() => table.SelectedItem as Device;

        var header = PageHeader("Devices", "Encoders are sources. Decoders are destinations.",
            Ui.Button("Refresh", async () => { lastSnapshot = ""; await Refresh(); }),
            Ui.Button("Add device", () => DeviceDialog(null), "Primary"));
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        // Discovery, at the bottom of the page.
        var discovery = new StackPanel();
        CardHeading("Find devices on the network", "Scans one /24 subnet and adds every Visionary device that answers.", discovery);
        var subnet = new TextBox { Width = 170, Tag = "192.168.0.0/24" };
        var scan = Ui.Button("Scan and add", async () => await Run(async () =>
        {
            var result = await Post("/api/discovery/scan", new { subnet = subnet.Text.Trim() });
            Ui.Notice(this, "Scan finished", DescribeScan(result), "Good");
        }));
        var scanRow = Ui.Row(subnet, scan);
        scanRow.Margin = new Thickness(0, 0, 0, -6);
        discovery.Children.Add(scanRow);
        var discoveryCard = Ui.Card(discovery);
        discoveryCard.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(discoveryCard, Dock.Bottom);
        layout.Children.Add(discoveryCard);
        _ = SuggestSubnet(subnet);

        // Actions on the selected row.
        var edit = Ui.Button("Edit", () => { if (Current() is { } d) DeviceDialog(d); });
        var probe = Ui.Button("Test connection", async () =>
        {
            if (Current() is not { } d) return;
            await Run(async () =>
            {
                var result = await Post($"/api/devices/{d.Id}/probe", new { });
                if (result.GetProperty("success").GetBoolean())
                {
                    var found = result.GetProperty("device");
                    Ui.Notice(this, $"{d.Name} answered", $"Model: {Value(found, "model") ?? "not reported"}\nFirmware: {Value(found, "firmware") ?? "not reported"}", "Good");
                }
                else Ui.Notice(this, $"No answer from {d.Name}", Value(result, "error") ?? "The device did not reply.", "Bad");
            });
        });
        var identify = Ui.Button("Identify", async () =>
        {
            if (Current() is not { } d) return;
            await Run(async () =>
            {
                var result = await Post($"/api/devices/{d.Id}/identify", new { });
                if (result.GetProperty("success").GetBoolean()) Ui.Notice(this, "Identify sent", $"{d.Name} was asked to identify itself.", "Good");
                else Ui.Notice(this, $"{d.Name} did not identify", Value(result, "error") ?? "The device did not reply.", "Bad");
            });
        });
        identify.ToolTip = "Ask the device to show which unit it is";
        Button Move(string text, int step) => Ui.Button(text, async () =>
        {
            if (Current() is not { } d) return;
            await Run(async () =>
            {
                var items = devices.Where(x => x.Type == d.Type).OrderBy(x => x.SortOrder).ToList();
                int from = items.FindIndex(x => x.Id == d.Id), to = from + step;
                if (to < 0 || to >= items.Count) return;
                (items[from], items[to]) = (items[to], items[from]);
                await Send(HttpMethod.Post, "/api/devices/order", new { type = d.Type, deviceIds = items.Select(x => x.Id).ToArray() });
            });
        });
        var up = Move("Move up", -1);
        var down = Move("Move down", 1);
        var clear = Ui.Button("Stop video", async () =>
        {
            if (Current() is not { Type: "Decoder" } d) return;
            if (!Ui.Confirm(this, "Stop video?", $"{d.Name} will stop showing its current source.", "Stop video", danger: true)) return;
            await Run(async () =>
            {
                var result = await Post($"/api/devices/{d.Id}/clear-route", new { });
                if (result.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True) Ui.Notice(this, "Video stopped", $"{d.Name} is no longer following a source.", "Good");
                else Ui.Notice(this, $"{d.Name} did not stop", Value(result, "error") ?? "The device did not confirm.", "Bad");
            });
        });
        clear.ToolTip = "Clear this decoder's route";
        var remove = Ui.Button("Remove", async () =>
        {
            if (Current() is not { } d) return;
            if (!Ui.Confirm(this, "Remove device?", $"{d.Name} will be removed from this router. The device itself is not changed.", "Remove", danger: true)) return;
            await Run(() => Send(HttpMethod.Delete, $"/api/devices/{d.Id}"));
        }, "Danger");
        var hint = Ui.Muted("Select a device to change it.");
        hint.VerticalAlignment = VerticalAlignment.Center;
        var actions = Ui.Row(edit, probe, identify, up, down, clear, remove, hint);
        actions.Margin = new Thickness(0, 8, 0, -6);
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);

        DockPanel.SetDock(filter, Dock.Top);
        layout.Children.Add(filter);

        table.Columns.Add(new DataGridTemplateColumn { Header = "Name", CellTemplate = (DataTemplate)FindResource("NameCell"), Width = new DataGridLength(2, DataGridLengthUnitType.Star), SortMemberPath = "Name" });
        table.Columns.Add(new DataGridTextColumn { Header = "Type", Binding = new Binding("Type"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "IP address", Binding = new Binding("IpAddress"), Width = new DataGridLength(1.3, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Model", Binding = new Binding("Model"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTemplateColumn { Header = "Status", CellTemplate = (DataTemplate)FindResource("StatusCell"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), SortMemberPath = "OnlineState" });
        layout.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = table });

        void UpdateActions()
        {
            var d = Current();
            foreach (var button in new[] { edit, probe, identify, up, down, remove }) button.IsEnabled = d != null && !busy;
            clear.IsEnabled = d is { Type: "Decoder" } && !busy;
            scan.IsEnabled = !busy;
            hint.Visibility = d == null ? Visibility.Visible : Visibility.Collapsed;
        }
        void Reload()
        {
            var keep = Current()?.Id;
            var rows = devices
                .Where(d => (d.Name + " " + d.IpAddress).Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.Type == "Encoder").ThenBy(d => d.SortOrder).ToArray();
            table.ItemsSource = rows;
            table.SelectedItem = rows.FirstOrDefault(d => d.Id == keep);
            UpdateActions();
        }
        table.SelectionChanged += (_, _) => UpdateActions();
        table.MouseDoubleClick += (_, _) => { if (Current() is { } d && !busy) DeviceDialog(d); };
        filter.TextChanged += (_, _) => Reload();
        pageRefresh = Reload;
        Reload();
        return layout;
    }

    /// <summary>Offers the PC's own subnet as the one to scan, so it rarely needs typing.</summary>
    async Task SuggestSubnet(TextBox subnet)
    {
        try
        {
            var info = await http.GetFromJsonAsync<JsonElement>("/api/system/status");
            foreach (var adapter in info.GetProperty("interfaces").EnumerateArray())
            {
                var parts = (Value(adapter, "address") ?? "").Split('.');
                if (parts.Length != 4 || subnet.Text.Length > 0) continue;
                subnet.Text = $"{parts[0]}.{parts[1]}.{parts[2]}.0/24";
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException) { }
    }

    static string DescribeScan(JsonElement result)
    {
        var text = new StringBuilder($"Scanned {Count(result, "addressesScanned")} addresses on {Value(result, "subnet")}.");
        var found = result.TryGetProperty("devices", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : [];
        if (found.Count == 0) return text.Append("\nNo Visionary devices answered.").ToString();
        text.Append($"\n{Ui.Plural(found.Count, "device")} answered:");
        foreach (var d in found) text.Append($"\n•  {Value(d, "name")} · {Value(d, "type")} · {Value(d, "ipAddress")} — {Value(d, "action")}");
        return text.ToString();
    }

    /// <summary>Add (device null) or edit a device.</summary>
    internal void DeviceDialog(Device? device)
    {
        var (window, body, footer) = Ui.Dialog(this, device is null ? "Add device" : "Edit device");
        var name = Ui.Field(body, "Name", device?.Name ?? "", "Lobby TV");
        var ip = Ui.Field(body, "IP address", device?.IpAddress ?? "", "192.168.0.20");
        body.Children.Add(Ui.FieldLabel("Type"));
        var type = device?.Type == "Decoder" ? 1 : 0;
        var (segments, _) = Ui.Segments(["Encoder (source)", "Decoder (destination)"], type, index => type = index);
        segments.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(segments);
        var port = Ui.Field(body, "Control port", (device?.ControlPort ?? 8000).ToString());
        port.Width = 90;
        port.HorizontalAlignment = HorizontalAlignment.Left;
        port.ToolTip = "Leave at 8000 unless the device was set to another port";
        var enabled = new CheckBox { Content = "Show this device on the Route page", IsChecked = device?.Enabled ?? true };
        if (device != null)
        {
            body.Children.Add(enabled);
            var facts = new[] { ("Model", device.Model), ("Firmware", device.Firmware), ("Last error", device.LastError) }.Where(f => !string.IsNullOrWhiteSpace(f.Item2)).ToList();
            if (facts.Count > 0)
            {
                var info = Ui.Muted(string.Join("\n", facts.Select(f => $"{f.Item1}: {f.Item2}")));
                info.Margin = new Thickness(0, 8, 0, 0);
                info.LineHeight = 18;
                body.Children.Add(info);
            }
        }
        var error = Ui.Text("", 12, "Bad");
        error.Margin = new Thickness(0, 8, 0, 0);
        error.Visibility = Visibility.Collapsed;
        body.Children.Add(error);

        var cancel = Ui.FooterButton(footer, "Cancel", window.Close);
        cancel.IsCancel = true;
        Button save = null!;
        save = Ui.FooterButton(footer, device is null ? "Add device" : "Save", async () =>
        {
            save.IsEnabled = false;
            try
            {
                if (string.IsNullOrWhiteSpace(name.Text)) throw new Exception("Give the device a name.");
                if (!System.Net.IPAddress.TryParse(ip.Text.Trim(), out _)) throw new Exception("Enter the device's IP address, for example 192.168.0.20.");
                if (!int.TryParse(port.Text, out var number) || number < 1 || number > 65535) throw new Exception("Control port must be between 1 and 65535.");
                var kind = type == 1 ? "Decoder" : "Encoder";
                if (device is null) await Post("/api/devices", new { name = name.Text.Trim(), ipAddress = ip.Text.Trim(), type = kind, controlPort = number });
                else await Send(HttpMethod.Put, $"/api/devices/{device.Id}", new { name = name.Text.Trim(), ipAddress = ip.Text.Trim(), controlPort = number, type = kind, enabled = enabled.IsChecked == true });
                window.Close();
                lastSnapshot = "";
                await Refresh();
            }
            catch (Exception e)
            {
                error.Text = e.Message;
                error.Visibility = Visibility.Visible;
                save.IsEnabled = true;
            }
        }, "Primary");
        save.IsDefault = true;
        window.Loaded += (_, _) => name.Focus();
        Ui.ShowModal(window);
    }

    internal void Login()
    {
        var (window, body, footer) = Ui.Dialog(this, "Sign in", 340);
        var hint = Ui.Muted("This routing engine is protected by an administrator password.");
        hint.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(hint);
        body.Children.Add(Ui.FieldLabel("Administrator password"));
        var password = new PasswordBox();
        body.Children.Add(password);
        var signIn = Ui.FooterButton(footer, "Sign in", () =>
        {
            http.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + password.Password)));
            window.Close();
        }, "Primary");
        signIn.IsDefault = true;
        window.Loaded += (_, _) => password.Focus();
        Ui.ShowModal(window);
    }

    // ----- Groups & presets ------------------------------------------------------------------

    sealed class Saved
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public Guid[] DecoderIds { get; set; } = [];
        public JsonElement[] Routes { get; set; } = [];
        public override string ToString() => Routes.Length > 0 ? $"{Name}   ·   {Ui.Plural(Routes.Length, "route")}"
            : DecoderIds.Length > 0 ? $"{Name}   ·   {Ui.Plural(DecoderIds.Length, "destination")}" : Name;
    }

    async Task<FrameworkElement> BuildSavedPage()
    {
        var layout = new DockPanel { Margin = new Thickness(14, 10, 14, 12) };
        var header = PageHeader("Groups & presets", "Save what you use often, so a show change is two clicks.");
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var groups = new ListBox();
        var presets = new ListBox();
        async Task Reload()
        {
            groups.ItemsSource = await http.GetFromJsonAsync<List<Saved>>("/api/groups");
            presets.ItemsSource = await http.GetFromJsonAsync<List<Saved>>("/api/presets");
        }

        // Groups: a named set of destinations.
        var useGroup = Ui.Button("Use group", async () =>
        {
            if (groups.SelectedItem is not Saved group || busy) return;
            selected.Clear();
            foreach (var id in group.DecoderIds.Where(id => devices.Any(d => d.Id == id && d.Enabled))) selected.Add(id);
            Render();
            await Navigate("route");
        }, "Primary");
        var deleteGroup = Ui.Button("Delete", async () =>
        {
            if (groups.SelectedItem is not Saved group) return;
            if (!Ui.Confirm(this, "Delete group?", $"“{group.Name}” will be deleted. Live routes are not changed.", "Delete", danger: true)) return;
            await Run(async () => { await Send(HttpMethod.Delete, $"/api/groups/{group.Id}"); await Reload(); });
        });
        var groupName = new TextBox { Tag = "Name for a new group" };
        var saveGroup = Ui.Button("Save group", async () => await Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(groupName.Text)) throw new Exception("Give the group a name first.");
            if (selected.Count == 0) throw new Exception("Pick the destinations on the Route page first, then save them as a group here.");
            await Post("/api/groups", new { name = groupName.Text.Trim(), decoderIds = selected.ToArray() });
            groupName.Text = "";
            await Reload();
        }));
        var groupHint = Ui.Muted("");
        var groupCard = SavedCard("Destination groups", "A group is a set of destinations you pick together, such as every lobby screen.",
            groups, [useGroup, deleteGroup], groupName, saveGroup, groupHint);

        // Presets: which source every destination shows.
        var recall = Ui.Button("Recall", async () =>
        {
            if (presets.SelectedItem is not Saved preset) return;
            if (!Ui.Confirm(this, "Recall preset?", $"Every destination in “{preset.Name}” switches to the source saved for it.", "Recall")) return;
            await Run(async () =>
            {
                var result = await Post($"/api/presets/{preset.Id}/recall", new { });
                int ok = Count(result, "successCount"), failed = Count(result, "failureCount");
                Ui.Notice(this, failed == 0 ? "Preset recalled" : "Preset recalled with problems",
                    failed == 0 ? $"“{preset.Name}” is live on {Ui.Plural(ok, "destination")}." : $"{ok} of {ok + failed} destinations switched. Check the offline devices on the Route page.",
                    failed == 0 ? "Good" : "Bad");
            });
        }, "Primary");
        var deletePreset = Ui.Button("Delete", async () =>
        {
            if (presets.SelectedItem is not Saved preset) return;
            if (!Ui.Confirm(this, "Delete preset?", $"“{preset.Name}” will be deleted. Live routes are not changed.", "Delete", danger: true)) return;
            await Run(async () => { await Send(HttpMethod.Delete, $"/api/presets/{preset.Id}"); await Reload(); });
        });
        var presetName = new TextBox { Tag = "Name for a new preset" };
        var savePreset = Ui.Button("Save preset", async () => await Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(presetName.Text)) throw new Exception("Give the preset a name first.");
            var routes = LiveRoutes();
            if (routes.Length == 0) throw new Exception("No destination is showing a known source right now, so there is nothing to save.");
            await Post("/api/presets", new { name = presetName.Text.Trim(), routes });
            presetName.Text = "";
            await Reload();
        }));
        var presetHint = Ui.Muted("");
        var presetCard = SavedCard("Routing presets", "A preset remembers which source every destination is showing right now.",
            presets, [recall, deletePreset], presetName, savePreset, presetHint);

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.Children.Add(groupCard);
        Grid.SetColumn(presetCard, 2);
        columns.Children.Add(presetCard);
        layout.Children.Add(columns);

        void Update()
        {
            useGroup.IsEnabled = deleteGroup.IsEnabled = groups.SelectedItem != null && !busy;
            recall.IsEnabled = deletePreset.IsEnabled = presets.SelectedItem != null && !busy;
            saveGroup.IsEnabled = savePreset.IsEnabled = !busy;
            groupHint.Text = selected.Count == 0 ? "Saves the destinations picked on the Route page. None are picked yet."
                : $"Saves the {Ui.Plural(selected.Count, "destination")} picked on the Route page.";
            presetHint.Text = $"Saves the live routes: {Ui.Plural(LiveRoutes().Length, "destination")} showing a known source.";
        }
        groups.SelectionChanged += (_, _) => Update();
        presets.SelectionChanged += (_, _) => Update();
        pageRefresh = Update;
        await Reload();
        Update();
        return layout;
    }

    /// <summary>Every decoder that reports following an encoder this router knows.</summary>
    object[] LiveRoutes() => devices
        .Where(d => d.Type == "Decoder" && devices.Any(e => e.Type == "Encoder" && e.IpAddress == d.CurrentEncoderIp))
        .Select(d => (object)new { decoderId = d.Id, encoderId = devices.First(e => e.Type == "Encoder" && e.IpAddress == d.CurrentEncoderIp).Id })
        .ToArray();

    static Border SavedCard(string title, string explanation, ListBox list, Button[] actions, TextBox name, Button save, TextBlock hint)
    {
        var layout = new DockPanel();
        var top = new StackPanel();
        CardHeading(title, explanation, top);
        DockPanel.SetDock(top, Dock.Top);
        layout.Children.Add(top);

        var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var actionRow = Ui.Row(actions);
        bottom.Children.Add(actionRow);
        bottom.Children.Add(new Border { Height = 1, Background = Ui.B("Line"), Margin = new Thickness(0, 2, 0, 10) });
        var saveRow = new DockPanel();
        save.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(save, Dock.Right);
        saveRow.Children.Add(save);
        saveRow.Children.Add(name);
        bottom.Children.Add(saveRow);
        hint.Margin = new Thickness(0, 6, 0, 0);
        bottom.Children.Add(hint);
        DockPanel.SetDock(bottom, Dock.Bottom);
        layout.Children.Add(bottom);

        list.MinHeight = 70;
        layout.Children.Add(list);
        return Ui.Card(layout);
    }

    // ----- Settings --------------------------------------------------------------------------

    async Task<FrameworkElement> BuildSettingsPage()
    {
        var info = await http.GetFromJsonAsync<JsonElement>("/api/system/status");
        var settings = await http.GetFromJsonAsync<JsonElement>("/api/network/settings");

        var stack = new StackPanel { MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 10, 14, 14) };
        stack.Children.Add(PageHeader("Settings", "The routing engine on this PC, and who else on the network may use it."));

        // Engine.
        var engine = new StackPanel();
        CardHeading("Routing engine", "The background service that talks to the encoders and decoders.", engine);
        engine.Children.Add(Facts(
            ("Version", Value(info, "version")),
            ("Address", $"http://localhost:{Value(info, "webPort")}"),
            ("Devices", $"{Count(info, "deviceCount")} saved · {Count(info, "onlineCount")} online"),
            ("Saved data", Value(info, "databasePath")),
            ("Last result", string.IsNullOrWhiteSpace(status.Text) ? null : status.Text)));
        var engineRow = Ui.Row(
            Ui.Button("Reconnect", async () => await Run(Connect)),
            Ui.Button("Restart engine", async () =>
            {
                if (owned is null)
                {
                    Ui.Notice(this, "Engine started separately", "This engine was not started by this window, so it cannot be restarted from here. Close that engine, then open Visionary Router again.", "Warn");
                    return;
                }
                if (!Ui.Confirm(this, "Restart the routing engine?", "Routes already on the devices stay as they are.", "Restart")) return;
                await Run(async () => { owned.Kill(true); await owned.WaitForExitAsync(); owned.Dispose(); owned = null; await Connect(); });
            }));
        engineRow.Margin = new Thickness(0, 10, 0, -6);
        engine.Children.Add(engineRow);
        stack.Children.Add(Ui.Card(engine));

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
        var passwordLabel = Ui.FieldLabel("New administrator password");
        passwordLabel.Margin = new Thickness(0, 10, 0, 4);
        network.Children.Add(passwordLabel);
        var password = new PasswordBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        network.Children.Add(password);
        var note = Ui.Muted("Leave blank to keep the current password. Network access uses HTTP Basic sign-in, so use it only on a trusted control network. Windows Firewall rules are managed separately.");
        note.Margin = new Thickness(0, 6, 0, 10);
        network.Children.Add(note);
        var save = Ui.Button("Save network settings", async () => await Run(async () =>
        {
            if (!int.TryParse(port.Text, out var number)) throw new Exception("Enter a port number, for example 8088.");
            await Post("/api/network/settings", new { webPort = number, interfaceIds = adapters.Where(a => a.Box.IsChecked == true).Select(a => a.Id).Distinct().ToArray(), newPassword = password.Password });
            Ui.Notice(this, "Saved", "Restart the routing engine to apply the changes.", "Good");
            await Navigate("settings");
        }), "Primary");
        save.HorizontalAlignment = HorizontalAlignment.Left;
        network.Children.Add(save);
        var networkCard = Ui.Card(network);
        networkCard.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(networkCard);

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
        stack.Children.Add(stopCard);

        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    /// <summary>A two-column list of label and value; rows without a value are left out.</summary>
    static Grid Facts(params (string Label, string? Value)[] rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (label, value) in rows.Where(r => !string.IsNullOrWhiteSpace(r.Value)))
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = Ui.Muted(label, 12.5);
            name.Margin = new Thickness(0, 2, 0, 2);
            Grid.SetRow(name, row);
            grid.Children.Add(name);
            var text = Ui.Text(value!, 12.5);
            text.Margin = new Thickness(0, 2, 0, 2);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
        }
        return grid;
    }
}
