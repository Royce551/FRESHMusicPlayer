using Avalonia.Controls;
using Avalonia.Threading;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.Handlers;
using FRESHMusicPlayer.Handlers.PlaybackIntegrations;
using FRESHMusicPlayer.Linux.DBus;
using FRESHMusicPlayer.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;
using Status = FRESHMusicPlayer.Handlers.PlaybackIntegrations.PlaybackStatus;

namespace FRESHMusicPlayer.Linux.Platform
{
    public class MPRISIntegration : IPlaybackIntegration
    {
        private DBusMediaPlayer? mediaPlayer;

        public MPRISIntegration(MainViewModel viewModel, Window window)
        {
            // The generated handler captures the current synchronization context.
            Dispatcher.UIThread.Post(() => _ = InitializeAsync(viewModel, window));
        }

        private async Task InitializeAsync(MainViewModel viewModel, Window window)
        {
            try
            {
                if (string.IsNullOrEmpty(DBusAddress.Session))
                {
                    LoggingHandler.Log("MPRIS: No session bus available.");
                    return;
                }

                using var connection = new DBusConnection(DBusAddress.Session);
                await connection.ConnectAsync();

                using var handler = new DBusMediaPlayer(connection, viewModel, window);
                mediaPlayer = handler;
                connection.AddMethodHandler(handler);
                await connection.RequestNameAsync($"org.mpris.MediaPlayer2.FRESHMusicPlayer.instance{Environment.ProcessId}");
                await connection.DisconnectedAsync();
            }
            catch (Exception ex)
            {
                LoggingHandler.Log($"MPRIS: {ex.Message}");
            }
            finally
            {
                mediaPlayer = null;
            }
        }

        public void Close() { }

        public Task UpdateAsync(IMetadataProvider track, Status status)
        {
            mediaPlayer?.UpdateMetadata(track, status);
            return Task.CompletedTask;
        }
    }

    sealed class DBusMediaPlayer : DBusHandler, IDisposable,
        IMediaPlayer2Handler, IMediaPlayer2Properties,
        IPlayerHandler, IPlayerProperties
    {
        private readonly MainViewModel viewModel;
        private readonly Window window;
        private Player Player => viewModel.Player;
        private IMetadataProvider? currentTrack;
        private ObjectPath trackId;
        private long trackNumber;
        private bool lastShuffle;
        private double lastVolume;
        private string lastLoopStatus;
        private bool lastCanSeek;

        public DBusMediaPlayer(DBusConnection connection, MainViewModel viewModel, Window window)
            : base(connection, "/org/mpris/MediaPlayer2", handlesChildPaths: false)
        {
            this.viewModel = viewModel;
            this.window = window;
            lastShuffle = Shuffle;
            lastVolume = Volume;
            lastLoopStatus = LoopStatus;
            lastCanSeek = CanSeek;
            if (Player.FileLoaded && !Player.IsLoading)
                UpdateMetadata(Player.Metadata, Player.Paused ? Status.Paused : Status.Playing, emit: false);

            viewModel.ShuffleOrRepeatChanged += SyncShuffleAndRepeat;
            viewModel.ProgressTimer.Tick += SyncProperties;
        }

        public void Dispose()
        {
            viewModel.ShuffleOrRepeatChanged -= SyncShuffleAndRepeat;
            viewModel.ProgressTimer.Tick -= SyncProperties;
        }

        public bool CanQuit => true;
        public bool CanRaise => true;
        public bool HasTrackList => false;
        public string Identity => "FRESHMusicPlayer";
        public string DesktopEntry => "";
        public string[] SupportedUriSchemes => ["file"];
        public string[] SupportedMimeTypes => ["audio/mpeg", "audio/ogg", "audio/flac", "audio/wav", "audio/mp4"];
        public bool CanSetFullscreen => false;
        public bool Fullscreen
        {
            get => window.WindowState == WindowState.FullScreen;
            set { }
        }

        public string PlaybackStatus { get; private set; } = "Stopped";
        public Dictionary<string, VariantValue> Metadata { get; private set; } = new();
        public long Position => Player.FileLoaded ? Player.CurrentTime.Ticks / 10 : 0;
        public double MinimumRate => 1;
        public double MaximumRate => 1;
        public bool CanGoNext => true;
        public bool CanGoPrevious => true;
        public bool CanPlay => true;
        public bool CanPause => true;
        public bool CanSeek => Player.FileLoaded && !Player.IsLoading && Player.TotalTime > TimeSpan.Zero;
        public bool CanControl => true;

        public double Rate
        {
            get => 1;
            set
            {
                if (value == 0 && Player.FileLoaded && !Player.Paused)
                    viewModel.Paused = true;
            }
        }

        public string LoopStatus
        {
            get => Player.Queue.RepeatMode switch
            {
                RepeatMode.RepeatOne => "Track",
                RepeatMode.RepeatAll => "Playlist",
                _ => "None"
            };
            set
            {
                viewModel.SetRepeatMode(value switch
                {
                    "None" => RepeatMode.None,
                    "Track" => RepeatMode.RepeatOne,
                    "Playlist" => RepeatMode.RepeatAll,
                    _ => throw new ArgumentException("Invalid loop status.")
                });
            }
        }

        public bool Shuffle
        {
            get => Player.Queue.Shuffle;
            set
            {
                if (value == Shuffle) return;
                viewModel.ToggleShuffle();
            }
        }

        public double Volume
        {
            get => viewModel.Volume;
            set
            {
                if (!double.IsFinite(value)) throw new ArgumentException("Invalid volume.");
                viewModel.Volume = Math.Clamp(value, 0, 1);
                SyncProperties();
            }
        }

        private void SyncShuffleAndRepeat(object? sender, EventArgs e)
        {
            if (lastShuffle != Shuffle)
            {
                lastShuffle = Shuffle;
                Connection.EmitPropertyChanged(Path, this, PlayerProperty.Shuffle);
            }
            if (lastLoopStatus != LoopStatus)
            {
                lastLoopStatus = LoopStatus;
                Connection.EmitPropertyChanged(Path, this, PlayerProperty.LoopStatus);
            }
        }

        private void SyncProperties(object? sender = null, EventArgs? e = null)
        {
            if (lastVolume != Volume)
            {
                lastVolume = Volume;
                Connection.EmitPropertyChanged(Path, this, PlayerProperty.Volume);
            }
            if (lastCanSeek != CanSeek)
            {
                lastCanSeek = CanSeek;
                Connection.EmitPropertyChanged(Path, this, PlayerProperty.CanSeek);
            }
        }

        public void UpdateMetadata(IMetadataProvider track, Status status, bool emit = true)
        {
            if (status == Status.Changing)
            {
                currentTrack = null;
                return;
            }

            // The view model can finish its stop animation after a new track starts.
            if (status == Status.Stopped && Player.FileLoaded) return;
            string nextStatus = status switch
            {
                Status.Playing => "Playing",
                Status.Paused => "Paused",
                _ => "Stopped"
            };
            bool statusChanged = PlaybackStatus != nextStatus;
            PlaybackStatus = nextStatus;

            IMetadataProvider? nextTrack = nextStatus == "Stopped" ? null : track;
            if (!ReferenceEquals(currentTrack, nextTrack) || (nextTrack == null && Metadata.Count != 0))
            {
                currentTrack = nextTrack;
                Metadata = nextTrack == null ? new() : CreateMetadata(nextTrack);
                if (emit) Connection.EmitPropertyChanged(Path, this, PlayerProperty.Metadata);
            }
            if (emit && statusChanged)
                Connection.EmitPropertyChanged(Path, this, PlayerProperty.PlaybackStatus);
            if (emit) SyncProperties();
        }

        private Dictionary<string, VariantValue> CreateMetadata(IMetadataProvider track)
        {
            trackId = new ObjectPath($"/org/mpris/MediaPlayer2/Track/{++trackNumber}");
            var metadata = new Dictionary<string, VariantValue>
            {
                ["mpris:trackid"] = trackId,
                ["mpris:length"] = CanSeek ? Player.TotalTime.Ticks / 10 : track.Length * 1_000_000L,
                ["xesam:artist"] = VariantValue.Array(track.Artists ?? []),
                ["xesam:album"] = track.Album ?? "",
                ["xesam:title"] = track.Title ?? ""
            };

            var cover = track.CoverArt;
            if (cover is null || cover.Length == 0) return metadata;

            var mime = FindMimeType(cover);
            if (mime is not null)
                metadata["mpris:artUrl"] = $"data:{mime};base64,{Convert.ToBase64String(cover)}";
            return metadata;
        }

        private static string? FindMimeType(ReadOnlySpan<byte> cover)
        {
            if (cover.StartsWith("BM"u8)) return "image/bmp";
            if (cover.StartsWith("GIF8"u8)) return "image/gif";
            if (cover.StartsWith<byte>([0xff, 0xd8, 0xff])) return "image/jpeg";
            if (cover.StartsWith<byte>([0x89, 0x50, 0x4e, 0x47])) return "image/png";
            if (cover.StartsWith("II*\0"u8)) return "image/tiff";
            return null;
        }

        ValueTask IMediaPlayer2Handler.RaiseAsync()
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
            return default;
        }

        ValueTask IMediaPlayer2Handler.QuitAsync()
        {
            Dispatcher.UIThread.Post(window.Close);
            return default;
        }

        async ValueTask IPlayerHandler.NextAsync()
        {
            if (!Player.FileLoaded || Player.IsLoading) return;
            bool paused = Player.Paused;
            await Player.NextAsync();
            if (paused && Player.FileLoaded) viewModel.Paused = true;
        }

        async ValueTask IPlayerHandler.PreviousAsync()
        {
            if (!Player.FileLoaded || Player.IsLoading || Player.Queue.Position <= 1) return;
            bool paused = Player.Paused;
            await Player.PreviousAsync();
            if (paused && Player.FileLoaded) viewModel.Paused = true;
        }

        ValueTask IPlayerHandler.PauseAsync()
        {
            if (Player.FileLoaded && !Player.Paused) viewModel.Paused = true;
            return default;
        }

        ValueTask IPlayerHandler.PlayPauseAsync()
        {
            if (!Player.FileLoaded) return PlayAsync();
            viewModel.TogglePause();
            return default;
        }

        ValueTask IPlayerHandler.StopAsync()
        {
            if (Player.FileLoaded)
            {
                Player.Stop();
                UpdateMetadata(Player.Metadata, Status.Stopped);
            }
            return default;
        }

        ValueTask IPlayerHandler.PlayAsync() => PlayAsync();

        private async ValueTask PlayAsync()
        {
            if (Player.FileLoaded)
            {
                if (Player.Paused) viewModel.Paused = false;
                return;
            }

            if (Player.IsLoading || Player.Queue.Queue.Count == 0) return;
            // FMP's queue position points at the next track. Restart the stopped one.
            Player.Queue.Position = Math.Clamp(Player.Queue.Position - 1, 0, Player.Queue.Queue.Count - 1);
            await Player.PlayAsync();
        }

        ValueTask IPlayerHandler.SeekAsync(long offset)
        {
            if (!CanSeek) return default;
            long position = Position;
            if (offset > Player.TotalTime.Ticks / 10 - position)
                return ((IPlayerHandler)this).NextAsync();

            SeekTo(Math.Max(0, position + offset));
            return default;
        }

        ValueTask IPlayerHandler.SetPositionAsync(ObjectPath trackId, long position)
        {
            if (CanSeek && currentTrack != null && this.trackId.Equals(trackId) && position >= 0 && position <= Player.TotalTime.Ticks / 10)
                SeekTo(position);
            return default;
        }

        private void SeekTo(long microseconds)
        {
            Player.CurrentTime = TimeSpan.FromTicks(microseconds * 10);
            Connection.EmitSeeked(Path, Position);
        }

        async ValueTask IPlayerHandler.OpenUriAsync(string uri)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var file) || !file.IsFile ||
                !file.IsLoopback || !File.Exists(file.LocalPath))
                throw new ArgumentException("Expected an existing local file URI.");

            await Player.PlayAsync(file.LocalPath);
        }

        ValueTask IMediaPlayer2Handler.HandleGetPropertyAsync(IMediaPlayer2Handler.GetPropertyContext context)
            => context.Handle(this);

        ValueTask IMediaPlayer2Handler.HandleGetAllPropertiesAsync(IMediaPlayer2Handler.GetAllPropertiesContext context)
            => context.Handle(this);

        ValueTask IMediaPlayer2Handler.HandleSetPropertyAsync(IMediaPlayer2Handler.SetPropertyContext context)
            => context.Handle(this);

        ValueTask IPlayerHandler.HandleGetPropertyAsync(IPlayerHandler.GetPropertyContext context)
            => context.Handle(this);

        ValueTask IPlayerHandler.HandleGetAllPropertiesAsync(IPlayerHandler.GetAllPropertiesContext context)
            => context.Handle(this);

        ValueTask IPlayerHandler.HandleSetPropertyAsync(IPlayerHandler.SetPropertyContext context)
            => context.Handle(this);
    }
}
