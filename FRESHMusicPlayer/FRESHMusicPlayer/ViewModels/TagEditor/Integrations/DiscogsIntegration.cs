using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels.TagEditor.Integrations;

public partial class DiscogsIntegration(HttpClient httpClient) : IReleaseIntegration
{
    private const string Key = "rYhrWVjHmbqOhVijxBtk";
    private const string Secret = "TaUMdjJnmmcjGttJbegdmRyOHyqQxljK";

    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web, GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(SearchResponse))]
    [JsonSerializable(typeof(Release))]
    private partial class DiscogsJsonContext : JsonSerializerContext { }

    private record SearchResponse(Result[] Results);
    private record Result(int Id, string Title, JsonElement Year, string[]? Format, string? Country);
    private record Artist(string Name, string? Role, string? Tracks);
    private record Track(string Position, string Title, Artist[]? Artists, Artist[]? ExtraArtists,
        [property: JsonPropertyName("type_")] string Type, [property: JsonPropertyName("sub_tracks")] Track[]? SubTracks);
    private record Release(string Title, Artist[]? Artists, int Year, string[]? Genres, string Uri, Track[]? Tracklist, Artist[]? ExtraArtists);

    private async Task<T> GetAsync<T>(string url, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Discogs", $"key={Key}, secret={Secret}");
        using var response = await httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(typeInfo) ?? throw new JsonException();
    }

    public async Task<List<ReleaseResult>> SearchAsync(string query)
    {
        var url = $"https://api.discogs.com/database/search?release_title={Uri.EscapeDataString(query)}&type=release&per_page=100";
        var data = await GetAsync(url, DiscogsJsonContext.Default.SearchResponse);
        var results = new List<ReleaseResult>();
        foreach (var item in data.Results ?? [])
        {
            var year = item.Year.ToString();
            if (string.IsNullOrEmpty(year)) year = "no year";
            var format = item.Format is null ? "no format" : string.Join(", ", item.Format);
            var name = $"{item.Title}; {year}; {format}; {item.Country ?? "no country"}";
            results.Add(new ReleaseResult(name, item.Id.ToString()));
        }
        return results;
    }

    public async Task<TagEditorRelease> FetchAsync(string id)
    {
        var url = $"https://api.discogs.com/releases/{id}";
        var data = await GetAsync(url, DiscogsJsonContext.Default.Release);
        var tracks = GetTracks(data.Tracklist).ToList();
        var discs = tracks.GroupBy(track => GetDiscNumber(track.Position)).ToList();
        var release = new TagEditorRelease
        {
            Artist = GetArtists(data.Artists),
            DiscTotal = discs.Count,
            Name = data.Title,
            Year = data.Year,
            Genre = data.Genres?.FirstOrDefault(),
            URL = data.Uri
        };
        foreach (var disc in discs)
        {
            var number = 0;
            foreach (var track in disc)
            {
                number++;
                var position = track.Position.Split('-').Last();
                if (!int.TryParse(position, out var trackNumber)) trackNumber = number;
                release.Tracks.Add(new TagEditorTrack(trackNumber, track.Title)
                {
                    Artist = GetArtists(track.Artists) ?? release.Artist,
                    Composer = GetComposer(track, data.ExtraArtists, tracks),
                    DiscNumber = disc.Key,
                    TrackTotal = disc.Count()
                });
            }
        }
        return release;
    }

    private static IEnumerable<Track> GetTracks(Track[]? tracks)
    {
        foreach (var track in tracks ?? [])
        {
            if (track.Type == "heading") continue;
            if (track.Type == "index" && track.SubTracks is not null)
            {
                foreach (var part in track.SubTracks)
                    yield return part with { Artists = part.Artists ?? track.Artists, ExtraArtists = part.ExtraArtists ?? track.ExtraArtists };
            }
            else yield return track;
        }
    }

    private static int GetDiscNumber(string position)
    {
        // Multi-disc positions such as 2-01 or CD2-01, and paired vinyl sides A/B, C/D.
        var match = Regex.Match(position, @"^(?:CD|DVD|LP)?(\d+)-\d+", RegexOptions.IgnoreCase);
        if (match.Success) return int.Parse(match.Groups[1].Value);
        if (Regex.IsMatch(position, @"^[A-Z]\d*$")) return (position[0] - 'A') / 2 + 1;
        return 1;
    }

    private static string? GetArtists(Artist[]? artists)
    {
        if (artists is null || artists.Length == 0) return null;
        return string.Join("; ", artists.Select(artist => artist.Name));
    }

    private static string? GetComposer(Track track, Artist[]? credits, List<Track> tracks)
    {
        static bool IsComposer(Artist artist) => artist.Role?.Split(',').Any(role =>
            role.Trim().StartsWith("Composed By", StringComparison.OrdinalIgnoreCase) ||
            role.Trim().StartsWith("Music By", StringComparison.OrdinalIgnoreCase)) == true;

        var composers = (track.ExtraArtists ?? []).Where(IsComposer).ToArray();
        if (composers.Length > 0) return GetArtists(composers);

        return GetArtists((credits ?? []).Where(IsComposer)
            .Where(artist => AppliesToTrack(artist.Tracks, track, tracks)).ToArray());
    }

    private static bool AppliesToTrack(string? positions, Track track, List<Track> tracks)
    {
        if (string.IsNullOrEmpty(positions)) return true;
        foreach (var range in positions.Split(',', StringSplitOptions.TrimEntries))
        {
            if (range == track.Position) return true;
            var bounds = range.Split(" to ", StringSplitOptions.TrimEntries);
            if (bounds.Length != 2) continue;

            var start = tracks.FindIndex(item => item.Position == bounds[0]);
            var end = tracks.FindIndex(item => item.Position == bounds[1]);
            var index = tracks.IndexOf(track);
            if (start >= 0 && start <= index && index <= end) return true;
        }
        return false;
    }
}
