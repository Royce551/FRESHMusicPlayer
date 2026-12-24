using DiscordRPC;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.ViewModels.TagEditor.Integrations;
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
        private DiscordRpcClient client;
        private string largeImageKey = "icon";
        private readonly MusicBrainzIntegration musicBrainz;
        private string? lastAlbum;

        public DiscordIntegration(HttpClient httpClient)
        {
            LoggingHandler.Log("Starting Discord integration");

            musicBrainz = new MusicBrainzIntegration(httpClient);

            client = new DiscordRpcClient("656678380283887626");
            client.Initialize();
            client.OnRpcMessage += (sender, e) =>
            {
                LoggingHandler.Log($"Discord: {e.Type}");
            };
        }

        public async Task UpdateAsync(IMetadataProvider track, PlaybackStatus status)
        {
            string activity = string.Empty;
            string state = string.Empty;
            bool showPresence = false;

            switch (status)
            {
                case PlaybackStatus.Playing:
                    showPresence = true;
                    activity = "play";
                    state = string.Join(", ", track.Artists);
                    break;
                case PlaybackStatus.Paused:
                case PlaybackStatus.Stopped:
                    showPresence = false;
                    break;
            }
          
            var updateTimeStamp = Timestamps.Now;

            string? releaseId = null;
            if (track is FileMetadataProvider file)
                releaseId = MusicBrainzIds.ReadReleaseId(file.ATLTrack);

            var hasTaggedRelease = !string.IsNullOrEmpty(releaseId);
            if (hasTaggedRelease || track.Album != lastAlbum)
            {
                if (!hasTaggedRelease)
                    releaseId = await FindReleaseAsync(track);

                if (string.IsNullOrEmpty(releaseId))
                {
                    largeImageKey = "icon";
                    lastAlbum = null;
                }
                else
                {
                    largeImageKey = $"https://coverartarchive.org/release/{releaseId}/front-250";
                    if (track.Album != lastAlbum)
                    {
                        if (hasTaggedRelease)
                            LoggingHandler.Log($"Discord: MusicBrainz MDID provided in file tags: using {largeImageKey}");
                        else
                            LoggingHandler.Log($"Discord: Cover art found: {largeImageKey}");
                    }
                    lastAlbum = track.Album;
                }
            }

            if (showPresence)
            {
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
            try
            {
                LoggingHandler.Log($"Discord: Searching for cover art for {track.Album}");
                var results = await musicBrainz.SearchAsync($"album:{track.Album} AND artist:{track.Artists.FirstOrDefault()}");
                if (results.Count == 0)
                {
                    LoggingHandler.Log("Discord: Using alternative search method to find this album");
                    results = await musicBrainz.SearchAsync($"{track.Album} {string.Join(", ", track.Artists)}");
                }
                return results.FirstOrDefault()?.Id;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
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
