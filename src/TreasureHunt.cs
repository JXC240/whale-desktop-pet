using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class TreasureHunt : IDisposable
    {
        internal static readonly string[] Shores = { "潮池", "珊瑚礁", "沉船湾" };
        internal static readonly string[] Treasures = {
            "海玻璃", "猫眼贝", "月牙石",
            "珍珠母贝", "海胆壳", "红枝珊瑚",
            "黄铜钥匙", "瓶中信", "旧罗盘"
        };
        internal static readonly string[] Hints = {
            "是浪磨亮的", "壳上有只眼睛", "像一弯小月亮",
            "里面藏着虹光", "空壳上有颗星", "像海底的小树",
            "能开哪扇门呢", "里面装着字条", "指针还会转"
        };
        private const string SettingsKey = @"HKEY_CURRENT_USER\Software\DaFeiYuInteractivePet";
        private const string ValueName = "TreasureCollectionV1";
        private const int PerShore = 3;
        private const int MaxCount = 999;

        private readonly Form owner;
        private readonly Action<string, string> respond;
        private readonly Random random = new Random();
        private readonly int[] counts = new int[Treasures.Length];
        private readonly ToolStripMenuItem[] shoreItems = new ToolStripMenuItem[Shores.Length];
        private readonly ToolStripMenuItem menu = new ToolStripMenuItem("海边寻宝");
        private int searchingShore = -1;
        private long readyAt;
        private string pendingLine;
        private TreasureBox box;
        private bool restoreBox;

        internal TreasureHunt(Form owner, Action<string, string> respond)
        {
            if (owner == null) throw new ArgumentNullException("owner");
            if (respond == null) throw new ArgumentNullException("respond");
            this.owner = owner;
            this.respond = respond;
            LoadCounts();
            for (int i = 0; i < Shores.Length; i++)
            {
                int shore = i;
                var item = new ToolStripMenuItem(Shores[i]);
                item.Click += delegate { Start(shore); };
                shoreItems[i] = item;
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add("我的收藏盒", null, delegate { ShowCollection(); });
        }

        internal ToolStripMenuItem Menu { get { return menu; } }
        internal bool Busy { get { return searchingShore >= 0 || pendingLine != null; } }

        private void Start(int shore)
        {
            if (Busy) return;
            searchingShore = shore;
            readyAt = Stopwatch.GetTimestamp() + 3 * Stopwatch.Frequency;
            foreach (var item in shoreItems) item.Enabled = false;
            respond("hunt", "我去" + Shores[shore] + "找找，等我冒个泡！");
        }

        internal void Tick(bool maySpeak)
        {
            if (searchingShore >= 0 && Stopwatch.GetTimestamp() >= readyAt)
            {
                Collect(searchingShore);
                searchingShore = -1;
            }
            if (pendingLine == null || !maySpeak) return;
            string result = pendingLine;
            pendingLine = null;
            foreach (var item in shoreItems) item.Enabled = true;
            respond("wave", result);
        }

        private void Collect(int shore)
        {
            int start = shore * PerShore;
            int[] missing = new int[PerShore];
            int missingCount = 0;
            for (int i = start; i < start + PerShore; i++)
                if (counts[i] == 0) missing[missingCount++] = i;

            int found = missingCount == 0 ? start + random.Next(PerShore) : missing[random.Next(missingCount)];
            bool isNew = counts[found] == 0;
            if (counts[found] < MaxCount) counts[found]++;
            string name = Treasures[found];
            if (isNew)
            {
                bool complete = Array.TrueForAll(counts, delegate(int n) { return n > 0; });
                pendingLine = complete ? "找到" + name + "啦！九件海边宝物，我们集齐了！"
                                       : "从" + Shores[shore] + "带回了" + name + "，送给你！";
            }
            else
                pendingLine = "又找到" + name + "啦！收藏盒里有 " + counts[found] + " 件了。";

            if (!SaveCounts()) pendingLine += " 这次只能暂存在这里。";
            if (box != null && !box.IsDisposed) box.RefreshCollection(counts);
        }

        private void ShowCollection()
        {
            if (box == null || box.IsDisposed)
            {
                box = new TreasureBox(owner);
                box.RefreshCollection(counts);
                box.Show(owner);
            }
            else
            {
                box.RefreshCollection(counts);
                box.Activate();
            }
        }

        internal void SetAutomaticallyHidden(bool hidden)
        {
            if (hidden)
            {
                restoreBox = box != null && !box.IsDisposed && box.Visible;
                if (restoreBox) box.Hide();
            }
            else if (restoreBox)
            {
                restoreBox = false;
                if (box != null && !box.IsDisposed) box.RestoreWithoutFocus();
            }
        }

        private void LoadCounts()
        {
            string stored;
            try { stored = Registry.GetValue(SettingsKey, ValueName, null) as string; }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            catch (SecurityException) { return; }
            if (String.IsNullOrEmpty(stored) || stored.Length > 200) return;
            string[] fields = stored.Split(',');
            if (fields.Length != counts.Length + 1 || fields[0] != "1") return;
            for (int i = 0; i < counts.Length; i++)
            {
                int n;
                if (Int32.TryParse(fields[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out n))
                    counts[i] = Math.Min(MaxCount, n);
            }
        }

        private bool SaveCounts()
        {
            string stored = "1," + String.Join(",", Array.ConvertAll(counts,
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }));
            try { Registry.SetValue(SettingsKey, ValueName, stored, RegistryValueKind.String); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        public void Dispose()
        {
            if (box != null) box.Dispose();
            menu.Dispose();
        }
    }
}
