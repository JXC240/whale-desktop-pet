using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class FocusSession : IDisposable
    {
        private enum State { Idle, Running, Paused, Complete }

        private const string PreferenceKey = @"HKEY_CURRENT_USER\Software\DaFeiYuInteractivePet";
        private const string ValueName = "FocusSession";
        private const long MaximumLength = 45 * TimeSpan.TicksPerMinute;
        private readonly Action<string, string> respond;
        private readonly ToolStripMenuItem status = new ToolStripMenuItem();
        private readonly ToolStripMenuItem pause = new ToolStripMenuItem();
        private readonly ToolStripMenuItem end = new ToolStripMenuItem("结束本轮");
        private readonly ToolStripMenuItem[] lengths;
        private State state;
        private long deadlineUtcTicks;
        private long pausedTicks;
        private long lastDisplayedSeconds = -1;

        internal ToolStripMenuItem Menu { get; private set; }
        internal bool Engaged { get { return state == State.Running || state == State.Paused; } }

        internal FocusSession(Action<string, string> respond)
        {
            if (respond == null) throw new ArgumentNullException("respond");
            this.respond = respond;
            Menu = new ToolStripMenuItem("陪我专注");
            status.Enabled = false;
            Menu.DropDownItems.Add(status);
            lengths = new[] { AddDuration(15), AddDuration(25), AddDuration(45) };
            pause.Click += delegate { TogglePause(); };
            end.Click += delegate
            {
                if (FinishIfDue(DateTime.UtcNow.Ticks)) { AnnounceCompletion(); return; }
                if (!Engaged) return;
                ChangeState(State.Idle);
                respond("wave", "这轮专注收好啦，伸个懒腰吧。");
            };
            Menu.DropDownItems.Add(pause);
            Menu.DropDownItems.Add(end);
            Menu.DropDownOpening += delegate
            {
                long now = DateTime.UtcNow.Ticks;
                FinishIfDue(now);
                UpdateCountdown(now);
            };
            Restore();
            UpdateMenu();
        }

        private ToolStripMenuItem AddDuration(int minutes)
        {
            var item = new ToolStripMenuItem(minutes + " 分钟");
            item.Click += delegate
            {
                if (state != State.Idle) return;
                deadlineUtcTicks = DateTime.UtcNow.AddMinutes(minutes).Ticks;
                ChangeState(State.Running);
                respond("write", "一起专注 " + minutes + " 分钟。你忙你的，到点我叫你。");
            };
            Menu.DropDownItems.Add(item);
            return item;
        }

        private void TogglePause()
        {
            long now = DateTime.UtcNow.Ticks;
            if (FinishIfDue(now)) { AnnounceCompletion(); return; }
            if (state == State.Running)
            {
                pausedTicks = Remaining(now);
                ChangeState(State.Paused);
                respond("idle", "暂停啦。我帮你记着时间。");
            }
            else if (state == State.Paused)
            {
                deadlineUtcTicks = now + pausedTicks;
                ChangeState(State.Running);
                respond("write", "接着来吧，剩下的时间我陪你。");
            }
        }

        internal void Tick(bool maySpeak)
        {
            if (state == State.Idle) return;
            long now = DateTime.UtcNow.Ticks;
            FinishIfDue(now);
            if (maySpeak && state == State.Complete)
                AnnounceCompletion();
            else if (Engaged && Menu.DropDown.Visible)
                UpdateCountdown(now);
        }

        private bool FinishIfDue(long now)
        {
            if (state == State.Running && now >= deadlineUtcTicks)
            {
                // Keep the expired deadline on disk until the pending reminder is delivered.
                state = State.Complete;
                UpdateMenu();
            }
            return state == State.Complete;
        }

        private void AnnounceCompletion()
        {
            ChangeState(State.Idle);
            respond("heart", "时间到！给认真了这么久的你比个心，休息一下吧。");
        }

        private long Remaining(long now)
        {
            return state == State.Paused ? pausedTicks : Math.Min(MaximumLength, Math.Max(0, deadlineUtcTicks - now));
        }

        private void UpdateCountdown(long now)
        {
            if (!Engaged) return;
            long seconds = (Remaining(now) + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
            if (seconds == lastDisplayedSeconds) return;
            lastDisplayedSeconds = seconds;
            status.Text = string.Format(CultureInfo.InvariantCulture, "{0}剩余 {1:00}:{2:00}",
                state == State.Paused ? "已暂停 · " : "", seconds / 60, seconds % 60);
        }

        private void UpdateMenu()
        {
            lastDisplayedSeconds = -1;
            status.Available = state != State.Idle;
            if (state == State.Complete) status.Text = "本轮已完成";
            foreach (ToolStripMenuItem item in lengths) item.Available = state == State.Idle;
            pause.Available = Engaged;
            end.Available = Engaged;
            pause.Text = state == State.Paused ? "继续计时" : "暂停计时";
            UpdateCountdown(DateTime.UtcNow.Ticks);
        }

        private void ChangeState(State next)
        {
            state = next;
            string value = "1|I|0";
            if (state == State.Running) value = "1|R|" + deadlineUtcTicks.ToString(CultureInfo.InvariantCulture);
            if (state == State.Paused) value = "1|P|" + pausedTicks.ToString(CultureInfo.InvariantCulture);
            try { Registry.SetValue(PreferenceKey, ValueName, value, RegistryValueKind.String); }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (IOException) { }
            UpdateMenu();
        }

        private void Restore()
        {
            string saved;
            try { saved = Registry.GetValue(PreferenceKey, ValueName, null) as string; }
            catch (UnauthorizedAccessException) { return; }
            catch (SecurityException) { return; }
            catch (IOException) { return; }
            if (saved == null) return;
            string[] parts = saved.Split('|');
            long value;
            if (parts.Length != 3 || parts[0] != "1" ||
                !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out value) || value <= 0)
                return;
            if (parts[1] == "P" && value <= MaximumLength)
            {
                pausedTicks = value;
                state = State.Paused;
            }
            else if (parts[1] == "R" && value <= DateTime.MaxValue.Ticks)
            {
                long now = DateTime.UtcNow.Ticks;
                deadlineUtcTicks = Math.Min(value, now + MaximumLength);
                state = value <= now ? State.Complete : State.Running;
            }
        }

        public void Dispose()
        {
            if (!Menu.IsDisposed) Menu.Dispose();
        }
    }
}
