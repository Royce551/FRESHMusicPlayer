using CommunityToolkit.Mvvm.ComponentModel;
using FRESHMusicPlayer.ViewModels.TagEditor.Integrations;
using System.Collections.Generic;

namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class ReleaseIntegrationViewModel : ViewModelBase
{
    private readonly TagEditorRelease release;

    public string Album => release.Name;
    public string URL => release.URL;
    public string? Year => release.Year == 0 ? null : release.Year.ToString();
    public string? AlbumArtist => release.Artist;
    public List<string> Tracks { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Artist), nameof(Composer), nameof(Genre), nameof(Track), nameof(Disc))]
    public partial int SelectedIndex { get; set; } = -1;

    public TagEditorTrack? SelectedTrack => SelectedIndex == -1 ? null : release.Tracks[SelectedIndex];
    public string? Artist => SelectedTrack?.Artist ?? release.Artist;
    public string? Composer => SelectedTrack?.Composer;
    public string? Genre => SelectedTrack?.Genre ?? release.Genre;
    public string? Track => SelectedTrack is null || SelectedTrack.TrackTotal == 0
        ? null : $"{SelectedTrack.TrackNumber} / {SelectedTrack.TrackTotal}";
    public string? Disc => SelectedTrack is null || release.DiscTotal == 0
        ? null : $"{SelectedTrack.DiscNumber} / {release.DiscTotal}";

    public ReleaseIntegrationViewModel(TagEditorRelease release, int trackNumber, int discNumber)
    {
        this.release = release;
        foreach (var track in release.Tracks)
        {
            var prefix = release.DiscTotal > 1 ? $"{track.DiscNumber}." : "";
            Tracks.Add($"{prefix}{track.TrackNumber} - {track.Title}");
        }

        if (discNumber == 0) discNumber = 1;
        SelectedIndex = release.Tracks.FindIndex(track =>
            track.DiscNumber == discNumber && track.TrackNumber == trackNumber);
    }
}
