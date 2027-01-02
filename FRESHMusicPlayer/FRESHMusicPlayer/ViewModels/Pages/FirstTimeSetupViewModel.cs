using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels;

public partial class FirstTimeSetupViewModel : SettingsViewModel
{
    private static readonly string wpfFolder = Path.Combine(App.DataFolderLocation, "Configuration", "FMP-WPF");

    public FirstTimeSetupViewModel(MainViewModel mainView) : base(mainView)
    {
        var name = MainViewModel.WindowName;
        if (CanImportSettings) name += " 13";
        WelcomeText = string.Format(Properties.Resources.FIRSTTIMESETUP_WELCOME, name);
    }

    public string WelcomeText { get; }

    [ObservableProperty]
    public partial bool CanImportSettings { get; set; } = File.Exists(Path.Combine(wpfFolder, "config.json"));

    public override void AfterPageLoaded()
    {
        base.AfterPageLoaded();
        MainView.SetControlsVisibility(false);
        MainView.IsContentFullscreen = true;
    }

    public override void OnNavigatingAway()
    {
        base.OnNavigatingAway();
        MainView.SetControlsVisibility(true);
        MainView.IsContentFullscreen = false;
    }

    public async Task ImportSettingsAsync()
    {
        var settings = JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(wpfFolder, "config.json")), ImportJsonContext.Default.WpfSettings)!;
        var config = MainView.Config;
        SelectedLanguageIndex = GetLanguageIndex(settings.Language);
        config.ShowTimeInWindow = settings.ShowTimeInWindow;
        config.ShowRemainingTime = settings.ShowRemainingProgress;
        config.WindowsShowProgressInTaskbar = settings.ShowProgressInTaskbar;
        config.AutoQueue = settings.AutoQueue;
        config.PlaytimeLogging = settings.PlaybackTracking;
        config.PreferLightTheme = settings.Theme == 0;
        config.PreferDarkTheme = settings.Theme == 1;
        config.PreferCoverArtSeekBar = settings.AccentColor == 6;
        config.IntegrateDiscordRichPresence = settings.IntegrateDiscordRPC;

        var sessionPath = Path.Combine(wpfFolder, "lastfmsession.txt");
        if (File.Exists(sessionPath)) config.LastFMToken = File.ReadAllText(sessionPath);
        config.IntegrateLastFM = settings.IntegrateLastFM;

        MainView.Volume = settings.Volume / 100.0;
        config.UseReplayGain = settings.UseReplayGain;
        config.PerformReplayGainByTrack = settings.PerformReplayGainByTrack;
        config.PerformReplayGainByAlbum = settings.PerformReplayGainByAlbum;
        config.ReplayGainPreAmp = settings.ReplayGainPreAmp;
        config.SEqualizerBand1 = settings.EQBand1;
        config.SEqualizerBand2 = settings.EQBand2;
        config.SEqualizerBand3 = settings.EQBand3;
        config.SEqualizerBand4 = settings.EQBand4;
        config.SEqualizerBand5 = settings.EQBand5;
        config.SEqualizerBand7 = settings.EQBand6;
        MainView.UpdateEqualizer();

        config.AutoImportPaths = settings.AutoImportPaths ?? [];
        UpdateAutoImportSection();
        CanImportSettings = false;
        await MainView.PerformAutoImportAsync();
    }

    public void Continue()
    {
        MainView.NavigateTo(Page.Tracks);
    }

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(WpfSettings))]
    private partial class ImportJsonContext : JsonSerializerContext { }

    private record WpfSettings(
        string Language = "automatic",
        bool ShowTimeInWindow = false,
        bool PlaybackTracking = false,
        bool ShowRemainingProgress = false,
        bool ShowProgressInTaskbar = false,
        bool AutoQueue = true,
        int Theme = 1,
        int AccentColor = 6,
        bool IntegrateDiscordRPC = false,
        bool IntegrateLastFM = false,
        int Volume = 100,
        bool UseReplayGain = true,
        bool PerformReplayGainByTrack = false,
        bool PerformReplayGainByAlbum = true,
        double ReplayGainPreAmp = 0,
        double EQBand1 = 0,
        double EQBand2 = 0,
        double EQBand3 = 0,
        double EQBand4 = 0,
        double EQBand5 = 0,
        double EQBand6 = 0,
        List<string>? AutoImportPaths = null);
}