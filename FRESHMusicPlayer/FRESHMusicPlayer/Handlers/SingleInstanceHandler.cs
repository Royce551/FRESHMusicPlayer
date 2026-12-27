using Avalonia.Controls;
using Avalonia.Threading;
using FRESHMusicPlayer.ViewModels;
using System;
using System.Diagnostics;
using System.IO;

namespace FRESHMusicPlayer.Handlers;

public sealed class SingleInstanceHandler : IDisposable
{
    private readonly MainViewModel viewModel;
    private readonly string path;
    private readonly FileSystemWatcher watcher;

    public SingleInstanceHandler(MainViewModel viewModel, string path)
    {
        this.viewModel = viewModel;
        this.path = path;
        watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path));

        using var process = Process.GetCurrentProcess();
        if (File.Exists(path) && File.GetLastWriteTimeUtc(path) < process.StartTime.ToUniversalTime()) File.Delete(path);
        watcher.Created += InstanceWatcher_Changed;
        watcher.Changed += InstanceWatcher_Changed;
        watcher.EnableRaisingEvents = true;
        if (File.Exists(path)) Dispatcher.UIThread.Post(HandleLaunch);
    }

    private void InstanceWatcher_Changed(object sender, FileSystemEventArgs e) =>
        Dispatcher.UIThread.Post(HandleLaunch);

    private async void HandleLaunch()
    {
        if (!File.Exists(path)) return;

        string[] files;
        try
        {
            files = File.ReadAllLines(path);
            File.Delete(path);
        }
        catch (Exception ex)
        {
            LoggingHandler.Log($"Single instance: {ex.Message}");
            return;
        }

        if (files.Length != 0)
        {
            viewModel.Player.Queue.Clear();
            viewModel.Player.Queue.Add(files);
            await viewModel.Player.PlayAsync();
        }
        else
        {
            if (viewModel.MainWindow.WindowState == WindowState.Minimized) viewModel.MainWindow.WindowState = WindowState.Normal;
            viewModel.MainWindow.Activate();
        }
    }

    public void Dispose() => watcher.Dispose();
}
