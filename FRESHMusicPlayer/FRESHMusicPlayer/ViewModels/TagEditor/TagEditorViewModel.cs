using ATL;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.Properties;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class TagEditorViewModel : ViewModelBase
{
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
                return Resources.TAGEDITOR_WINDOWTITLE;
            }

            var title = $"{Path.GetFileName(FilePath)} - {Resources.TAGEDITOR_WINDOWTITLE}";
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

    public ObservableCollection<CoverArtItem> CoverArts { get; } = [];

    private CoverArtItem? selectedCoverArt;
    public CoverArtItem? SelectedCoverArt
    {
        get => selectedCoverArt;
        set
        {
            var previousCoverArt = selectedCoverArt;
            if (!SetProperty(ref selectedCoverArt, value)) return;

            OnPropertyChanged(nameof(HasSelectedCoverArt));
            previousCoverArt?.Preview = null;
            value?.LoadPreview();
        }
    }

    public bool HasSelectedCoverArt => SelectedCoverArt is not null;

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
        SelectedCoverArt = null;
        CoverArts.Clear();
        foreach (var coverArt in track.EmbeddedPictures)
        {
            CoverArts.Add(new CoverArtItem(coverArt, CoverArts.Count + 1));
        }
        SelectedCoverArt = CoverArts.FirstOrDefault();
        UnsavedChanges = false;
        StatusMessage = null;
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(CanEditTags));
        OnPropertyChanged(nameof(CanSave));
    }

    public void AddCoverArt()
    {
        var lastFrontPosition = CoverArts.Select(cover => cover.Picture)
            .Where(cover => cover.PicType == PictureInfo.PIC_TYPE.Front)
            .Select(cover => cover.Position).DefaultIfEmpty(0).Max();
        var coverArt = new CoverArtItem(new PictureInfo(PictureInfo.PIC_TYPE.Front, lastFrontPosition + 1), CoverArts.Count + 1);
        CoverArts.Add(coverArt);
        SelectedCoverArt ??= coverArt;
        UnsavedChanges = true;
        StatusMessage = null;
    }

    public void RemoveCoverArt()
    {
        var coverArt = SelectedCoverArt;
        if (coverArt is null) return;

        var index = CoverArts.IndexOf(coverArt);
        CoverArts.RemoveAt(index);
        for (var i = index; i < CoverArts.Count; i++)
        {
            CoverArts[i].Number = i + 1;
        }
        SelectedCoverArt = CoverArts.Count == 0 ? null : CoverArts[Math.Min(index, CoverArts.Count - 1)];
        UnsavedChanges = true;
        StatusMessage = null;
    }

    public void ImportCoverArt(byte[] imageData)
    {
        var coverArt = SelectedCoverArt;
        if (coverArt is null) return;

        coverArt.ReplacePicture(imageData);
        UnsavedChanges = true;
        StatusMessage = null;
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
        var filePath = FilePath;
        if (filePath is null || !UnsavedChanges) return;

        if (OperatingSystem.IsWindows() && filePath == MainView.Player.FilePath)
        {
            SavePending = true;
            StatusMessage = Resources.TAGEDITOR_BACKGROUNDSAVE;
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
        track.EmbeddedPictures.Clear();
        foreach (var coverArt in CoverArts)
        {
            if (coverArt.Picture.PictureData is not null && coverArt.Picture.PictureData.Length > 0)
            {
                track.EmbeddedPictures.Add(coverArt.Picture);
            }
        }

        if (!await Task.Run(() => track.Save()))
        {
            throw new IOException();
        }

        UnsavedChanges = false;
        MainView.Library.Update(filePath, new FileMetadataProvider(filePath));
        StatusMessage = string.Empty;
    }
}

public partial class CoverArtItem : ObservableObject
{
    public PictureInfo Picture { get; private set; }

    [ObservableProperty]
    public partial int Number { get; set; }

    private Bitmap? preview;
    public Bitmap? Preview
    {
        get => preview;
        set
        {
            var previousPreview = preview;
            if (!SetProperty(ref preview, value)) return;

            previousPreview?.Dispose();
            OnPropertyChanged(nameof(Label));
        }
    }

    public string Label => preview is not null
        ? $"{preview.PixelSize.Width}x{preview.PixelSize.Height}\n{Picture.NativeFormat.ToString().ToUpperInvariant()}\n{Picture.PicType}"
        : Resources.TAGEDITOR_NOCOVERART;

    public CoverArtItem(PictureInfo picture, int number)
    {
        Picture = picture;
        Number = number;
    }

    public void LoadPreview()
    {
        var data = Picture.PictureData;
        if (data is null || data.Length == 0) return;

        Preview = DecodePreview(data);
    }

    public void ReplacePicture(byte[] data)
    {
        var picture = PictureInfo.fromBinaryData(data, Picture.PicType);
        picture.Position = Picture.Position;
        var preview = DecodePreview(data);
        Picture = picture;
        Preview = preview;
    }

    private static Bitmap DecodePreview(byte[] data)
    {
        using var stream = new MemoryStream(data);
        return new Bitmap(stream);
    }
}
