using Avalonia.Controls;
using Avalonia.Interactivity;
using FRESHMusicPlayer.ViewModels.TagEditor;
using System;

namespace FRESHMusicPlayer.Views.TagEditor;

public partial class ReleaseIntegrationPage : Window
{
    private ReleaseIntegrationViewModel ViewModel => (ReleaseIntegrationViewModel)DataContext!;

    public ReleaseIntegrationPage()
    {
        InitializeComponent();
    }

    private void OKButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedTrack is not null) Close(ViewModel.SelectedTrack);
    }

    private async void Link_Click(object? sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new Uri(ViewModel.URL));
}
