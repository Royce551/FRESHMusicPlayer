using Avalonia.Controls;
using Avalonia.Interactivity;
using FRESHMusicPlayer.ViewModels.TagEditor;

namespace FRESHMusicPlayer.Views.TagEditor;

public partial class IntegrationDisambiguation : Window
{
    public IntegrationDisambiguation()
    {
        InitializeComponent();
    }

    private void OKButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(((IntegrationDisambiguationViewModel)DataContext!).SelectedRelease);
    }
}
