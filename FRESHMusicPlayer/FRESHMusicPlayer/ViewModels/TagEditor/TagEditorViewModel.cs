using ATL;
using CommunityToolkit.Mvvm.ComponentModel;
using FRESHMusicPlayer.Backends;
using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class TagEditorViewModel : ViewModelBase
{
    private const string EditorTitle = "FRESHMusicPlayer Tag Editor";

    public string? FilePath { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial bool UnsavedChanges { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    [NotifyPropertyChangedFor(nameof(CanEditTags))]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial bool SavePending { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool CanOpen => !SavePending;
    public bool CanEditTags => FilePath is not null && CanOpen;
    public bool CanSave => CanEditTags && UnsavedChanges;

    public string WindowTitle
    {
        get
        {
            if (FilePath is null)
            {
                return EditorTitle;
            }

            var title = $"{Path.GetFileName(FilePath)} - {EditorTitle}";
            return UnsavedChanges && !SavePending ? $"*{title}" : title;
        }
    }

    [ObservableProperty]
    public partial string? Artist { get; set; }

    [ObservableProperty]
    public partial string? Title { get; set; }

    [ObservableProperty]
    public partial string? Album { get; set; }

    [ObservableProperty]
    public partial string? Genre { get; set; }

    [ObservableProperty]
    public partial string? Year { get; set; }

    [ObservableProperty]
    public partial string? AlbumArtist { get; set; }

    [ObservableProperty]
    public partial string? Composer { get; set; }

    [ObservableProperty]
    public partial string? TrackNumber { get; set; }

    [ObservableProperty]
    public partial string? DiscNumber { get; set; }

    [ObservableProperty]
    public partial string? TrackTotal { get; set; }

    [ObservableProperty]
    public partial string? DiscTotal { get; set; }

    [ObservableProperty]
    public partial string? UntimedLyrics { get; set; }

    public TagEditorViewModel(string? filePath = null)
    {
        if (filePath is null) return;

        OpenFile(filePath);
    }

    public void OpenFile(string filePath)
    {
        var track = new Track(filePath);

        FilePath = filePath;
        Artist = track.Artist;
        Title = track.Title;
        Album = track.Album;
        Genre = track.Genre;
        Year = track.Year.ToString();
        AlbumArtist = track.AlbumArtist;
        Composer = track.Composer;
        TrackNumber = track.TrackNumber.ToString();
        DiscNumber = track.DiscNumber.ToString();
        TrackTotal = track.TrackTotal.ToString();
        DiscTotal = track.DiscTotal.ToString();
        UntimedLyrics = track.Lyrics?.UnsynchronizedLyrics;
        UnsavedChanges = false;
        StatusMessage = null;
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(CanEditTags));
        OnPropertyChanged(nameof(CanSave));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Artist) or nameof(Title) or nameof(Album) or nameof(Genre)
            or nameof(Year) or nameof(AlbumArtist) or nameof(Composer) or nameof(TrackNumber)
            or nameof(DiscNumber) or nameof(TrackTotal) or nameof(DiscTotal) or nameof(UntimedLyrics))
        {
            UnsavedChanges = true;
            StatusMessage = null;
        }
    }

    public async Task SaveAsync()
    {
        if (FilePath is not { } filePath || !UnsavedChanges)
        {
            return;
        }

        if (OperatingSystem.IsWindows() && filePath == MainView.Player.FilePath)
        {
            SavePending = true;
            StatusMessage = "The changes will be applied when you play a new track.";
            return;
        }

        SavePending = false;
        var track = new Track(filePath)
        {
            Artist = Artist ?? string.Empty,
            Title = Title ?? string.Empty,
            Album = Album ?? string.Empty,
            Genre = Genre ?? string.Empty,
            AlbumArtist = AlbumArtist ?? string.Empty,
            Composer = Composer ?? string.Empty,
            Year = Convert.ToInt32(Year),
            TrackNumber = Convert.ToInt32(TrackNumber),
            DiscNumber = Convert.ToInt32(DiscNumber),
            TrackTotal = Convert.ToInt32(TrackTotal),
            DiscTotal = Convert.ToInt32(DiscTotal)
        };
        track.Lyrics ??= new LyricsInfo();
        track.Lyrics.UnsynchronizedLyrics = UntimedLyrics ?? string.Empty;

        if (!await Task.Run(() => track.Save()))
        {
            throw new IOException();
        }

        UnsavedChanges = false;
        MainView.Library.Update(filePath, new FileMetadataProvider(filePath));
        StatusMessage = string.Empty;
    }
}
