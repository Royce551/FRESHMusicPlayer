using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FRESHMusicPlayer.ViewModels.TagEditor;
using System;
using System.IO;

namespace FRESHMusicPlayer.Views.TagEditor;

public partial class TagEditorWindow : Window
{
    private bool allowClose;

    public TagEditorWindow()
    {
        InitializeComponent();
    }

    private TagEditorViewModel ViewModel => (TagEditorViewModel)DataContext!;

    private void Window_Opened(object? sender, EventArgs e)
    {
        Opened -= Window_Opened;
        ViewModel.MainView.Player.SongChanged += Player_SongChanged;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        ViewModel.MainView.Player.SongChanged -= Player_SongChanged;
        ViewModel.SavePending = false;
    }

    private void Player_SongChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (!ViewModel.SavePending)
            {
                return;
            }

            try
            {
                await ViewModel.SaveAsync();
            }
            finally
            {
                if (!ViewModel.SavePending && ViewModel.UnsavedChanges && !IsVisible)
                {
                    Show();
                }
            }

            if (!ViewModel.SavePending && !ViewModel.UnsavedChanges)
            {
                Close();
            }
        });
    }

    private async void OpenFile_Click(object? sender, EventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Audio File"
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } filePath)
        {
            ViewModel.OpenFile(filePath);
        }
    }

    private void Close_Click(object? sender, EventArgs e)
    {
        Close();
    }

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        await ViewModel.SaveAsync();
    }

    private async void SaveMenu_Click(object? sender, EventArgs e)
    {
        await ViewModel.SaveAsync();
    }

    private async void Window_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (allowClose || e.CloseReason is WindowCloseReason.OwnerWindowClosing
            or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)
        {
            return;
        }

        if (!ViewModel.UnsavedChanges)
        {
            return;
        }

        e.Cancel = true;
        if (ViewModel.SavePending)
        {
            Hide();
            return;
        }

        var fileName = Path.GetFileName(ViewModel.FilePath);
        var dialog = new MessageDialog($"Save changes to \"{fileName}\"?",
            showYes: true, showNo: true, showCancel: true, defaultButton: DefaultButton.Yes);
        await dialog.ShowDialog(this);
        if (!dialog.Yes && !dialog.No)
        {
            return;
        }

        if (dialog.Yes)
        {
            await ViewModel.SaveAsync();
            if (ViewModel.SavePending)
            {
                Hide();
                return;
            }
            if (ViewModel.UnsavedChanges)
            {
                return;
            }
        }

        allowClose = true;
        Close();
    }
}
