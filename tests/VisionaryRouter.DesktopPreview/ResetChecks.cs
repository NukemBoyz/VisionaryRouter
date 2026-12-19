using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using VisionaryRouter.Desktop;

// Drives the real window and a real engine it starts itself through setting a password,
// clearing it, and starting from scratch. This wipes the engine's data, so it needs
//   - a "server" folder beside this program holding the packaged engine, and
//   - Router__DataDirectory set to a folder under the temp folder,
// and stops before changing anything when the engine reports any other database.
static class ResetChecks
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

    static async Task<bool> Until(Func<bool> done, int seconds = 25)
    {
        for (var i = 0; i < seconds * 20 && !done(); i++) await Task.Delay(50);
        await Preview.Settle();
        return done();
    }

    public static async Task<int> Run()
    {
        var folder = Path.GetFullPath(Environment.GetEnvironmentVariable("Router__DataDirectory") ?? "");
        if (!folder.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("FAIL the data folder is not a temporary one; nothing was changed"); return 1; }

        const string Password = "a test password";
        var seen = new List<string>();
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
                seen.Add(TextOf(dialog));
                if (Preview.Find<PasswordBox>(dialog) is { } box) box.Password = Password;
                foreach (var answer in new[] { "Sign in", "Restart", "Clear password", "Clear everything", "OK" })
                    if (open && ButtonNamed(dialog, answer) is { } button) { Click(button); break; }
                if (dialog.Title == "Sign in") await Until(() => !open);
                if (open) dialog.Close();
            };
            dialog.ShowDialog();
        };

        var window = new RouterWindow();
        await Preview.Show(window);
        try
        {
            bool Idle() => Preview.Get<bool>(window, "connected") && !Preview.Get<bool>(window, "busy");
            if (!await Until(Idle, 40)) { Console.WriteLine("FAIL the window did not start its engine"); return 1; }
            using var http = new HttpClient { BaseAddress = new Uri("http://localhost:8088") };
            var database = (await http.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/system/status")).GetProperty("databasePath").GetString()!;
            if (!Path.GetFullPath(database).StartsWith(folder, StringComparison.OrdinalIgnoreCase)) { Console.WriteLine($"FAIL the engine uses {database}; nothing was changed"); return 1; }

            // Addresses nothing answers on: this is about saved data, not routing.
            async Task<Guid> Add(string name, string type, string ip) =>
                (await (await http.PostAsJsonAsync("/api/devices", new { name, type, ipAddress = ip })).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
            var encoder = await Add("Source", "Encoder", "127.0.0.201");
            var decoder = await Add("Screen", "Decoder", "127.0.0.202");
            await http.PostAsJsonAsync("/api/presets", new { name = "Show", routes = new[] { new { encoderId = encoder, decoderId = decoder } } });
            List<Device> Devices() => Preview.Get<List<Device>>(window, "devices");
            List<Preset> Presets() => Preview.Get<List<Preset>>(window, "presets");
            Check(await Until(() => Devices().Count == 2 && Presets().Count == 1), "two devices and a preset are saved");

            // Set a password, and restart to apply it.
            await window.Navigate("settings");
            await Preview.Settle();
            Check(ButtonNamed(window, "Clear password") == null, "with no password there is nothing to clear");
            Preview.FindAll<PasswordBox>(window).Single().Password = Password;
            Click(ButtonNamed(window, "Save network settings")!);
            Check(await Until(() => Idle() && ButtonNamed(window, "Clear password") != null), "after saving a password it can be cleared");
            seen.Clear();
            Click(ButtonNamed(window, "Restart engine")!);
            Check(await Until(() => Idle() && seen.Any(s => s.Contains("Administrator password"))), "after a restart the app asks for it");

            // Clear it.
            Check(await Until(() => ButtonNamed(window, "Clear password") != null), "the Settings page comes back by itself");
            seen.Clear();
            Click(ButtonNamed(window, "Clear password")!);
            Check(await Until(() => Idle() && seen.Any(s => s.Contains("Password cleared"))), "Clear password asks, restarts the engine and reports it is done");
            Check(!seen.Any(s => s.Contains("Administrator password |")) && (await http.GetAsync("/api/devices")).IsSuccessStatusCode, "the engine no longer wants a password");
            Check(Devices().Count == 2 && Presets().Count == 1, "devices and presets are still there");

            // Start from scratch.
            await window.Navigate("settings");
            await Preview.Settle();
            seen.Clear();
            Click(ButtonNamed(window, "Clear everything")!);
            Check(await Until(() => Idle() && seen.Any(s => s.Contains("Everything is cleared"))), "Clear everything asks, restarts the engine and reports it is done");
            Check(seen[0].Contains("2 devices") && seen[0].Contains("1 preset"), "the question says what will go");
            Check(await Until(() => Devices().Count == 0 && Presets().Count == 0), "no devices or presets are left");
            Check(Directory.GetFiles(folder, "router-backup-*.db").Length == 1, "a backup copy was kept");
            Check((await http.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/devices")).GetArrayLength() == 0, "they are gone after the restart too");
        }
        finally { window.Close(); }
        Console.WriteLine(failures == 0 ? "ALL RESET CHECKS PASSED" : $"{failures} RESET CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
