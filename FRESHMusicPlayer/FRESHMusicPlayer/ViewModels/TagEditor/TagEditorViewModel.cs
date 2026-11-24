namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class TagEditorViewModel : ViewModelBase
{
    public string? FilePath { get; }

    public TagEditorViewModel(string? filePath = null)
    {
        FilePath = filePath;
    }
}
