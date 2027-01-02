using DiscordRPC;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.ViewModels.TagEditor.Integrations;
using LiteDB;
using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Handlers.PlaybackIntegrations
{
    public class DiscordIntegration : IPlaybackIntegration
    {
        private readonly DiscordRpcClient client;
        private readonly GUILibrary library;
        private readonly MusicBrainzIntegration musicBrainz;

        public DiscordIntegration(HttpClient httpClient, GUILibrary library)
        {
            LoggingHandler.Log("Starting Discord integration");

            musicBrainz = new MusicBrainzIntegration(httpClient);
            this.library = library;

            client = new DiscordRpcClient("656678380283887626");
            client.Initialize();
            client.OnRpcMessage += (sender, e) =>
            {
                LoggingHandler.Log($"Discord: {e.Type}");
            };
        }

        public async Task UpdateAsync(IMetadataProvider track, PlaybackStatus status)
        {
            string state = string.Empty;
            bool showPresence = false;

            switch (status)
            {
                case PlaybackStatus.Playing:
                    showPresence = true;
                    state = string.Join(", ", track.Artists);
                    break;
                case PlaybackStatus.Paused:
                case PlaybackStatus.Stopped:
                    showPresence = false;
                    break;
            }

            if (showPresence)
            {
                string? releaseId = null;
                if (track is FileMetadataProvider file)
                    releaseId = MusicBrainzIds.ReadReleaseId(file.ATLTrack);

                if (string.IsNullOrEmpty(releaseId))
                    releaseId = await FindReleaseAsync(track);
                else
                    LoggingHandler.Log($"Discord: Using MusicBrainz release ID from tags: {releaseId}");

                var largeImageKey = "icon";
                if (!string.IsNullOrEmpty(releaseId))
                    largeImageKey = $"https://coverartarchive.org/release/{releaseId}/front-250";

                client?.SetPresence(new RichPresence
                {
                    Details = TruncateBytes(track.Title, 120),
                    State = TruncateBytes(state, 120),
                    Assets = new Assets
                    {
                        LargeImageKey = largeImageKey,
                        LargeImageText = TruncateBytes(track.Album, 120),
                    },
                    Timestamps = Timestamps.FromTimeSpan(track.Length),
                    Type = ActivityType.Listening,
                    StatusDisplay = StatusDisplayType.Details,
                });
            }
            else client?.ClearPresence();
        }

        private async Task<string?> FindReleaseAsync(IMetadataProvider track)
        {
            var album = track.Album?.Trim();
            var artist = track.Artists.FirstOrDefault()?.Trim();
            if (string.IsNullOrEmpty(album) || string.IsNullOrEmpty(artist)) return null;

            var key = $"{artist.Length}:{artist}{album}";
            try
            {
                var cached = library.CachedMusicBrainzReleases.FindById(key);
                if (cached != null && (cached.ReleaseId != null || cached.LastChecked.ToUniversalTime() > DateTime.UtcNow.AddDays(-1)))
                {
                    if (cached.ReleaseId != null)
                        LoggingHandler.Log($"Discord: Using cached MusicBrainz release ID: {cached.ReleaseId}");
                    else
                        LoggingHandler.Log($"Discord: Not attempting to get cover for {artist} - {album} because it failed today");
                    return cached.ReleaseId;
                }

                LoggingHandler.Log($"Discord: Searching MusicBrainz for {artist} - {album}");
                var results = await musicBrainz.SearchAsync($"album:{track.Album} AND artist:{track.Artists.FirstOrDefault()}");
                if (results.Count == 0)
                {
                    LoggingHandler.Log("Discord: Using alternative search method to find this album");
                    results = await musicBrainz.SearchAsync($"{track.Album} {string.Join(", ", track.Artists)}");
                }
                var releaseId = results.FirstOrDefault()?.Id;
                library.CachedMusicBrainzReleases.Upsert(new CachedMusicBrainzRelease
                {
                    Id = key,
                    ReleaseId = releaseId,
                    LastChecked = DateTime.UtcNow
                });
                return releaseId;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or LiteException)
            {
                LoggingHandler.Log($"Discord: Cover art lookup failed: {ex.Message}");
                return null;
            }
        }

        public void Close()
        {
            LoggingHandler.Log("Closing Discord integration");

            client.ClearPresence();
            client.Dispose();
        }

        private static string TruncateBytes(string str, int bytes)
        {
            if (Encoding.UTF8.GetByteCount(str) <= bytes) return str;
            int i = 0;
            while (true)
            {
                if (Encoding.UTF8.GetByteCount(str.Substring(0, i)) > bytes) return str.Substring(0, i);
                i++;
            }
        }
    }

}
