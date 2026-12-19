using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VisionaryRouter.Desktop;

// Drives the real window, off screen, through making, pressing, editing and deleting presets.
//
// By default the engine is FakeEngine. With the environment variable VISIONARY_TEST_SIMULATOR
// set, it uses the engine running on this PC instead, and really routes: it refuses to start
// unless every saved device is on a loopback address, which only the simulator uses.
static class PresetChecks
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static Button? ButtonNamed(DependencyObject root, string text) => Preview.FindAll<Button>(root).FirstOrDefault(b => b.Content as string == text);
    static string TextOf(DependencyObject root) => string.Join(" | ", Preview.FindAll<TextBlock>(root).Where(t => t.IsVisible).Select(t => t.Text).Where(t => t.Length > 0));

    static async Task<bool> Until(Func<bool> done, int seconds = 20)
    {
        for (var i = 0; i < seconds * 20 && !done(); i++) await Task.Delay(50);
        await Preview.Settle();
        return done();
    }

    public static async Task<int> Run()
    {
        var real = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VISIONARY_TEST_SIMULATOR"));

        // Dialogs are modal, as for a person; the script plays the person.
        Func<Window, Task> person = _ => Task.CompletedTask;
        Ui.DialogHook = dialog =>
        {
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = -30000;
            dialog.ShowActivated = false;
            var open = true;
            dialog.Closed += (_, _) => open = false;
            dialog.Loaded += async (_, _) =>
            {
                await Preview.Settle();
                try { await person(dialog); }
                catch (Exception e) { Check(false, "dialog script: " + e.Message); }
                if (open) dialog.Close();
            };
            dialog.ShowDialog();
        };

        var window = new RouterWindow(real ? null : new FakeEngine { Remembers = true });
        await Preview.Show(window);
        bool Idle() => Preview.Get<bool>(window, "connected") && !Preview.Get<bool>(window, "busy");
        if (!await Until(Idle)) { Console.WriteLine("FAIL the engine did not answer"); return 1; }
        List<Device> Devices() => Preview.Get<List<Device>>(window, "devices");
        if (real && Devices().Any(d => !d.IpAddress.StartsWith("127."))) { Console.WriteLine("FAIL a saved device is not simulated; nothing was sent"); return 1; }

        var selected = Preview.Get<HashSet<Guid>>(window, "selected");
        var status = Preview.Get<TextBlock>(window, "status");
        var bar = Preview.Get<WrapPanel>(window, "presetBar");
        var sources = Devices().Where(d => d.IsEncoder && d.IsOnline).Take(2).ToList();
        var screens = Devices().Where(d => d.IsDecoder && d.IsOnline).Take(2).ToList();
        Button? Quick(string name) => bar.Children.OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b).StartsWith($"Preset {name}:"));
        bool SaysLive(string name) => Quick(name) is { } button && AutomationProperties.GetName(button).EndsWith(", live");
        bool Shows(Device screen, Device from) => Devices().Single(d => d.Id == screen.Id).CurrentEncoderIp == from.IpAddress;

        Check(ButtonNamed(window, "Deck mode") == null, "there is no Deck mode");
        if (!real) Check(TextOf(bar).Contains("A preset is a one-click button"), "with no presets the Route page says how to make one");

        // From what is picked on the Route page, without typing a name.
        Preview.Set(window, "source", (Guid?)sources[0].Id);
        foreach (var screen in screens) selected.Add(screen.Id);
        Preview.Call(window, "Render");
        await Preview.Settle();
        person = async dialog =>
        {
            var ticked = Preview.FindAll<CheckBox>(dialog).Where(b => b.IsChecked == true).Select(b => b.Content as string).ToList();
            Check((Preview.Find<ListBox>(dialog)!.SelectedItem as Device)?.Id == sources[0].Id && ticked.SequenceEqual(screens.Select(s => s.Name)), "New preset starts with the source and destinations that are picked");
            Click(ButtonNamed(dialog, "Save")!);
            await Until(() => !dialog.IsVisible);
        };
        Click(ButtonNamed(window, "+ New preset")!);
        var first = $"{sources[0].Name} to {screens[0].Name}, {screens[1].Name}";
        Check(await Until(() => Quick(first) != null), "saving adds a button, named after its devices");
        Click(ButtonNamed(window, "Clear")!);

        // From nothing, choosing both in the dialog.
        person = async dialog =>
        {
            Click(ButtonNamed(dialog, "Save")!);
            Check(await Until(() => TextOf(dialog).Contains("Pick the source")) && dialog.IsVisible, "saving without a source says so");
            var list = Preview.Find<ListBox>(dialog)!;
            list.SelectedItem = list.Items.Cast<Device>().Single(d => d.Id == sources[1].Id);
            Click(ButtonNamed(dialog, "Save")!);
            Check(await Until(() => TextOf(dialog).Contains("at least one destination")) && dialog.IsVisible, "saving without a destination says so");
            foreach (var box in Preview.FindAll<CheckBox>(dialog).Where(b => screens.Any(s => s.Name == b.Content as string))) box.IsChecked = true;
            Preview.FindAll<TextBox>(dialog).First().Text = "Second";
            Click(ButtonNamed(dialog, "Save")!);
            await Until(() => !dialog.IsVisible);
        };
        Click(ButtonNamed(window, "+ New preset")!);
        Check(await Until(() => Quick("Second") is { IsEnabled: true }), "a preset can also be made with nothing picked");

        // Pressing them.
        Click(Quick(first)!);
        Check(await Until(() => Idle() && status.Text.StartsWith($"{first}: {sources[0].Name} routed to 2 destinations")), "one press routes it and reports the result");
        if (real) Check(await Until(() => screens.All(s => Shows(s, sources[0])) && SaysLive(first)), "both screens follow the first source, and the button says Live");
        // A second preset with the same routes: only the one that was pressed may say Live.
        person = async dialog =>
        {
            var list = Preview.Find<ListBox>(dialog)!;
            list.SelectedItem = list.Items.Cast<Device>().Single(d => d.Id == sources[0].Id);
            foreach (var box in Preview.FindAll<CheckBox>(dialog).Where(b => screens.Any(s => s.Name == b.Content as string))) box.IsChecked = true;
            Preview.FindAll<TextBox>(dialog).First().Text = "Twin";
            Click(ButtonNamed(dialog, "Save")!);
            await Until(() => !dialog.IsVisible);
        };
        Click(ButtonNamed(window, "+ New preset")!);
        Check(await Until(() => Quick("Twin") != null && SaysLive(first) && !SaysLive("Twin")), "only the preset that was pressed is marked, not another with the same routes");
        Preview.Capture(window, "16-presets-on-route");

        // Dragging, with the same steps the mouse handlers take.
        string Order() => string.Join(", ", bar.Children.OfType<Button>().Where(b => b.Tag is Guid).Select(b => AutomationProperties.GetName(b)["Preset ".Length..].Split(':')[0]).Where(n => n == first || n is "Second" or "Twin"));
        Check(Order() == $"{first}, Second, Twin", "presets start in the order they were made");
        Point Middle(Button card, Panel panel, double across = 0.5) => card.TranslatePoint(new Point(card.ActualWidth * across, card.ActualHeight / 2), panel);
        Func<List<Guid>, Task> savePresets = order => (Task)window.GetType().GetMethod("SavePresetOrder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [order])!;
        string Stored() => string.Join(", ", Preview.Get<List<Preset>>(window, "presets").Select(p => p.Name).Where(n => n == first || n is "Second" or "Twin"));
        var twin = Quick("Twin")!;
        window.DragStart(twin, bar, Middle(twin, bar), savePresets);
        window.DragTo(Middle(Quick(first)!, bar, 0.25));
        await Preview.Settle();
        Check(Order() == $"Twin, {first}, Second" && Stored() == $"{first}, Second, Twin", "while dragging, the others make room at once and nothing is saved yet");
        Check(twin.RenderTransform is System.Windows.Media.TranslateTransform && bar.Children.Contains(twin), "the dragged one follows the pointer");
        window.DragCancel();
        await Preview.Settle();
        Check(Order() == $"{first}, Second, Twin", "giving up the drag puts everything back");
        twin = Quick("Twin")!;
        window.DragStart(twin, bar, Middle(twin, bar), savePresets);
        window.DragTo(Middle(Quick(first)!, bar, 0.25));
        await window.DragEnd();
        Check(await Until(() => Idle() && Order() == $"Twin, {first}, Second" && Stored() == Order()), "letting go saves the new order");

        // Cards: sources are in a column and destinations in rows of equal width.
        foreach (var (name, type) in new[] { ("sources", "Encoder"), ("destinations", "Decoder") })
        {
            var panel = Preview.Get<Panel>(window, name);
            List<Guid> Shown() => panel.Children.OfType<Button>().Select(b => (Guid)b.Tag).ToList();
            var was = Shown();
            Func<List<Guid>, Task> save = order => (Task)window.GetType().GetMethod("SaveDeviceOrder", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [type, order])!;
            var card = panel.Children.OfType<Button>().First();
            var next = panel.Children.OfType<Button>().ElementAt(1);
            window.DragStart(card, panel, Middle(card, panel), save);
            window.DragTo(next.TranslatePoint(new Point(next.ActualWidth * 0.8, next.ActualHeight * 0.8), panel));
            await Preview.Settle();
            List<Guid> swapped = [was[1], was[0], .. was.Skip(2)];
            Check(Shown().SequenceEqual(swapped), $"dragging the first of the {name} past the second moves it live");
            if (real)
            {
                await window.DragEnd();
                Check(await Until(() => Idle() && Shown().SequenceEqual(swapped) && Devices().Where(d => d.Type == type && d.Enabled).OrderBy(d => d.SortOrder).Select(d => d.Id).SequenceEqual(swapped)), $"the order of the {name} is saved");
            }
            else window.DragCancel();
            await Preview.Settle();
        }
        Click(Quick("Second")!);
        Check(await Until(() => Idle() && status.Text.StartsWith($"Second: {sources[1].Name} routed to 2 destinations")), "the other button routes the second source");
        if (real) Check(await Until(() => screens.All(s => Shows(s, sources[1])) && SaysLive("Second") && !SaysLive(first)), "both screens switched, and Live moved to the other button");

        // The Presets page: edit, then delete.
        await window.Navigate("presets");
        await Preview.Settle();
        var rows = Preview.Find<ListBox>(window)!;
        object? Row(string name) => rows.Items.Cast<object>().FirstOrDefault(r => r.ToString()!.StartsWith(name));
        Check(Row(first) != null && Row("Second") != null, "the Presets page lists both");
        rows.SelectedItem = Row("Twin");
        await Preview.Settle();
        Check(ButtonNamed(window, "Move up")!.IsEnabled == (rows.SelectedIndex > 0) && ButtonNamed(window, "Move down")!.IsEnabled, "Move up is off only for the first preset");
        Click(ButtonNamed(window, "Move down")!);
        Check(await Until(() => Idle() && Order() == $"{first}, Twin, Second") && rows.SelectedItem?.ToString()!.StartsWith("Twin") == true, "Move down moves it and keeps it selected");
        person = async dialog =>
        {
            Preview.FindAll<CheckBox>(dialog).Single(b => b.Content as string == screens[1].Name).IsChecked = false;
            var list = Preview.Find<ListBox>(dialog)!;
            list.SelectedItem = list.Items.Cast<Device>().Single(d => d.Id == sources[0].Id);
            Click(ButtonNamed(dialog, "Save")!);
            await Until(() => !dialog.IsVisible);
        };
        rows.SelectedItem = Row("Second");
        await Preview.Settle();
        Click(ButtonNamed(window, "Edit")!);
        Check(await Until(() => Row("Second")?.ToString() is { } text && text.Contains($"{sources[0].Name} to {screens[0].Name}") && !text.Contains(screens[1].Name)), "editing changes its source and destinations");
        rows.SelectedItem = Row("Second");
        await Preview.Settle();
        Click(ButtonNamed(window, "Route now")!);
        Check(await Until(() => Idle() && status.IsVisible && status.Text.StartsWith($"Second: {sources[0].Name} routed to")), "Route now uses the edited preset and returns to the Route page");
        if (real) Check(await Until(() => Shows(screens[0], sources[0]) && Shows(screens[1], sources[1])), "only the screen left in the preset was switched");

        person = async dialog =>
        {
            Click(ButtonNamed(dialog, "Delete")!);
            await Until(() => !dialog.IsVisible);
        };
        await window.Navigate("presets");
        await Preview.Settle();
        rows = Preview.Find<ListBox>(window)!;
        foreach (var name in new[] { first, "Second", "Twin" })
        {
            rows.SelectedItem = Row(name);
            await Preview.Settle();
            Click(ButtonNamed(window, "Delete")!);
            Check(await Until(() => Idle() && Row(name) == null && Quick(name) == null), $"deleting “{name}” removes its button");
        }

        window.Close();
        Console.WriteLine(failures == 0 ? "ALL PRESET CHECKS PASSED" : $"{failures} PRESET CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
