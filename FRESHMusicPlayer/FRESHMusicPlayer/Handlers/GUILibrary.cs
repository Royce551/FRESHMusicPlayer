using ATL;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FRESHMusicPlayer;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.ViewModels;
using FRESHMusicPlayer.Views;
using LiteDB;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace FRESHMusicPlayer.Handlers
{
    /// <summary>
    /// Builds on FMP Core's library to provide notifications.
    /// </summary>
    public class GUILibrary : Library
    {
        public event EventHandler<IEnumerable<string>> TracksUpdated;
        public event EventHandler<string> PlaylistAdded;
        public event EventHandler<string> PlaylistRemoved;

        public bool RaiseLibraryChangedEvents { get; set; } = true;

        private readonly MainViewModel viewModel;
        public GUILibrary(LiteDatabase library, MainViewModel viewModel) : base(library)
        {
            this.viewModel = viewModel;
        }

        public void TriggerUpdate() => TracksUpdated?.Invoke(null, []);

        public override void Update(string path, IMetadataProvider newMetadata)
        {
            var tracks = Database.GetCollection<DatabaseTrack>(TracksCollectionName);
            var track = tracks.FindOne(x => x.Path == path);
            if (track is null) return;

            var previousAlbum = track.Album;
            track.UpdateFieldsFrom(newMetadata);
            if (!tracks.Update(track)) return;

            var album = track.Album;
            Database.GetCollection<CachedCoverArt>("CachedCoverArt")
                .DeleteMany(x => x.Album == previousAlbum || x.Album == album);
            if (RaiseLibraryChangedEvents)
            {
                Dispatcher.UIThread.Invoke(() => TracksUpdated?.Invoke(null, [path]));
            }
        }

        public override async Task ImportAsync(List<string> tracks)
        {
            LoggingHandler.Log($"Importing {string.Join(", ", tracks)}");
            await base.ImportAsync(tracks);
            HandleImportUndoNotification([.. tracks]);

            Dispatcher.UIThread.Invoke(() => { if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, tracks); });
            //if (App.Config.ProcessReplayGainAfterImporting) window.ScanLibraryForReplayGain();
        }

        public override async Task ImportAsync(string[] tracks)
        {
            LoggingHandler.Log($"Importing {string.Join(", ", tracks)}");
            await base.ImportAsync(tracks);
            HandleImportUndoNotification(tracks);

            Dispatcher.UIThread.Invoke(() => { if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, tracks); });
            //if (App.Config.ProcessReplayGainAfterImporting) window.ScanLibraryForReplayGain();
        }

        public override async Task ImportAsync(string path)
        {
            //LoggingHandler.Log($"Importing {path}");
            await base.ImportAsync(path);
            HandleImportUndoNotification([path]);

            Dispatcher.UIThread.Invoke(() => { if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, [path]); });
        }

        public override void Nuke(bool nukePlaylists = true)
        {
            base.Nuke(nukePlaylists);
            Database.GetCollection<CachedCoverArt>("CachedCoverArt").DeleteAll();
            Dispatcher.UIThread.Invoke(() =>
            {
                viewModel.Notifications.Add(new Notification(viewModel)
                {
                    ContentText = Properties.Resources.NOTIFICATION_LIBRARY_CLEARED,
                    Type = NotificationType.Success,
                    DisplayAsToast = true,
                    ToastDisplayTime = null
                });
                if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, []);
            });
        }


        // TODO: backport this into FMP core
        private async Task<List<DatabaseTrack>> processDatabaseMetadataAsync(Action<int> progress = null)
        {
            var tracksToProcess = Database.GetCollection<DatabaseTrack>(TracksCollectionName).Query().Where(x => !x.HasBeenProcessed).ToList();
            var remainingTracksToProcess = tracksToProcess.Count;

            var cancellationTokenSource = new CancellationTokenSource();
            var token = cancellationTokenSource.Token;

            await Parallel.ForEachAsync(tracksToProcess, async (track, token) =>
            {
                Debug.WriteLine("Thread started");
                try
                {
                    IMetadataProvider metadata = (await BackendManager.CreateAndLoadBackendAndGetMetadataAsync(track.Path)).metadata;

                    if (metadata is null) metadata = new FileMetadataProvider(track.Path);

                    track.UpdateFieldsFrom(metadata);
                    track.HasBeenProcessed = true;
                    if (!Database.GetCollection<DatabaseTrack>(TracksCollectionName).Update(track)) throw new Exception("Fueh?!?!?!");
                }
                catch
                {
                    // ignored for now
                    Debug.WriteLine("Error occured processing metadata");
                }

                remainingTracksToProcess--;
                progress?.Invoke(remainingTracksToProcess);
            });

            return tracksToProcess;
        }

        public override async Task<List<DatabaseTrack>> ProcessDatabaseMetadataAsync(Action<int> progress = null)
        {
            var notification = new Notification(viewModel)
            {
                ContentText = string.Format(Properties.Resources.NOTIFICATION_PROCESSING_LIBRARY, "???"),
                StatusBarText = Properties.Resources.NOTIFICATION_PROCESSING_LIBRARY_STATUS,
                Type = NotificationType.Progress,
                DisplayAsToast = true,
                ToastDisplayTime = TimeSpan.FromSeconds(5)
            };
            Dispatcher.UIThread.Invoke(() => viewModel.Notifications.Add(notification));

            LoggingHandler.Log("Processing library metadata...");

            var startTime = DateTime.Now;
            int? tracksToProcess = null;
            var updatedTracks = await processDatabaseMetadataAsync(p =>
            {
                if (tracksToProcess is null) tracksToProcess = p;

                Dispatcher.UIThread.Invoke(() =>
                {
                    notification.ContentText = string.Format(Properties.Resources.NOTIFICATION_PROCESSING_LIBRARY, p);
                });
            });    

            Dispatcher.UIThread.Invoke(() =>
            {
                viewModel.Notifications.Remove(notification);
                if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, updatedTracks.Select(x => x.Path));
            });

            return updatedTracks;
        }

        public override async Task AddTrackToPlaylistAsync(string playlist, string path, bool isSystemPlaylist = false)
        {
            await base.AddTrackToPlaylistAsync(playlist, path, isSystemPlaylist);
            if (RaiseLibraryChangedEvents) TracksUpdated?.Invoke(null, new string[] { path });
        }
        public override async Task<DatabasePlaylist> CreatePlaylistAsync(string playlist, bool isSystemPlaylist, string path = null)
        {
            var newPlaylist = await base.CreatePlaylistAsync(playlist, isSystemPlaylist, path);
            if (RaiseLibraryChangedEvents) PlaylistAdded?.Invoke(null, playlist);
            return newPlaylist;
        }

        public override void DeletePlaylist(string playlist)
        {
            base.DeletePlaylist(playlist);
            if (RaiseLibraryChangedEvents) PlaylistRemoved?.Invoke(null, playlist);
        } 

        public override void Remove(string path)
        {
            base.Remove(path);
            TracksUpdated?.Invoke(null, new string[] { path });
        }

        public override void RemoveTrackFromPlaylist(string playlist, string path)
        {
            base.RemoveTrackFromPlaylist(playlist, path);
            TracksUpdated?.Invoke(null, new string[] { path });
        }

        public async Task<byte[]?> GetCoverArtThumbnail(string albumName)
        {
            var cachedCover = Database.GetCollection<CachedCoverArt>("CachedCoverArt").FindOne(x => x.Album == albumName);
            if (cachedCover != null) return cachedCover.Cover;

            return await CacheCoverArtThumbnail(albumName);
        }

        private async Task<byte[]?> CacheCoverArtThumbnail(string albumName)
        {
            using var saveStream = new MemoryStream();

            await Task.Run(async () =>
            {
                var tracks = GetTracksForAlbum(albumName);
                if (tracks.Count == 0) return;

                var track = tracks[0];
                var metadata = (await BackendManager.CreateAndLoadBackendAndGetMetadataAsync(track.Path)).metadata;
                var coverArt = metadata?.CoverArt;
                if (coverArt is null || coverArt.Length == 0) return;

                using var imageStream = new MemoryStream(coverArt);
                using var thumbnail = Bitmap.DecodeToWidth(imageStream, 48);
                thumbnail.Save(saveStream);

                Database.GetCollection<CachedCoverArt>("CachedCoverArt").Insert(new CachedCoverArt { Album = albumName, Cover = saveStream.ToArray() });
            });
            
            return saveStream.Length == 0 ? null : saveStream.ToArray();
        }

        private void HandleImportUndoNotification(string[] tracks)
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                var notification = new Notification(viewModel)
                {
                    ContentText = string.Format(Properties.Resources.NOTIFICATION_IMPORTED, tracks.Length),
                    Type = NotificationType.Success,
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromSeconds(5),
                    ButtonText = Properties.Resources.NOTIFICATION_IMPORT_UNDO,
                    IsTransient = true,
                    OnButtonClicked = () =>
                    {
                        var matchingIDs = GetAllTracks().Where(x => tracks.Contains(x.Path)).Select(x => x.Id);
                        foreach (var id in matchingIDs)
                        {
                            Database.GetCollection<DatabaseTrack>(TracksCollectionName).Delete(id);
                        }
                        TracksUpdated?.Invoke(null, tracks);
                        return true;
                    }
                };
                viewModel.Notifications.Add(notification);
            });
        }
    }

    public class CachedCoverArt
    {
        public int Id { get; set; }

        public string Album { get; set; } = string.Empty;

        public required byte[] Cover { get; set; }
    }

    //public class DatabaseQueue
    //{
    //    public int DatabaseQueueId { get; set; }
    //    public List<string> Queue { get; set; }
    //    public int QueuePosition { get; set; }
    //}
}
