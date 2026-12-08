using System.Windows;
using System.Windows.Interop;
using AionMeter.App.Controls;

namespace AionMeter.App.Services;

/// <summary>
/// What the click-through cards share (crowd control, theostone feed, hidden cube): they never take the mouse or the
/// keyboard, they sit centred on a point of the screen, and in UI placement mode (Settings → UI placement) they take
/// the mouse so that they can be dragged; where one is dropped is kept as its centre and its top, so a card that
/// grows or shrinks with its text stays centred on the same point.
/// </summary>
public sealed class CardPlacement
{
    private readonly Window _window;
    private readonly Func<(double? CenterX, double? Top)> _saved;
    private readonly Action<double, double>? _save;
    private readonly Func<Rect, double> _defaultTop;
    private nint _hwnd;

    /// <param name="saved">Where the card was dropped, null until it is.</param>
    /// <param name="save">Keeps a new place (centre, top); null for a card that is only rendered.</param>
    /// <param name="defaultTop">The card's top on the primary screen's work area until it is moved.</param>
    public CardPlacement(Window window, Func<(double? CenterX, double? Top)> saved, Action<double, double>? save, Func<Rect, double> defaultTop)
    {
        _window = window;
        _saved = saved;
        _save = save;
        _defaultTop = defaultTop;
        window.SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(window).Handle;
            NativeMethods.SetExStyle(_hwnd, NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
            ApplyMouse();
        };
        window.SizeChanged += (_, _) => Place();
        DragAnywhere.Attach(window, canDrag: () => Placing, dropped: () => _save?.Invoke(window.Left + window.ActualWidth / 2, window.Top));
    }

    /// <summary>The card is being placed: it takes the mouse and can be dragged.</summary>
    public bool Placing { get; private set; }

    public void SetPlacing(bool on)
    {
        Placing = on;
        ApplyMouse();
    }

    private void ApplyMouse()
    {
        _window.IsHitTestVisible = Placing;
        if (_hwnd == 0) return;
        if (Placing) NativeMethods.SetExStyle(_hwnd, 0, NativeMethods.WS_EX_TRANSPARENT);
        else NativeMethods.SetExStyle(_hwnd, NativeMethods.WS_EX_TRANSPARENT);
    }

    /// <summary>Where it was dropped (pulled back inside the screens if they changed since), else its default place.</summary>
    public void Place()
    {
        // Crossing to a screen with another scaling resizes the card: it must not jump back while it is in the hand.
        if (Placing && System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return;
        var area = SystemParameters.WorkArea;
        var (centerX, top) = _saved();
        var left = (centerX ?? area.Left + area.Width / 2) - _window.ActualWidth / 2;
        var y = top ?? _defaultTop(area);
        _window.Left = Clamp(left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth - _window.ActualWidth);
        _window.Top = Clamp(y, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight - _window.ActualHeight);
    }

    private static double Clamp(double value, double start, double room) => Math.Clamp(value, start, start + Math.Max(0, room));
}
