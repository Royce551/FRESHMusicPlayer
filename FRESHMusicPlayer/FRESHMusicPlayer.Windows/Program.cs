using System;

using Avalonia;
using FRESHMusicPlayer.Windows.Platform;

namespace FRESHMusicPlayer.Desktop;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure(() => new App { PlatformWrapper = new WindowsPlatformWrapper() })
                .UsePlatformDetect()
                .With(new Win32PlatformOptions
                {
                    UseCompositionSwapChain = true
                })
                .LogToTrace();
    }
}
