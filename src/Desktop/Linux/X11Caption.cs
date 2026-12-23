using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;

namespace Relay;

// On Xfwm4, handing the pointer to the WM on the first press can swallow
// the second click. Defer the drag until movement and let AwAUI maximize.
internal sealed class X11Caption(Window window)
{
    TimeSpan? lastPress;
    Point lastPosition;
    long? pendingDrag;

    public void Bind(Div titleBar)
    {
        titleBar.OnPointerDown = PointerDown;
        titleBar.OnPointerMove = PointerMove;
        titleBar.OnPointerUp = EndPress;
        titleBar.OnPointerCancel = EndPress;
    }

    void PointerDown(PointerEvent e)
    {
        if (e.Button != PointerButtons.Left || !e.IsPrimary || e.DefaultPrevented) return;
        for (var node = e.Target; node != null && node != e.CurrentTarget; node = node.Parent)
        {
            if (!node.IsFocusable && node.Tag != "button") continue;
            lastPress = null;
            return;
        }

        e.PreventDefault();
        var settings = window.PlatformSettings;
        double slop = e.PointerType == PointerType.Touch ? settings?.TouchDoubleClickDistance ?? 16
            : settings?.DoubleClickDistance ?? 4;
        if (lastPress is { } previous && e.Timestamp >= previous &&
            e.Timestamp - previous <= (settings?.DoubleClickTime ?? TimeSpan.FromMilliseconds(400)) &&
            Math.Abs(e.Position.X - lastPosition.X) <= slop && Math.Abs(e.Position.Y - lastPosition.Y) <= slop)
        {
            lastPress = null;
            window.ToggleMaximize();
            return;
        }
        lastPress = e.Timestamp;
        lastPosition = e.Position;
        pendingDrag = e.PointerId;
        e.CurrentTarget?.SetPointerCapture(e.PointerId);
    }

    void PointerMove(PointerEvent e)
    {
        if (pendingDrag != e.PointerId) return;
        if (Math.Abs(e.Position.X - lastPosition.X) < 2 && Math.Abs(e.Position.Y - lastPosition.Y) < 2) return;
        EndPress(e);
        lastPress = null;
        window.BeginDragMove();
    }

    void EndPress(PointerEvent e)
    {
        if (pendingDrag != e.PointerId) return;
        pendingDrag = null;
        e.CurrentTarget?.ReleasePointerCapture(e.PointerId);
    }
}
