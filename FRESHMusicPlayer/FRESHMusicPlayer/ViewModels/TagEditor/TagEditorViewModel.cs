using ATL;
using CommunityToolkit.Mvvm.ComponentModel;
using System.IO;

namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class TagEditorViewModel : ViewModelBase
{
    public string? FilePath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial bool UnsavedChanges { get; set; } = false;

    public string WindowTitle
    {
        get
        {
            var title = $"{Path.GetFileName(FilePath)} - FRESHMusicPlayer Tag Editor";

            return UnsavedChanges ? $"*{title}" : title;
        }
    }

    [ObservableProperty]
    public partial string Artist { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Album { get; set; }

    [ObservableProperty]
    public partial string Genre { get; set; }

    [ObservableProperty]
    public partial string Year { get; set; }

    [ObservableProperty]
    public partial string AlbumArtist { get; set; }

    [ObservableProperty]
    public partial string Composer { get; set; }

    [ObservableProperty]
    public partial string TrackNumber { get; set; }

    [ObservableProperty]
    public partial string DiscNumber { get; set; }

    [ObservableProperty]
    public partial string TrackTotal { get; set; }

    [ObservableProperty]
    public partial string DiscTotal { get; set; }

    public TagEditorViewModel(string? filePath = null)
    {
        OpenFile(filePath);
    }

    public void OpenFile(string? filePath)
    {
        FilePath = filePath;

        var track = new Track(FilePath);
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
        OnPropertyChanged(nameof(WindowTitle));
    }

    public void Save()
    {
        if (FilePath == null) return;

        var track = new Track(FilePath)
        {
            Artist = Artist,
            Title = Title,
            Album = Album,
            Genre = Genre,
            AlbumArtist = AlbumArtist,
            Composer = Composer
        };
        if (int.TryParse(Year, out int year)) track.Year = year;
        if (int.TryParse(TrackNumber, out int trackNumber)) track.TrackNumber = trackNumber;
        if (int.TryParse(DiscNumber, out int discNumber)) track.DiscNumber = discNumber;
        if (int.TryParse(TrackTotal, out int trackTotal)) track.TrackTotal = trackTotal;
        if (int.TryParse(DiscTotal, out int discTotal)) track.DiscTotal = discTotal;

        track.Save();
    }
}
