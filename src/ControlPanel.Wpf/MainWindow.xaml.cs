using System.Windows;
using System.Windows.Controls.Primitives;
using SmartRoomControl.Wpf.ViewModels;

namespace SmartRoomControl.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.InitializeAsync();
        }
    }

    private async void MainWindow_Closed(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.DisposeAsync();
        }
    }

    private void VolumeSlider_DragStarted(object sender, DragStartedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.Audio.BeginDrag();
        }
    }

    private async void VolumeSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.Audio.EndDragAsync();
        }
    }
}
