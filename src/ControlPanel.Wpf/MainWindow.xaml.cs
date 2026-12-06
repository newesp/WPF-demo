using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using SmartRoomControl.Wpf.ViewModels;

namespace SmartRoomControl.Wpf;

public partial class MainWindow : Window
{
    private bool _isDisposing;
    private bool _isClosingCompleted;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.InitializeAsync();
        }
    }

    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_isClosingCompleted)
        {
            return;
        }

        e.Cancel = true;
        if (_isDisposing)
        {
            return;
        }

        _isDisposing = true;
        try
        {
            if (DataContext is MainViewModel vm)
            {
                await Task.WhenAny(vm.DisposeAsync().AsTask(), Task.Delay(3000));
            }
        }
        finally
        {
            _isClosingCompleted = true;
            Close();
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
