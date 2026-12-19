using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VisionaryRouter.Desktop;

/// <summary>
/// The main window: a top bar with four pages (Route, Devices, Presets, Settings).
/// This file holds the shell and the pieces every page shares. Each page is in its own
/// RouterWindow.*.cs file, and RouterWindow.Engine.cs talks to the routing engine over HTTP.
/// </summary>
public sealed partial class RouterWindow : Window
{
    const int PageSize = 12;
    static readonly Thickness PageMargin = new(14, 10, 14, 12);

    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };

    // What the engine last reported, and what is picked on the Route page.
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
    FrameworkElement routing = null!, welcome = null!;
    TextBox welcomeSubnet = null!;
    readonly DockPanel finder = new();

    /// <summary>The Route page's size, which decides how large its cards can be.</summary>
    Size routeSize;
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
    Button? clearSelection, selectAll, checkInputs;

    /// <summary>Encoders are on borrowed inputs. Closing now would stop the engine before it puts them back.</summary>
    bool checkingInputs;

    public RouterWindow() : this(null) { }

    /// <param name="handler">A stand-in for the engine, used by the offline preview. Null talks to the real engine.</param>
    internal RouterWindow(HttpMessageHandler? handler)
    {
        this.handler = handler;
        http = NewClient(null);
        Ui.Prepare(this);
        Title = "RouteDeck";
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
        PreviewKeyDown += (_, e) =>
        {
            if (drag is not { } d || e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            DragCancel();
            d.Item.ReleaseMouseCapture();
        };
        Closing += (_, e) =>
        {
            if (!checkingInputs) return;
            e.Cancel = true;
            Ui.Notice(this, "Still checking inputs", "Wait a few seconds until the sources are back on their own inputs, then close the app.", "Warn");
        };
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

        var icon = Ui.AppIcon(20);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(icon, Dock.Left);
        layout.Children.Add(icon);
        var title = Ui.Text("RouteDeck", 14, bold: true);
        SizeChanged += (_, e) => title.Visibility = e.NewSize.Width < 780 ? Visibility.Collapsed : Visibility.Visible;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 14, 0);
        title.TextWrapping = TextWrapping.NoWrap;
        DockPanel.SetDock(title, Dock.Left);
        layout.Children.Add(title);

        var pill = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        connection.TextWrapping = TextWrapping.NoWrap;
        pill.Children.Add(connectionDot);
        pill.Children.Add(connection);
        DockPanel.SetDock(pill, Dock.Right);
        layout.Children.Add(pill);

        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, label) in new[] { ("route", "Route"), ("devices", "Devices"), ("presets", "Presets"), ("settings", "Settings") })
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

    /// <summary>Shows one of the pages: "route", "devices", "presets" or "settings".</summary>
    internal async Task Navigate(string name)
    {
        pageRefresh = null;
        tabs[name].IsChecked = true;
        if (needsSignIn && name != "route")
        {
            host.Content = new SignInPage(() => Reconnect());
            return;
        }
        try
        {
            host.Content = name switch
            {
                "devices" => BuildDevicesPage(),
                "presets" => BuildPresetsPage(),
                "settings" => await BuildSettingsPage(),
                _ => routePage
            };
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            needsSignIn = true;
            connected = false;
            Render();
            host.Content = new SignInPage(() => Reconnect());
        }
        catch (Exception e)
        {
            var message = Ui.Text("This page could not be loaded: " + e.Message, 15, "Bad");
            message.Margin = new Thickness(24);
            host.Content = message;
        }
    }

    string CurrentPage => tabs.First(tab => tab.Value.IsChecked == true).Key;

    /// <summary>What a page shows instead of its content until someone signs in to the engine.</summary>
    sealed class SignInPage : StackPanel
    {
        public SignInPage(Func<Task> signIn)
        {
            Margin = PageMargin;
            Children.Add(PageHeader("Sign in", "This routing engine is protected by an administrator password."));
            var button = Ui.Button("Sign in", async () => await signIn(), "Primary");
            button.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(button);
        }
    }

    void UpdateConnection()
    {
        if (needsSignIn)
        {
            connectionDot.Fill = Ui.B("Warn");
            connection.Text = "Sign in needed";
            connection.ToolTip = "The routing engine on this PC is running and wants its administrator password";
            return;
        }
        var online = devices.Count(d => d.Enabled && d.IsOnline);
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

    // ----- Page furniture --------------------------------------------------------------------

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
