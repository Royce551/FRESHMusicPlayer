using CommunityToolkit.Mvvm.ComponentModel;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Handlers
{
    [JsonSerializable(typeof(ConfigurationFile))]
    internal partial class ConfigurationJsonContext : JsonSerializerContext { }

    public partial class ConfigurationFile : ObservableRecipient
    {
        [ObservableProperty]
        public partial string Language { get; set; } = "automatic";

        [ObservableProperty]
        public partial bool ShowTimeInWindow { get; set; } = false;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool ShowRemainingTime { get; set; } = false;

        [ObservableProperty]
        public partial bool WindowsShowProgressInTaskbar { get; set; } = false;

        [ObservableProperty]
        public partial double Volume { get; set; } = 1;

        [ObservableProperty]
        public partial Page Page { get; set; } = Page.Tracks;

        [ObservableProperty]
        public partial double WindowWidth { get; set; } = 1000;

        [ObservableProperty]
        public partial double WindowHeight { get; set; } = 800;

        [ObservableProperty]
        public partial bool AutoQueue { get; set; } = true;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PlaytimeLogging { get; set; }

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool IntegrateDiscordRichPresence { get; set; } = false;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool IntegrateLastFM { get; set; } = false;

        [ObservableProperty]
        public partial string? LastFMToken { get; set; } = null;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool UseReplayGain { get; set; } = true;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PerformReplayGainByTrack { get; set; } = false;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PerformReplayGainByAlbum { get; set; } = true;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial double ReplayGainPreAmp { get; set; } = 0;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial double ReplayGainFallbackPreAmp { get; set; } = -8.5;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial List<string> AutoImportPaths { get; set; } = new List<string>();

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PreferDarkTheme { get; set; } = false; // the reason for this setup is to make binding to radio buttons easier

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PreferLightTheme { get; set; } = false;

        [ObservableProperty]
        [NotifyPropertyChangedRecipients]
        public partial bool PreferCoverArtSeekBar { get; set; } = true;

        [ObservableProperty]
        public partial double SEqualizerBand1 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand2 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand3 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand4 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand5 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand6 { get; set; } = 0;
        [ObservableProperty]
        public partial double SEqualizerBand7 { get; set; } = 0;

        public string[]? PersistenceQueue { get; set; } = null;

        public int PersistenceQueuePosition { get; set; } = -1;

        public RepeatMode? PersistenceRepeatMode { get; set; } = null;

        public bool? PersistenceShuffle { get; set; } = null;

        public static ConfigurationFile Read(string filePath, out bool created)
        {
            var path = Path.Combine(filePath, "config.json");
            created = !File.Exists(path);
            if (created)
            {
                var config = new ConfigurationFile();
                config.Save(filePath);
                return config;
            }

            return JsonSerializer.Deserialize(File.ReadAllText(path), ConfigurationJsonContext.Default.ConfigurationFile) ?? throw new Exception();
        }

        public void Save(string filePath)
        {
            if (!Directory.Exists(filePath)) Directory.CreateDirectory(filePath);

            File.WriteAllText(Path.Combine(filePath, "config.json"), JsonSerializer.Serialize(this, ConfigurationJsonContext.Default.ConfigurationFile));
        }
    }
}
