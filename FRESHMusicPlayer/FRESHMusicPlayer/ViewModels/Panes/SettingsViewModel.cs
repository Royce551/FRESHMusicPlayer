using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.Handlers;
using FRESHMusicPlayer.Handlers.PlaybackIntegrations;
using FRESHMusicPlayer.Views;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Resources;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels
{
    public partial class SettingsViewModel : ViewModelBase, IRecipient<PropertyChangedMessage<bool>>
    {
        public bool IsWindows => OperatingSystem.IsWindows();

        private int initialSelectedLanguageIndex;
        public SettingsViewModel(MainViewModel mainView)
        {
            MainView = mainView;

            initialSelectedLanguageIndex = GetLanguageIndex(MainView.Config.Language);
            selectedLanguageIndex = initialSelectedLanguageIndex;

            UpdateLastFMStatus();
        }

        public static List<LanguageOption> Languages { get; } = GetLanguages();

        private static List<LanguageOption> GetLanguages()
        {
            var languages = new List<LanguageOption>
            {
                new("automatic", Properties.Resources.SETTINGS_LANGUAGE_AUTOMATIC),
                new("en", "English")
            };

            var resources = new ResourceManager(typeof(Properties.Resources));
            foreach (var culture in CultureInfo.GetCultures(CultureTypes.AllCultures))
            {
                if (culture.Equals(CultureInfo.InvariantCulture) || culture.Name == "en") continue;
                if (resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false) is null) continue;

                languages.Add(new LanguageOption(culture.Name, culture.NativeName));
            }

            return languages;
        }

        protected int GetLanguageIndex(string language)
        {
            var index = Languages.FindIndex(x => x.Code == language);
            return index < 0 ? 0 : index;
        }

        public record LanguageOption(string Code, string Name)
        {
            public override string ToString() => Name;
        }

        public override void AfterPageLoaded()
        {
            base.AfterPageLoaded();
            UpdateAutoImportSection();
        }

        public override void OnNavigatingAway()
        {
            base.OnNavigatingAway();
        }

        private int selectedLanguageIndex;
        public int SelectedLanguageIndex
        {
            get => selectedLanguageIndex;
            set
            {
                if (value >= 0 && SetProperty(ref selectedLanguageIndex, value))
                {
                    MainView.Config.Language = Languages[value].Code;

                    LanguageChanged = selectedLanguageIndex != initialSelectedLanguageIndex;
                }
            }
        }

        [ObservableProperty]
        public partial bool LanguageChanged { get; set; } = false;

        [ObservableProperty]
        public partial AvaloniaList<AutoImportFolderViewModel> AutoImportFolders { get; set; } = [];

        public void UpdateAutoImportSection()
        {
            AutoImportFolders = [.. MainView.Config.AutoImportPaths.Select(x => new AutoImportFolderViewModel(x, this))];
        }
        
        public async Task AddAutoImportFolderAsync()
        {
            var topLevel = TopLevel.GetTopLevel(MainView.MainWindow);
            if (topLevel is null) return;
            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
            {
                AllowMultiple = false
            });
            if (folders.Count >= 1)
            {
                MainView.Config.AutoImportPaths.Add(folders[0].Path.LocalPath);
                UpdateAutoImportSection();
                _ = MainView.PerformAutoImportAsync();
            }
        }

        public void RemoveAutoImportFolder(string path)
        {
            MainView.Config.AutoImportPaths.Remove(path);
            UpdateAutoImportSection();
            _ = MainView.PerformAutoImportAsync();
        }

        public void ResetSettings()
        {
            var config = MainView.Config;
            MainView.Config = new ConfigurationFile
            {   // old persistence file information
                IsActive = true,
                Volume = config.Volume,
                Page = config.Page,
                WindowWidth = config.WindowWidth,
                WindowHeight = config.WindowHeight,
                PersistenceQueue = config.PersistenceQueue,
                PersistenceQueuePosition = config.PersistenceQueuePosition,
                PersistenceRepeatMode = config.PersistenceRepeatMode,
                PersistenceShuffle = config.PersistenceShuffle
            };
            App.UpdateRequestedTheme(MainView.Config);
            SelectedLanguageIndex = 0;
            UpdateAutoImportSection();
        }

        public async void CleanAndUpdateLibrary()
        {
            var tracks = MainView.Library.GetAllTracks().Select(x => x.Path);
            var tracksWithoutDuplicates = tracks.Distinct();

            var tracksToRemove = tracks.Except(tracksWithoutDuplicates);
            foreach (var track in tracksToRemove)
                MainView.Library.Remove(track);

            var remainingTracks = MainView.Library.GetAllTracks();
            foreach (var track in remainingTracks)
                if (!track.Path.StartsWith("http") && !File.Exists(track.Path))
                    MainView.Library.Remove(track.Path);

            var remainingTracks2 = MainView.Library.GetAllTracks();
            foreach (var track in remainingTracks2)
            {
                track.HasBeenProcessed = false;
                MainView.Library.Database.GetCollection<DatabaseTrack>(Library.TracksCollectionName).Update(track);
            }

            await MainView.Library.ProcessDatabaseMetadataAsync();
        }

        public async Task OpenDataFolder()
        {
            await MainView.MainWindow.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(App.DataFolderLocation));
        }

        [ObservableProperty]
        public partial string LastFMStatus { get; set; }
        [ObservableProperty]
        public partial bool IsLastFMSignInButtonVisible { get; set; } = false;
        [ObservableProperty]
        public partial bool IsLastFMConfirmButtonVisible { get; set; } = false;
        [ObservableProperty]
        public partial bool IsLastFMSignOutButtonVisible { get; set; } = false;

        private LastFMIntegration lastFMIntegration;

        private void UpdateLastFMStatus()
        {
            if (MainView.PlaybackIntegrations.Find(x => x is LastFMIntegration) is not LastFMIntegration lastFMIntegration) return;
            this.lastFMIntegration = lastFMIntegration;

            if (lastFMIntegration.IsInitialized)
            {
                LastFMStatus = Properties.Resources.SETTINGS_LASTFM_SIGNED_IN;
                IsLastFMSignInButtonVisible = false;
                IsLastFMConfirmButtonVisible = false;
                IsLastFMSignOutButtonVisible = true;
            }
            else
            {
                LastFMStatus = Properties.Resources.SETTINGS_LASTFM_SIGNED_OUT;
                IsLastFMSignInButtonVisible = true;
                IsLastFMConfirmButtonVisible = false;
                IsLastFMSignOutButtonVisible = false;
            }
        }

        private string lastFMToken;

        public async void LastFMSignIn()
        {
            var httpClient = MainView.HttpClient;

            lastFMToken = await lastFMIntegration.GetAuthorizationToken();

            await MainView.MainWindow.Launcher.LaunchUriAsync(new Uri($"http://www.last.fm/api/auth?api_key={LastFMIntegration.ApiKey}&token={lastFMToken}"));

            LastFMStatus = Properties.Resources.SETTINGS_LASTFM_AUTHENTICATE;
            IsLastFMSignInButtonVisible = false;
            IsLastFMConfirmButtonVisible = true;
            IsLastFMSignOutButtonVisible = false;
           
        }
        public async void LastFMConfirm()
        {
            var result = await lastFMIntegration.ConfirmSignIn(lastFMToken);

            if (!result.IsSuccessStatusCode)
            {
                LastFMStatus = Properties.Resources.SETTINGS_LASTFM_ACCESS_DENIED;
                IsLastFMSignInButtonVisible = true;
                IsLastFMConfirmButtonVisible = false;
                IsLastFMSignOutButtonVisible = false;
            }
            else
            {
                var json = JObject.Parse(await result.Content.ReadAsStringAsync());
                MainView.Config.LastFMToken = json?.SelectToken("session.key").ToString();

                lastFMIntegration.Initialize();
                UpdateLastFMStatus();
            }
        }
        public void LastFMSignOut()
        {
            MainView.Config.LastFMToken = null;
            lastFMIntegration.Initialize();
            UpdateLastFMStatus();
        }

        public bool IsEQAvailable => BackendManager.LoadedBackends.Any(x => x is ISupportEqualization);

        public bool IsEQPotentiallyUnavailable => IsEQAvailable && BackendManager.LoadedBackends.Any(x => x is not ISupportEqualization);

        public void SEqualizerBassPreset()
        {
            MainView.Config.SEqualizerBand1 = 3.5;
            MainView.Config.SEqualizerBand2 = 2.3;
            MainView.Config.SEqualizerBand3 = 0.9;
            MainView.Config.SEqualizerBand4 = 0;
            MainView.Config.SEqualizerBand5 = 0;
            MainView.Config.SEqualizerBand6 = 0;
            MainView.Config.SEqualizerBand7 = 0;
        }

        public void SEqualizerTreblePreset()
        {
            MainView.Config.SEqualizerBand1 = 0;
            MainView.Config.SEqualizerBand2 = 0;
            MainView.Config.SEqualizerBand3 = 0;
            MainView.Config.SEqualizerBand4 = 0;
            MainView.Config.SEqualizerBand5 = 1.2;
            MainView.Config.SEqualizerBand6 = 2.6;
            MainView.Config.SEqualizerBand7 = 3.2;
        }

        public void SEqualizerReset()
        {
            MainView.Config.SEqualizerBand1 = 0;
            MainView.Config.SEqualizerBand2 = 0;
            MainView.Config.SEqualizerBand3 = 0;
            MainView.Config.SEqualizerBand4 = 0;
            MainView.Config.SEqualizerBand5 = 0;
            MainView.Config.SEqualizerBand6 = 0;
            MainView.Config.SEqualizerBand7 = 0;
        }

        public async void AddReplayGainData() => await MainView.ScanLibraryForReplayGainAsync();

        public void NukeLibrary() => MainView.Library.Nuke();

        public async Task OpenReportIssuePage() => await MainView.MainWindow.Launcher.LaunchUriAsync(new Uri("https://github.com/Royce551/FRESHMusicPlayer/issues?q=is%3Aissue"));

        public async Task OpenSourceCodePage() => await MainView.MainWindow.Launcher.LaunchUriAsync(new Uri("https://github.com/Royce551/FRESHMusicPlayer"));

        public void Receive(PropertyChangedMessage<bool> message)
        {
            if (message is { Sender: ConfigurationFile, PropertyName: nameof(ConfigurationFile.IntegrateLastFM) }) UpdateLastFMStatus();
        }
    }

    public partial class AutoImportFolderViewModel
    {
        public string Path { get; set; }

        private readonly SettingsViewModel viewModel;

        public AutoImportFolderViewModel(string path, SettingsViewModel viewModel)
        {
            this.viewModel = viewModel;
            Path = path;
        }

        public void Remove() => viewModel.RemoveAutoImportFolder(Path);
    }

    //public partial class SettingsItem : ObservableRecipient
    //{
    //    private readonly ViewModelBase viewModel;

    //    public SettingsItem(ViewModelBase viewModel)
    //    {
    //        this.viewModel = viewModel;
    //    }
    //}
}
