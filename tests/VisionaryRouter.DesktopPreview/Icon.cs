using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Draws the application icon: one source fanning out to three screens, in the app's own
// colours. It is drawn as vectors at each size (thicker and simpler when small) and written
// as app.ico plus PNG copies. Usage: VisionaryRouter.DesktopPreview --icon [output folder]
static class Icon
{
    static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    static SolidColorBrush Hex(string colour) => new((Color)ColorConverter.ConvertFromString(colour));

    public static void Write(string folder)
    {
        var images = Sizes.Select(size => (size, png: Png(size))).ToList();
        foreach (var (size, png) in images.Where(i => i.size is 32 or 64 or 256)) File.WriteAllBytes(Path.Combine(folder, $"icon-{size}.png"), png);

        // An .ico file: a 6-byte header, one 16-byte entry per image, then the PNG data.
        using var file = new BinaryWriter(File.Create(Path.Combine(folder, "app.ico")));
        file.Write((short)0); file.Write((short)1); file.Write((short)images.Count);
        var offset = 6 + 16 * images.Count;
        foreach (var (size, png) in images)
        {
            file.Write((byte)(size == 256 ? 0 : size)); file.Write((byte)(size == 256 ? 0 : size));
            file.Write((byte)0); file.Write((byte)0); file.Write((short)1); file.Write((short)32);
            file.Write(png.Length); file.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in images) file.Write(png);
        Console.WriteLine($"app.ico  {images.Count} sizes");
    }

    static byte[] Png(int size)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            Draw(context, size);
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>Draws on a 256×256 canvas. <paramref name="size"/> is the final pixel size, used to simplify small icons.</summary>
    static void Draw(DrawingContext context, int size)
    {
        var small = size <= 24;

        // Tile.
        var tile = new LinearGradientBrush(Hex("#22344A").Color, Hex("#0B1118").Color, new Point(0, 0), new Point(1, 1));
        context.DrawRoundedRectangle(tile, null, new Rect(8, 8, 240, 240), 54, 54);
        if (!small) context.DrawRoundedRectangle(null, new Pen(Hex("#3A506B"), 3), new Rect(9.5, 9.5, 237, 237), 53, 53);

        // Where things sit.
        var source = new Point(small ? 62 : 66, 128);
        double screenLeft = small ? 150 : 158, screenWidth = small ? 62 : 54, screenHeight = small ? 44 : 38;
        double[] rows = small ? [56, 128, 200] : [62, 128, 194];
        string[] colours = ["#2FD4B8", "#4C9FFF", "#F2A63C"];

        // Routes: a curve from the source to each screen, fading from blue into the screen's colour.
        for (var i = 0; i < rows.Length; i++)
        {
            var end = new Point(screenLeft + 4, rows[i]);
            var path = new PathGeometry([new PathFigure(source, [new BezierSegment(new Point(source.X + 58, source.Y), new Point(end.X - 58, end.Y), end, true)], false)]);
            var stroke = new LinearGradientBrush(new GradientStopCollection { new(Hex("#4C9FFF").Color, 0), new(Hex("#4C9FFF").Color, 0.3), new(Hex(colours[i]).Color, 0.8) }) { MappingMode = BrushMappingMode.Absolute, StartPoint = source, EndPoint = new Point(end.X, source.Y) };
            context.DrawGeometry(null, new Pen(stroke, small ? 20 : 13) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, path);
        }

        // Screens.
        for (var i = 0; i < rows.Length; i++)
        {
            var screen = new Rect(screenLeft, rows[i] - screenHeight / 2, screenWidth, screenHeight);
            context.DrawRoundedRectangle(Hex(colours[i]), null, screen, small ? 8 : 9, small ? 8 : 9);
            if (size >= 48)
            {
                var shine = new LinearGradientBrush(Color.FromArgb(95, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
                context.DrawRoundedRectangle(shine, null, new Rect(screen.X + 5, screen.Y + 5, screen.Width - 10, screen.Height / 2 - 4), 5, 5);
            }
        }

        // Source.
        if (size >= 48) context.DrawEllipse(new SolidColorBrush(Color.FromArgb(60, 76, 159, 255)), null, source, 44, 44);
        context.DrawEllipse(Hex("#4C9FFF"), null, source, small ? 36 : 31, small ? 36 : 31);
        context.DrawEllipse(Hex("#F4F8FD"), null, source, small ? 17 : 15, small ? 17 : 15);
    }
}
