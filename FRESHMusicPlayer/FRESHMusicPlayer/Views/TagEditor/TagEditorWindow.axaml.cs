using Avalonia.Controls;
using FRESHMusicPlayer.ViewModels.TagEditor;

namespace FRESHMusicPlayer.Views.TagEditor;

public partial class TagEditorWindow : Window
{
    public TagEditorWindow()
    {
        InitializeComponent();
    }

    private TagEditorViewModel viewModel => DataContext as TagEditorViewModel;

    private void TextBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        viewModel.UnsavedChanges = true;
    }
}
