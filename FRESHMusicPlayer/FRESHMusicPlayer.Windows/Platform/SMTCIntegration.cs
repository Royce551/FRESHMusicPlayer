using Avalonia.Controls;
using Avalonia.Threading;
using FRESHMusicPlayer.Backends;
using FRESHMusicPlayer.Handlers;
using FRESHMusicPlayer.Handlers.PlaybackIntegrations;
using FRESHMusicPlayer.ViewModels;
using FRESHMusicPlayer.Views;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Vanara.Windows.Shell;
using static Vanara.PInvoke.Shell32;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Storage.Streams;
using WinRT;

namespace FRESHMusicPlayer.Windows.Platform
{
    public class SMTCIntegration : IPlaybackIntegration
    {
        private readonly SystemMediaTransportControls smtc;

        private readonly MainViewModel viewModel;
        private readonly Window window;
        private readonly IntPtr hWnd;
        private PlaybackStatus playbackStatus = PlaybackStatus.Closed;
        private TaskbarButtonProgressState taskbarProgressState = TaskbarButtonProgressState.None;

        private bool ShowTaskbarProgress => viewModel.Config.WindowsShowProgressInTaskbar
            && (playbackStatus == PlaybackStatus.Playing || playbackStatus == PlaybackStatus.Changing);

        public SMTCIntegration(MainViewModel viewModel, Window window)
        {
            LoggingHandler.Log("Starting SMTC Integration");

            this.viewModel = viewModel;
            this.window = window;

            hWnd = window.TryGetPlatformHandle()?.Handle ?? throw new PlatformNotSupportedException();
            smtc = SystemMediaTransportControlsInterop.GetForWindow(hWnd);
            smtc.IsPlayEnabled = true;
            smtc.IsPauseEnabled = true;
            smtc.IsNextEnabled = true;
            smtc.IsStopEnabled = true;
            smtc.IsPreviousEnabled = true;
            smtc.ButtonPressed += Smtc_ButtonPressed;
            viewModel.ProgressTimer.Tick += ProgressTimer_Tick;
            Win32Properties.AddWndProcHookCallback(window, HandleTaskbarMessage);
        }

        public async Task UpdateAsync(IMetadataProvider track, PlaybackStatus status)
        {
            playbackStatus = status;
            if (!ShowTaskbarProgress)
                SetTaskbarProgressState(TaskbarButtonProgressState.None);

            smtc.PlaybackStatus = (MediaPlaybackStatus)status;

            if (status == PlaybackStatus.Changing) return;

            var updater = smtc.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            updater.MusicProperties.Artist = string.Join(", ", track.Artists);
            updater.MusicProperties.AlbumTitle = track.Album;
            updater.MusicProperties.TrackNumber = (uint)track.TrackNumber;
            updater.MusicProperties.AlbumTrackCount = (uint)track.TrackTotal;
            if (track.CoverArt != null)
            {
                var decoder = await BitmapDecoder.CreateAsync(new MemoryStream(track.CoverArt, 0, track.CoverArt.Length, true, true).AsRandomAccessStream());
                var transcodedImage = new InMemoryRandomAccessStream();

                BitmapEncoder encoder = await BitmapEncoder.CreateForTranscodingAsync(transcodedImage, decoder);
                await encoder.FlushAsync();

                transcodedImage.Seek(0);
                updater.Thumbnail = RandomAccessStreamReference.CreateFromStream(transcodedImage);
            }
            else updater.Thumbnail = null;

            updater.MusicProperties.Title = track.Title;
            updater.Update();
        }

        private static readonly uint taskbarButtonCreated = User32.RegisterWindowMessage("TaskbarButtonCreated");
        private const int PreviousButton = 1;
        private const int PlayPauseButton = 2;
        private const int NextButton = 3;

        private IntPtr HandleTaskbarMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Explorer sends this again when it recreates the taskbar.
            if (message == taskbarButtonCreated)
            {
                AddThumbnailButtons();
            }
            else if (message == (uint)User32.WindowMessage.WM_COMMAND && (wParam >> 16 & 0xffff) == THUMBBUTTON.THBN_CLICKED)
            {
                switch ((int)(wParam & 0xffff))
                {
                    case PreviousButton:
                        viewModel.Previous();
                        break;
                    case PlayPauseButton:
                        viewModel.TogglePause();
                        break;
                    case NextButton:
                        viewModel.Next();
                        break;
                    default:
                        return IntPtr.Zero;
                }
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void AddThumbnailButtons()
        {
            using var previous = new Icon(typeof(SMTCIntegration), "previous_icon.ico");
            using var play = new Icon(typeof(SMTCIntegration), "play_icon.ico");
            using var next = new Icon(typeof(SMTCIntegration), "next_icon.ico");
            TaskbarList.ThumbBarAddButtons(hWnd,
            [
                new THUMBBUTTON { dwMask = THUMBBUTTONMASK.THB_ICON, iId = PreviousButton, hIcon = previous.Handle },
                new THUMBBUTTON { dwMask = THUMBBUTTONMASK.THB_ICON, iId = PlayPauseButton, hIcon = play.Handle },
                new THUMBBUTTON { dwMask = THUMBBUTTONMASK.THB_ICON, iId = NextButton, hIcon = next.Handle }
            ]);
        }

        private void ProgressTimer_Tick(object? sender, EventArgs e)
        {
            if (!ShowTaskbarProgress || !viewModel.Player.FileLoaded || viewModel.Player.TotalTime <= TimeSpan.Zero)
            {
                SetTaskbarProgressState(TaskbarButtonProgressState.None);
                return;
            }

            SetTaskbarProgressState(TaskbarButtonProgressState.Normal);

            // if progress is 0, the progress bar will not show
            TaskbarList.SetProgressValue(hWnd, Math.Max(1, (uint)((viewModel.Player.CurrentTime.TotalMicroseconds / viewModel.Player.TotalTime.TotalMicroseconds) * 100)), 100);

        }

        private void SetTaskbarProgressState(TaskbarButtonProgressState state)
        {
            if (taskbarProgressState == state) return;
            TaskbarList.SetProgressState(hWnd, state);
            taskbarProgressState = state;
        }

        public void Close()
        {
            Win32Properties.RemoveWndProcHookCallback(window, HandleTaskbarMessage);
            playbackStatus = PlaybackStatus.Closed;
            viewModel.ProgressTimer.Tick -= ProgressTimer_Tick;
            smtc.ButtonPressed -= Smtc_ButtonPressed;
            SetTaskbarProgressState(TaskbarButtonProgressState.None);
            LoggingHandler.Log("Closing SMTC integration");
        }

        private void Smtc_ButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            switch (args.Button)
            {
                case SystemMediaTransportControlsButton.Play:
                    Dispatcher.UIThread.Invoke(viewModel.TogglePause);
                    break;
                case SystemMediaTransportControlsButton.Pause:
                    Dispatcher.UIThread.Invoke(viewModel.TogglePause);
                    break;
                case SystemMediaTransportControlsButton.Next:
                    Dispatcher.UIThread.Invoke(viewModel.Next);
                    break;
                case SystemMediaTransportControlsButton.Previous:
                    Dispatcher.UIThread.Invoke(viewModel.Previous);
                    break;
                case SystemMediaTransportControlsButton.Stop:
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        viewModel.Player.Stop();
                    });
                    break;
                default:
                    break;
            }
        }
    }
}
