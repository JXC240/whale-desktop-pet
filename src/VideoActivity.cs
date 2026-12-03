using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media;
using Windows.Media.Control;

namespace WhaleCompanion
{
    // Reads transport controls only for the foreground application's publisher.
    // A single outstanding broker request is sufficient, even if the broker hangs.
    internal sealed class VideoActivity : IDisposable
    {
        private sealed class PlayingMedia
        {
            internal bool Video;
            internal string Title;
        }

        private readonly object gate = new object();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private GlobalSystemMediaTransportControlsSessionManager manager;
        private PlayingMedia[] media = new PlayingMedia[0];
        private string sampledExe, sampledApp;
        private long finishedAt, nextRead;
        private bool busy, disposed;

        internal bool IsPlayingVideo(string exeName, string appUserModelId, string foregroundWindowTitle)
        {
            if (String.IsNullOrEmpty(exeName) && String.IsNullOrEmpty(appUserModelId)) return false;
            string exe = (exeName ?? "").ToLowerInvariant();
            string app = appUserModelId ?? "";
            bool browser = ForegroundActivity.IsBrowser(exe);
            lock (gate)
            {
                if (disposed) return false;
                bool sameApp = String.Equals(exe, sampledExe, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(app, sampledApp, StringComparison.OrdinalIgnoreCase);
                long now = clock.ElapsedMilliseconds;
                if (!busy && (!sameApp || now >= nextRead))
                {
                    busy = true;
                    Task.Run(() => Refresh(exe, app, browser));
                }
                if (!sameApp || now - finishedAt > 5500) return false;
                foreach (PlayingMedia item in media)
                {
                    if (!browser) { if (item.Video) return true; }
                    else if (MatchesBrowserTab(foregroundWindowTitle, item.Title, item.Video)) return true;
                }
                return false;
            }
        }

        private async Task Refresh(string exe, string app, bool browser)
        {
            var found = new List<PlayingMedia>();
            int retryMs = 1500;
            try
            {
                using (var timeout = new CancellationTokenSource(3500))
                {
                    if (manager == null)
                        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()
                            .AsTask(timeout.Token).ConfigureAwait(false);
                    foreach (var session in manager.GetSessions())
                    {
                        try
                        {
                            if (!MatchesSource(exe, app, session.SourceAppUserModelId)) continue;
                            var info = session.GetPlaybackInfo();
                            if (info == null || info.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                                continue;
                            var type = info.PlaybackType;
                            string title = null;
                            if (browser || !type.HasValue)
                            {
                                var properties = await session.TryGetMediaPropertiesAsync()
                                    .AsTask(timeout.Token).ConfigureAwait(false);
                                if (properties != null)
                                {
                                    if (!type.HasValue || properties.PlaybackType == MediaPlaybackType.Video)
                                        type = properties.PlaybackType;
                                    if (browser) title = properties.Title;
                                }
                            }
                            if (type != MediaPlaybackType.Image && (browser || type == MediaPlaybackType.Video))
                                found.Add(new PlayingMedia { Video = type == MediaPlaybackType.Video, Title = title });
                        }
                        catch (COMException) { } // A tab or player may close mid-snapshot.
                        catch (InvalidOperationException) { }
                    }
                }
            }
            catch (Exception e)
            {
                if (e is OutOfMemoryException || e is AccessViolationException) throw;
                // A disabled broker, unsupported OS or denied capability must leave other detection available.
                manager = null;
                retryMs = 10000;
            }
            finally
            {
                lock (gate)
                {
                    if (!disposed)
                    {
                        media = found.ToArray();
                        sampledExe = exe;
                        sampledApp = app;
                        finishedAt = clock.ElapsedMilliseconds;
                        nextRead = finishedAt + retryMs;
                    }
                    busy = false;
                }
            }
        }

        private static bool SourceFamily(string source, string name)
        {
            return String.Equals(source, name, StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith(name + "_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesSource(string exe, string app, string source)
        {
            if (String.IsNullOrEmpty(source)) return false;
            if (String.Equals(app, source, StringComparison.OrdinalIgnoreCase)) return true;
            int slash = source.LastIndexOf('\\');
            if (slash >= 0) source = source.Substring(slash + 1);
            if (!String.IsNullOrEmpty(exe) && (String.Equals(source, exe, StringComparison.OrdinalIgnoreCase) ||
                SourceFamily(source, Path.GetFileNameWithoutExtension(exe)))) return true;
            switch (exe)
            {
                case "chrome.exe": return SourceFamily(source, "Google.Chrome") || SourceFamily(source, "Google Chrome");
                case "msedge.exe": return SourceFamily(source, "Microsoft.MicrosoftEdge");
                case "brave.exe": return SourceFamily(source, "BraveSoftware.Brave-Browser");
                case "firefox.exe":
                    return SourceFamily(source, "Mozilla.Firefox") ||
                        String.Equals(source, "308046B0AF4A39CB", StringComparison.OrdinalIgnoreCase);
                default: return false;
            }
        }

        private static readonly string[] VideoSites = {
            " - YouTube", " | YouTube", "哔哩哔哩", "_bilibili", " - Bilibili", " - Vimeo",
            " on Vimeo", "Twitch", "Netflix", "Disney+", "Crunchyroll", "优酷", "腾讯视频",
            "爱奇艺", "芒果TV", "西瓜视频", "抖音", "AcFun", "斗鱼", "虎牙直播"
        };
        private static readonly string[] AudioSites = {
            "YouTube Music", "music.youtube.com", "Spotify", "SoundCloud", "Apple Music",
            "网易云音乐", "QQ音乐", "酷狗音乐", "喜马拉雅"
        };

        private static bool MatchesBrowserTab(string caption, string mediaTitle, bool explicitVideo)
        {
            if (String.IsNullOrWhiteSpace(caption) || String.IsNullOrWhiteSpace(mediaTitle)) return false;
            string title = mediaTitle.Trim();
            int start = caption.IndexOf(title, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return false;
            int end = start + title.Length;
            if (start > 0 && Char.IsLetterOrDigit(caption[start - 1]) && Char.IsLetterOrDigit(title[0])) return false;
            if (end < caption.Length && Char.IsLetterOrDigit(caption[end]) && Char.IsLetterOrDigit(title[title.Length - 1])) return false;
            foreach (string site in AudioSites)
                if (caption.IndexOf(site, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (explicitVideo) return true;
            // Browsers often publish Music (or no type) for an ordinary video tab.
            // Require both a matching foreground title and a video-service cue.
            foreach (string site in VideoSites)
                if (caption.IndexOf(site, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                media = new PlayingMedia[0];
            }
        }
    }
}
