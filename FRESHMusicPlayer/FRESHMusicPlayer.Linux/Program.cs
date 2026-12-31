using Avalonia;
using FRESHMusicPlayer.Linux.Platform;
using System;

namespace FRESHMusicPlayer.Desktop;

class Program
{
    private static bool disableWayland = false;

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains("--disable-wayland")) disableWayland = true;

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }
    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var appBuilder = AppBuilder.Configure(() => new App { PlatformWrapper = new LinuxPlatformWrapper() })
                .UsePlatformDetect()
                .LogToTrace();

        if (!disableWayland) appBuilder = appBuilder.UseWaylandWithFallback();

        return appBuilder;
    }
}
