using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.Handlers;
using FRESHMusicPlayer.Handlers.PlaybackIntegrations;
using FRESHMusicPlayer.Utilities;
using FRESHMusicPlayer.Utilities.ColorQuantization;
using FRESHMusicPlayer.Views;
using FRESHMusicPlayer.Views.TagEditor;
using FRESHMusicPlayer.ViewModels.TagEditor;
using LiteDB;
using NReplayGain;
using SIADL.Avalonia;
using Splat;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels;

public partial class MainViewModel : ViewModelBase, IRecipient<PropertyChangedMessage<bool>>
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavbarVisible))]
    public partial Control? SelectedView { get; set; }

    private ViewModelBase? selectedViewModel;

    public bool IsNavbarVisible => true;

    public Player Player { get; private set; }

    public GUILibrary Library { get; private set; }

    public MainWindow MainWindow { get; private set; } = default!;

    public ConfigurationFile Config { get; private set; } = default!;

    public HttpClient HttpClient { get; private set; }

    public ObservableCollection<Notification> Notifications { get; private set; } = new ObservableCollection<Notification>();

    /// <summary>
    /// This is for the designer. Should not be used for any other purpose.
    /// </summary>
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
    public MainViewModel()
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
    {
    }

    public MainViewModel(MainWindow mainWindow, string[] initialFiles, ConfigurationFile config)
    {
        MainWindow = mainWindow;
        Config = config;

        if (!Design.IsDesignMode)
        {
        }

        Dispatcher.UIThread.UnhandledException += UIThread_UnhandledException;

        var platformWrapper = Locator.Current.GetService<IPlatformWrapper>() ?? throw new PlatformNotSupportedException();
        BackendManager.LoadBackend(platformWrapper.GetPlatformAudioBackend(this, mainWindow));
        platformWrapper.SetupFMPCore();

        Player = new Player();
        Player.SongLoading += Player_SongLoading;
        Player.SongChanged += Player_SongChanged;
        Player.SongStopped += Player_SongStopped;
        Player.SongException += Player_SongException;

        Directory.CreateDirectory(App.DataFolderLocation);

        LiteDatabase library;
        //try
        //{
        library = new LiteDatabase(Path.Combine(App.DataFolderLocation, "database.fdb3"));

        Library = new GUILibrary(library, this);
        //}
        //catch (IOException)
        //{
        //    // TODO: single instance handling
        //}

        IsActive = true;
        UpdateRequestedTheme();

        HttpClient = new HttpClient();
        HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"FRESHMusicPlayer/{Assembly.GetEntryAssembly()!.GetName().Version} ( https://github.com/Royce551/FRESHMusicPlayer )");

        StartIntegrations();

        ProgressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        ProgressTimer.Tick += ProgressTimer_Tick;

        PlaybackIntegrations.Add(platformWrapper.GetPlatformPlaybackIntegration(this, MainWindow));

        Notifications.CollectionChanged += Notifications_CollectionChanged;

        if (Config.Page != Page.Fullscreen) NavigateTo(Config.Page);
        else NavigateTo(Page.Import);

        if (initialFiles.Length > 0)
        {
            Player.Queue.Add(initialFiles);
            _ = Player.PlayAsync();
        }
        else if (Config.PersistenceQueue != null)
        {
            Player.Queue.Clear();
            Player.Queue.Add(Config.PersistenceQueue);
            Player.Queue.Position = Config.PersistenceQueuePosition - 1; // because fmp's queue position is "the track that plays next"
            _ = Dispatcher.UIThread.Invoke(async () =>    // ordering matters, however it can be fire and forget
            {
                await Player.PlayAsync();
                Paused = true;
            });
        }

        if (Config.PersistenceRepeatMode != null) Player.Queue.RepeatMode = Config.PersistenceRepeatMode.Value;
        if (Config.PersistenceShuffle != null) Player.Queue.Shuffle = Config.PersistenceShuffle.Value;

    }

    private void UIThread_UnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        string logPath = Path.Combine(App.DataFolderLocation, "Logs");
        string fileName = $"{DateTime.Now:s}.txt".Replace(':', '-');
        if (!Directory.Exists(logPath)) Directory.CreateDirectory(logPath);
        File.WriteAllText(Path.Combine(logPath, fileName),
            $"FRESHMusicPlayer {Assembly.GetEntryAssembly()?.GetName().Version}\n" +
            $"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}\n" +
            $"{Environment.OSVersion.VersionString}\n" +
            $"{e.Exception}");
        Notifications.Add(new Notification(this)
        {
            ContentText = Properties.Resources.NOTIFICATION_UNHANDLED_ERROR,
            ButtonText = Properties.Resources.NOTIFICATION_OPEN_DEBUG_LOG,
            Type = NotificationType.Failure,
            DisplayAsToast = true,
            OnButtonClicked = () =>
            {
                SIADLUtilities.OpenURL(logPath);
                SIADLUtilities.OpenURL(Path.Combine(logPath, fileName));
                return true;
            }
        });

        e.Handled = true;
    }

    public bool NotificationsNotEmpty => Notifications.Count > 0;
    public string? CurrentNotificationStatusBarText => Notifications.FirstOrDefault(x => !string.IsNullOrEmpty(x.StatusBarText))?.StatusBarText ?? null;

    public ObservableCollection<Notification> ActiveToastNotifications { get; private set; } = new();
    public bool ShowToastNotifications => SidePaneView is not NotificationsView;

    private void Notifications_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(NotificationsNotEmpty));
        OnPropertyChanged(nameof(CurrentNotificationStatusBarText));

        if (e.Action == NotifyCollectionChangedAction.Move) return;
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var notification in ActiveToastNotifications.ToArray())
                _ = HideToastAsync(notification);
            return;
        }

        if (e.OldItems is not null)
        {
            foreach (Notification notification in e.OldItems)
                _ = HideToastAsync(notification);
        }

        if (e.NewItems is not null)
        {
            foreach (Notification notification in e.NewItems)
                ShowToast(notification);
        }
    }

    private void ShowToast(Notification notification)
    {
        if (!notification.DisplayAsToast) return;

        ActiveToastNotifications.Add(notification);
        if (notification.ToastDisplayTime is null) return;

        notification.ToastTimer = new DispatcherTimer { Interval = notification.ToastDisplayTime.Value };
        notification.ToastTimer.Tick += (_, _) =>
        {
            if (notification.IsTransient) Notifications.Remove(notification);
            else _ = HideToastAsync(notification);
        };
        notification.ToastTimer.Start();
    }

    private async Task HideToastAsync(Notification notification)
    {
        if (!ActiveToastNotifications.Contains(notification)) return;

        notification.ToastTimer?.Stop();
        notification.ToastTimer = null;
        if (ShowToastNotifications) await MainWindow.AnimateToastOutAsync(notification);
        ActiveToastNotifications.Remove(notification);
    }

    private void ProgressTimer_Tick(object? sender, EventArgs e) => ProgressTick();

    public bool Paused
    {
        get => Player.Paused;
        set
        {
            if (Player.FileLoaded)
            {
                if (value)
                {
                    Player.Pause();
                    if (Player.FileLoaded)
                    {
                        WindowTitle = WindowName;
                        _ = UpdateIntegrationsAsync(PlaybackStatus.Paused);
                    }

                }
                else
                {
                    Player.Resume();
                    if (Player.FileLoaded)
                    {
                        WindowTitle = $"{Player.Metadata.Title} • {string.Join(", ", Player.Metadata.Artists)} - {WindowName}";
                        _ = UpdateIntegrationsAsync(PlaybackStatus.Playing);
                    }

                }
            }
            
            OnPropertyChanged(nameof(Player.Paused));
            MainWindow.UpdateIconStates();
        }
    }

    public void TogglePause() => Paused = !Paused;

    public async void Next() => await Player.NextAsync();

    public async void Previous()
    {
        if (!Player.FileLoaded) return;
        if (CurrentTimeSeconds <= 5) await Player.PreviousAsync();
        else
        {
            Player.CurrentTime = TimeSpan.FromSeconds(0);
            await AnimateProgressTo0Async();
        }
    }

    public void ToggleShuffle()
    {
        Player.Queue.Shuffle = !Player.Queue.Shuffle;
        MainWindow.UpdateIconStates();
    }

    public void ToggleRepeat()
    {
        if (Player.Queue.RepeatMode == RepeatMode.None) Player.Queue.RepeatMode = RepeatMode.RepeatAll;
        else if (Player.Queue.RepeatMode == RepeatMode.RepeatAll) Player.Queue.RepeatMode = RepeatMode.RepeatOne;
        else Player.Queue.RepeatMode = RepeatMode.None;
        MainWindow.UpdateIconStates();
    }

    private double volumeBeforeMute;
    public void ToggleMute()
    {
        if (Volume != 0)
        {
            volumeBeforeMute = Volume;
            Volume = 0;
        }
        else Volume = volumeBeforeMute; // set directly, otherwise it'll be log scaled
    }

    [ObservableProperty]
    public partial bool PauseAfterCurrentTrack { get; set; } = false;

    [ObservableProperty]
    public partial string WindowTitle { get; set; } = WindowName;

    [ObservableProperty]
    public partial string Title { get; set; } = Properties.Resources.MAINWINDOW_NOTHINGPLAYING;

    [ObservableProperty]
    public partial string Artist { get; set; } = Properties.Resources.MAINWINDOW_NOTHINGPLAYING;

    [ObservableProperty]
    public partial string ProgressIndicator1 { get; set; } = "00:00";

    [ObservableProperty]
    public partial string ProgressIndicator2 { get; set; } = "00:00";

    //private double currentTimeSeconds = 0;
    public double CurrentTimeSeconds
    {
        get
        {
            if (Player.FileLoaded) return Player.CurrentTime.TotalSeconds;
            else return 0;
        }
        set
        {
            if (IsDragging && Player.FileLoaded)
                Player.CurrentTime = TimeSpan.FromSeconds(value);
        }
    }

    [ObservableProperty]
    public partial double TotalTimeSeconds { get; set; } = 1;

    [ObservableProperty]
    public partial Bitmap? CoverArt { get; set; } = null;

    [ObservableProperty]
    public partial Bitmap? CoverArtFullSize { get; set; } = null;

    public const string WindowName = "FRESHMusicPlayer";

    public DispatcherTimer ProgressTimer { get; private set; }

    private void ProgressTick()
    {
        if (!Player.FileLoaded) return;

        var time = Player.CurrentTime;
        var totalTime = Player.TotalTime;
        TotalTimeSeconds = totalTime.TotalSeconds;

        var currentTimeString = time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");
        string totalTimeString;
        if (Config.ShowRemainingTime)
        {
            var remainingTime = time - totalTime;
            totalTimeString = $"-{remainingTime.ToString(remainingTime.TotalHours <= -1 ? @"h\:mm\:ss" : @"mm\:ss")}";
        }
        else totalTimeString = totalTime == TimeSpan.Zero ? "∞" : totalTime.ToString(totalTime.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss");

        ProgressIndicator1 = currentTimeString;
        ProgressIndicator2 = totalTimeString;

        if (Config.ShowTimeInWindow) WindowTitle = $"{currentTimeString}/{totalTimeString} - {WindowName}";

        OnPropertyChanged(nameof(CurrentTimeSeconds));

        Player.AvoidNextQueue = false;
        ProgressTimer.Start();
    }

    public void ToggleShowRemainingTime()
    {
        var newShowRemainingTime = !Config.ShowRemainingTime;

        Config.ShowRemainingTime = newShowRemainingTime;
        //if (ProgressTimer.IsEnabled && !newShowRemainingTime)
        //{
        //    if (Player.CurrentBackend.TotalTime.TotalSeconds != 0) ProgressIndicator2 = Player.CurrentBackend.TotalTime.ToString(@"mm\:ss");
        //    else ProgressIndicator2 = "∞";
        //}
        ProgressTick();
    }

    private async void Player_SongException(object? sender, PlaybackExceptionEventArgs e)
    {
        var message = new StringBuilder();
        var metadata = await Library.GetFallbackTrackAsync(Player.FilePath);

        message.AppendLine($"\"{string.Join(", ", metadata.Artists)} - {metadata.Title}\" could not be played. The file type may not be supported.");
        LoggingHandler.Log("Song Exception:");
        foreach (var exception in e.Exceptions)
        {
            LoggingHandler.Log(exception.ToString());
        }

        if (Player.Queue.Position < Player.Queue.Queue.Count)
        {
            message.AppendLine(Properties.Resources.NOTIFICATION_SKIPPED_TRACK);
            await Task.Delay(100); // it's a little silly but it works
            Dispatcher.UIThread.Invoke(() => Next());
        }
        
        Notifications.Add(new Notification(this)
        {
            ContentText = message.ToString(),
            DisplayAsToast = true,
            ToastDisplayTime = TimeSpan.FromMinutes(1),
            Type = NotificationType.Failure
        });
    }

    private bool coverArtIsVisible = false;
    public bool SetCoverArtVisibility(bool show)
    {
        if (show && !coverArtIsVisible)
        {
            coverArtIsVisible = true;
            _ = MainWindow.AnimateCoverArtShowAsync();
            return true;
        }
        else if (!show && coverArtIsVisible)
        {
            coverArtIsVisible = false;
            _ = MainWindow.AnimateCoverArtHideAsync();
            return true;
        }
        return false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MainContentMargin))]
    [NotifyPropertyChangedFor(nameof(SidePanePadding))]
    public partial bool IsContentFullscreen { get; set; } = false;

    private static readonly Thickness controlsMargin = new(0, 27, 0, 84);
    public Thickness MainContentMargin => IsContentFullscreen ? default : controlsMargin;
    public Thickness SidePanePadding => IsContentFullscreen && !AreControlsHidden ? controlsMargin : default;

    private bool areControlsHidden = false;
    public bool AreControlsHidden => areControlsHidden;

    public bool SetControlsVisibility(bool show, bool animate = true)
    {
        if (animate && areControlsHidden == !show) return false;

        areControlsHidden = !show;
        OnPropertyChanged(nameof(SidePanePadding));
        _ = MainWindow.AnimateControlsAsync(show, animate);
        return true;
    }

    private async void Player_SongStopped(object? sender, PlaybackStoppedEventArgs e)
    {
        ProgressTimer.Stop();

        if (e.IsEndOfPlayback)
        {
            WindowTitle = WindowName;
            SetCoverArtVisibility(false);
            await AnimateProgressTo0Async();
            OnPropertyChanged(nameof(CurrentTimeSeconds));
            ProgressIndicator1 = ProgressIndicator2 = "00:00";
            Title = Artist = Properties.Resources.MAINWINDOW_NOTHINGPLAYING;
            CoverArt = null;
            _ = UpdateIntegrationsAsync(PlaybackStatus.Stopped);
        }
        else
        {
            WindowTitle = string.Format(Properties.Resources.MAINWINDOW_LOADING_TITLE, WindowName);
            Title = Properties.Resources.MAINWINDOW_LOADING;
            Artist = Properties.Resources.MAINWINDOW_LOADING;
            //CoverArt = null;
            _ = UpdateIntegrationsAsync(PlaybackStatus.Changing);
        }
    }

    private IMetadataProvider? previousMetadata;

    private async void Player_SongChanged(object? sender, EventArgs e)
    {
        if (!Player.FileLoaded)
        {
            Debug.WriteLine("This is weird");
            return;
        }

        // TODO: handle exceptions
        WindowTitle = $"{Player.Metadata.Title} • {string.Join(", ", Player.Metadata.Artists)} - {WindowName}";
        Title = Player.Metadata.Title;
        Artist = string.Join(", ", Player.Metadata.Artists) == "" ? Properties.Resources.MAINWINDOW_NOARTIST : string.Join(", ", Player.Metadata.Artists);

        if (Player.CurrentBackend.TotalTime.TotalSeconds != 0) ProgressIndicator2 = Player.CurrentBackend.TotalTime.ToString(@"mm\:ss");
        else ProgressIndicator2 = "∞";

        if (Player.Metadata.CoverArt is not { Length: > 0 })
        {
            CoverArt = null;
            CoverArtFullSize = null;
            SetCoverArtVisibility(false);
            CoverArtChanged?.Invoke(null, EventArgs.Empty);
        }
        else _ = LoadCoverArtAsync();  

        _ = UpdateIntegrationsAsync(PlaybackStatus.Playing);
        UpdateEqualizer();
        UpdateReplayGain();

        if (PauseAfterCurrentTrack)
        {
            TogglePause();
            PauseAfterCurrentTrack = false;
        }

        MainWindow.UpdateIconStates();

        await AnimateProgressTo0Async();

        TotalTimeSeconds = Player.TotalTime.TotalSeconds;
        ProgressTimer.Start();  
    }
    public event EventHandler<EventArgs>? CoverArtChanged;

    private async Task LoadCoverArtAsync()
    {
        var coverChanged = !(previousMetadata?.CoverArt?.SequenceEqual(Player.Metadata.CoverArt) ?? false);
        if (previousMetadata == null || coverChanged || CoverArt == null)
        {
            await Task.Run(() =>
            {
                CoverArt = Bitmap.DecodeToWidth(new MemoryStream(Player.Metadata.CoverArt), 128);
                CoverArtFullSize = Bitmap.DecodeToWidth(new MemoryStream(Player.Metadata.CoverArt), 900); // doing these separately for clearer results
            });
            if (!coverArtIsVisible && currentSidePanePath != "FRESHMusicPlayer.TrackInfo")
                SetCoverArtVisibility(true);
            CoverArtChanged?.Invoke(null, EventArgs.Empty);
        }

        previousMetadata = Player.Metadata;
        _ = ApplyCoverArtAccentColorAsync();
    }

    public async Task ApplyCoverArtAccentColorAsync()
    {
        var coverArt = CoverArt;
        if (!Config.PreferCoverArtSeekBar || !Player.FileLoaded || coverArt is null)
        {
            return;
        }

        var palette = await Task.Run(() => CoverArtAccentColors.ExtractPalette(coverArt));
        if (palette.Count == 0)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (CoverArt != coverArt || !Config.PreferCoverArtSeekBar)
            {
                return;
            }

            var app = (App)Application.Current!;
            var isDarkTheme = MainWindow.ActualThemeVariant == ThemeVariant.Dark;
            var (primaryColor, secondaryColor) = CoverArtAccentColors.SelectColors(palette, isDarkTheme);
            app.ApplyAccentColor(primaryColor, secondaryColor);
        });
    }

    public bool IsDragging { get; set; } = false;

    private async Task AnimateProgressTo0Async()
    {
        await MainWindow.AnimateProgressTo0Async();
    }

    private void Player_SongLoading(object? sender, EventArgs e)
    {

    }

    public double Volume
    {
        get => Config.Volume;
        set
        {
            OnPropertyChanged(nameof(Volume));
            Config.Volume = value;

            Player.Volume = (float)value * replayGainAdjustment;
            //UpdateVolume();
        }
    }

    //private void UpdateVolume()
    //{
    //    if (Config.Volume > 0.99) Player.Volume = 1;
    //    else if (Config.Volume < 0.01) Player.Volume = 0;
    //    else Player.Volume = (float)(((Math.Pow(Math.E, Math.Log(40) * Config.Volume)) / 40) * 1.066 - 0.02745);
    //}

    public void UpdateEqualizer()
    {
        if (Player.FileLoaded && Player.CurrentBackend is ISupportEqualization equalizableBackend)
        {
            LoggingHandler.Log("EQ: Applying");
            equalizableBackend.EqualizerBands = new List<EqualizerBand>()
            {
                new(){ Bandwidth = 1f, Frequency = 60, Gain = (float)Config.SEqualizerBand1 },
                new(){ Bandwidth = 1f, Frequency = 150, Gain = (float)Config.SEqualizerBand2 },
                new(){ Bandwidth = 1f, Frequency = 400, Gain = (float)Config.SEqualizerBand3 },
                new(){ Bandwidth = 1f, Frequency = 1000, Gain = (float)Config.SEqualizerBand4 },
                new(){ Bandwidth = 1f, Frequency = 2400, Gain = (float)Config.SEqualizerBand5 },
                new(){ Bandwidth = 1f, Frequency = 6000, Gain = (float)Config.SEqualizerBand6 },
                new(){ Bandwidth = 1f, Frequency = 15000, Gain = (float)Config.SEqualizerBand7 },
            }.Where(band => band.Gain != 0).ToList();
            equalizableBackend.UpdateEqualizer();
        }
        else LoggingHandler.Log("EQ: Not applying");
    }

    private float replayGainAdjustment = 0;
    public void UpdateReplayGain()
    {
        if (!Config.UseReplayGain)
        {
            replayGainAdjustment = 1;
            return;
        }

        if (Player.Metadata is FileMetadataProvider file)
        {
            replayGainAdjustment = 1;

            float albumGain = 0;
            float albumPeak = 1;
            bool albumGainIsPresent = false;

            float trackGain = 0;
            float trackPeak = 1;
            bool trackGainIsPresent = false;

            var atlTrack = file.ATLTrack;
            var fields = atlTrack.AdditionalFields;
            var albumGainField = InterfaceUtils.GetReplayGainField(atlTrack, "replaygain_album_gain");
            if (fields.TryGetValue(albumGainField, out var albumGainText))
            {
                float.TryParse(albumGainText.Replace("dB", string.Empty).Trim(), out albumGain);
                albumGainIsPresent = true;
            }

            var trackGainField = InterfaceUtils.GetReplayGainField(atlTrack, "replaygain_track_gain");
            if (fields.TryGetValue(trackGainField, out var trackGainText))
            {
                float.TryParse(trackGainText.Replace("dB", string.Empty).Trim(), out trackGain);
                trackGainIsPresent = true;
            }

            var albumPeakField = InterfaceUtils.GetReplayGainField(atlTrack, "replaygain_album_peak");
            if (fields.TryGetValue(albumPeakField, out var albumPeakText))
            {
                float.TryParse(albumPeakText.Trim(), out albumPeak);
            }

            var trackPeakField = InterfaceUtils.GetReplayGainField(atlTrack, "replaygain_track_peak");
            if (fields.TryGetValue(trackPeakField, out var trackPeakText))
            {
                float.TryParse(trackPeakText.Trim(), out trackPeak);
            }

            float decibelsToAdjust = 0;
            float peak = 0;
            if (Config.PerformReplayGainByTrack)
            {
                decibelsToAdjust = trackGainIsPresent ? trackGain : albumGain;
                peak = trackPeak;
            }
            else if (Config.PerformReplayGainByAlbum)
            {
                decibelsToAdjust = albumGainIsPresent ? albumGain : trackGain;
                peak = albumPeak;
            }

            if (!trackGainIsPresent && !albumGainIsPresent)
            {
                LoggingHandler.Log("ReplayGain: Using fallback adjustment");
                decibelsToAdjust = (float)Config.ReplayGainFallbackPreAmp;
                peak = 1;
            }
            else decibelsToAdjust += (float)Config.ReplayGainPreAmp;

            replayGainAdjustment = Math.Min((float)Math.Pow(10, decibelsToAdjust / 20), (1 / peak));
            LoggingHandler.Log($"ReplayGain: Specified adjustment is {decibelsToAdjust}dB and peak is {peak}. Applying adjustment of {replayGainAdjustment}");
        }
        Player.Volume = (float)Volume * replayGainAdjustment;
    }

    private bool isScanningReplayGain;

    public async Task ScanLibraryForReplayGainAsync(bool forceScanAll = false)
    {
        if (!OperatingSystem.IsWindows() || isScanningReplayGain)
        {
            return;
        }

        var platformWrapper = Locator.Current.GetService<IPlatformWrapper>()
            ?? throw new PlatformNotSupportedException();
        var libraryTracks = Library.GetAllTracks();
        var tracksRemaining = libraryTracks.Count;
        var notification = new Notification(this)
        {
            ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAIN, tracksRemaining),
            StatusBarText = Properties.Resources.NOTIFICATION_ADDINGREPLAYGAIN_HEADER,
            Type = NotificationType.Progress
        };

        isScanningReplayGain = true;
        try
        {
            Notifications.Add(notification);
            await Task.Run(() =>
            {
                string[] replayGainFields =
                [
                    "replaygain_track_gain",
                    "replaygain_album_gain",
                    "replaygain_track_peak",
                    "replaygain_album_peak"
                ];
                var tracksToWrite = new ConcurrentBag<ATL.Track>();
                var albums = libraryTracks.GroupBy(track => track.Album);
                Parallel.ForEach(albums, album =>
                {
                    var albumTracks = new List<ATL.Track>();
                    var shouldScanAlbum = forceScanAll;
                    foreach (var libraryTrack in album)
                    {
                        var path = libraryTrack.Path;
                        ATL.Track track;
                        try
                        {
                            if (!File.Exists(path))
                            {
                                throw new FileNotFoundException();
                            }

                            track = new ATL.Track(path);
                        }
                        catch
                        {
                            Dispatcher.UIThread.Invoke(() =>
                            {
                                Notifications.Add(new Notification(this)
                                {
                                    ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAINERROR, path),
                                    Type = NotificationType.Failure,
                                    DisplayAsToast = true
                                });
                                tracksRemaining--;
                                notification.ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAIN, tracksRemaining);
                            });
                            continue;
                        }

                        albumTracks.Add(track);
                        if (!shouldScanAlbum)
                        {
                            // One existing ReplayGain field is enough for a track to count as tagged.
                            var hasReplayGain = replayGainFields.Any(field =>
                            {
                                var fieldKey = InterfaceUtils.GetReplayGainField(track, field);
                                return track.AdditionalFields.ContainsKey(fieldKey);
                            });
                            shouldScanAlbum = !hasReplayGain;
                        }
                    }

                    if (!shouldScanAlbum)
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            tracksRemaining -= albumTracks.Count;
                            notification.ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAIN, tracksRemaining);
                        });
                        return;
                    }

                    var albumGain = new AlbumGain();
                    var trackGains = new List<(ATL.Track Track, double Gain, double Peak)>();
                    foreach (var track in albumTracks)
                    {
                        try
                        {
                            using var trackGainData = platformWrapper.CalculateReplayGainDataForTrack(track.Path);
                            var gain = trackGainData.GetGain();
                            var peak = trackGainData.GetPeak();
                            albumGain.AppendTrackData(trackGainData);
                            trackGains.Add((track, gain, peak));
                        }
                        catch
                        {
                            Dispatcher.UIThread.Invoke(() =>
                                Notifications.Add(new Notification(this)
                                {
                                    ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAINERROR, track.Path),
                                    Type = NotificationType.Failure,
                                    DisplayAsToast = true
                                }));
                        }

                        Dispatcher.UIThread.Invoke(() =>
                        {
                            tracksRemaining--;
                            notification.ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAIN, tracksRemaining);
                        });
                    }

                    if (trackGains.Count == 0)
                    {
                        return;
                    }

                    var albumGainText = $"{albumGain.GetGain()} dB";
                    var albumPeakText = $"{albumGain.GetPeak()}";
                    foreach (var (track, trackGain, trackPeak) in trackGains)
                    {
                        var trackGainField = InterfaceUtils.GetReplayGainField(track, "replaygain_track_gain");
                        var albumGainField = InterfaceUtils.GetReplayGainField(track, "replaygain_album_gain");
                        var trackPeakField = InterfaceUtils.GetReplayGainField(track, "replaygain_track_peak");
                        var albumPeakField = InterfaceUtils.GetReplayGainField(track, "replaygain_album_peak");

                        var fields = track.AdditionalFields;
                        var addedTrackGain = fields.TryAdd(trackGainField, $"{trackGain} dB");
                        var addedAlbumGain = fields.TryAdd(albumGainField, albumGainText);
                        var addedTrackPeak = fields.TryAdd(trackPeakField, $"{trackPeak}");
                        var addedAlbumPeak = fields.TryAdd(albumPeakField, albumPeakText);
                        if (addedTrackGain || addedAlbumGain || addedTrackPeak || addedAlbumPeak)
                        {
                            tracksToWrite.Add(track);
                        }
                    }
                });

                Dispatcher.UIThread.Invoke(() =>
                {
                    notification.ContentText = Properties.Resources.NOTIFICATION_WRITINGREPLAYGAIN;
                    notification.StatusBarText = notification.ContentText;
                    OnPropertyChanged(nameof(CurrentNotificationStatusBarText));
                });

                foreach (var track in tracksToWrite)
                {
                    bool saved;
                    try
                    {
                        saved = track.Save();
                    }
                    catch
                    {
                        saved = false;
                    }

                    if (saved)
                    {
                        continue;
                    }

                    Dispatcher.UIThread.Invoke(() =>
                        Notifications.Add(new Notification(this)
                        {
                            ContentText = string.Format(Properties.Resources.NOTIFICATION_ADDINGREPLAYGAINERROR, track.Path),
                            Type = NotificationType.Failure,
                            DisplayAsToast = true
                        }));
                }
            });
        }
        finally
        {
            Notifications.Remove(notification);
            isScanningReplayGain = false;
        }
    }

    public void HandleAppClosing()
    {
        Config.PersistenceQueue = [.. Player.Queue.Queue];
        Config.PersistenceQueuePosition = Player.Queue.Position;
        Config.PersistenceRepeatMode = Player.Queue.RepeatMode;
        Config.PersistenceShuffle = Player.Queue.Shuffle;

        Config.Save(Path.Combine(App.DataFolderLocation, "Configuration"));
        Library.Database?.Dispose();
    }

    private Dictionary<Page, (ViewModelBase vm, Control pg)> viewModelCache = new();
    public void NavigateTo(Page pageType, object? args = null, bool skipCache = false)
    {
        if (selectedViewModel is FullscreenViewModel)
        {
            // Keep Back one step away from the page that opened fullscreen.
            if (pageType == Page.Fullscreen) return;

            _ = OpenSidePaneAsync("FRESHMusicPlayer.FullscreenTab", 750, onLeft: true, libraryPage: CreatePageViewModel(pageType, args));
            return;
        }

        if (!skipCache && viewModelCache.TryGetValue(pageType, out var cachedPage) && ReferenceEquals(selectedViewModel, cachedPage.vm)) return;

        ShowPage(pageType, args, skipCache);
        backLog.Push((pageType, args, skipCache));
        forwardLog.Clear();
    }

    private static ViewModelBase CreatePageViewModel(Page pageType, object? args) => pageType switch
    {
        Page.Tracks => new TracksViewModel(),
        Page.Artists => new ArtistsViewModel(args as string),
        Page.Albums => new AlbumsViewModel(args as string),
        Page.Import => new ImportViewModel(),
        Page.Playlists => new PlaylistsViewModel(),
        Page.Fullscreen => new FullscreenViewModel(),
        _ => throw new InvalidOperationException()
    };

    private static Control CreateView(ViewModelBase page)
    {
        Control view = page switch
        {
            TracksViewModel => new TracksView(),
            ArtistsViewModel => new ArtistsView(),
            AlbumsViewModel => new AlbumsView(),
            ImportViewModel => new ImportView(),
            PlaylistsViewModel => new PlaylistsView(),
            FullscreenViewModel => new FullscreenView(),
            QueueViewModel => new QueueView(),
            SettingsViewModel => new SettingsView(),
            TrackInfoViewModel => new TrackInfoView(),
            LyricsViewModel => new LyricsView(),
            NotificationsViewModel => new NotificationsView(),
            SearchViewModel => new SearchView(),
            _ => new ContentControl()
        };
        view.DataContext = page;
        return view;
    }

    private void ShowPage(Page pageType, object? args, bool skipCache)
    {
        if (selectedViewModel is FullscreenViewModel && currentSidePanePath == "FRESHMusicPlayer.FullscreenTab")
            _ = CloseSidePaneAsync();

        ViewModelBase page;
        Control view;

        var pageIsInCache = viewModelCache.TryGetValue(pageType, out var cachedViewModel);

        if (selectedViewModel != null && !viewModelCache.Values.Any(x => ReferenceEquals(x.vm, selectedViewModel)))
        {
            selectedViewModel.OnNavigatingAway();
        }

        if (!skipCache && pageIsInCache)
        {
            page = cachedViewModel.vm;
            view = cachedViewModel.pg;
        }
        else
        {
            page = CreatePageViewModel(pageType, args);
            view = CreateView(page);

            if (!skipCache) viewModelCache[pageType] = (page, view);
            page.MainView = this;
            page.AfterPageLoaded();
        }

        SelectedView = view;
        selectedViewModel = page;

        Config.Page = pageType;

        OnPropertyChanged(nameof(TracksTabFontWeight));
        OnPropertyChanged(nameof(ArtistsTabFontWeight));
        OnPropertyChanged(nameof(AlbumsTabFontWeight));
        OnPropertyChanged(nameof(PlaylistsTabFontWeight));
        OnPropertyChanged(nameof(ImportTabFontWeight));
    }

    private Stack<(Page pageType, object? args, bool skipCache)> backLog = new(16);
    private Stack<(Page pageType, object? args, bool skipCache)> forwardLog = new(16);
    public void NavigateBack()
    {
        if (backLog.Count <= 1) return;

        var forwardPage = backLog.Pop();
        var lastPage = backLog.Peek();
        ShowPage(lastPage.pageType, lastPage.args, lastPage.skipCache);
        forwardLog.Push(forwardPage);
    }

    public void NavigateForward()
    {
        if (forwardLog.Count == 0) return;

        var nextPage = forwardLog.Pop();
        ShowPage(nextPage.pageType, nextPage.args, nextPage.skipCache);
        backLog.Push(nextPage);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowToastNotifications))]
    public partial Control? SidePaneView { get; set; }

    [ObservableProperty]
    public partial double SidePanelWidth { get; set; }

    private string? currentSidePanePath = null;

    public async Task OpenSidePaneAsync(string? path, double width, bool onLeft = false, ViewModelBase? libraryPage = null)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopLifetime && desktopLifetime.MainWindow is not null)
        {
            bool openInWindow = IsShiftHeld && path is not null;
            if (!openInWindow && currentSidePanePath is not null)
            {
                bool toggleOff = path == currentSidePanePath && libraryPage is null;
                await MainWindow.AnimateSidePaneOutAsync();
                if (SidePaneView?.DataContext is ViewModelBase previousPane)
                    previousPane.OnNavigatingAway();
                currentSidePanePath = null;
                SidePaneView = null;
                if (toggleOff) return;
            }

            if (path is null) return;

            ViewModelBase pane = libraryPage ?? path switch
            {
                "FRESHMusicPlayer.Queue" => new QueueViewModel(),
                "FRESHMusicPlayer.Settings" => new SettingsViewModel(this),
                "FRESHMusicPlayer.TrackInfo" => new TrackInfoViewModel(),
                "FRESHMusicPlayer.Lyrics" => new LyricsViewModel(this),
                "FRESHMusicPlayer.Notifications" => new NotificationsViewModel(this),
                "FRESHMusicPlayer.Search" => new SearchViewModel(),
                _ => new ViewModelBase()
            };
            pane.MainView = this;
            var view = CreateView(pane);
            if (openInWindow)
            {
                IsShiftHeld = false;
                var window = new Window
                {
                    Title = WindowName,
                    Content = view,
                    Width = 450,
                    Height = 750,
                    Topmost = true,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };
                window.Closed += (_, _) => pane.OnNavigatingAway();
                pane.AfterPageLoaded();
                window.Show(MainWindow);
                return;
            }

            currentSidePanePath = path;
            SidePaneView = view;
            pane.AfterPageLoaded();

            SidePanelWidth = width;
            await MainWindow.AnimateSidePaneInAsync(width, onLeft);
        }
    }

    public async Task CloseSidePaneAsync() => await OpenSidePaneAsync(null, 0);

    // this will need to be changed when tabs become more dynamic, but for now, this works
    public FontWeight TracksTabFontWeight => selectedViewModel is TracksViewModel ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight ArtistsTabFontWeight => selectedViewModel is ArtistsViewModel ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight AlbumsTabFontWeight => selectedViewModel is AlbumsViewModel ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight PlaylistsTabFontWeight => selectedViewModel is PlaylistsViewModel ? FontWeight.Bold : FontWeight.Normal;
    public FontWeight ImportTabFontWeight => selectedViewModel is ImportViewModel ? FontWeight.Bold : FontWeight.Normal;

    public void OpenTracksTab() => NavigateTo(Page.Tracks);
    public void OpenArtistsTab() => NavigateTo(Page.Artists);
    public void OpenAlbumsTab() => NavigateTo(Page.Albums);
    public void OpenPlaylistsTab() => NavigateTo(Page.Playlists);
    public void OpenImportTab() => NavigateTo(Page.Import);
    public async void OpenSettingsCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.Settings", 450);

    public async void OpenQueueCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.Queue", 300);

    public async void OpenTrackInfoCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.TrackInfo", 250, true);

    public async void OpenLyricsCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.Lyrics", 250, true);

    public async void OpenNotificationsCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.Notifications", 300);

    public async void OpenSearchCommand() => await OpenSidePaneAsync("FRESHMusicPlayer.Search", 300);

    public void OpenTagEditor()
    {
        var filePath = Player.FileLoaded && File.Exists(Player.FilePath) ? Player.FilePath : null;
        var window = new TagEditorWindow
        {
            DataContext = new TagEditorViewModel(filePath)
            {
                MainView = this
            }
        };

        window.Show(MainWindow);
    }

    public async Task OpenPlaylistManagement()
    {
        var window = new PlaylistManagementWindow();
        var vm = new PlaylistManagementViewModel(Player.FilePath)
        {
            MainView = this
        };
        window.DataContext = vm;
        await vm.UpdatePlaylistsAsync();

        await window.ShowDialog(MainWindow);
    }

    public async void OpenFullscreen() => NavigateTo(Page.Fullscreen, skipCache:true);
    public bool AutoQueueIsQueued { get; set; } = false;

    public void AddToQueueAndHandleAutoQueue(string[] filePaths)
    {
        if (AutoQueueIsQueued) Player.Queue.Clear();
        AutoQueueIsQueued = false;
        Player.Queue.Add(filePaths);
    }

    public void AddToQueueAndHandleAutoQueue(string filePath) => AddToQueueAndHandleAutoQueue([filePath]);

    public void GoToArtist()
    {
        NavigateTo(Page.Artists, Player.FileLoaded ? Player.Metadata.Artists[0] : null, true);
    }

    public void GoToAlbum()
    {
        NavigateTo(Page.Albums, Player.FileLoaded ? Player.Metadata.Album : null, true);
    }

    public List<IPlaybackIntegration> PlaybackIntegrations { get; } = new List<IPlaybackIntegration>();

    public async Task UpdateIntegrationsAsync(PlaybackStatus status)
    {
        await Task.WhenAll(PlaybackIntegrations.Select(x => x.UpdateAsync(Player.Metadata, status)));
    }

    private void StartIntegrations()
    {
        if (Config.IntegrateDiscordRichPresence) StartIntegration(new DiscordIntegration(HttpClient));
        if (Config.IntegrateLastFM) StartIntegration(new LastFMIntegration(this));
    }

    private void StartIntegration(IPlaybackIntegration integration)
    {
        if (!PlaybackIntegrations.Contains(integration))
            PlaybackIntegrations.Add(integration);
    }

    public void Receive(PropertyChangedMessage<bool> message)
    {
        if (message is { Sender: ConfigurationFile, PropertyName: nameof(ConfigurationFile.IntegrateDiscordRichPresence) })
        {
            if (Config.IntegrateDiscordRichPresence) StartIntegration(new DiscordIntegration(HttpClient));
            else
            {
                var discordIntegration = PlaybackIntegrations.OfType<DiscordIntegration>().FirstOrDefault();
                if (discordIntegration != null)
                {
                    discordIntegration.Close();
                    PlaybackIntegrations.Remove(discordIntegration);
                }
            }
        }
        else if (message is { Sender: ConfigurationFile, PropertyName: nameof(ConfigurationFile.IntegrateLastFM) })
        {
            if (Config.IntegrateLastFM) StartIntegration(new LastFMIntegration(this));
            else
            {
                var lastFMIntegration = PlaybackIntegrations.OfType<LastFMIntegration>().FirstOrDefault();
                if (lastFMIntegration != null)
                {
                    lastFMIntegration.Close();
                    PlaybackIntegrations.Remove(lastFMIntegration);
                }
            }
        }
        else if (message is { Sender: ConfigurationFile, PropertyName: nameof(ConfigurationFile.PreferDarkTheme) } or { Sender: ConfigurationFile, PropertyName: nameof(ConfigurationFile.PreferLightTheme) })
            UpdateRequestedTheme();
    }
 
    [ObservableProperty]
    public partial bool ShowDragDropOverlay { get; set; } = false;

    public void OpenMiniPlayer()
    {
        var miniplayer = new MiniPlayerWindow() { DataContext = new MiniPlayerViewModel(this) };
        miniplayer.Show(MainWindow);
    }

    [ObservableProperty]
    public partial bool IsShiftHeld { get; set; } = false;

    private bool CheckIfFileEndsWithAutoImportableFileExtension(string name) => name.EndsWith(".mp3")
        || name.EndsWith(".wav") || name.EndsWith(".m4a") || name.EndsWith(".ogg")
        || name.EndsWith(".flac") || name.EndsWith(".aiff")
        || name.EndsWith(".wma")
        || name.EndsWith(".aac");

    public async Task PerformAutoImportAsync()
    {
        var folders = Config.AutoImportPaths.ToArray();
        if (folders.Length > 0)
        {
            LoggingHandler.Log("Auto Import: Scanning for new tracks...");
            var notification = new Notification(this)
            {
                ContentText = Properties.Resources.NOTIFICATION_SCANNING,
                StatusBarText = Properties.Resources.NOTIFICATION_SCANNING,
                Type = NotificationType.Progress,
            };
            Notifications.Add(notification);
            await Task.Run(async () =>
            {
                var filesToImport = GetNonImportedFiles(folders);
                if (filesToImport.Count > 0) await Library.ImportAsync(filesToImport);
            });
            Notifications.Remove(notification);
        }
        
        foreach (var folder in Config.AutoImportPaths)
            AddAutoImportFileWatcher(folder);

        var watchersToRemove = autoImportFileWatches
            .Where(x => !Config.AutoImportPaths.Any(p => string.Equals(p, x.Path)))
            .ToList();
        
        foreach (var match in watchersToRemove)
        {
            LoggingHandler.Log($"Auto Import: Folder removed from config, removing auto import watch for {match.Path}");
            try
            {
                match.EnableRaisingEvents = false;
                match.Dispose();
            }
            catch
            {
                // ignored
            }

            autoImportFileWatches.Remove(match);
        }
    }

    private List<string> GetNonImportedFiles(IEnumerable<string> folders)
    {
        var knownPaths = Library.GetAllTracks().Select(track => track.Path).ToHashSet();
        var filesToImport = new List<string>();
        foreach (var folder in folders)
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (CheckIfFileEndsWithAutoImportableFileExtension(file) && knownPaths.Add(file))
                    filesToImport.Add(file);
            }
        }

        return filesToImport;
    }

    private List<FileSystemWatcher> autoImportFileWatches = new();
    public void AddAutoImportFileWatcher(string folder)
    {
        if (autoImportFileWatches.Any(x => x.Path == folder)) return;

        LoggingHandler.Log($"Auto Import: Creating file watcher for {folder}");
        var autoImportPathWatcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            EnableRaisingEvents = true
        };
        autoImportPathWatcher.Created += async (s, e) =>
        {
            LoggingHandler.Log($"Auto Import: {e.FullPath} was created, attempting to import...");
            try
            {
                var attributes = File.GetAttributes(e.FullPath);
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    var filesToImport = GetNonImportedFiles([folder]);
                    if (filesToImport.Count > 0) await Library.ImportAsync(filesToImport);
                }
                else
                {
                    if (CheckIfFileEndsWithAutoImportableFileExtension(e.FullPath) && !Library.GetAllTracks().Select(x => x.Path).Contains(e.FullPath))
                    {
                        await Library.ImportAsync(e.FullPath);
                    }
                }
            }
            catch (Exception x)
            {
                LoggingHandler.Log($"Auto Import: File watch auto import not handled; probably not auto importable ({x})");
            }
        };

        autoImportFileWatches.Add(autoImportPathWatcher);
    }

    public void UpdateRequestedTheme()
    {
        if (App.Current is null) throw new InvalidOperationException();

        if (Config.PreferDarkTheme) App.Current.RequestedThemeVariant = ThemeVariant.Dark;
        else if (Config.PreferLightTheme) App.Current.RequestedThemeVariant = ThemeVariant.Light;
        else App.Current.RequestedThemeVariant = ThemeVariant.Default;
    }
}

public enum Page
{
    Tracks,
    Artists,
    Albums,
    Playlists,
    Import,
    Fullscreen
}

public class CombineMarginsConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (!values.All(x => x is Thickness)) throw new NotSupportedException();

        var valuesAsThickness = values.OfType<Thickness>();

        var y = new Thickness(valuesAsThickness.Sum(x => x.Left),
                             valuesAsThickness.Sum(x => x.Top),
                             valuesAsThickness.Sum(x => x.Right),
                             valuesAsThickness.Sum(x => x.Bottom));
        return y;
    }
}
