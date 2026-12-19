using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VisionaryRouter.Desktop;

// Live click-through: drives the real window against the routing engine already running on
// this PC (start the desktop app first). It presses the same buttons a person would, off
// screen, and saves what each page looked like.
//
// It changes nothing that is saved.
// What it sends to devices: one "test connection" query to the first saved device.
// It never routes, clears a route, switches an input, or edits or removes a device.
static class Live
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    static Button? ButtonNamed(DependencyObject root, string text) =>
        Preview.FindAll<Button>(root).FirstOrDefault(b => b.Content as string == text);

    static async Task<bool> Until(Func<bool> done, int seconds = 10)
    {
        for (var i = 0; i < seconds * 10 && !done(); i++) await Task.Delay(100);
        await Preview.Settle();
        return done();
    }

    static string TextOf(Window dialog) => string.Join(" | ", Preview.FindAll<TextBlock>(dialog).Select(t => t.Text).Where(t => t.Length > 0));

    public static async Task<int> Run(string output)
    {
        var dialogs = new List<Window>();
        Ui.DialogHook = dialogs.Add;
        async Task<string> TakeDialog(string name)
        {
            if (dialogs.Count == 0) return "";
            var dialog = dialogs[0];
            dialogs.Clear();
            await Preview.Show(dialog);
            Preview.Capture(dialog, name);
            var text = TextOf(dialog);
            dialog.Close();
            return text;
        }

        var window = new RouterWindow();
        await Preview.Show(window);
        Check(await Until(() => Preview.Get<bool>(window, "connected")), "connects to the running engine");
        var devices = Preview.Get<List<Device>>(window, "devices");
        Console.WriteLine($"     engine reports {devices.Count} devices: " + string.Join(", ", devices.Select(d => $"{d.Name} ({d.Type}, {d.OnlineState})")));
        Preview.Capture(window, "live-01-route");

        // Route page: pick a source and two destinations by clicking the cards.
        var sources = Preview.Get<StackPanel>(window, "sources");
        var destinations = Preview.Get<WrapPanel>(window, "destinations");
        var selected = Preview.Get<HashSet<Guid>>(window, "selected");
        var route = Preview.Get<Button>(window, "route");
        Check(sources.Children.OfType<Button>().Count() == devices.Count(d => d.Enabled && d.Type == "Encoder"), "every enabled encoder has a source card");
        Check(destinations.Children.OfType<Button>().Count() == devices.Count(d => d.Enabled && d.Type == "Decoder"), "every enabled decoder has a destination card");
        Click(sources.Children.OfType<Button>().First());
        Click(destinations.Children.OfType<Button>().First());
        Click(destinations.Children.OfType<Button>().Last());
        await Preview.Settle();
        Check(Preview.Get<Guid?>(window, "source") != null && selected.Count == 2, "clicking cards selects one source and two destinations");
        Check(route.IsEnabled && (route.Content as string)!.Contains("2 destinations"), "Route button is enabled and says 2 destinations");
        Preview.Capture(window, "live-02-route-selected");

        Click(ButtonNamed(window, "Clear")!);
        await Preview.Settle();
        Check(selected.Count == 0 && Preview.Get<Guid?>(window, "source") == null && !route.IsEnabled, "Clear unpicks everything and disables Route");

        // Search.
        var search = Preview.FindAll<TextBox>(window).First();
        var lastDecoder = devices.Last(d => d.Enabled && d.Type == "Decoder");
        search.Text = lastDecoder.Name;
        await Preview.Settle();
        Check(destinations.Children.OfType<Button>().Count() == devices.Count(d => d.Enabled && d.Type == "Decoder" && d.Name.Contains(lastDecoder.Name)), $"search for “{lastDecoder.Name}” narrows the destinations");
        search.Text = "";

        // Devices page.
        await window.Navigate("devices");
        await Preview.Settle();
        var table = Preview.FindAll<DataGrid>(window).First();
        Check(table.Items.Count == devices.Count, "Devices table lists every device");
        Check(!ButtonNamed(window, "Edit")!.IsEnabled, "row actions are disabled until a row is selected");
        table.SelectedIndex = 0;
        await Preview.Settle();
        Check(ButtonNamed(window, "Edit")!.IsEnabled, "selecting a row enables its actions");
        Preview.Capture(window, "live-05-devices");
        var subnet = Preview.FindAll<TextBox>(window).First(t => (t.Tag as string ?? "").Contains("/24"));
        Check(subnet.Text.EndsWith(".0/24"), $"scan box is pre-filled with this PC's subnet ({subnet.Text})");
        Click(ButtonNamed(window, "Edit")!);
        var editText = await TakeDialog("live-06-edit-device");
        Check(editText.Contains("Edit device"), "Edit opens the device dialog (closed without saving)");
        Click(ButtonNamed(window, "Test connection")!);
        Check(await Until(() => dialogs.Count > 0, 15), "Test connection comes back with an answer");
        Console.WriteLine("     " + await TakeDialog("live-07-test-connection"));
        await Until(() => !Preview.Get<bool>(window, "busy"));

        // Presets. Making and pressing them is in PresetChecks.
        await window.Navigate("presets");
        await Preview.Settle();
        Check(ButtonNamed(window, "New preset") != null && !ButtonNamed(window, "Edit")!.IsEnabled, "the Presets page opens");
        Preview.Capture(window, "live-08-presets");

        // Settings.
        await window.Navigate("settings");
        await Preview.Settle();
        Check(Preview.FindAll<TextBlock>(window).Any(t => t.Text == "Routing engine") && Preview.FindAll<CheckBox>(window).Any(), "Settings loads engine status and the network adapters");
        Preview.Capture(window, "live-09-settings");

        window.Close();
        Console.WriteLine(failures == 0 ? "ALL LIVE CHECKS PASSED" : $"{failures} LIVE CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
