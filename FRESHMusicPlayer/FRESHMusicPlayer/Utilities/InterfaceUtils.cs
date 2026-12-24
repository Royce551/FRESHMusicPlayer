using FRESHMusicPlayer.Handlers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Utilities
{
    public static class InterfaceUtils
    {
        public static string GetReplayGainField(ATL.Track track, string field)
        {
            if (track.AudioFormat.ID != ATL.AudioData.AudioDataIOFactory.CID_MP4)
            {
                return field;
            }

            // This version of ATL requires explicit freeform keys for custom MP4 tags.
            var mp4Field = $"----:com.apple.iTunes:{field}";
            var existingField = track.AdditionalFields.Keys.FirstOrDefault(key =>
                key.Equals(mp4Field, StringComparison.OrdinalIgnoreCase));
            return existingField ?? mp4Field;
        }

        /// <summary>
        /// Handles everything related to drag drop
        /// </summary>
        /// <param name="tracks">The file paths that were dropped</param>
        /// <param name="player">An instance of the Player</param>
        /// <param name="library">An instance of the Library</param>
        /// <param name="enqueue">Whether to enqueue the tracks that were dropped</param>
        /// <param name="import">Whether to import the tracks that were dropped</param>
        /// <param name="clearqueue">Whether to clear the queue before handling everything else</param>
        public static async Task DoDragDropAsync(string[] tracks, Player player, GUILibrary library, bool enqueue = true, bool import = true, bool clearqueue = true)
        {
            if (tracks is null) return;

            if (clearqueue) player.Queue.Clear();
            if (tracks.Any(Directory.Exists))
            {
                var paths = new List<string>();
                foreach (var track in tracks)
                {
                    if (Directory.Exists(track))
                    {
                        paths.AddRange(Directory.EnumerateFiles(track, "*", SearchOption.AllDirectories)
                            .Where(name => name.EndsWith(".mp3")
                                || name.EndsWith(".wav") || name.EndsWith(".m4a") || name.EndsWith(".ogg")
                                || name.EndsWith(".flac") || name.EndsWith(".aiff")
                                || name.EndsWith(".wma") || name.EndsWith(".aac")));
                    }
                    else paths.Add(track);
                }
                tracks = paths.ToArray();
            }

            if (import) await library.ImportAsync(tracks);
            if (enqueue) player.Queue.Add(tracks);
        }
    }
}
