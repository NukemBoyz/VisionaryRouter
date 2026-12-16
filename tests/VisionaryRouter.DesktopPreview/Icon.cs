using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Draws the application icon: one HDMI plug fanning out to three, in the app's own
// colours. It is drawn as vectors at each size (thicker and simpler when small) and written
// as app.ico plus PNG copies. Usage: VisionaryRouter.DesktopPreview --icon [output folder]
// With --msix-assets [folder] it writes the logo images for the MSIX package instead.
static class Icon
{
    static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    static SolidColorBrush Hex(string colour) => new((Color)ColorConverter.ConvertFromString(colour));

    public static void Write(string folder)
    {
        var images = Sizes.Select(size => (size, png: Png(size))).ToList();
        foreach (var (size, png) in images.Where(i => i.size is 16 or 24 or 32 or 48 or 64 or 256)) File.WriteAllBytes(Path.Combine(folder, $"icon-{size}.png"), png);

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

    static byte[] Png(int size) => Png(size, size, size);

    /// <summary>The icon drawn <paramref name="icon"/> pixels wide, centred on a transparent <paramref name="width"/>×<paramref name="height"/> image.</summary>
    static byte[] Png(int width, int height, int icon)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new TranslateTransform((width - icon) / 2.0, (height - icon) / 2.0));
            context.PushTransform(new ScaleTransform(icon / 256.0, icon / 256.0));
            Draw(context, icon);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// The logo images an MSIX package needs, named the way MakePri expects (scale and
    /// targetsize qualifiers), plus the 300×300 icon the Store listing asks for.
    /// </summary>
    public static void WriteMsixAssets(string folder)
    {
        Directory.CreateDirectory(folder);
        var count = 0;
        void Save(string name, int width, int height, int icon)
        {
            File.WriteAllBytes(Path.Combine(folder, name), Png(width, height, icon));
            count++;
        }
        foreach (var scale in new[] { 100, 125, 150, 200, 400 })
        {
            double s = scale / 100.0;
            int Px(double value) => (int)Math.Round(value * s);
            // Square44x44: the app list and taskbar. The art fills it.
            Save($"Square44x44Logo.scale-{scale}.png", Px(44), Px(44), Px(44));
            // Tiles: the icon at about two thirds of the tile, centred.
            Save($"Square150x150Logo.scale-{scale}.png", Px(150), Px(150), Px(100));
            Save($"Wide310x150Logo.scale-{scale}.png", Px(310), Px(150), Px(100));
            Save($"SmallTile.scale-{scale}.png", Px(71), Px(71), Px(50));
            Save($"LargeTile.scale-{scale}.png", Px(310), Px(310), Px(206));
            Save($"StoreLogo.scale-{scale}.png", Px(50), Px(50), Px(50));
        }
        // Exact pixel sizes for the taskbar, Start and File Explorer, with and without a plate.
        foreach (var size in new[] { 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256 })
            foreach (var form in new[] { "", "_altform-unplated", "_altform-lightunplated" })
                Save($"Square44x44Logo.targetsize-{size}{form}.png", size, size, size);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder))!, "store-icon-300.png"), Png(300, 300, 300));
        Console.WriteLine($"{count} MSIX logo images, and store-icon-300.png");
    }

    /// <summary>Draws on a 256×256 canvas. <paramref name="size"/> is the final pixel size, used to simplify small icons.</summary>
    static void Draw(DrawingContext context, int size)
    {
        var small = size <= 24;

        // Tile.
        var tile = new LinearGradientBrush(Hex("#22344A").Color, Hex("#0B1118").Color, new Point(0, 0), new Point(1, 1));
        context.DrawRoundedRectangle(tile, null, new Rect(8, 8, 240, 240), 54, 54);
        if (!small) context.DrawRoundedRectangle(null, new Pen(Hex("#3A506B"), 3), new Rect(9.5, 9.5, 237, 237), 53, 53);

        // One HDMI plug pointing left (the source) and three pointing right (the screens).
        // Each is placed by the point where its cable enters the back of the plug.
        var source = new Point(small ? 124 : 120, 128);
        double outX = small ? 156 : 160;
        double[] rows = small ? [54, 128, 202] : [60, 128, 196];
        string[] colours = ["#2FD4B8", "#4C9FFF", "#F2A63C"];

        // Cables, fading from the source colour into each screen colour.
        for (var i = 0; i < rows.Length; i++)
        {
            var end = new Point(outX, rows[i]);
            var path = new PathGeometry([new PathFigure(source, [new BezierSegment(new Point(source.X + 24, source.Y), new Point(end.X - 24, end.Y), end, true)], false)]);
            var stroke = new LinearGradientBrush(new GradientStopCollection { new(Hex("#4C9FFF").Color, 0), new(Hex("#4C9FFF").Color, 0.25), new(Hex(colours[i]).Color, 0.85) }) { MappingMode = BrushMappingMode.Absolute, StartPoint = source, EndPoint = new Point(end.X, source.Y) };
            context.DrawGeometry(null, new Pen(stroke, small ? 16 : 11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, path);
        }

        for (var i = 0; i < rows.Length; i++) Plug(context, new Point(outX, rows[i]), 1, small ? 0.84 : 0.74, colours[i], size);
        Plug(context, source, -1, small ? 1.24 : 1.14, "#4C9FFF", size);
    }

    /// <summary>
    /// An HDMI plug seen from above: a coloured grip, then the metal end with its two cut corners.
    /// <paramref name="back"/> is where the cable enters; <paramref name="direction"/> is 1 to point right, -1 to point left.
    /// </summary>
    static void Plug(DrawingContext context, Point back, int direction, double scale, string colour, int size)
    {
        double grip = 50 * scale, gripBack = 19 * scale, gripFront = 31 * scale, metal = 27 * scale, metalHalf = 25 * scale, cut = 9 * scale;
        Point At(double along, double across) => new(back.X + direction * along, back.Y + across);
        StreamGeometry Shape(params Point[] points)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(points[0], true, true);
                foreach (var point in points.Skip(1)) g.LineTo(point, true, true);
            }
            return shape;
        }

        // Metal end: wide and flat with two cut corners, drawn first so the grip overlaps its inner edge.
        var end = Shape(At(grip - 4, -metalHalf), At(grip + metal - cut, -metalHalf), At(grip + metal, -metalHalf + cut),
            At(grip + metal, metalHalf - cut), At(grip + metal - cut, metalHalf), At(grip - 4, metalHalf));
        context.DrawGeometry(new LinearGradientBrush(Hex("#F7FAFD").Color, Hex("#AEBCCC").Color, 90), null, end);
        if (size >= 40)
        {
            // The two small holes in the shell of an HDMI plug.
            double hole = 7.5 * scale, along = grip + metal * 0.5;
            foreach (var across in new[] { -metalHalf * 0.5, metalHalf * 0.5 })
                context.DrawRectangle(Hex("#33475E"), null, new Rect(At(along - hole / 2, across - hole / 2), At(along + hole / 2, across + hole / 2)));
        }

        // Grip: narrow where the cable enters, wide at the metal end.
        var edge = 7 * scale;
        var body = Shape(At(edge / 2, -gripBack), At(grip * 0.45, -gripFront + edge / 2), At(grip - edge / 2, -gripFront + edge / 2),
            At(grip - edge / 2, gripFront - edge / 2), At(grip * 0.45, gripFront - edge / 2), At(edge / 2, gripBack));
        var fill = Hex(colour);
        context.DrawGeometry(fill, new Pen(fill, edge) { LineJoin = PenLineJoin.Round }, body);
        if (size >= 48)
        {
            var shine = new LinearGradientBrush(Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
            context.DrawRoundedRectangle(shine, null, new Rect(At(grip * 0.5, -gripFront + 5 * scale), At(grip - 6 * scale, -3 * scale)), 4 * scale, 4 * scale);
        }
    }
}
