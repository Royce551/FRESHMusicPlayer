using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FRESHMusicPlayer.ViewModels;
using FRESHMusicPlayer.ViewModels.TagEditor;
using SIADL.Avalonia.Dialogs;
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

    public TagEditorWindow(string? filePath, MainViewModel? mainView = null) : this()
    {
        var viewModel = new TagEditorViewModel(this, filePath);
        if (mainView is not null) viewModel.MainView = mainView;
        DataContext = viewModel;
    }

    private TagEditorViewModel ViewModel => (TagEditorViewModel)DataContext!;

    private void Window_Opened(object? sender, EventArgs e)
    {
        Opened -= Window_Opened;
        ViewModel.MainView?.Player.SongChanged += Player_SongChanged;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        ViewModel.MainView?.Player.SongChanged -= Player_SongChanged;
        ViewModel.SavePending = false;
        ViewModel.SelectedCoverArt = null;
    }

    private void Player_SongChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (!ViewModel.SavePending) return;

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

    private void NewWindow_Click(object? sender, EventArgs e)
    {
        var window = new TagEditorWindow(ViewModel.FilePath, ViewModel.MainView);
        if (ViewModel.MainView is null) window.Show();
        else window.Show(ViewModel.MainView.MainWindow);
    }

    private void Exit_Click(object? sender, EventArgs e)
    {
        Close();
    }

    private async void OpenFile_Click(object? sender, EventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Properties.Resources.TAGEDITOR_OPEN_AUDIO_FILE
        });
        if (files.Count == 0) return;
        var filePath = files[0].TryGetLocalPath();
        if (filePath is not null)
        {
            ViewModel.OpenFile(filePath);
        }
    }

    private async void ImportCoverArt_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            FileTypeFilter =
            [
                new FilePickerFileType(Properties.Resources.FILEFILTER_IMAGEFILES) { Patterns = ["*.png", "*.jpg"] },
                new FilePickerFileType(Properties.Resources.FILEFILTER_OTHER) { Patterns = ["*"] }
            ]
        });
        if (files.Count == 0) return;

        await using var image = await files[0].OpenReadAsync();
        using var imageData = new MemoryStream();
        await image.CopyToAsync(imageData);
        ViewModel.ImportCoverArt(imageData.ToArray());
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
            or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;

        if (!ViewModel.UnsavedChanges) return;

        e.Cancel = true;
        if (ViewModel.SavePending)
        {
            Hide();
            return;
        }

        var fileName = Path.GetFileName(ViewModel.FilePath);
        var dialog = new MessageDialog(string.Format(Properties.Resources.TAGEDITOR_SAVECHANGES, fileName),
            showYes: true, showNo: true, showCancel: true, defaultButton: DefaultButton.Yes);

        await dialog.ShowDialog(this);
        if (dialog.Cancel) return;

        if (dialog.Yes)
        {
            await ViewModel.SaveAsync();
            if (ViewModel.SavePending)
            {
                Hide();
                ViewModel.MainView.Notifications.Add(new Handlers.Notification(ViewModel.MainView)
                {
                    ContentText = Properties.Resources.TAGEDITOR_BACKGROUNDSAVE,
                    Type = Handlers.NotificationType.Success,
                    DisplayAsToast = true
                });
                return;
            }
            if (ViewModel.UnsavedChanges) return;
        }

        allowClose = true;
        Close();
    }
}
