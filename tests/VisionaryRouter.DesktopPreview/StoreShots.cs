using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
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
        var routeShot = Preview.Snap(window);
        Preview.Save(routeShot, "store-1-route");

        Preview.Call(window, "SetStatus", "Lectern PC routed to 3 destinations. All confirmed.", "Good");
        selected.Clear();
        Preview.Call(window, "Render");
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-2-route-confirmed");
        Preview.Call(window, "SetStatus", null, "Muted");

        // Deck mode, drawn floating over the Route page the way it sits beside other apps.
        Guid? source = devices[1].Id;
        var targets = new HashSet<Guid>(devices.Where(d => d.IsDecoder).Skip(1).Take(2).Select(d => d.Id));
        DeckState State() => new(devices, source, targets, true, false, "");
        var deck = new DeckWindow(State, id => source = id, id => { if (!targets.Add(id)) targets.Remove(id); }, _ => { }, () => Task.CompletedTask);
        await Preview.Show(deck);
        deck.Width = 620; deck.Height = 440; // big enough to show every button without scrolling
        await Preview.Settle();
        var deckShot = Preview.Snap(deck);
        deck.Close();
        Preview.Save(Overlay(routeShot, deckShot), "store-3-deck-mode");

        await window.Navigate("devices");
        await Preview.Settle();
        Preview.Find<DataGrid>(window)!.SelectedIndex = 4;
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-4-devices");

        await window.Navigate("saved");
        await Preview.Settle();
        foreach (var list in Preview.FindAll<ListBox>(window)) list.SelectedIndex = 0;
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-5-groups-presets");

        await window.Navigate("settings");
        await Preview.Settle();
        Preview.Save(Preview.Snap(window), "store-6-settings");
        window.Close();
    }

    /// <summary>The deck panel with a border and shadow, placed at the right of a dimmed main window.</summary>
    static BitmapSource Overlay(BitmapSource background, BitmapSource panel)
    {
        const int pad = 60;
        var frame = new Border
        {
            Width = panel.PixelWidth + 2, Height = panel.PixelHeight + 2,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x50, 0x6B)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Background = new ImageBrush(panel),
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 8, Opacity = 0.7, Color = Colors.Black }
        };
        frame.Measure(new Size(frame.Width, frame.Height));
        frame.Arrange(new Rect(pad, pad, frame.Width, frame.Height)); // rendered at this offset, leaving room for the shadow
        var floating = new RenderTargetBitmap((int)frame.Width + 2 * pad, (int)frame.Height + 2 * pad, 96, 96, PixelFormats.Pbgra32);
        floating.Render(frame);

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(background, new Rect(0, 0, Width, Height));
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 5, 8, 12)), null, new Rect(0, 0, Width, Height));
            context.DrawImage(floating, new Rect(Width - floating.PixelWidth - 20, (Height - floating.PixelHeight) / 2.0, floating.PixelWidth, floating.PixelHeight));
        }
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }
}
