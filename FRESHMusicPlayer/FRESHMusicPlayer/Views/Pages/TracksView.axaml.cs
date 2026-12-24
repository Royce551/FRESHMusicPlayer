using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using FRESHMusicPlayer.Utilities;
using FRESHMusicPlayer.ViewModels;
using System.Diagnostics;
using System.Linq;

namespace FRESHMusicPlayer.Views;

public partial class TracksView : UserControl
{
    public TracksView()
    {
        InitializeComponent();
    }

    private TracksViewModel? viewModel => DataContext as TracksViewModel;

    private void ListBox_SelectionChanged(object? sender, Avalonia.Controls.SelectionChangedEventArgs e)
    {
    
    }

    private void DragEnter(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Copy;
    }

    private async void DragDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is not null && viewModel is not null)
        {
            viewModel.MainView.ShowDragDropOverlay = false;
            await InterfaceUtils.DoDragDropAsync([.. files.Select(x => x.Path.LocalPath)], viewModel.MainView.Player, viewModel.MainView.Library);
        }
    }

    private void Grid_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (sender is Grid grid && grid.DataContext is DatabaseTrackViewModel trackViewModel)
        {
            if (e.ClickCount >= 2) trackViewModel.Play();
        }
    }
}
