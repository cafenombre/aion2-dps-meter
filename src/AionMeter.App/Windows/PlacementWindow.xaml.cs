using System.Windows;

namespace AionMeter.App.Windows;

/// <summary>
/// The bar of UI placement mode (Settings → UI placement): says what to do while the cards are up to be dragged, puts
/// them back to their default places, and ends the mode — closing it is what ends it.
/// </summary>
public partial class PlacementWindow : Window
{
    private readonly Action _reset;

    public PlacementWindow(Action reset)
    {
        _reset = reset;
        InitializeComponent();
        Controls.DragAnywhere.Attach(this);
        // Top middle of the primary screen, clear of the cards' default places.
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Left + (area.Width - ActualWidth) / 2;
            Top = area.Top + 20;
        };
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => _reset();

    private void Done_Click(object sender, RoutedEventArgs e) => Close();
}
