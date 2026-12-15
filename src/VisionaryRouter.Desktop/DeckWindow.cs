using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace VisionaryRouter.Desktop;

public sealed record DeckState(IReadOnlyList<Device> Devices, Guid? Source, IReadOnlySet<Guid> Destinations, bool Ready, bool Busy, string Result);

/// <summary>
/// Deck mode: a small button panel for routing, meant to sit beside other apps. A row of
/// source buttons, a grid of destination buttons and one Route bar. It shares the main
/// window's selection and its verified route operation, and it never switches an encoder's input.
/// </summary>
public sealed class DeckWindow : Window
{
    const int PageSize = 12;
    static readonly double[] ButtonWidths = [84, 108, 140];

    readonly Func<DeckState> read;
    readonly Action<Guid> selectSource;
    readonly Action<Guid> toggleDestination;
    readonly Action<bool> selectAll;
    readonly Func<Task> route;

    readonly WrapPanel sources = new(), destinations = new();
    readonly ScrollViewer sourceScroll = Scroller(), destinationScroll = Scroller();
    readonly TextBlock result = Ui.Text("", 11.5, "Muted");
    readonly TextBlock sourcePageLabel = Ui.Text("", 11.5, "Muted"), destinationPageLabel = Ui.Text("", 11.5, "Muted");
    readonly TextBlock destinationHint = Ui.Text("", 11.5, "Muted");
    readonly TextBlock sendText = new() { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 14, FontWeight = FontWeights.SemiBold };
    readonly Button send = new();
    readonly Button sourcePrevious = new(), sourceNext = new(), destinationPrevious = new(), destinationNext = new();
    readonly Button clear, all, pin;
    int sourcePage, destinationPage, size = 1;

    static ScrollViewer Scroller() => new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    public DeckWindow(Func<DeckState> read, Action<Guid> selectSource, Action<Guid> toggleDestination, Action<bool> selectAll, Func<Task> route)
    {
        this.read = read; this.selectSource = selectSource; this.toggleDestination = toggleDestination; this.selectAll = selectAll; this.route = route;
        Ui.Prepare(this);
        Title = "Visionary Router · Deck";
        Width = 460; Height = 400; MinWidth = 300; MinHeight = 240;

        var root = new DockPanel { Margin = new Thickness(8) };
        Content = root;

        // Bottom: the one button that routes, saying what it will do.
        var bottom = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        send.Style = Ui.S("Primary");
        send.Content = sendText;
        send.MinHeight = 38;
        send.Click += async (_, _) => { if (!send.IsEnabled) return; send.IsEnabled = false; await this.route(); UpdateState(); };
        bottom.Children.Add(send);
        result.Margin = new Thickness(2, 5, 2, 0);
        bottom.Children.Add(new ScrollViewer { Content = result, MaxHeight = 32, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        // Window controls share the Source heading row, so they cost no height.
        clear = Small(Act("Clear", () => selectAll(false), "Ghost"));
        clear.ToolTip = "Clear what is picked here. Live routes are not changed.";
        pin = Small(Ui.Button("Pin", TogglePin));
        pin.ToolTip = "Keep the deck above other windows";
        var (sizes, _) = Ui.Segments(["S", "M", "L"], size, index => { size = index; UpdateState(); });
        AutomationProperties.SetName(sizes, "Deck button size");
        sizes.ToolTip = "Button size";
        sizes.VerticalAlignment = VerticalAlignment.Center;
        sizes.Margin = new Thickness(6, 0, 0, 0);
        all = Small(Act("All", () => selectAll(true), "Ghost"));
        all.ToolTip = "Select every destination";

        // Sources take the height they need (at most about 40%); destinations get the rest.
        var sections = new Grid();
        sections.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sections.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sections.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sections.RowDefinitions.Add(new RowDefinition());
        sections.SizeChanged += (_, e) => sourceScroll.MaxHeight = Math.Max(40, e.NewSize.Height * 0.4 - 26);
        root.Children.Add(sections);
        AddSection(sections, 0, "Source", null, sources, sourceScroll, sourcePageLabel, sourcePrevious, sourceNext, () => sourcePage--, () => sourcePage++, clear, pin, sizes);
        AddSection(sections, 2, "Destinations", destinationHint, destinations, destinationScroll, destinationPageLabel, destinationPrevious, destinationNext, () => destinationPage--, () => destinationPage++, all);

        UpdateState();
    }

    static Button Small(Button button)
    {
        button.MinHeight = 24;
        button.Padding = new Thickness(8, 0, 8, 0);
        button.FontSize = 12;
        button.Margin = new Thickness(6, 0, 0, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }

    void TogglePin()
    {
        Topmost = !Topmost;
        pin.Content = Topmost ? "Pinned" : "Pin";
        pin.Style = Topmost ? Ui.S("Primary") : (Style)FindResource(typeof(Button));
    }

    /// <summary>A button whose action is ignored while a route is in progress.</summary>
    Button Act(string text, Action action, string? style = null) =>
        Ui.Button(text, () => { if (read().Busy) return; action(); UpdateState(); }, style);

    /// <summary>A heading row (title, hint, then controls on the right) and the buttons under it.</summary>
    void AddSection(Grid root, int row, string title, TextBlock? hint, WrapPanel buttons, ScrollViewer scroll, TextBlock pageLabel,
        Button previous, Button next, Action back, Action forward, params FrameworkElement[] controls)
    {
        var heading = new DockPanel { MinHeight = 26, Margin = new Thickness(0, row == 0 ? 0 : 4, 0, 4) };
        foreach (var control in controls)
        {
            DockPanel.SetDock(control, Dock.Right);
            heading.Children.Add(control);
        }
        previous.Content = "‹"; next.Content = "›";
        foreach (var button in new[] { next, previous })
        {
            Small(button);
            button.Padding = new Thickness(0);
            button.MinWidth = 24;
            button.FontSize = 14;
        }
        AutomationProperties.SetName(previous, "Previous page of " + title);
        AutomationProperties.SetName(next, "Next page of " + title);
        previous.Click += (_, _) => { back(); UpdateState(); };
        next.Click += (_, _) => { forward(); UpdateState(); };
        pageLabel.VerticalAlignment = VerticalAlignment.Center;
        pageLabel.Margin = new Thickness(6, 0, 0, 0);
        foreach (var item in new FrameworkElement[] { next, pageLabel, previous })
        {
            DockPanel.SetDock(item, Dock.Right);
            heading.Children.Add(item);
        }
        var name = Ui.Text(title, 12.5, bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(1, 0, 8, 0);
        DockPanel.SetDock(name, Dock.Left);
        heading.Children.Add(name);
        if (hint != null)
        {
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.TextWrapping = TextWrapping.NoWrap;
            hint.TextTrimming = TextTrimming.CharacterEllipsis;
            heading.Children.Add(hint);
        }
        else heading.Children.Add(new Border());
        Grid.SetRow(heading, row);
        root.Children.Add(heading);

        scroll.Content = buttons;
        scroll.ScrollChanged += (_, e) => { if (e.ViewportWidthChange != 0) ResizeButtons(); };
        Grid.SetRow(scroll, row + 1);
        root.Children.Add(scroll);
    }

    /// <summary>Redraws the deck from the main window's state.</summary>
    public void UpdateState()
    {
        var state = read();
        Fill(sources, state.Devices.Where(d => d.Enabled && d.Type == "Encoder").OrderBy(d => d.SortOrder).ToList(), ref sourcePage, sourcePageLabel, sourcePrevious, sourceNext, state, true);
        Fill(destinations, state.Devices.Where(d => d.Enabled && d.Type == "Decoder").OrderBy(d => d.SortOrder).ToList(), ref destinationPage, destinationPageLabel, destinationPrevious, destinationNext, state, false);

        var sourceName = state.Devices.FirstOrDefault(d => d.Id == state.Source)?.Name;
        var count = state.Destinations.Count;
        destinationHint.Text = count == 0 ? "" : $"{count} selected";
        sendText.Text = state.Busy ? "Routing…"
            : !state.Ready ? "Routing engine not connected"
            : sourceName is null ? "Pick a source"
            : count == 0 ? $"{sourceName}  →  pick destinations"
            : $"Route  {sourceName}  →  {Ui.Plural(count, "destination")}";
        send.IsEnabled = state.Ready && !state.Busy && sourceName != null && count > 0;
        clear.IsEnabled = !state.Busy && (state.Source != null || count > 0);
        all.IsEnabled = !state.Busy;

        result.Text = state.Ready ? state.Result : "";
        result.Visibility = string.IsNullOrWhiteSpace(result.Text) ? Visibility.Collapsed : Visibility.Visible;
        ResizeButtons();
    }

    void Fill(WrapPanel panel, List<Device> devices, ref int page, TextBlock label, Button previous, Button next, DeckState state, bool encoder)
    {
        var pages = Math.Max(1, (devices.Count + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        label.Text = $"{page + 1}/{pages}";
        previous.IsEnabled = page > 0;
        next.IsEnabled = page < pages - 1;
        label.Visibility = previous.Visibility = next.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;

        panel.Children.Clear();
        foreach (var device in devices.Skip(page * PageSize).Take(PageSize))
        {
            var selected = encoder ? state.Source == device.Id : state.Destinations.Contains(device.Id);
            var button = Ui.DeckButton(device, selected, size, () =>
            {
                if (read().Busy) return;
                if (encoder) selectSource(device.Id); else toggleDestination(device.Id);
                UpdateState();
            });
            button.IsEnabled = !state.Busy;
            AutomationProperties.SetName(button, device.Name + (selected ? " selected" : "") + (encoder ? " source" : " destination"));
            panel.Children.Add(button);
        }
        if (devices.Count == 0)
            panel.Children.Add(Ui.Muted(encoder ? "No sources yet. Add an encoder on the Devices page." : "No destinations yet. Add a decoder on the Devices page."));
    }

    void ResizeButtons()
    {
        foreach (var (panel, scroll) in new[] { (sources, sourceScroll), (destinations, destinationScroll) })
        {
            var available = scroll.ViewportWidth > 0 ? scroll.ViewportWidth : Math.Max(200, ActualWidth - 32);
            Ui.FitTiles(panel, available, ButtonWidths[size], gap: 5);
        }
    }
}

public sealed partial class RouterWindow
{
    DeckWindow? deck;

    DeckState ReadDeck() => new(devices, source, new HashSet<Guid>(selected), connected, busy, status.Text);

    void OpenDeck()
    {
        if (deck != null) { deck.Activate(); return; }
        deck = new DeckWindow(ReadDeck,
            id => { if (busy) return; source = id; Render(); },
            id => { if (busy) return; if (!selected.Add(id)) selected.Remove(id); Render(); },
            all =>
            {
                if (busy) return;
                selected.Clear();
                if (all) foreach (var d in devices.Where(d => d.Enabled && d.Type == "Decoder")) selected.Add(d.Id);
                else source = null;
                Render();
            },
            Route);
        if (IsLoaded) deck.Owner = this;
        deck.Closed += (_, _) => deck = null;
        deck.Show();
    }
}
