using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class AutomaticAvoidance : IDisposable
    {
        private readonly Form owner;
        private readonly Action<bool> changeVisibility;
        private readonly Action quietTick;
        private readonly ForegroundActivity foreground = new ForegroundActivity();
        private readonly Timer watcher = new Timer { Interval = 450 };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ToolStripMenuItem toggle = new ToolStripMenuItem("游戏或视频时自动收起");
        private readonly ToolStripMenuItem extra = new ToolStripMenuItem("额外避让的应用");
        private readonly SortedSet<string> extraApps = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private VideoActivity video;
        private bool started, hidden;
        private long changeSince = -1;
        private long unknownSince = -1;

        internal ToolStripMenuItem Menu { get; private set; }

        internal AutomaticAvoidance(Form owner, Action<bool> changeVisibility, Action quietTick)
        {
            this.owner = owner;
            this.changeVisibility = changeVisibility;
            this.quietTick = quietTick;
            Menu = new ToolStripMenuItem("自动避让");
            toggle.CheckOnClick = true;
            toggle.Checked = !Object.Equals(PetWindow.ReadPreference("AutoAvoidEnabled"), 0);
            toggle.Click += delegate
            {
                PetWindow.SavePreference("AutoAvoidEnabled", toggle.Checked ? 1 : 0, RegistryValueKind.DWord);
                ApplyEnabled();
            };
            Menu.DropDownItems.Add(toggle);
            Menu.DropDownItems.Add(extra);
            var savedApps = PetWindow.ReadPreference("AutoAvoidApps") as string[];
            if (savedApps != null)
                foreach (string app in savedApps)
                    if (ValidName(app)) extraApps.Add(app);
            RebuildExtraMenu();
            watcher.Tick += delegate { Sample(false); };
        }

        internal void Start()
        {
            if (started) return;
            started = true;
            ApplyEnabled();
        }

        private void ApplyEnabled()
        {
            watcher.Stop();
            changeSince = unknownSince = -1;
            if (!started) return;
            if (toggle.Checked)
            {
                if (video == null) video = new VideoActivity();
                Sample(true);
                watcher.Start();
            }
            else
            {
                if (video != null) video.Dispose();
                video = null;
                SetHidden(false);
            }
        }

        private void Sample(bool initial)
        {
            if (!started || !toggle.Checked) return;
            ProcessSample(foreground.Read(), initial);
        }

        internal void ProcessSample(ForegroundSample window, bool initial)
        {
            if (!started || !toggle.Checked) return;
            long now = clock.ElapsedMilliseconds;
            if (!window.IsUsable)
            {
                // A foreground HWND can briefly disappear while a game changes display mode.
                changeSince = -1;
                if (unknownSince < 0) unknownSince = now;
                if (now - unknownSince >= 2500) SetHidden(false);
            }
            else
            {
                unknownSince = -1;
                bool avoid = !window.IsOwnApp &&
                    (window.IsImmersive || (window.ExeName != null && extraApps.Contains(window.ExeName)) ||
                     (window.ExeName != null && video.IsPlayingVideo(window.ExeName, window.AppUserModelId, window.WindowTitle)));
                if (avoid == hidden)
                    changeSince = -1;
                else if (initial)
                    SetHidden(avoid);
                else if (changeSince < 0)
                    changeSince = now;
                else if (now - changeSince >= (avoid ? 300 : 900))
                    SetHidden(avoid);
            }
            if (hidden) quietTick();
        }

        private void SetHidden(bool value)
        {
            changeSince = -1;
            if (hidden == value) return;
            hidden = value;
            changeVisibility(value);
        }

        private void RebuildExtraMenu()
        {
            while (extra.DropDownItems.Count > 0)
            {
                var item = extra.DropDownItems[0];
                extra.DropDownItems.RemoveAt(0);
                item.Dispose();
            }
            extra.DropDownItems.Add("添加游戏或播放器…", null, delegate { BrowseForApp(); });
            if (extraApps.Count == 0) return;
            extra.DropDownItems.Add(new ToolStripSeparator());
            foreach (string app in extraApps)
            {
                string name = app;
                extra.DropDownItems.Add("移除 " + name, null, delegate
                {
                    extraApps.Remove(name);
                    SaveExtraApps();
                });
            }
        }

        private void BrowseForApp()
        {
            using (var dialog = new OpenFileDialog {
                Title = "选择需要自动避让的游戏或播放器",
                Filter = "Windows 应用程序 (*.exe)|*.exe",
                CheckFileExists = true, RestoreDirectory = true })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                string name = Path.GetFileName(dialog.FileName);
                if (!ValidName(name)) return;
                if (extraApps.Add(name)) SaveExtraApps();
            }
        }

        private static bool ValidName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= 255 &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(name, Path.GetFileName(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase);
        }

        private void SaveExtraApps()
        {
            string[] apps = new string[extraApps.Count];
            extraApps.CopyTo(apps);
            PetWindow.SavePreference("AutoAvoidApps", apps, RegistryValueKind.MultiString);
            RebuildExtraMenu();
        }

        public void Dispose()
        {
            watcher.Dispose();
            if (video != null) video.Dispose();
            foreground.Dispose();
            Menu.Dispose();
        }
    }
}
