using System.Windows;
using System.Windows.Controls;
using VisionaryRouter.Desktop;

// Microsoft Store screenshots: the main screens at exactly 1366×768 (the Store's minimum),
// drawn from the same made-up devices as the other renders. Nothing reaches the network.
// Usage: VisionaryRouter.DesktopPreview --store [output folder]
static class StoreShots
{
    const int Width = 1366, Height = 768;

    /// <summary>Grows or shrinks the window until its content is exactly 1366×768.</summary>
    static async Task Fit(Window window)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var content = (FrameworkElement)window.Content;
            window.Width += Width - content.ActualWidth;
            window.Height += Height - content.ActualHeight;
            await Preview.Settle();
        }
    }

    public static async Task Run()
    {
        var engine = new FakeEngine { Store = true };
        var window = new RouterWindow(engine);
        await Preview.Show(window);
        await Fit(window);

        var devices = Preview.Get<List<Device>>(window, "devices");
        var selected = Preview.Get<HashSet<Guid>>(window, "selected");
        Preview.Set(window, "source", (Guid?)devices[0].Id);
        foreach (var d in devices.Where(d => d.IsDecoder).Take(3)) selected.Add(d.Id);
        Preview.Call(window, "Render");
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-1-route");

        Preview.Call(window, "SetStatus", "Lectern PC routed to 3 destinations. All confirmed.", "Good");
        selected.Clear();
        Preview.Call(window, "Render");
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-2-route-confirmed");
        Preview.Call(window, "SetStatus", null, "Muted");

        await window.Navigate("devices");
        await Preview.Settle();
        Preview.Find<DataGrid>(window)!.SelectedIndex = 4;
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-3-devices");

        await window.Navigate("presets");
        await Preview.Settle();
        foreach (var list in Preview.FindAll<ListBox>(window)) list.SelectedIndex = 0;
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-4-presets");

        await window.Navigate("settings");
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-5-settings");
        window.Close();
    }
}
