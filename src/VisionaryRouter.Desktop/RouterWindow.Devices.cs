using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace VisionaryRouter.Desktop;

// The Devices page: the device table, its row actions, network scan, and the add/edit dialog.
public sealed partial class RouterWindow
{
    FrameworkElement BuildDevicesPage()
    {
        var layout = new DockPanel { Margin = PageMargin };
        var table = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, EnableRowVirtualization = true, SelectionMode = DataGridSelectionMode.Single };
        var filter = new TextBox { Width = 220, Tag = "Filter by name or IP address", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        Device? Current() => table.SelectedItem as Device;

        var header = PageHeader("Devices", "Encoders are sources. Decoders are destinations.",
            Ui.Button("Refresh", async () => await RefreshNow()),
            Ui.Button("Add device", () => DeviceDialog(null), "Primary"));
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        // Discovery, at the bottom of the page.
        var discovery = new DockPanel();
        var subnet = new TextBox { Width = 150, Tag = "192.168.0.0/24", VerticalAlignment = VerticalAlignment.Center };
        var scan = Ui.Button("Scan and add", async () => await ScanNetwork(subnet.Text));
        scan.VerticalAlignment = VerticalAlignment.Center;
        scan.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(scan, Dock.Right);
        discovery.Children.Add(scan);
        DockPanel.SetDock(subnet, Dock.Right);
        discovery.Children.Add(subnet);
        var about = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        about.Children.Add(Ui.Text("Find devices on the network", 13.5, bold: true));
        about.Children.Add(Ui.Muted("Adds every Visionary device that answers on this network.", 12));
        discovery.Children.Add(about);
        var discoveryCard = Ui.Card(discovery, 12);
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
        Button up = Move("↑", -1), down = Move("↓", 1);
        (up.ToolTip, down.ToolTip) = ("Move up. You can also drag the cards on the Route page.", "Move down. You can also drag the cards on the Route page.");
        System.Windows.Automation.AutomationProperties.SetName(up, "Move up");
        System.Windows.Automation.AutomationProperties.SetName(down, "Move down");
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
        var page = Ui.Button("Web page", () =>
        {
            if (Current() is { } d && System.Net.IPAddress.TryParse(d.IpAddress, out var address))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"http://{address}/") { UseShellExecute = true });
        });
        page.ToolTip = "The device's own page, for its settings. It asks for the device's own password, not this app's.";
        var firmware = Ui.Text("", 12, "Muted");
        firmware.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(firmware, Dock.Bottom);
        // Everyday actions on the left, removing a device well away from them.
        var actions = new DockPanel { Margin = new Thickness(0, 8, 0, -6) };
        var leaving = Ui.Row(remove);
        DockPanel.SetDock(leaving, Dock.Right);
        actions.Children.Add(leaving);
        actions.Children.Add(Ui.Row(edit, probe, identify, clear, page, up, down, hint));
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        layout.Children.Add(firmware);

        DockPanel.SetDock(filter, Dock.Top);
        layout.Children.Add(filter);

        table.Columns.Add(new DataGridTemplateColumn { Header = "Name", CellTemplate = (DataTemplate)FindResource("NameCell"), Width = new DataGridLength(2, DataGridLengthUnitType.Star), SortMemberPath = "Name" });
        table.Columns.Add(new DataGridTextColumn { Header = "Type", Binding = new Binding("Type"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "IP address", Binding = new Binding("IpAddress"), Width = new DataGridLength(1.3, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Model", Binding = new Binding("Model"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Firmware", Binding = new Binding("Firmware"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTemplateColumn { Header = "Status", CellTemplate = (DataTemplate)FindResource("StatusCell"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), SortMemberPath = "OnlineState" });
        var nothing = Ui.Muted("No devices yet. Scan the network below, or add one by its IP address.", 13);
        nothing.HorizontalAlignment = HorizontalAlignment.Center;
        nothing.VerticalAlignment = VerticalAlignment.Center;
        var tableArea = new Grid();
        tableArea.Children.Add(table);
        tableArea.Children.Add(nothing);
        layout.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = tableArea });

        void UpdateActions()
        {
            var d = Current();
            firmware.Text = d?.FirmwareAdvice is { } advice ? $"{d.Name} runs firmware {d.Firmware}. {advice} Update it with Visionary's Vision Lite program, following their guide." : "";
            firmware.Visibility = firmware.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            foreach (var button in new[] { edit, probe, identify, up, down, page, remove }) button.IsEnabled = d != null && !busy;
            clear.IsEnabled = d is { Type: "Decoder" } && !busy;
            scan.IsEnabled = !busy;
            nothing.Visibility = connected && devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            filter.Visibility = filter.Text.Length > 0 || devices.Count > 8 ? Visibility.Visible : Visibility.Collapsed;
            hint.Visibility = d == null ? Visibility.Visible : Visibility.Collapsed;
        }
        void Reload()
        {
            var keep = Current()?.Id;
            var rows = devices
                .Where(d => (d.Name + " " + d.IpAddress).Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.IsEncoder).ThenBy(d => d.SortOrder).ToArray();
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

    async Task ScanNetwork(string subnet) => await Run(async () =>
    {
        var result = await Post("/api/discovery/scan", new { subnet = subnet.Trim() });
        Ui.Notice(this, "Scan finished", DescribeScan(result), "Good");
    });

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
                await RefreshNow();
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
}
