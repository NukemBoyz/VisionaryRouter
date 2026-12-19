using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace VisionaryRouter.Desktop;

/// <summary>
/// Shared look for every window: the theme, small element factories and the themed dialogs.
/// Colours live in Theme.xaml; nothing here hard-codes one except the source palette, which
/// matches the browser UI so a source keeps its colour everywhere.
/// </summary>
static class Ui
{
    static readonly string[] SourcePalette =
        ["#3B9DFF", "#F2A63C", "#B06CF0", "#2FD4B8", "#F2708F", "#A8D84A", "#8B93FF", "#FF8A5C"];

    /// <summary>Set by the offline preview so a dialog is captured instead of shown modally.</summary>
    internal static Action<Window>? DialogHook;

    /// <summary>Loads the theme once. Works with or without an Application already running.</summary>
    public static void EnsureTheme()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (app.Resources.Contains("Bg")) return;
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
            new Uri("/VisionaryRouter.Desktop;component/Theme.xaml", UriKind.Relative)));
    }

    // Field initialisers build text before any window constructor runs, so these load the theme on first use.
    public static Brush B(string key) { EnsureTheme(); return (Brush)Application.Current.FindResource(key); }
    public static Style S(string key) { EnsureTheme(); return (Style)Application.Current.FindResource(key); }
    public static Brush Hex(string value) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));

    /// <summary>The colour slot an encoder owns; grey when a destination follows nothing we know.</summary>
    public static Brush SourceColour(int? index) =>
        index is null ? Hex("#6B7684") : Hex(SourcePalette[(int)(index.Value % SourcePalette.Length + SourcePalette.Length) % SourcePalette.Length]);

    /// <summary>A dark version of a colour, for the background of something highlighted in it.</summary>
    public static Brush Tint(Brush brush)
    {
        Color colour = ((SolidColorBrush)brush).Color, under = ((SolidColorBrush)B("Surface")).Color;
        static byte Mix(byte top, byte bottom) => (byte)(bottom + (top - bottom) * 0.24);
        return new SolidColorBrush(Color.FromRgb(Mix(colour.R, under.R), Mix(colour.G, under.G), Mix(colour.B, under.B)));
    }

    public static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>Applies the window-level look, including a dark title bar on Windows 10/11.</summary>
    public static void Prepare(Window window)
    {
        EnsureTheme();
        window.Background = B("Bg");
        window.Foreground = B("Text");
        window.FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        window.UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        window.SourceInitialized += (_, _) =>
        {
            int dark = 1;
            try { DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref dark, sizeof(int)); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        };
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static TextBlock Text(string text, double size = 13, string brush = "Text", bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = B(brush), TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
    };

    public static TextBlock Muted(string text, double size = 12) => Text(text, size, "Muted");

    public static Button Button(string text, Action click, string? style = null)
    {
        var button = new Button { Content = text };
        if (style != null) button.Style = S(style);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A horizontal row of controls with even gaps.</summary>
    public static WrapPanel Row(params UIElement[] items)
    {
        var row = new WrapPanel();
        foreach (var item in items)
        {
            if (item is FrameworkElement element) element.Margin = new Thickness(0, 0, 6, 6);
            row.Children.Add(item);
        }
        return row;
    }

    public static Border Card(UIElement child, double padding = 14) => new()
    {
        Background = B("Surface"), BorderBrush = B("Line"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(padding), Child = child
    };

    /// <summary>A labelled text box added to <paramref name="parent"/>.</summary>
    public static TextBox Field(Panel parent, string label, string value = "", string hint = "")
    {
        parent.Children.Add(FieldLabel(label));
        var box = new TextBox { Text = value, Tag = hint, Margin = new Thickness(0, 0, 0, 10) };
        parent.Children.Add(box);
        return box;
    }

    public static TextBlock FieldLabel(string label)
    {
        var text = Text(label, 12, "Muted", bold: true);
        text.Margin = new Thickness(0, 0, 0, 4);
        return text;
    }

    /// <summary>The app's icon, for the top bar and the welcome page.</summary>
    public static Image AppIcon(double size)
    {
        using var file = Application.GetResourceStream(new Uri("/VisionaryRouter.Desktop;component/app.ico", UriKind.Relative)).Stream;
        var frames = System.Windows.Media.Imaging.BitmapDecoder.Create(file, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
        var icon = new Image { Source = frames.OrderBy(f => f.PixelWidth).FirstOrDefault(f => f.PixelWidth >= size * 2) ?? frames.MaxBy(f => f.PixelWidth), Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        return icon;
    }

    /// <summary>A few side-by-side choices. <paramref name="changed"/> fires on a user click only.</summary>
    /// <param name="stretch">Share the whole width equally instead of fitting the labels.</param>
    public static (FrameworkElement Element, RadioButton[] Options) Segments(string[] labels, int selected, Action<int> changed, bool stretch = false)
    {
        Panel row = stretch ? new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 } : new StackPanel { Orientation = Orientation.Horizontal };
        var group = Guid.NewGuid().ToString("N");
        var options = new RadioButton[labels.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var option = new RadioButton { Content = labels[i], Style = S("Segment"), GroupName = group, IsChecked = i == selected };
            if (stretch) option.Padding = new Thickness(0);
            option.Click += (_, _) => changed(index);
            options[i] = option;
            row.Children.Add(option);
        }
        var frame = new Border
        {
            Background = B("Bg"), BorderBrush = B("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(2), Child = row, HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left
        };
        return (frame, options);
    }

    /// <summary>Adds a small light to a segment, after its label: filled when live, a ring when remembered.</summary>
    public static void AddLight(RadioButton option, string brush, string meaning, bool live)
    {
        var label = (string)option.Content;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var compact = option.FontSize < 12;
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        // The ring keeps the light visible against the blue of the selected segment.
        row.Children.Add(new Ellipse { Width = compact ? 8 : 9, Height = compact ? 8 : 9, Fill = live ? B(brush) : Brushes.Transparent, Stroke = B(live ? "Bg" : brush), StrokeThickness = live ? 1 : 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(compact ? 3 : 5, 1, 0, 0) });
        option.Content = row;
        option.ToolTip = $"{label}: {meaning}";
        System.Windows.Automation.AutomationProperties.SetName(option, $"{label}, {meaning}");
    }

    static Brush StateBrush(Device device) => B(!device.Enabled ? "Faint" : device.OnlineState switch { "Online" => "Good", "Offline" => "Bad", _ => "Faint" });

    /// <summary>What a decoder is playing: the reported source, else what this router last sent it.</summary>
    static (string Text, bool Known) Showing(Device device)
    {
        var following = device.CurrentSourceName ?? (string.IsNullOrWhiteSpace(device.CurrentEncoderIp) ? null : device.CurrentEncoderIp);
        if (following != null) return (following, true);
        // A decoder that is unreachable reports nothing; fall back to what this router last sent it.
        return device.AssignedSourceName is null ? ("No source", false) : (device.AssignedSourceName + " (not confirmed)", false);
    }

    static string Details(Device device) =>
        $"{device.Name}\n{(string.IsNullOrEmpty(device.OnlineState) ? "Unknown" : device.OnlineState)} · {device.IpAddress}" +
        (string.IsNullOrWhiteSpace(device.Model) ? "" : $" · {device.Model}") +
        (device.IsDecoder ? $"\nShowing: {Showing(device).Text}" : "") +
        (device.HasNoSignal ? "\nNo video signal on its input. Check that the source is on and plugged in, or try another input." : "") +
        "\nDrag to rearrange.";

    static Border CheckBadge(double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = B("Accent"),
        Child = new Viewbox { Margin = new Thickness(size * 0.18), Child = new Path { Data = Geometry.Parse("M 2,7 L 6,11 L 13,3"), Stroke = Brushes.White, StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } }
    };

    /// <summary>
    /// One device as a compact two-line card that is a single button. The stripe carries the
    /// source colour: an encoder's own, or for a decoder the colour of the source it is showing.
    /// The IP address and model are in the tooltip, to keep the card small.
    /// </summary>
    /// <remarks>
    /// Two separate signs: the source's colour over the whole card means it is part of a route
    /// that is up, and a white outline with a tick means it is picked for the next one.
    /// </remarks>
    /// <param name="roomy">Larger, for a system small enough that its cards would look lost in the window.</param>
    public static Button DeviceTile(Device device, bool selected, bool routed, bool roomy, Action click, UIElement? extra = null)
    {
        var encoder = device.IsEncoder;
        var colour = SourceColour(encoder ? device.ColorIndex : device.RoutedSourceColorIndex);
        var body = new StackPanel { Margin = roomy ? new Thickness(13, 12, 12, 13) : new Thickness(9, 6, 8, 7) };

        var top = new DockPanel();
        if (selected)
        {
            var badge = CheckBadge(roomy ? 19 : 16);
            badge.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(badge, Dock.Right);
            top.Children.Add(badge);
        }
        if (!device.IsOnline || device.HasNoSignal)
        {
            var word = device.HasNoSignal ? Text("No signal", roomy ? 12 : 11, "Warn")
                : Text(string.IsNullOrEmpty(device.OnlineState) ? "Unknown" : device.OnlineState, roomy ? 12 : 11, device.IsOffline ? "Bad" : "Faint");
            word.VerticalAlignment = VerticalAlignment.Center;
            word.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(word, Dock.Right);
            top.Children.Add(word);
        }
        var dot = new Ellipse { Width = 7, Height = 7, Fill = StateBrush(device), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0) };
        DockPanel.SetDock(dot, Dock.Left);
        top.Children.Add(dot);
        var name = Text(device.Name, roomy ? 15.5 : 13, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (device.IsOffline) name.Opacity = 0.75;
        top.Children.Add(name);
        body.Children.Add(top);

        if (!encoder)
        {
            var (text, known) = Showing(device);
            var showing = new DockPanel { Margin = new Thickness(0, roomy ? 8 : 3, 0, 0) };
            var swatch = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = SourceColour(device.RoutedSourceColorIndex), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0) };
            DockPanel.SetDock(swatch, Dock.Left);
            showing.Children.Add(swatch);
            var label = Text(text, roomy ? 13 : 11.5, known ? "Muted" : "Faint");
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            showing.Children.Add(label);
            body.Children.Add(showing);
        }
        if (extra != null) body.Children.Add(extra);

        var edge = selected || routed ? 2 : 1;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4 + edge) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Background = colour,
            CornerRadius = new CornerRadius(5, 0, 0, 5), Margin = new Thickness(edge, edge, 0, edge)
        });
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);

        var tile = new Button { Style = S("Tile"), Content = grid, ToolTip = Details(device) };
        tile.BorderThickness = new Thickness(edge);
        if (routed) { tile.Background = Tint(colour); tile.BorderBrush = colour; }
        else if (selected) tile.Background = B("Raised");
        if (selected) tile.BorderBrush = B("Text");
        tile.Click += (_, _) => click();
        return tile;
    }

    /// <summary>A one-click preset: its name, what it routes, and the source colour down the edge.</summary>
    public static Button PresetButton(string name, string detail, Brush stripe, bool live, Action click)
    {
        var words = new StackPanel { Margin = new Thickness(9, 5, 10, 6) };
        var top = new DockPanel();
        if (live)
        {
            var word = Text("Live", 11, "Good", bold: true);
            word.VerticalAlignment = VerticalAlignment.Center;
            word.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(word, Dock.Right);
            top.Children.Add(word);
        }
        var title = Text(name, 13, bold: true);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        top.Children.Add(title);
        words.Children.Add(top);
        var line = Text(detail, 11, "Muted");
        line.TextWrapping = TextWrapping.NoWrap;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(line);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border { Background = stripe, CornerRadius = new CornerRadius(5, 0, 0, 5), Margin = new Thickness(1, 1, 0, 1) });
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);

        var button = new Button { Style = S("Tile"), Content = grid, MinWidth = 120, MaxWidth = 240, Margin = new Thickness(0, 0, 6, 6) };
        if (live) { button.Background = Tint(stripe); button.BorderBrush = stripe; }
        System.Windows.Automation.AutomationProperties.SetName(button, $"Preset {name}: {detail}{(live ? ", live" : "")}");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Sizes the tiles in a wrap panel so they fill its width in equal columns.</summary>
    public static void FitTiles(Panel panel, double available, double preferred, double gap = 6)
    {
        if (available <= 0) return;
        var columns = Math.Max(1, (int)((available + gap) / (preferred + gap)));
        var width = Math.Floor((available - 2 - gap * (columns - 1)) / columns);
        var index = 0;
        foreach (var tile in panel.Children.OfType<Button>())
        {
            tile.Width = Math.Max(60, width);
            tile.Margin = new Thickness(0, 0, (index + 1) % columns == 0 ? 0 : gap, gap);
            index++;
        }
    }

    // ----- Dialogs ---------------------------------------------------------------------------

    /// <summary>A themed dialog: heading, body, and a right-aligned row of buttons.</summary>
    public static (Window Window, StackPanel Body, StackPanel Footer) Dialog(Window? owner, string title, double width = 400)
    {
        var window = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, MaxHeight = 720, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, WindowStartupLocation = owner is { IsLoaded: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
        };
        if (owner is { IsLoaded: true }) window.Owner = owner;
        Prepare(window);

        var body = new StackPanel();
        var heading = Text(title, 16, bold: true);
        heading.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(heading);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };

        var layout = new DockPanel { Margin = new Thickness(18) };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) });
        window.Content = layout;
        return (window, body, footer);
    }

    public static Button FooterButton(StackPanel footer, string text, Action click, string? style = null)
    {
        var button = Button(text, click, style);
        button.MinWidth = 80;
        button.Margin = new Thickness(8, 0, 0, 0);
        footer.Children.Add(button);
        return button;
    }

    public static void ShowModal(Window window)
    {
        if (DialogHook != null) DialogHook(window);
        else window.ShowDialog();
    }

    /// <summary>A plain message. <paramref name="tone"/> is "Good", "Bad", "Warn" or "Accent".</summary>
    public static void Notice(Window? owner, string title, string message, string tone = "Accent")
    {
        var (window, body, footer) = Dialog(owner, title);
        var text = Text(message, 13);
        text.LineHeight = 19;
        body.Children.Add(new Border
        {
            BorderBrush = B(tone), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 2, 0, 2), Child = text
        });
        var ok = FooterButton(footer, "OK", window.Close, "Primary");
        ok.IsDefault = true;
        ok.IsCancel = true;
        ShowModal(window);
    }

    /// <summary>Asks before something that changes hardware or deletes saved data.</summary>
    public static bool Confirm(Window? owner, string title, string message, string action, bool danger = false)
    {
        var (window, body, footer) = Dialog(owner, title);
        var text = Text(message, 13);
        text.LineHeight = 19;
        body.Children.Add(text);
        var confirmed = false;
        var cancel = FooterButton(footer, "Cancel", window.Close);
        cancel.IsCancel = true;
        FooterButton(footer, action, () => { confirmed = true; window.Close(); }, danger ? "Danger" : "Primary");
        ShowModal(window);
        return confirmed;
    }
}
