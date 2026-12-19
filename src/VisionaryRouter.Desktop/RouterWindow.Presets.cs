using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

namespace VisionaryRouter.Desktop;

/// <summary>One source and the destinations that should show it, as the engine stores it.</summary>
public sealed class Preset
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public PresetRoute[] Routes { get; set; } = [];

    /// <summary>It is the preset that was used last.</summary>
    public bool Active { get; set; }
}

public sealed class PresetRoute
{
    public Guid DecoderId { get; set; }
    public Guid EncoderId { get; set; }
}

// Presets: one-click buttons at the top of the Route page, the dialog that makes them, and the
// page that lists them. The engine allows several sources in one preset, and older versions
// saved such presets, so those still work; the dialog makes presets with one source.
public sealed partial class RouterWindow
{
    List<Preset> presets = [];
    readonly WrapPanel presetBar = new();

    FrameworkElement BuildPresetBar()
    {
        var scroll = new ScrollViewer { Content = presetBar, MaxHeight = 102, Margin = new Thickness(0, 0, 0, 6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // Two rows of buttons, or one when the window is short, so the sources below stay in view. The rest scroll.
        SizeChanged += (_, e) => scroll.MaxHeight = e.NewSize.Height < 560 ? 49 : 102;
        return scroll;
    }

    void DrawPresetBar()
    {
        presetBar.Children.Clear();
        foreach (var preset in presets)
        {
            var routes = LinkedRoutes(preset);
            var button = Ui.PresetButton(preset.Name, Describe(preset), Ui.SourceColour(SingleSource(preset)?.ColorIndex), IsLive(preset), async () => await UsePreset(preset));
            button.IsEnabled = connected && !busy && routes.Count > 0;
            button.ToolTip = routes.Count == 0 ? "The devices in this preset have been removed. Edit or delete it on the Presets page."
                : string.Join("\n", routes.Select(r => $"{r.Source.Name} to {r.Screen.Name}")) + "\nClick to route now. Right-click to edit. Drag to rearrange.";
            ToolTipService.SetShowOnDisabled(button, true);
            button.MouseRightButtonUp += (_, e) => { e.Handled = true; if (!busy) PresetDialog(preset); };
            Arrange(button, preset.Id, presetBar, SavePresetOrder);
            presetBar.Children.Add(button);
        }

        // Last in the row, where the next preset will appear.
        var add = Ui.Button("+ New preset", () => PresetDialog(null), "Tile");
        add.Background = System.Windows.Media.Brushes.Transparent;
        add.Foreground = Ui.B("Accent");
        add.FontWeight = FontWeights.SemiBold;
        add.Padding = new Thickness(14, 0, 14, 0);
        add.VerticalContentAlignment = VerticalAlignment.Center;
        add.MinHeight = 43;
        add.Margin = new Thickness(0, 0, 10, 6);
        add.IsEnabled = connected && !busy;
        add.ToolTip = "Make a button that sends one source to the destinations you choose";
        presetBar.Children.Add(add);
        if (presets.Count > 0 || !connected) return;
        var hint = Ui.Muted("A preset is a one-click button. Pick a source and destinations, then click here to save them.", 12);
        hint.VerticalAlignment = VerticalAlignment.Center;
        presetBar.Children.Add(hint);
    }

    /// <summary>The preset's routes whose devices still exist and are in use.</summary>
    List<(Device Source, Device Screen)> LinkedRoutes(Preset preset) => preset.Routes
        .Select(r => (Source: devices.Find(d => d.Id == r.EncoderId), Screen: devices.Find(d => d.Id == r.DecoderId)))
        .Where(r => r.Source is { Enabled: true } && r.Screen is { Enabled: true })
        .Select(r => (r.Source!, r.Screen!)).ToList();

    Device? SingleSource(Preset preset) =>
        preset.Routes.Select(r => r.EncoderId).Distinct().ToList() is [var only] ? devices.Find(d => d.Id == only) : null;

    /// <summary>
    /// The preset that was pressed last, while every destination still reports following the
    /// source it gives them. Another preset that happens to match is not marked.
    /// </summary>
    bool IsLive(Preset preset)
    {
        var routes = LinkedRoutes(preset);
        return preset.Active && connected && routes.Count > 0 && routes.Count == preset.Routes.Length && routes.All(r => r.Screen.IsOnline && r.Screen.CurrentEncoderIp == r.Source.IpAddress);
    }

    /// <summary>"Encoder-1 to Decoder-1, Decoder-2".</summary>
    string Describe(Preset preset)
    {
        var routes = LinkedRoutes(preset);
        if (routes.Count == 0) return "Devices removed";
        var sources = routes.Select(r => r.Source.Name).Distinct().ToList();
        return $"{(sources.Count == 1 ? sources[0] : Ui.Plural(sources.Count, "source"))} to {Screens(routes.Select(r => r.Screen.Name).ToList())}";
    }

    static string Screens(List<string> names) => names.Count <= 2 ? string.Join(", ", names) : Ui.Plural(names.Count, "screen");

    /// <summary>Routes the preset at once. The result is shown beside the Route button, like any other route.</summary>
    async Task UsePreset(Preset preset)
    {
        if (!connected || busy) return;
        await Run(async () =>
        {
            SetStatus($"Switching to {preset.Name}…");
            var result = await Post($"/api/presets/{preset.Id}/recall", new { });
            if (Count(result, "successCount") + Count(result, "failureCount") == 0)
            {
                SetStatus($"{preset.Name}: nothing was switched, because its devices have been removed.", "Bad");
                return;
            }
            var (text, tone) = DescribeRoutes(result, $"{preset.Name}: {SingleSource(preset)?.Name ?? "sources"} routed to");
            SetStatus(text, tone);
        }, quiet: true);
    }

    /// <summary>New (preset null) or edit: a name, one source, and the destinations that should show it.</summary>
    internal void PresetDialog(Preset? preset)
    {
        var (window, body, footer) = Ui.Dialog(this, preset is null ? "New preset" : "Edit preset", 460);
        var name = Ui.Field(body, "Button name", preset?.Name ?? "", "Leave empty to name it after its devices");

        // A new preset starts with whatever is picked on the Route page.
        var chosen = new HashSet<Guid>(preset?.Routes.Select(r => r.DecoderId) ?? selected);
        var sourceId = preset is null ? source : SingleSource(preset)?.Id;

        body.Children.Add(Ui.FieldLabel("Source"));
        var encoders = devices.Where(d => d.IsEncoder && (d.Enabled || d.Id == sourceId)).OrderBy(d => d.SortOrder).ToList();
        var sourceList = new ListBox { ItemsSource = encoders, DisplayMemberPath = nameof(Device.Name), MaxHeight = 136, Margin = new Thickness(0, 0, 0, 10), SelectedItem = encoders.Find(d => d.Id == sourceId) };
        body.Children.Add(sourceList);
        if (preset != null && preset.Routes.Select(r => r.EncoderId).Distinct().Count() > 1)
        {
            var note = Ui.Text("This preset used several sources. Saving makes it use only the one you pick.", 12, "Warn");
            note.Margin = new Thickness(0, 0, 0, 10);
            body.Children.Add(note);
        }

        var decoders = devices.Where(d => d.IsDecoder && (d.Enabled || chosen.Contains(d.Id))).OrderBy(d => d.SortOrder).ToList();
        var boxes = decoders.Select(d => (Device: d, Box: new CheckBox { Content = d.Name, IsChecked = chosen.Contains(d.Id), Margin = new Thickness(0, 0, 16, 6) })).ToList();
        var heading = new DockPanel();
        var all = Ui.Button("All", () =>
        {
            var on = boxes.Any(b => b.Box.IsChecked != true);
            foreach (var b in boxes) b.Box.IsChecked = on;
        }, "Ghost");
        all.MinHeight = 22;
        DockPanel.SetDock(all, Dock.Right);
        heading.Children.Add(all);
        var label = Ui.FieldLabel("Destinations that show it");
        label.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(label);
        body.Children.Add(heading);
        var picks = new WrapPanel();
        foreach (var b in boxes) picks.Children.Add(b.Box);
        body.Children.Add(new ScrollViewer { Content = picks, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var error = Ui.Text("", 12, "Bad");
        error.Margin = new Thickness(0, 8, 0, 0);
        error.Visibility = Visibility.Collapsed;
        body.Children.Add(error);

        Button save = null!;
        async Task Try(Func<Task> action)
        {
            save.IsEnabled = false;
            try
            {
                await action();
                window.Close();
                await RefreshNow();
            }
            catch (Exception e)
            {
                error.Text = e.Message;
                error.Visibility = Visibility.Visible;
                save.IsEnabled = true;
            }
        }
        if (preset != null)
        {
            Ui.FooterButton(footer, "Delete", async () =>
            {
                if (ConfirmDelete(preset)) await Try(() => Send(HttpMethod.Delete, $"/api/presets/{preset.Id}"));
            }, "Danger");
        }
        Ui.FooterButton(footer, "Cancel", window.Close).IsCancel = true;
        save = Ui.FooterButton(footer, "Save", async () => await Try(async () =>
        {
            if (sourceList.SelectedItem is not Device from) throw new Exception("Pick the source.");
            var to = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Device).ToList();
            if (to.Count == 0) throw new Exception("Tick at least one destination.");
            var title = string.IsNullOrWhiteSpace(name.Text) ? $"{from.Name} to {Screens(to.Select(d => d.Name).ToList())}" : name.Text.Trim();
            var content = new { name = title, routes = to.Select(d => new { decoderId = d.Id, encoderId = from.Id }).ToArray() };
            if (preset is null) await Post("/api/presets", content);
            else await Send(HttpMethod.Put, $"/api/presets/{preset.Id}", content);
        }), "Primary");
        save.IsDefault = true;
        window.Loaded += (_, _) => name.Focus();
        Ui.ShowModal(window);
    }

    bool ConfirmDelete(Preset preset) =>
        Ui.Confirm(this, "Delete preset?", $"The button “{preset.Name}” will be deleted. What the screens are showing does not change.", "Delete", danger: true);

    /// <summary>One line of the Presets page, drawn by the PresetRow template.</summary>
    internal sealed record PresetRow(Preset Preset, string Detail, System.Windows.Media.Brush Stripe, bool Live)
    {
        public string Name => Preset.Name;
        public string LiveText => Live ? "Live" : "";
        public override string ToString() => $"{Name}, {Detail}{(Live ? ", live" : "")}";
    }

    FrameworkElement BuildPresetsPage()
    {
        var layout = new DockPanel { Margin = PageMargin };
        var header = PageHeader("Presets", "Each preset is a button on the Route page that sends one source to the screens you choose.", Ui.Button("New preset", () => PresetDialog(null), "Primary"));
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var list = new ListBox { MinHeight = 70, ItemTemplate = (DataTemplate)FindResource("PresetRow") };
        Preset? Picked() => (list.SelectedItem as PresetRow)?.Preset;
        var use = Ui.Button("Route now", async () =>
        {
            if (Picked() is not { } preset) return;
            await UsePreset(preset);
            await Navigate("route");
        });
        var edit = Ui.Button("Edit", () => { if (Picked() is { } preset) PresetDialog(preset); });
        var delete = Ui.Button("Delete", async () =>
        {
            if (Picked() is { } preset && ConfirmDelete(preset)) await Run(() => Send(HttpMethod.Delete, $"/api/presets/{preset.Id}"));
        });
        Button Move(string text, int step) => Ui.Button(text, async () =>
        {
            if (Picked() is not { } preset) return;
            var place = presets.FindIndex(p => p.Id == preset.Id) + step;
            if (place >= 0 && place < presets.Count) await MovePreset(preset.Id, presets[place].Id);
        });
        Button up = Move("Move up", -1), down = Move("Move down", 1);
        var empty = Ui.Muted("No presets yet. Click New preset to make the first one.");
        empty.Margin = new Thickness(0, 8, 0, 0);
        var actions = Ui.Row(use, edit, up, down, delete);
        actions.Margin = new Thickness(0, 8, 0, 0);

        void Update()
        {
            var rows = presets.Select(p => new PresetRow(p, Describe(p), Ui.SourceColour(SingleSource(p)?.ColorIndex), IsLive(p))).ToList();
            var shown = list.Items.OfType<PresetRow>().Select(r => (r.Preset.Id, r.ToString()));
            if (!rows.Select(r => (r.Preset.Id, r.ToString())).SequenceEqual(shown))
            {
                var keep = Picked()?.Id;
                list.ItemsSource = rows;
                list.SelectedItem = rows.Find(r => r.Preset.Id == keep);
            }
            empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            edit.IsEnabled = delete.IsEnabled = Picked() != null && !busy;
            var place = presets.FindIndex(p => p.Id == Picked()?.Id);
            up.IsEnabled = place > 0 && !busy;
            down.IsEnabled = place >= 0 && place < presets.Count - 1 && !busy;
            use.IsEnabled = Picked() is { } picked && connected && !busy && LinkedRoutes(picked).Count > 0;
        }
        list.SelectionChanged += (_, _) => Update();
        list.MouseDoubleClick += (_, _) => { if (Picked() is { } preset && !busy) PresetDialog(preset); };
        pageRefresh = Update;

        var card = new DockPanel();
        DockPanel.SetDock(actions, Dock.Bottom);
        card.Children.Add(actions);
        DockPanel.SetDock(empty, Dock.Bottom);
        card.Children.Add(empty);
        card.Children.Add(list);
        layout.Children.Add(card);
        Update();
        return layout;
    }
}
