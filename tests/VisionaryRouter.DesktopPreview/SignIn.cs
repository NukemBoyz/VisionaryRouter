using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VisionaryRouter.Desktop;

// Drives the real window, off screen, through signing in to a password-protected engine:
// cancelled, wrong, right, and a password that changes while the window is open.
//
// By default the engine is FakeEngine, so nothing leaves this process. When the environment
// variable VISIONARY_TEST_PASSWORD is set, it uses the engine already running on this PC
// instead and signs in with that password. It only reads from that engine.
static class SignIn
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

    static async Task<bool> Until(Func<bool> done, int seconds = 10)
    {
        for (var i = 0; i < seconds * 20 && !done(); i++) await Task.Delay(50);
        await Preview.Settle();
        return done();
    }

    public static async Task<int> Run()
    {
        var realPassword = Environment.GetEnvironmentVariable("VISIONARY_TEST_PASSWORD");
        var engine = string.IsNullOrEmpty(realPassword) ? new FakeEngine { Password = "right password" } : null;
        var password = engine?.Password ?? realPassword!;

        // Dialogs really are modal here, as they are for a person; the script plays the person.
        var shown = 0;
        Func<Window, Task> person = _ => Task.CompletedTask;
        Ui.DialogHook = dialog =>
        {
            shown++;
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

        var window = new RouterWindow(engine);
        bool Connected() => Preview.Get<bool>(window, "connected");
        bool Busy() => Preview.Get<bool>(window, "busy");
        string Pill() => Preview.Get<TextBlock>(window, "connection").Text;

        // Closing the box without signing in.
        await Preview.Show(window);
        Check(await Until(() => shown == 1 && Pill() == "Sign in needed"), "opening the app asks for the password, and closing the box leaves \"Sign in needed\"");
        Check(ButtonNamed(window, "Sign in") != null && ButtonNamed(window, "Reconnect") == null, "the Route page offers Sign in");
        Preview.Capture(window, "20-route-sign-in");
        await Task.Delay(3500); // longer than one refresh of the device list
        Check(shown == 1 && Pill() == "Sign in needed", "the box does not keep popping up by itself");
        foreach (var page in new[] { "devices", "presets", "settings" })
        {
            await window.Navigate(page);
            await Preview.Settle();
            Check(ButtonNamed(window, "Sign in") != null && !TextOf(window).Contains("401"), $"the {page} page offers Sign in instead of an error");
        }
        Preview.Capture(window, "21-settings-sign-in");

        // An empty and a wrong password, then giving up.
        person = async dialog =>
        {
            var box = Preview.FindAll<PasswordBox>(dialog).Single();
            Click(ButtonNamed(dialog, "Sign in")!);
            Check(await Until(() => TextOf(dialog).Contains("Enter the password")) && dialog.IsVisible, "an empty password is not accepted");
            box.Password = "not the password";
            Click(ButtonNamed(dialog, "Sign in")!);
            Check(await Until(() => TextOf(dialog).Contains("not right")) && dialog.IsVisible, "a wrong password says so and keeps the box open");
            Check(box.Password == "" && ButtonNamed(dialog, "Sign in")!.IsEnabled, "the box is ready for another try");
            Preview.Capture(dialog, "22-dialog-sign-in-wrong");
            Click(ButtonNamed(dialog, "Cancel")!);
        };
        Click(ButtonNamed(window, "Sign in")!);
        Check(await Until(() => shown == 2 && !Busy()) && Pill() == "Sign in needed" && ButtonNamed(window, "Sign in") != null, "after Cancel the page still offers Sign in");

        // Wrong once, then right, in the same box.
        person = async dialog =>
        {
            var box = Preview.FindAll<PasswordBox>(dialog).Single();
            box.Password = "not the password";
            Click(ButtonNamed(dialog, "Sign in")!);
            await Until(() => TextOf(dialog).Contains("not right"));
            box.Password = password;
            Click(ButtonNamed(dialog, "Sign in")!);
            Check(await Until(() => !dialog.IsVisible), "the right password closes the box");
        };
        Click(ButtonNamed(window, "Sign in")!);
        Check(await Until(() => Connected() && !Busy()), "the app connects after signing in");
        Check(await Until(() => TextOf(window).Contains("Network access")), "the Settings page that was asked for opens by itself");
        await window.Navigate("route");
        await Preview.Settle();
        Check(ButtonNamed(window, "Sign in") == null && Pill() != "Sign in needed", "the Route page is back to normal");

        if (engine != null)
        {
            Check(Preview.Get<List<Device>>(window, "devices").Count == 10, "the devices are listed");
            // The engine restarts with another password while a page is open.
            await window.Navigate("devices");
            var before = shown;
            engine.Password = "changed";
            Check(await Until(() => Pill() == "Sign in needed") && ButtonNamed(window, "Sign in") != null, "a password changed meanwhile brings back Sign in on the open page");
            Check(shown == before, "without a box popping up over someone's work");
            password = "changed";
            person = async dialog =>
            {
                Preview.FindAll<PasswordBox>(dialog).Single().Password = password;
                Click(ButtonNamed(dialog, "Sign in")!);
                await Until(() => !dialog.IsVisible);
            };
            Click(ButtonNamed(window, "Sign in")!);
            Check(await Until(() => Connected() && Preview.Find<DataGrid>(window) is { } table && table.Items.Count == 10), "signing in again returns to the Devices page");
        }

        window.Close();
        Console.WriteLine(failures == 0 ? "ALL SIGN-IN CHECKS PASSED" : $"{failures} SIGN-IN CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
