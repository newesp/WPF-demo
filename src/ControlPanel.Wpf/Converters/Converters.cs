using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SmartRoomControl.Shared.Models;

namespace SmartRoomControl.Wpf.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility v && (Invert ? v != Visibility.Visible : v == Visibility.Visible);
}

public sealed class StringNotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ConnectionStateToBrushConverter : IValueConverter
{
    private static readonly Brush OfflineBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
    private static readonly Brush PendingBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
    private static readonly Brush SyncedBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22C55E"));

    static ConnectionStateToBrushConverter()
    {
        OfflineBrush.Freeze();
        PendingBrush.Freeze();
        SyncedBrush.Freeze();
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is DeviceConnectionState state
            ? state switch
            {
                DeviceConnectionState.Synced => SyncedBrush,
                DeviceConnectionState.Hydrating or DeviceConnectionState.Pending => PendingBrush,
                _ => OfflineBrush
            }
            : OfflineBrush;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ConnectionStateToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is DeviceConnectionState state
            ? state switch
            {
                DeviceConnectionState.Offline => "OFFLINE",
                DeviceConnectionState.Hydrating => "SYNCING...",
                DeviceConnectionState.Synced => "ONLINE",
                DeviceConnectionState.Pending => "PENDING...",
                DeviceConnectionState.Error => "ERROR",
                _ => "UNKNOWN"
            }
            : "OFFLINE";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class DirectionToBrushConverter : IValueConverter
{
    private static readonly Brush TxBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38BDF8"));
    private static readonly Brush RxBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22C55E"));

    static DirectionToBrushConverter()
    {
        TxBrush.Freeze();
        RxBrush.Freeze();
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string dir && string.Equals(dir, "TX", StringComparison.OrdinalIgnoreCase)
            ? TxBrush
            : RxBrush;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
