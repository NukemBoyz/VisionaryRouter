using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace VisionaryRouter.Desktop;

// Dragging presets, sources and destinations into the order someone wants. The order is the
// engine's, so it is the same the next time and in every window.
public sealed partial class RouterWindow
{
    /// <summary>A drag is under way. Redrawing now would replace the buttons it is moving between.</summary>
    bool dragging;

    /// <summary>What to do once the drag has ended; set when something was dropped on another of its kind.</summary>
    Func<Task>? pendingDrop;

    /// <summary>Lets a button be dragged onto another of the same kind to take its place.</summary>
    void Arrange(Button item, string kind, Guid id, Func<Guid, Guid, Task> move)
    {
        var format = "VisionaryRouter." + kind;
        Point? pressed = null;
        item.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(this);
        item.PreviewMouseMove += async (_, e) =>
        {
            if (pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || busy || !connected || dragging) return;
            var moved = e.GetPosition(this) - from;
            if (Math.Abs(moved.X) < 8 && Math.Abs(moved.Y) < 8) return;
            pressed = null;
            item.ReleaseMouseCapture(); // so letting go ends the drag instead of also clicking the button
            dragging = true;
            pendingDrop = null;
            item.Opacity = 0.45;
            try { DragDrop.DoDragDrop(item, new DataObject(format, id), DragDropEffects.Move); }
            finally { dragging = false; item.Opacity = 1; }
            if (pendingDrop is { } drop) { pendingDrop = null; await drop(); }
        };

        bool Fits(DragEventArgs e) => e.Data.GetDataPresent(format) && (Guid)e.Data.GetData(format) != id;
        item.AllowDrop = true;
        item.DragEnter += (_, e) => { if (Fits(e)) item.Opacity = 0.7; };
        item.DragLeave += (_, e) => { if (Fits(e)) item.Opacity = 1; };
        item.DragOver += (_, e) => { e.Effects = Fits(e) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        item.Drop += (_, e) =>
        {
            e.Handled = true;
            if (!Fits(e)) return;
            item.Opacity = 1;
            var dropped = (Guid)e.Data.GetData(format);
            pendingDrop = () => move(dropped, id);
        };
    }

    /// <summary>The order after moving one item to another's place; everything between shifts by one.</summary>
    internal static List<Guid> Moved(IEnumerable<Guid> order, Guid item, Guid to)
    {
        var list = order.ToList();
        int from = list.IndexOf(item), place = list.IndexOf(to);
        if (from < 0 || place < 0) return list;
        list.RemoveAt(from);
        list.Insert(place, item);
        return list;
    }

    Task MovePreset(Guid preset, Guid to) => Run(() =>
        Send(HttpMethod.Post, "/api/presets/order", new { presetIds = Moved(presets.Select(p => p.Id), preset, to) }), quiet: true);

    Task MoveDevice(string type, Guid device, Guid to) => Run(() =>
        Send(HttpMethod.Post, "/api/devices/order", new { type, deviceIds = Moved(devices.Where(d => d.Type == type).OrderBy(d => d.SortOrder).Select(d => d.Id), device, to) }), quiet: true);
}
