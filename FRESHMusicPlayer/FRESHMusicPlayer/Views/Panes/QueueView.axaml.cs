using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using FRESHMusicPlayer.Utilities;
using FRESHMusicPlayer.ViewModels;
using System.Linq;

namespace FRESHMusicPlayer.Views;

public partial class QueueView : UserControl
{
    public QueueView()
    {
        InitializeComponent();
    }

    private QueueViewModel? viewModel => DataContext as QueueViewModel;

    private async void UserControl_Drop(object? sender, Avalonia.Input.DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is not null && viewModel is not null)
        {
            viewModel.MainView.ShowDragDropOverlay = false;
            await InterfaceUtils.DoDragDropAsync([.. files.Select(x => x.Path.LocalPath)], viewModel.MainView.Player, viewModel.MainView.Library, import: false, clearqueue: false);
        }
    }

    private void MainListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        MainListBox.SelectedItem = null;
    }
}