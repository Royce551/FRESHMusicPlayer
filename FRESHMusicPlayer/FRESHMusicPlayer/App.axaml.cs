using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using FRESHMusicPlayer.Handlers;
using FRESHMusicPlayer.ViewModels;
using FRESHMusicPlayer.Views;
using FRESHMusicPlayer.Views.TagEditor;
using LiteDB;
using SIADL.Avalonia;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;

namespace FRESHMusicPlayer;

public partial class App : Application
{
    public IPlatformWrapper? PlatformWrapper { get; init; }

    public static HttpClient HttpClient { get; } = new();

    public static string DataFolderLocation
    {
        get
        {
            if (Directory.Exists("Data")) return "Data";
            else return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FRESHMusicPlayer");
        }
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        //// Line below is needed to remove Avalonia data validation.
        //// Without this line you will get duplicate validations from both Avalonia and CT
        //BindingPlugins.DataValidators.RemoveAt(0);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var config = ConfigurationFile.Read(Path.Combine(DataFolderLocation, "Configuration"), out var isFirstRun);
            config.IsActive = true;
            UpdateRequestedTheme(config);
            if (config.Language != "automatic") Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo(config.Language);

            HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"FRESHMusicPlayer/{Assembly.GetEntryAssembly()!.GetName().Version} ( https://github.com/Royce551/FRESHMusicPlayer )");

            var args = desktop.Args ?? [];
            var initialFiles = args.Where(arg => arg.Contains('.')).ToArray();
            if (args.Contains("--tageditor"))
            {
                desktop.MainWindow = new TagEditorWindow(initialFiles.FirstOrDefault());
                foreach (var file in initialFiles.Skip(1))
                    new TagEditorWindow(file).Show();
            }
            else
            {
                var mainWindow = new MainWindow();
                mainWindow.DataContext = new MainViewModel(mainWindow, initialFiles, config, PlatformWrapper ?? throw new PlatformNotSupportedException(), isFirstRun);
                desktop.MainWindow = mainWindow;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void UpdateRequestedTheme(ConfigurationFile config)
    {
        if (Current is null) throw new InvalidOperationException();

        if (config.PreferDarkTheme) Current.RequestedThemeVariant = ThemeVariant.Dark;
        else if (config.PreferLightTheme) Current.RequestedThemeVariant = ThemeVariant.Light;
        else Current.RequestedThemeVariant = ThemeVariant.Default;
    }

    public void ApplyAccentColor(Color primaryColor, Color secondaryColor)
    {
        Resources["SeekbarThumbColor"] = new SolidColorBrush(primaryColor);

        var gradient = (LinearGradientBrush)Resources["AccentGradientColor"]!;
        gradient.GradientStops[0].Color = primaryColor;
        gradient.GradientStops[1].Color = secondaryColor;
    }
}
