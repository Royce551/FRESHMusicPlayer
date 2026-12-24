using ATL;
using ATL.AudioData;
using System;
using System.Linq;

namespace FRESHMusicPlayer.ViewModels.TagEditor.Integrations;

public record MusicBrainzIds(string ReleaseId, string? ReleaseGroupId, string? AlbumArtistId, string TrackId, string? RecordingId, string? ArtistId)
{
    private const string AlbumIdTag = "MusicBrainz Album Id";
    private const string VorbisAlbumIdTag = "MUSICBRAINZ_ALBUMID";

    public static string? ReadReleaseId(Track track)
    {
        foreach (var field in track.AdditionalFields)
        {
            if (field.Key.Equals(AlbumIdTag, StringComparison.OrdinalIgnoreCase) ||
                field.Key.Equals(VorbisAlbumIdTag, StringComparison.OrdinalIgnoreCase) ||
                field.Key == "----:com.apple.iTunes:MusicBrainz Album Id" ||
                field.Key == "MusicBrainz/Album Id")
                return field.Value;
        }
        return null;
    }

    public void WriteTo(Track track)
    {
        var format = track.AudioFormat.ID;
        var vorbis = format == AudioDataIOFactory.CID_FLAC || format == AudioDataIOFactory.CID_OGG;

        void Write(string name, string vorbisName, string? id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (vorbis) name = vorbisName;
            else if (format == AudioDataIOFactory.CID_WMA) name = name.Replace("MusicBrainz ", "MusicBrainz/");
            var key = track.AdditionalFields.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            track.AdditionalFields[key ?? name] = id;
        }

        Write(AlbumIdTag, VorbisAlbumIdTag, ReleaseId);
        Write("MusicBrainz Release Group Id", "MUSICBRAINZ_RELEASEGROUPID", ReleaseGroupId);
        Write("MusicBrainz Album Artist Id", "MUSICBRAINZ_ALBUMARTISTID", AlbumArtistId);
        Write("MusicBrainz Release Track Id", "MUSICBRAINZ_RELEASETRACKID", TrackId);
        Write("MusicBrainz Track Id", "MUSICBRAINZ_TRACKID", RecordingId);
        Write("MusicBrainz Artist Id", "MUSICBRAINZ_ARTISTID", ArtistId);
    }
}
