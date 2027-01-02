using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels.TagEditor.Integrations;

public partial class MusicBrainzIntegration(HttpClient httpClient) : IReleaseIntegration
{
    private const string ReleaseEndpoint = "https://musicbrainz.org/ws/2/release/";

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(SearchResponse))]
    [JsonSerializable(typeof(Release))]
    private partial class MusicBrainzJsonContext : JsonSerializerContext { }

    private record SearchResponse(ReleaseResultData[] Releases);
    private record ReleaseResultData(string Id, string Title, string? Date, string? Country, SearchMedium[]? Media,
        [property: JsonPropertyName("artist-credit")] Credit[]? Credits);
    private record SearchMedium(string? Format);
    private record Artist(string Id, string Name);
    private record Credit(string Name, string? Joinphrase, Artist? Artist);
    private record Genre(string Name, int Count);
    private record ReleaseGroup(string Id, Genre[]? Genres,
        [property: JsonPropertyName("first-release-date")] string? FirstReleaseDate);
    private record Relation(string Type, Artist? Artist, Work? Work);
    private record Work(Relation[]? Relations);
    private record Recording(string Id, Genre[]? Genres, Relation[]? Relations,
        [property: JsonPropertyName("artist-credit")] Credit[]? Credits);
    private record Track(string Id, string Title, string Number, int Position, Recording? Recording,
        [property: JsonPropertyName("artist-credit")] Credit[]? Credits);
    private record Medium(int Position, Track[]? Tracks, [property: JsonPropertyName("track-count")] int TrackCount);
    private record Release(string Title, string? Date, Genre[]? Genres, Medium[] Media,
        [property: JsonPropertyName("artist-credit")] Credit[]? Credits,
        [property: JsonPropertyName("release-group")] ReleaseGroup? Group);

    public async Task<List<ReleaseResult>> SearchAsync(string query)
    {
        var url = $"{ReleaseEndpoint}?query={Uri.EscapeDataString(query)}&fmt=json";
        var response = await httpClient.GetFromJsonAsync(url, MusicBrainzJsonContext.Default.SearchResponse);
        var results = new List<ReleaseResult>();
        foreach (var release in response?.Releases ?? throw new JsonException())
        {
            if (string.IsNullOrEmpty(release.Id)) continue;

            var artist = GetArtist(release.Credits);
            var title = string.IsNullOrEmpty(artist) ? release.Title : $"{artist} - {release.Title}";
            var formats = (release.Media ?? []).Select(medium => medium.Format).Where(format => !string.IsNullOrEmpty(format)).Distinct();
            var details = new[] { title, string.Join(", ", formats), release.Date, release.Country };
            var displayName = string.Join("; ", details.Where(value => !string.IsNullOrEmpty(value)));
            results.Add(new ReleaseResult(release.Title, release.Id, displayName));
        }
        return results;
    }

    public async Task<TagEditorRelease> FetchAsync(string id)
    {
        var url = $"{ReleaseEndpoint}{id}?inc=artist-credits+release-groups+recordings+genres" +
                  "+recording-level-rels+work-rels+work-level-rels+artist-rels&fmt=json";
        var data = await httpClient.GetFromJsonAsync(url, MusicBrainzJsonContext.Default.Release) ?? throw new JsonException();
        var date = string.IsNullOrEmpty(data.Date) ? data.Group?.FirstReleaseDate : data.Date;
        int.TryParse(date?.Split('-')[0], out var year);
        var release = new TagEditorRelease
        {
            Artist = GetArtist(data.Credits),
            Name = data.Title,
            Year = year,
            Genre = GetGenre(data.Genres) ?? GetGenre(data.Group?.Genres),
            DiscTotal = data.Media.Length,
            URL = $"https://musicbrainz.org/release/{id}"
        };

        foreach (var disc in data.Media)
        {
            foreach (var track in disc.Tracks ?? [])
            {
                if (!int.TryParse(track.Number, out var number)) number = track.Position;
                var credits = track.Credits;
                if (credits is null || credits.Length == 0) credits = track.Recording?.Credits;
                if (credits is null || credits.Length == 0) credits = data.Credits;
                var ids = new MusicBrainzIds(id, data.Group?.Id, data.Credits?.FirstOrDefault()?.Artist?.Id,
                    track.Id, track.Recording?.Id, credits?.FirstOrDefault()?.Artist?.Id);
                release.Tracks.Add(new TagEditorTrack(number, track.Title, ids)
                {
                    Artist = GetArtist(credits),
                    Composer = GetComposer(track.Recording),
                    Genre = GetGenre(track.Recording?.Genres) ?? release.Genre,
                    DiscNumber = disc.Position,
                    TrackTotal = disc.TrackCount
                });
            }
        }
        return release;
    }

    private static string? GetArtist(Credit[]? credits)
    {
        if (credits is null || credits.Length == 0) return null;
        return string.Concat(credits.Select(credit => credit.Name + credit.Joinphrase));
    }

    private static string? GetGenre(Genre[]? genres) =>
        genres?.Where(genre => genre.Count > 0).MaxBy(genre => genre.Count)?.Name;

    private static string? GetComposer(Recording? recording)
    {
        if (recording?.Relations is null) return null;
        var composers = recording.Relations
            .Where(relation => relation.Type == "performance")
            .SelectMany(relation => relation.Work?.Relations ?? [])
            .Where(relation => relation.Type == "composer" && relation.Artist is not null)
            .Select(relation => relation.Artist!.Name)
            .Distinct();
        var names = string.Join("; ", composers);
        return names.Length == 0 ? null : names;
    }
}
