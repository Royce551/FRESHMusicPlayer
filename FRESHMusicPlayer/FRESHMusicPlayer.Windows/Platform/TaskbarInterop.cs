using System;
using System.Runtime.InteropServices;

namespace FRESHMusicPlayer.Windows.Platform;

internal static class TaskbarInterop
{
    internal const uint WmCommand = 0x0111;
    internal const int ThumbnailClicked = 0x1800;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint RegisterWindowMessage(string name);

    internal enum TaskbarButtonProgressState : uint { None = 0, Normal = 2 }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct ThumbnailButton(uint id, nint icon)
    {
        public uint Mask = 2;
        public uint Id = id;
        public uint Bitmap;
        public nint Icon = icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string? Tooltip;
        public uint Flags;
    }

    [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarList { }

    internal static ITaskbarList3 CreateTaskbar()
    {
        var taskbar = (ITaskbarList3)new TaskbarList();
        taskbar.HrInit();
        return taskbar;
    }

    internal static void AddButtons(this ITaskbarList3 taskbar, nint hwnd, ThumbnailButton[] buttons) =>
        taskbar.ThumbBarAddButtons(hwnd, (uint)buttons.Length, buttons);

    internal static void UpdateButtons(this ITaskbarList3 taskbar, nint hwnd, ThumbnailButton[] buttons) =>
        taskbar.ThumbBarUpdateButtons(hwnd, (uint)buttons.Length, buttons);

    // Include inherited slots in native vtable order through ThumbBarUpdateButtons.
    [ComImport, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ITaskbarList3
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
        void MarkFullscreenWindow(nint hwnd, bool fullscreen);
        void SetProgressValue(nint hwnd, ulong completed, ulong total);
        void SetProgressState(nint hwnd, TaskbarButtonProgressState state);
        void RegisterTab(nint tab, nint owner);
        void UnregisterTab(nint tab);
        void SetTabOrder(nint tab, nint before);
        void SetTabActive(nint tab, nint owner, uint reserved);
        void ThumbBarAddButtons(nint hwnd, uint count,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] ThumbnailButton[] buttons);
        void ThumbBarUpdateButtons(nint hwnd, uint count,
            [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] ThumbnailButton[] buttons);
    }
}
