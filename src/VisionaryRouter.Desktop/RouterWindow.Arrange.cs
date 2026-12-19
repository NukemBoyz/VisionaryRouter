using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VisionaryRouter.Desktop;

// Dragging presets, sources and destinations into order. The card follows the pointer and the
// others make room as it passes them, so what is on screen is what will be saved on release.
// The order is the engine's, so it is the same the next time and in every window.
public sealed partial class RouterWindow
{
    /// <summary>One drag: the card, where it was taken hold of, and the order it started from.</summary>
    sealed record Drag(Button Item, Panel Panel, Vector Grab, List<Guid> Start, Func<List<Guid>, Task> Save);

    /// <summary>Set while dragging. Redrawing then would replace the cards being moved, so refreshes wait.</summary>
    Drag? drag;

    /// <summary>Lets a card be dragged among the others in its panel.</summary>
    void Arrange(Button item, Guid id, Panel panel, Func<List<Guid>, Task> save)
    {
        item.Tag = id;
        Point? pressed = null;
        item.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(panel);
        item.PreviewMouseMove += (_, e) =>
        {
            if (drag?.Item == item)
            {
                DragTo(e.GetPosition(panel));
                e.Handled = true;
                return;
            }
            if (pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || busy || !connected || drag != null) return;
            var moved = e.GetPosition(panel) - from;
            if (Math.Abs(moved.X) < 6 && Math.Abs(moved.Y) < 6) return;
            pressed = null;
            DragStart(item, panel, from, save);
            item.CaptureMouse();
            DragTo(e.GetPosition(panel));
            e.Handled = true;
        };
        item.PreviewMouseLeftButtonUp += async (_, e) =>
        {
            pressed = null;
            if (drag?.Item != item) return;
            e.Handled = true; // letting go ends the drag; it must not also click the card
            var saving = DragEnd();
            item.ReleaseMouseCapture();
            await saving;
        };
        item.LostMouseCapture += (_, e) => { if (drag?.Item == item && e.OriginalSource == item && !item.IsMouseCaptured) DragCancel(); };
    }

    static List<Guid> OrderIn(Panel panel) => panel.Children.OfType<Button>().Where(b => b.Tag is Guid).Select(b => (Guid)b.Tag).ToList();

    /// <param name="at">The pointer, in the panel's coordinates, as for <see cref="DragTo"/>.</param>
    internal void DragStart(Button item, Panel panel, Point at, Func<List<Guid>, Task> save)
    {
        drag = new Drag(item, panel, at - LayoutInformation.GetLayoutSlot(item).TopLeft, OrderIn(panel), save);
        Panel.SetZIndex(item, 10);
        item.Opacity = 0.9;
        item.Cursor = Cursors.SizeAll;
    }

    internal void DragTo(Point at)
    {
        if (drag is not { } d) return;
        var cards = d.Panel.Children;
        var from = cards.IndexOf(d.Item);
        var to = Enumerable.Range(0, cards.Count).Where(i => i != from && cards[i] is Button { Tag: Guid } && Passed(d, from, i, at)).DefaultIfEmpty(from).First();
        if (to != from)
        {
            // Move the others past the dragged card. Taking that one out would lose the mouse.
            var before = cards.OfType<Button>().Where(b => b != d.Item).ToDictionary(b => b, b => LayoutInformation.GetLayoutSlot(b).TopLeft);
            var step = Math.Sign(to - from);
            for (var i = from; i != to; i += step)
            {
                var other = cards[i + step];
                cards.RemoveAt(i + step);
                cards.Insert(i, other);
            }
            if (d.Panel == destinations) FitDestinations();
            d.Panel.UpdateLayout();
            foreach (var (card, old) in before) Slide(card, old - LayoutInformation.GetLayoutSlot(card).TopLeft);
        }
        var offset = at - d.Grab - LayoutInformation.GetLayoutSlot(d.Item).TopLeft;
        d.Item.RenderTransform = new TranslateTransform(offset.X, offset.Y);
    }

    /// <summary>
    /// The pointer is on that card and beyond its middle, seen from where the dragged one is.
    /// Without the middle, two cards of different sizes would swap back and forth.
    /// </summary>
    static bool Passed(Drag d, int from, int other, Point at)
    {
        var slot = LayoutInformation.GetLayoutSlot((FrameworkElement)d.Panel.Children[other]);
        if (!slot.Contains(at)) return false;
        var own = LayoutInformation.GetLayoutSlot(d.Item);
        double middleX = slot.X + slot.Width / 2, middleY = slot.Y + slot.Height / 2;
        if (d.Panel is StackPanel) return other > from ? at.Y > middleY : at.Y < middleY;
        if (Math.Abs(slot.Y - own.Y) > 1) return true; // another row
        return other > from ? at.X > middleX : at.X < middleX;
    }

    /// <summary>Glides a card from where it was to its new place, unless Windows animations are off.</summary>
    static void Slide(Button card, Vector from)
    {
        if (from.Length < 1 || !SystemParameters.ClientAreaAnimation) return;
        var move = new TranslateTransform();
        card.RenderTransform = move;
        var glide = new Duration(TimeSpan.FromMilliseconds(130));
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.X, 0, glide) { EasingFunction = ease });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Y, 0, glide) { EasingFunction = ease });
    }

    /// <summary>Lets go: the card takes its place, and a changed order is saved.</summary>
    internal async Task DragEnd()
    {
        if (drag is not { } d) return;
        drag = null;
        d.Item.RenderTransform = Transform.Identity;
        d.Item.Opacity = 1;
        d.Item.ClearValue(CursorProperty);
        Panel.SetZIndex(d.Item, 0);
        var order = OrderIn(d.Panel);
        if (!order.SequenceEqual(d.Start)) await d.Save(order);
    }

    /// <summary>Gives up the drag and puts every card back.</summary>
    internal void DragCancel()
    {
        if (drag is null) return;
        drag = null;
        Render();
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

    /// <summary>
    /// The whole order after rearranging only the cards on screen. Search and paging can hide
    /// some; those keep their places, and the visible ones fill the rest in their new order.
    /// </summary>
    internal static List<Guid> Merged(IEnumerable<Guid> all, IReadOnlyCollection<Guid> shown)
    {
        var next = new Queue<Guid>(shown);
        var visible = shown.ToHashSet();
        return all.Select(id => visible.Contains(id) ? next.Dequeue() : id).ToList();
    }

    Task SavePresetOrder(List<Guid> order) => Run(() =>
        Send(HttpMethod.Post, "/api/presets/order", new { presetIds = Merged(presets.Select(p => p.Id), order) }), quiet: true);

    Task SaveDeviceOrder(string type, List<Guid> order) => Run(() =>
        Send(HttpMethod.Post, "/api/devices/order", new { type, deviceIds = Merged(devices.Where(d => d.Type == type).OrderBy(d => d.SortOrder).Select(d => d.Id), order) }), quiet: true);

    Task MovePreset(Guid preset, Guid to) => SavePresetOrder(Moved(presets.Select(p => p.Id), preset, to));
}
