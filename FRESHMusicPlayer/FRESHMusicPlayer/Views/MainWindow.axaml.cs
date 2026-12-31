using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using FRESHMusicPlayer.Utilities;
using FRESHMusicPlayer.ViewModels;
using SIADL.Avalonia.Dialogs;
using System;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Threading;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ProgressSlider.AddHandler(PointerPressedEvent, ProgressSlider_PointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ProgressSlider.AddHandler(PointerReleasedEvent, ProgressSlider_PointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, root_TunnelingKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, root_TunnelingKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private MainViewModel viewModel => (DataContext as MainViewModel)!;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
    }

    public void UpdateIconStates()
    {
        if (viewModel.Player.Paused)
        {
            if (TryGetResource("PlayIcon", null, out object? icon)) PlayPauseIcon.Data = (Geometry?)icon;

        }
        else
        {
            if (TryGetResource("PauseIcon", null, out object? icon)) PlayPauseIcon.Data = (Geometry?)icon;
        }

        UpdateShuffleAndRepeatIcons();
    }

    private void UpdateShuffleAndRepeatIcons(object? sender = null, EventArgs? e = null)
    {
        if (viewModel.Player.Queue.Shuffle)
        {
            if (Application.Current!.TryFindResource("AccentGradientColor", ActualThemeVariant, out object? brush))
                ShuffleIcon.Foreground = (Brush?)brush;
        }
        else
        {
            if (Application.Current!.TryFindResource("PrimaryTextColor", ActualThemeVariant, out object? brush))
                ShuffleIcon.Foreground = (Brush?)brush;
        }

        if (viewModel.Player.Queue.RepeatMode == RepeatMode.None)
        {
            if (TryGetResource("RepeatIcon", null, out object? icon)) RepeatIcon.Data = (Geometry?)icon;
            if (Application.Current!.TryFindResource("PrimaryTextColor", ActualThemeVariant, out object? brush))
                RepeatIcon.Foreground = (Brush?)brush;
        }
        else if (viewModel.Player.Queue.RepeatMode == RepeatMode.RepeatAll)
        {
            if (TryGetResource("RepeatIcon", null, out object? icon)) RepeatIcon.Data = (Geometry?)icon;
            if (Application.Current!.TryFindResource("AccentGradientColor", ActualThemeVariant, out object? brush))
                RepeatIcon.Foreground = (Brush?)brush;
        }
        else
        {
            if (TryGetResource("RepeatOneIcon", null, out object? icon)) RepeatIcon.Data = (Geometry?)icon;
            if (Application.Current!.TryFindResource("AccentGradientColor", ActualThemeVariant, out object? brush))
                RepeatIcon.Foreground = (Brush?)brush;
        }
    }

    public async Task AnimateSidePaneInAsync(double width, bool onLeft = false)
    {
        // TODO: Left: 250 and 750, Right: 300 and 450. This is kind of scuffed.
        var dock = onLeft ? Dock.Left : Dock.Right;
        DockPanel.SetDock(SidePaneControl, dock);
        SidePaneControl.Width = width;

        var animation = (Animation)Resources[$"{dock}SidePaneIn{width}"]!;
        await animation.RunAsync(SidePaneControl);
    }

    public async Task AnimateSidePaneOutAsync()
    {
        var dock = DockPanel.GetDock(SidePaneControl);
        var animation = (Animation)Resources[$"{dock}SidePaneOut{SidePaneControl.Width}"]!;
        await animation.RunAsync(SidePaneControl);
    }

    public async Task AnimateCoverArtShowAsync()
    {
        var animation = (Animation?)Resources["ShowCoverArt"]!;
        await animation.RunAsync(CoverArt);
    }

    public async Task AnimateCoverArtHideAsync()
    {
        var animation = (Animation?)Resources["HideCoverArt"]!;
        await animation.RunAsync(CoverArt);
    }

    private CancellationTokenSource? controlsAnimationCancellation;

    public async Task AnimateControlsAsync(bool show, bool animate = true)
    {
        controlsAnimationCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        controlsAnimationCancellation = cancellation;

        try
        {
            if (animate)
            {
                var animation1 = (Animation)Resources[show ? "ShowNavBar" : "HideNavBar"]!;
                var animation2 = (Animation)Resources[show ? "ShowControlBar" : "HideControlBar"]!;
                await Task.WhenAll(
                    animation1.RunAsync(NavBar, cancellation.Token),
                    animation2.RunAsync(ControlBar, cancellation.Token));
            }

            if (!cancellation.IsCancellationRequested)
            {
                NavBar.Margin = show ? new Thickness(0) : new Thickness(0, -27, 0, 0);
                ControlBar.Margin = show ? new Thickness(0) : new Thickness(0, 0, 0, -84);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(controlsAnimationCancellation, cancellation))
                controlsAnimationCancellation = null;
            cancellation.Dispose();
        }
    }

    private CancellationTokenSource? progressAnimation;

    public bool ProgressSliderIsAnimating => progressAnimation is not null;

    public async Task AnimateProgressTo0Async()
    {
        if (ProgressSlider.Value == 0 || viewModel.IsDragging) return;

        using var cancellation = new CancellationTokenSource();
        progressAnimation = cancellation;
        try
        {
            var animation = (Animation)Resources["SetProgressTo0"]!;
            await animation.RunAsync(ProgressSlider, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            progressAnimation = null;
        }
    }

    private void Window_PointerWheelChanged(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (e.Source is Control control)
        {
            if (control.FindLogicalAncestorOfType<ListBox>(true) != null || control.FindLogicalAncestorOfType<ScrollViewer>(true) != null)
                return;
        }


        VolumeSlider.Value += ((e.Delta.Y / 100) * 3);
    }

    private void Window_Deactivated(object? sender, System.EventArgs e)
    {
        viewModel.ProgressTimer.Interval = TimeSpan.FromMilliseconds(1000);
    }

    private void Window_Activated_1(object? sender, System.EventArgs e)
    {
        viewModel.ProgressTimer.Interval = TimeSpan.FromMilliseconds(100);
    }

    private void Window_ActualThemeVariantChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel mainViewModel)
        {
            _ = mainViewModel.ApplyCoverArtAccentColorAsync();
        }
    }

    private void ProgressSlider_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        progressAnimation?.Cancel();
        viewModel.IsDragging = true;
    }

    private void ProgressSlider_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        viewModel.IsDragging = false;
    }

    private void Window_Opened(object? sender, EventArgs e)
    {
        viewModel.ShuffleOrRepeatChanged += UpdateShuffleAndRepeatIcons;
        UpdateShuffleAndRepeatIcons();
        Dispatcher.UIThread.Post(async () => await viewModel.PerformAutoImportAsync(), DispatcherPriority.Background);
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        viewModel.ShuffleOrRepeatChanged -= UpdateShuffleAndRepeatIcons;
        viewModel.HandleAppClosing();
    }

    private void OverflowMenuButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        OverflowMenuButton.ContextMenu?.Open();
    }

    private void TextBlock_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        viewModel.OpenTrackInfoCommand();
    }

    private void CoverArt_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        viewModel.OpenTrackInfoCommand();
    }

    private void root_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Avalonia.Input.Key.F1:
                _ = Launcher.LaunchUriAsync(new Uri("https://royce551.github.io/FRESHMusicPlayer/docs/index.html"));
                break;
            case Avalonia.Input.Key.F10:
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ContentText = "Debug Tools",
                    DisplayAsToast = true,
                });
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ButtonText = "Throw exception",
                    OnButtonClicked = () =>
                    {
                        throw new Exception();
                    },
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromMinutes(1)
                });
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ButtonText = "Toggle content fullscreen mode",
                    OnButtonClicked = () =>
                    {
                        viewModel.IsContentFullscreen = !viewModel.IsContentFullscreen;
                        if (viewModel.AreControlsHidden)
                        {
                            viewModel.SetControlsVisibility(true);
                        }
                        else
                        {
                            viewModel.SetControlsVisibility(false);
                        }
                        return false;
                    },
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromMinutes(1)
                });
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ButtonText = "Toggle window fullscreen mode",
                    OnButtonClicked = () =>
                    {
                        if (WindowState == WindowState.FullScreen) WindowState = WindowState.Normal;
                        else WindowState = WindowState.FullScreen;
                        return false;
                    },
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromMinutes(1)
                });
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ButtonText = "Garbage collect",
                    OnButtonClicked = () =>
                    {
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive);
                        return false;
                    },
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromMinutes(1)
                });
                viewModel.Notifications.Add(new Handlers.Notification(viewModel)
                {
                    ButtonText = "Open first time setup",
                    OnButtonClicked = () =>
                    {
                        viewModel.NavigateTo(ViewModels.Page.FirstTimeSetup);
                        return false;
                    },
                    DisplayAsToast = true,
                    ToastDisplayTime = TimeSpan.FromMinutes(1)
                });
                break;
        }
    }

    private void root_TunnelingKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.LeftShift:
            case Key.RightShift:
                viewModel.IsShiftHeld = true;
                break;
        }
    }

    private void root_TunnelingKeyUp(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.LeftShift:
            case Key.RightShift:
                viewModel.IsShiftHeld = false;
                break;
        }
    }

    public async Task AnimateToastOutAsync(Handlers.Notification notification)
    {
        var container = ToastItems.ContainerFromItem(notification);
        if (container is null || !container.IsEffectivelyVisible) return;

        container.IsHitTestVisible = false;
        container.RenderTransform = new TranslateTransform();
        var animation = (Animation)Resources["ToastOut"]!;
        await animation.RunAsync(container);
    }

    private void Toast_Tapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control source && source.FindLogicalAncestorOfType<Button>(true) is not null) return;
        if (sender is Border { DataContext: Handlers.Notification notification })
        {
            viewModel.Notifications.Remove(notification);
            e.Handled = true;
        }
    }

    private void MenuItem_PointerReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        var ctrl = sender as Control;
        if (ctrl != null)
        {
            (Resources["OpenFileFlyout"] as Flyout)?.ShowAt(this, true);
        }
    }

    private void root_DragEnter(object? sender, Avalonia.Input.DragEventArgs e)
    {
        viewModel.ShowDragDropOverlay = true;
    }

    private void root_DragLeave(object? sender, Avalonia.Input.DragEventArgs e)
    {
        viewModel.ShowDragDropOverlay = false;
    }

    private async void DockPanel_Drop(object? sender, Avalonia.Input.DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is not null && viewModel is not null)
        {
            viewModel.ShowDragDropOverlay = false;
            await InterfaceUtils.DoDragDropAsync([.. files.Select(x => x.Path.LocalPath)], viewModel.Player, viewModel.Library, import: false);
            await viewModel.Player.PlayAsync();
        }
    }

    private void root_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Properties.IsXButton1Pressed)
        {
            viewModel.NavigateBack();
            e.Handled = true;
        }
        else if (e.Properties.IsXButton2Pressed)
        {
            viewModel.NavigateForward();
            e.Handled = true;
        }
    }

    private async void MenuItem_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var topLevel = GetTopLevel(this) ?? throw new Exception();
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            AllowMultiple = true,
            FileTypeFilter = [FilePickerFileTypes.All] // TODO: do this correctly
        });

        if (files.Count >= 1)
        {
            var paths = files.Select(x => x.Path.LocalPath).ToArray();
            viewModel.Player.Queue.Add(paths);
            await viewModel.Player.PlayAsync();
        }
    }

    private async void MenuItem_Click_1(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var input = new TextInputDialog(Properties.Resources.CONTROLS_STREAM_PROMPT);
        var path = await input.ShowDialog<string?>(this);
        if (string.IsNullOrWhiteSpace(path)) return; // cancel case

        await viewModel.Player.PlayAsync(path);
    }
}
