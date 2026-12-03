using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WhaleCompanion
{
    internal sealed class ForegroundSample
    {
        internal readonly string ExeName, AppUserModelId, WindowTitle;
        internal readonly bool IsUsable, IsOwnApp, IsImmersive;

        internal ForegroundSample(bool usable, bool own, bool immersive,
            string exeName, string appId, string browserTitle)
        {
            IsUsable = usable;
            IsOwnApp = own;
            IsImmersive = immersive;
            ExeName = exeName;
            AppUserModelId = appId;
            WindowTitle = browserTitle;
        }
    }

    internal sealed class ForegroundActivity : IDisposable
    {
        private static readonly ForegroundSample Unknown = new ForegroundSample(false, false, false, null, null, null);
        private static readonly ForegroundSample Desktop = new ForegroundSample(true, false, false, null, null, null);
        private static readonly ForegroundSample Own = new ForegroundSample(true, true, false, null, null, null);
        private static readonly HashSet<string> Browsers = Names(
            "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "vivaldi.exe", "opera.exe", "opera_gx.exe",
            "floorp.exe", "librewolf.exe", "waterfox.exe", "zen.exe", "arc.exe", "browser.exe", "chromium.exe",
            "360se.exe", "360chrome.exe", "360chromex.exe", "qqbrowser.exe");
        private static readonly HashSet<string> Players = Names(
            "vlc.exe", "mpv.exe", "mpvnet.exe", "mpc-hc.exe", "mpc-hc64.exe", "mpc-be.exe", "mpc-be64.exe",
            "potplayermini.exe", "potplayermini64.exe", "potplayer.exe", "potplayer64.exe",
            "smplayer.exe", "kmplayer.exe", "kmplayer64.exe", "video.ui.exe", "kodi.exe", "plex htpc.exe");
        private static readonly HashSet<string> Games = Names(
            "league of legends.exe", "valorant-win64-shipping.exe", "cs2.exe", "csgo.exe", "dota2.exe",
            "genshinimpact.exe", "yuanshen.exe", "starrail.exe", "zenlesszonezero.exe", "overwatch.exe",
            "wow.exe", "wowclassic.exe", "ffxiv_dx11.exe", "minecraft.windows.exe", "robloxplayerbeta.exe",
            "fortniteclient-win64-shipping.exe", "eldenring.exe", "gta5.exe", "gta5_enhanced.exe");
        private static readonly HashSet<string> HostsAndTools = Names(
            "steam.exe", "steamwebhelper.exe", "gameoverlayui.exe", "epicgameslauncher.exe", "epicwebhelper.exe",
            "battle.net.exe", "riotclientux.exe", "riotclientservices.exe", "ubisoftconnect.exe", "upc.exe",
            "eadesktop.exe", "hoyoplay.exe", "unity.exe", "unrealeditor.exe", "ue4editor.exe",
            "blender.exe", "obs64.exe", "wallpaper32.exe", "wallpaper64.exe", "ui32.exe");
        private static readonly string[] SteamTools = {
            "blender", "obs studio", "wallpaper_engine", "wallpaper engine", "steamvr", "steamworks shared",
            "sourcefilmmaker", "source filmmaker", "aseprite", "godot engine", "rpg maker"
        };
        private static readonly HashSet<string> ShellClasses = Names(
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "MultitaskingViewFrame",
            "TaskSwitcherWnd", "TaskListThumbnailWnd");
        private static readonly HashSet<string> ShellProcesses = Names(
            "startmenuexperiencehost.exe", "shellexperiencehost.exe", "searchhost.exe", "searchapp.exe",
            "textinputhost.exe");
        private static readonly uint SelfId = GetCurrentProcessId();
        private uint cachedId;
        private SafeWaitHandle cachedProcess;
        private string exeName, exePath, appId;

        private static HashSet<string> Names(params string[] values)
        {
            return new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
        }

        internal static bool IsBrowser(string exeName)
        {
            return Browsers.Contains(exeName);
        }

        internal ForegroundSample Read()
        {
            return ReadWindow(GetForegroundWindow());
        }

        internal ForegroundSample ReadWindow(IntPtr window)
        {
            if (window == IntPtr.Zero) return Unknown;
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            if (pid == SelfId) return Own;
            if (window == GetShellWindow() || window == GetDesktopWindow()) return Desktop;
            if (pid == 0 || IsIconic(window) || !IsWindowVisible(window)) return Unknown;
            int cloaked;
            if (DwmGetWindowAttribute(window, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return Unknown;
            string windowClass = ClassOf(window);
            if (ShellClasses.Contains(windowClass)) return Desktop;

            // Older packaged players share a frame host. Attribute playback to the inner application.
            if (windowClass == "ApplicationFrameWindow")
            {
                uint appPid = pid;
                EnumChildWindows(window, delegate(IntPtr child, IntPtr ignored) {
                    uint childPid;
                    GetWindowThreadProcessId(child, out childPid);
                    if (childPid != 0 && childPid != pid && ClassOf(child) == "Windows.UI.Core.CoreWindow")
                    {
                        appPid = childPid;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                pid = appPid;
            }
            ReadIdentity(pid);
            if (ShellProcesses.Contains(exeName)) return Desktop;
            bool immersive = Players.Contains(exeName) || IsGame(exeName, exePath, windowClass);
            if (!immersive && !String.Equals(exeName, "explorer.exe", StringComparison.OrdinalIgnoreCase)
                && !HostsAndTools.Contains(exeName))
            {
                int mode;
                immersive = CoversMonitor(window) ||
                    (SHQueryUserNotificationState(out mode) == 0 && mode == 3); // QUNS_RUNNING_D3D_FULL_SCREEN
            }
            string title = null;
            if (IsBrowser(exeName))
            {
                var buffer = new StringBuilder(640);
                if (GetWindowText(window, buffer, buffer.Capacity) > 0) title = buffer.ToString();
            }
            return new ForegroundSample(true, false, immersive, exeName, appId, title);
        }

        private void ReadIdentity(uint pid)
        {
            // A retained process handle also distinguishes process-ID reuse.
            if (pid == cachedId && cachedProcess != null &&
                WaitForSingleObject(cachedProcess, 0) == 258) return;
            Dispose();
            cachedId = pid;
            exeName = exePath = appId = null;
            const uint query = 0x1000, synchronize = 0x100000;
            var process = OpenProcess(query | synchronize, false, pid);
            if (process.IsInvalid)
            {
                process.Dispose();
                // Some apps allow image queries but deny synchronization. Do not cache their PID.
                using (var limited = OpenProcess(query, false, pid))
                    if (!limited.IsInvalid) QueryIdentity(limited);
                return;
            }
            cachedProcess = process;
            QueryIdentity(process);
        }

        private void QueryIdentity(SafeWaitHandle process)
        {
            int length = 1024;
            var path = new StringBuilder(length);
            if (QueryFullProcessImageName(process, 0, path, ref length))
            {
                exePath = path.ToString();
                exeName = Path.GetFileName(exePath).ToLowerInvariant();
            }
            uint count = 0;
            if (GetApplicationUserModelId(process, ref count, null) == 122 && count > 1 && count <= 1024)
            {
                var id = new StringBuilder((int)count);
                if (GetApplicationUserModelId(process, ref count, id) == 0) appId = id.ToString();
            }
        }

        private static bool IsGame(string name, string path, string windowClass)
        {
            if (HostsAndTools.Contains(name) || (name != null && name.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0))
                return false;
            if (Games.Contains(name) || windowClass == "UnityWndClass" || windowClass == "UnrealWindow" ||
                windowClass == "Valve001" || windowClass == "LWJGL") return true;
            if (path == null) return false;
            const string marker = @"\steamapps\common\";
            int index = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return false;
            int start = index + marker.Length;
            int end = path.IndexOf('\\', start);
            if (end <= start) return false;
            string libraryFolder = path.Substring(start, end - start);
            foreach (string tool in SteamTools)
                if (libraryFolder.StartsWith(tool, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        private static bool CoversMonitor(IntPtr window)
        {
            Rect client;
            if (!GetClientRect(window, out client) || client.Right <= 0 || client.Bottom <= 0) return false;
            var origin = new Point();
            if (!ClientToScreen(window, ref origin)) return false;
            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor)) return false;
            Rect bounds = monitor.Monitor;
            // The pet is per-monitor-DPI aware. Compare client pixels with the full display,
            // including the taskbar. An ordinary maximized window usually only fills the work area.
            if (Math.Abs(origin.X - bounds.Left) > 2 || Math.Abs(origin.Y - bounds.Top) > 2 ||
                Math.Abs(origin.X + client.Right - bounds.Right) > 2 ||
                Math.Abs(origin.Y + client.Bottom - bounds.Bottom) > 2) return false;
            const int caption = 0x00C00000;
            return !IsZoomed(window) || (GetWindowLong(window, -16) & caption) != caption;
        }

        private static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(128);
            GetClassName(window, name, name.Capacity);
            return name.ToString();
        }

        public void Dispose()
        {
            if (cachedProcess != null) cachedProcess.Dispose();
            cachedProcess = null;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
        private delegate bool WindowVisitor(IntPtr window, IntPtr data);
        [DllImport("kernel32")] private static extern uint GetCurrentProcessId();
        [DllImport("kernel32", SetLastError = true)] private static extern SafeWaitHandle OpenProcess(uint access, bool inherit, uint process);
        [DllImport("kernel32")] private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(SafeWaitHandle process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int GetApplicationUserModelId(SafeWaitHandle process, ref uint size, StringBuilder id);
        [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] private static extern IntPtr GetShellWindow();
        [DllImport("user32")] private static extern IntPtr GetDesktopWindow();
        [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder buffer, int length);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
        [DllImport("user32")] private static extern bool EnumChildWindows(IntPtr window, WindowVisitor visitor, IntPtr data);
        [DllImport("user32")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int bytes);
        [DllImport("shell32")] private static extern int SHQueryUserNotificationState(out int state);
    }
}
