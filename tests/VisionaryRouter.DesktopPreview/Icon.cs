using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Draws the application icon: one HDMI plug fanning out to three, in the app's own
// colours. It is drawn as vectors at each size (thicker and simpler when small) and written
// as app.ico plus PNG copies. Usage: VisionaryRouter.DesktopPreview --icon [output folder]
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
