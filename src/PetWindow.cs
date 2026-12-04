using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhaleCompanion
{
    internal sealed class PetWindow : CompanionForm
    {
        private readonly WhaleAnimation animation;
        private readonly Timer frameTimer = new Timer();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly ContextMenuStrip petMenu = new ContextMenuStrip();
        private readonly CompanionSpeech speech = new CompanionSpeech();
        private readonly ToolStripMenuItem ambientItem = new ToolStripMenuItem("偶尔说喜欢你");
        private readonly ToolStripMenuItem classicItem = new ToolStripMenuItem("原版大肥鱼");
        private readonly ToolStripMenuItem matureItem = new ToolStripMenuItem("汐绮（御姐鲸鱼娘）");
        private readonly ToolStripMenuItem xiaozhiItem = new ToolStripMenuItem("小知（GPT 小伙伴）");
        private readonly ToolStripMenuItem outfits = new ToolStripMenuItem("换衣服");
        private readonly ToolStripMenuItem displayMenu = new ToolStripMenuItem("显示大小");
        private readonly ToolStripMenuItem invitation = new ToolStripMenuItem("汐绮的邀约");
        private readonly ToolStripMenuItem outfitScene = new ToolStripMenuItem();
        private readonly ToolStripMenuItem officeLetter = new ToolStripMenuItem("递上密函");
        private readonly ToolStripMenuItem deskInvite = new ToolStripMenuItem("桌沿邀约");
        private readonly ToolStripMenuItem queenInvite = new ToolStripMenuItem("扶镜凝眸");
        private readonly ToolStripMenuItem chalkInvite = new ToolStripMenuItem("板书回眸");
        private readonly ToolStripMenuItem breakInvite = new ToolStripMenuItem("下班小憩");
        private readonly TideRadio radio;
        private readonly WhaleLetters letters;
        private readonly PetNames names = new PetNames();
        private PetNameDialog nameDialog;
        private readonly FocusSession focus;
        private readonly TreasureHunt treasure;
        private readonly HandGame handGame;
        private readonly AutomaticAvoidance avoidance;
        private bool autoHidden;
        private readonly Random random = new Random();
        private readonly Dictionary<string, int> nextLines = new Dictionary<string, int>();
        private const string PreferenceKey = @"HKEY_CURRENT_USER\Software\DaFeiYuInteractivePet";
        private long nextAffectionAt;
        private long hideSpeechAt;
        private bool greetingPending = true;
        private bool pressedHead;
        private long lastTick;
        private Bitmap drawnFrame;
        private Bitmap resizedFrame;
        private static readonly int[] DisplaySizes = { 100, 125, 150, 175, 200, 225 };
        private int displayPercent;
        private bool sceneAnswered;
        private string sceneReply;
        private bool tracking;
        private bool dragging;
        private Point pressPosition;
        private Point dragOffset;
        private int steeringOriginX;
        private string dragAction;

        // Windows reads premultiplied BGRA pixels from this top-down DIB.
        // A layered window passes mouse input through pixels whose alpha is zero.
        private IntPtr memoryDC;
        private IntPtr dib;
        private IntPtr previousObject;
        private IntPtr pixels;
        private Size surfaceSize;
        private byte[] pixelBuffer;

        internal PetWindow(WhaleAnimation animation)
        {
            if (animation == null) throw new ArgumentNullException("animation");
            this.animation = animation;
            animation.Look = CharacterNames.FromPreference(ReadPreference("CharacterLook"));
            Text = "大肥鱼互动桌宠";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Rectangle desktop = Screen.PrimaryScreen.WorkingArea;
            displayPercent = ReadDisplayPercent();
            ClientSize = FrameSize(desktop);
            Location = FitInside(new Point(desktop.Right - Width - 32, desktop.Bottom - Height - 22), desktop);

            handGame = new HandGame(RespondToActivity);
            treasure = new TreasureHunt(this, RespondToActivity);
            focus = new FocusSession(RespondToActivity);
            radio = new TideRadio(RespondToActivity);
            letters = new WhaleLetters(() => this.animation.Look, names, Respond);
            letters.Menu.DropDownItems.Add(new ToolStripSeparator());
            letters.Menu.DropDownItems.Add("专属称呼…", null, delegate { EditName(false); });
            var wardrobe = new ToolStripMenuItem("切换形象");
            UpdateLookLabels();
            classicItem.Click += delegate { SelectLook(CharacterLook.Classic); };
            matureItem.Click += delegate { SelectLook(CharacterLook.Xiqi); };
            xiaozhiItem.Click += delegate { SelectLook(CharacterLook.Xiaozhi); };
            wardrobe.DropDownItems.Add(classicItem);
            wardrobe.DropDownItems.Add(matureItem);
            wardrobe.DropDownItems.Add(xiaozhiItem);
            petMenu.Items.Add(wardrobe);
            var personalization = new ToolStripMenuItem("名字与称呼");
            personalization.DropDownItems.Add("给桌宠改名…", null, delegate { EditName(true); });
            personalization.DropDownItems.Add("更换我的称呼…", null, delegate { EditName(false); });
            petMenu.Items.Add(personalization);
            BuildDisplayMenu();
            petMenu.Items.Add(displayMenu);
            BuildOutfitMenu();
            petMenu.Items.Add(outfits);
            outfitScene.Click += delegate { StartOutfitScene(); };
            invitation.DropDownItems.Add(outfitScene);
            officeLetter.Click += delegate
            {
                StartScene("office-letter", "给你的密函。请收下，我想亲眼看看你拆开它。",
                    "日程上只剩你这一项了。你慢慢读，我就在这里等你。");
            };
            invitation.DropDownItems.Add(officeLetter);
            invitation.DropDownItems.Add(new ToolStripSeparator());
            invitation.DropDownItems.Add("送我飞吻", null, delegate { Interact("kiss"); });
            invitation.DropDownItems.Add("为我跳支舞", null, delegate { Interact("dance"); });
            deskInvite.Click += delegate { Interact("desk"); };
            invitation.DropDownItems.Add(deskInvite);
            queenInvite.Click += delegate { Interact("queen"); };
            invitation.DropDownItems.Add(queenInvite);
            chalkInvite.Click += delegate { Interact("chalk"); };
            breakInvite.Click += delegate { Interact("break"); };
            invitation.DropDownItems.Add(chalkInvite);
            invitation.DropDownItems.Add(breakInvite);
            petMenu.Items.Add(invitation);
            petMenu.Items.Add(new ToolStripSeparator());
            petMenu.Items.Add(letters.Menu);
            petMenu.Items.Add(radio.Menu);
            petMenu.Items.Add(handGame.Menu);
            petMenu.Items.Add(treasure.Menu);
            petMenu.Items.Add(focus.Menu);
            petMenu.Items.Add(new ToolStripSeparator());
            AddAction("比个心", "heart");
            AddAction("抱抱我", "hug");
            AddAction("摸摸头", "pat");
            AddAction("喂小鱼饼干", "snack");
            petMenu.Items.Add(new ToolStripSeparator());
            AddAction("挥手", "wave");
            AddAction("打鼓", "drum");
            AddAction("写字", "write");
            AddAction("猜猜我在想什么", "think");
            AddAction("装作晕倒", "tumble");
            ToolStripItem sleepItem = petMenu.Items.Add("打盹");
            sleepItem.Click += delegate { Interact(this.animation.Sleeping ? "idle" : "sleep"); };
            petMenu.Opening += delegate
            {
                speech.Hide();
                ScheduleAffection();
                sleepItem.Text = this.animation.Sleeping ? "叫醒" : "打盹";
                handGame.Menu.Enabled = !treasure.Busy;
                treasure.Menu.Enabled = !handGame.Busy;
            };
            petMenu.Items.Add(new ToolStripSeparator());
            ambientItem.CheckOnClick = true;
            ambientItem.Checked = !Object.Equals(ReadPreference("AmbientAffection"), 0);
            ambientItem.Click += delegate
            {
                SavePreference("AmbientAffection", ambientItem.Checked ? 1 : 0, RegistryValueKind.DWord);
                ScheduleAffection();
                if (ambientItem.Checked)
                    Say(this.animation.Look == CharacterLook.Xiaozhi ? "好，那下次翻到喜欢的那一页，我就来找你。" :
                        this.animation.MatureLook ? "好，下次潮声响起，我再向你说句喜欢。" : "好呀，偶尔给你送一颗小爱心。");
                else
                    speech.Hide();
            };
            petMenu.Items.Add(ambientItem);
            avoidance = new AutomaticAvoidance(this, SetAutomaticallyHidden, delegate
            {
                treasure.Tick(false);
                focus.Tick(false);
            });
            petMenu.Items.Add(avoidance.Menu);
            petMenu.Items.Add(new ToolStripSeparator());
            petMenu.Items.Add("退出", null, delegate { Close(); });
            ContextMenuStrip = petMenu;

            frameTimer.Interval = 16;
            frameTimer.Tick += delegate
            {
                if (autoHidden) return;
                long now = clock.ElapsedMilliseconds;
                this.animation.Advance((int)Math.Min(250L, now - lastTick));
                lastTick = now;
                RenderFrame();
                if (speech.Visible && now >= hideSpeechAt) speech.Hide();
                handGame.Tick(CanSpeak);
                treasure.Tick(CanSpeak);
                focus.Tick(CanSpeak && !handGame.Busy && !treasure.Busy);
                if (ambientItem.Checked && now >= nextAffectionAt && CanSpeak &&
                    !focus.Engaged && !handGame.Busy && !treasure.Busy && this.animation.IsIdle)
                {
                    string occasion = greetingPending ? "hello" : "spontaneous";
                    Play(greetingPending || random.Next(2) == 0 ? "heart" : "hug");
                    Say(NextLine(occasion));
                    ScheduleAffection();
                }
            };
        }

        private bool CanSpeak { get { return !autoHidden && Visible && nameDialog == null && !tracking && !petMenu.Visible && !speech.Visible; } }

        private void SetAutomaticallyHidden(bool hidden)
        {
            autoHidden = hidden;
            radio.SetAutomaticallyHidden(hidden);
            if (hidden)
            {
                frameTimer.Stop();
                if (nameDialog != null) nameDialog.DialogResult = DialogResult.Cancel;
                if (animation.PlayingScene) animation.Play("idle");
                if (tracking)
                {
                    if (dragging) animation.Play("idle");
                    tracking = dragging = false;
                    Capture = false;
                }
                if (petMenu.Visible) petMenu.Close();
                speech.Hide();
                treasure.SetAutomaticallyHidden(true);
                Hide();
                return;
            }

            lastTick = clock.ElapsedMilliseconds;
            ScheduleAffection();
            drawnFrame = null;
            Location = FitInside(Location, Screen.FromRectangle(Bounds).WorkingArea);
            Show();
            RenderFrame();
            treasure.SetAutomaticallyHidden(false);
            frameTimer.Start();
        }

        private void UpdateLookLabels()
        {
            classicItem.Text = LookMenuLabel(CharacterLook.Classic, "原版大肥鱼");
            matureItem.Text = LookMenuLabel(CharacterLook.Xiqi, "汐绮（御姐鲸鱼娘）");
            xiaozhiItem.Text = LookMenuLabel(CharacterLook.Xiaozhi, "小知（GPT 小伙伴）");
            classicItem.Checked = animation.Look == CharacterLook.Classic;
            matureItem.Checked = animation.MatureLook;
            xiaozhiItem.Checked = animation.Look == CharacterLook.Xiaozhi;
            outfits.Available = animation.MatureLook;
            invitation.Available = animation.MatureLook;
            invitation.Text = PetNames.MenuText(names.Name(CharacterLook.Xiqi)) + "的邀约";
            UpdateOutfitActions();
            handGame.SetOpponentName(names.Name(animation.Look));
        }

        private string LookMenuLabel(CharacterLook look, string defaultLabel)
        {
            string custom = names.CustomName(look);
            return custom.Length == 0 ? defaultLabel : PetNames.MenuText(custom) + "（" + look.DisplayName() + "）";
        }

        private void EditName(bool renamePet)
        {
            if (autoHidden || nameDialog != null) return;
            speech.Hide();
            CharacterLook look = animation.Look;
            using (var dialog = renamePet
                ? new PetNameDialog("给桌宠改名", "给「" + look.DisplayName() + "」取个新名字",
                    names.CustomName(look), look.DisplayName(), "恢复默认名", value => names.SetName(look, value))
                : new PetNameDialog("更换我的称呼", "你希望桌宠怎么称呼你？",
                    names.Address, "", "清除称呼", names.SetAddress))
            {
                nameDialog = dialog;
                DialogResult result;
                try { result = dialog.ShowDialog(this); }
                finally { nameDialog = null; }
                if (result != DialogResult.OK || Disposing || IsDisposed) return;
            }
            UpdateLookLabels();
            ScheduleAffection();
            Say(renamePet ? "以后就叫我" + names.Name(look) + "吧！" :
                names.Address.Length > 0 ? "我记住啦，以后就这么叫你。" : "好，我会直接和你打招呼。");
        }

        private void UpdateOutfitActions()
        {
            outfitScene.Text = animation.Outfit.SceneTitle;
            outfitScene.Available = animation.CanPlay("scene");
            officeLetter.Available = animation.CanPlay("office-letter");
            deskInvite.Available = animation.CanUseDesk;
            queenInvite.Available = animation.CanPlay("queen");
            chalkInvite.Available = animation.CanPlay("chalk");
            breakInvite.Available = animation.CanPlay("break");
        }

        private void StartOutfitScene()
        {
            var outfit = animation.Outfit;
            StartScene("scene", outfit.SceneInvitation, outfit.SceneReply);
        }

        private void StartScene(string action, string opening, string reply)
        {
            if (!animation.CanPlay(action)) return;
            ScheduleAffection();
            sceneAnswered = false;
            sceneReply = reply;
            Play(action);
            Say(opening + "（轻点我回应）");
            hideSpeechAt = clock.ElapsedMilliseconds + 8600;
        }

        private int ReadDisplayPercent()
        {
            object stored = ReadPreference("DisplayPercent." + animation.Look.Id());
            return stored is int && Array.IndexOf(DisplaySizes, (int)stored) >= 0
                ? (int)stored : animation.MatureLook ? 175 : 100;
        }

        private Size FrameSize(Rectangle workArea)
        {
            Size original = WhaleAnimation.LogicalSize;
            double scale = Math.Min(displayPercent / 100.0,
                Math.Min(workArea.Width / (double)original.Width, workArea.Height / (double)original.Height));
            return new Size(Math.Max(1, (int)Math.Round(original.Width * scale)),
                Math.Max(1, (int)Math.Round(original.Height * scale)));
        }

        private void ApplyDisplaySize()
        {
            Rectangle old = Bounds;
            Rectangle work = Screen.FromRectangle(old).WorkingArea;
            Size next = FrameSize(work);
            if (ClientSize == next) return;
            ClientSize = next;
            Location = FitInside(new Point(old.X + (old.Width - Width) / 2, old.Bottom - Height), work);
            drawnFrame = null;
        }

        private void BuildDisplayMenu()
        {
            ((ToolStripDropDownMenu)displayMenu.DropDown).ShowCheckMargin = true;
            foreach (int percent in DisplaySizes)
            {
                var item = new ToolStripMenuItem(percent + "%") { Tag = percent };
                item.Click += delegate
                {
                    if (displayPercent == percent) return;
                    displayPercent = percent;
                    SavePreference("DisplayPercent." + animation.Look.Id(), percent, RegistryValueKind.DWord);
                    speech.Hide();
                    ApplyDisplaySize();
                    RenderFrame();
                };
                displayMenu.DropDownItems.Add(item);
            }
            displayMenu.DropDownOpening += delegate
            {
                foreach (ToolStripMenuItem item in displayMenu.DropDownItems)
                    item.Checked = (int)item.Tag == displayPercent;
            };
        }

        private void BuildOutfitMenu()
        {
            var menu = (ToolStripDropDownMenu)outfits.DropDown;
            menu.ShowCheckMargin = true;
            menu.ShowImageMargin = true;
            menu.ImageScalingSize = new Size(38, 42);
            using (Stream source = typeof(PetWindow).Assembly.GetManifestResourceStream("WhaleCompanion.OutfitThumbnails.png"))
            using (var strip = new Bitmap(source))
            {
                int width = strip.Width / XiqiOutfit.Choices.Length;
                for (int i = 0; i < XiqiOutfit.Choices.Length; i++)
                {
                    var outfit = XiqiOutfit.Choices[i];
                    var icon = strip.Clone(new Rectangle(i * width, 0, width, strip.Height), PixelFormat.Format32bppArgb);
                    var item = new ToolStripMenuItem(outfit.Name, icon) { Tag = outfit, Checked = outfit == animation.Outfit };
                    item.Click += delegate { ChangeOutfit(outfit); };
                    item.Disposed += delegate { icon.Dispose(); };
                    menu.Items.Add(item);
                }
            }
        }

        private void ChangeOutfit(XiqiOutfit next)
        {
            if (!animation.MatureLook || animation.Outfit == next) return;
            if (animation.PlayingScene) speech.Hide();
            animation.SelectOutfit(next);
            UpdateOutfitActions();
            foreach (ToolStripMenuItem item in outfits.DropDownItems)
                item.Checked = item.Tag == next;
            RenderFrame();
            SavePreference(XiqiOutfit.PreferenceKey, next.Id, RegistryValueKind.String);
        }

        private void SelectLook(CharacterLook look)
        {
            if (animation.Look == look) return;
            animation.Look = look;
            speech.Hide();
            displayPercent = ReadDisplayPercent();
            ApplyDisplaySize();
            UpdateLookLabels();
            SavePreference("CharacterLook", look.Id(), RegistryValueKind.String);
            RenderFrame();
            if (ambientItem.Checked && animation.IsIdle && !tracking && !speech.Visible &&
                !focus.Engaged && !handGame.Busy && !treasure.Busy)
            {
                ScheduleAffection();
                Say(Voice(look == CharacterLook.Xiaozhi ? "{pet}就位！你忙你的，我在旁边翻翻书。" :
                    animation.MatureLook ? "是我，{pet}。过来，陪我吹一会儿海风。" : "我回来啦！今天想和{pet}玩什么？"));
            }
        }

        private void RespondToActivity(string action, string line)
        {
            Respond(action, names.AddressLine(line));
        }

        private void Respond(string action, string line)
        {
            ScheduleAffection();
            Play(action);
            ShowSpeech(line);
            if (action == "think" && handGame.Busy)
                hideSpeechAt = clock.ElapsedMilliseconds + 1050;
            else if (action == "hunt")
                hideSpeechAt = clock.ElapsedMilliseconds + 2800;
        }

        private void AddAction(string label, string action)
        {
            petMenu.Items.Add(label, null, delegate { Interact(action); });
        }

        private static readonly Dictionary<string, string[]> Lines = new Dictionary<string, string[]>
        {
            { "hello", new[] { "今天也喜欢你，先给你比个心！", "你来啦！这颗小爱心给你。" } },
            { "spontaneous", new[] { "偷偷冒个泡，说声喜欢你。", "我的小鱼鳍比了个心，你看见了吗？", "好喜欢和你待在一起呀。", "从海里捞到了一颗爱心，送你！", "鲸鱼来信：今天也爱你。", "借你一个软乎乎的抱抱。" } },
            { "heart", new[] { "喜欢你！这颗心刚好是你的尺寸。", "两只小鱼鳍，凑成一颗心。", "啵！把今天份的喜欢送给你。" } },
            { "hug", new[] { "来，给你一个软乎乎的鲸鱼抱抱。", "张开手啦，抱一下。", "抱到你啦！尾巴都高兴得翘起来了。" } },
            { "pat", new[] { "唔，好舒服……再摸一下也行。", "你一摸，我的尾巴就藏不住啦。", "嘿嘿，喜欢你摸摸我的头。" } },
            { "snack", new[] { "咔嚓！居然是小鱼形状的。", "这块好香，最后一口分给你！", "收到投喂！饼干屑沾到脸上了吗？" } },
            { "think", new[] { "你猜？刚才在想你呀。", "如果云是棉花糖，海浪会是什么味道？", "在想怎样用鱼鳍把你画得更可爱。" } },
            { "tumble", new[] { "哎呀，鲸鱼翻肚皮啦……偷偷睁一只眼。", "扑通！这段表演能给几分？" } },
            { "wave", new[] { "嗨，这里有一只想你的鲸鱼！", "看这边！小鱼鳍在跟你打招呼。", "看见你啦，嗨！" } },
            { "drum", new[] { "咚，咚咚！这是给你的出场曲。", "听，尾巴也在打拍子！" } },
            { "write", new[] { "今天的日记里，先写上你的名字。", "正在给你写一张海底明信片。" } },
            { "sleep", new[] { "借这朵小浪花当枕头，眯一会儿。", "呼……等我梦见大海，再讲给你听。" } },
            { "idle", new[] { "醒啦！好高兴一睁眼就见到你。", "唔，我刚才梦见我们一起看海。" } }
        };

        private static readonly Dictionary<string, string[]> XiqiLines = new Dictionary<string, string[]>
        {
            { "hello", new[] { "来得正好。我叫{pet}，今晚的第一支舞留给你。", "我刚从海边回来。过来一点，发梢上还有海风。" } },
            { "kiss", new[] { "嘘，别眨眼。这个吻要你亲自接住。", "我数三声。三……怎么，你已经脸红了？", "接好了。下一次，换你先开口。" } },
            { "desk", new[] { "站那么远做什么？过来一点，让我看看是谁先脸红。", "抬眼，看我。今晚最后一个预约，我留给你了。", "文件先放下。接下来这几分钟，我想听你亲口说，你想我了。" } },
            { "queen", new[] { "日程上还有一件事。抬头，看我。", "眼镜歪了？我倒觉得，是你偷偷看了我好几次。", "把椅子拉近一点。今天余下的时间，我留给你。" } },
            { "chalk", new[] { "刚才我一回头，你怎么先把目光移开了？", "最后一行写完了。走吧，楼下那杯咖啡我请。", "我在黑板上留了个问号。你刚刚想问我的，是什么？" } },
            { "break", new[] { "今天这双高跟鞋先下班。过来，我给你留了半张凳子。", "日程表已经合上了。晚风正好，我们再坐一会儿。", "今天最后一件事，就是舒舒服服地陪你坐一下。" } },
            { "dance", new[] { "把手给我。第一拍，我来带。", "等我转回来，记得牵住我的手。", "这一曲只有我们。跟着我，慢一点也好。" } },
            { "spontaneous", new[] { "喜欢你这件事，我倒是很确定。", "今天海面很静，我有一点想你。", "有空一起去听潮吗？我知道一处好地方。" } },
            { "heart", new[] { "我想了想，还是想亲口说喜欢你。", "看好了，这颗心是给你的。" } },
            { "hug", new[] { "来，给你一个拥抱。", "靠近一点吧。肩膀借你。" } },
            { "pat", new[] { "嗯，很舒服。别把发饰碰掉了。", "再摸一下也好。我不急着走。" } },
            { "snack", new[] { "这枚小鱼饼干烤得恰好。尝半块？", "谢谢，这点甜正合我意。" } },
            { "think", new[] { "在想你会喜欢哪一片海。猜到了吗？", "我在想，一封海上的信该怎样开头。" } },
            { "tumble", new[] { "这场戏演得如何？我可要谢幕了。", "别担心，我只是在排练这一幕。" } },
            { "wave", new[] { "这边。我给你留了个位置。", "看见你了，过来坐坐？" } },
            { "drum", new[] { "听仔细，这一段是潮涨时的节拍。", "来，为你敲一段返航的曲子。" } },
            { "write", new[] { "写给你的信，开头已经想好了。", "稍等，我把今天的潮汐记下来。" } },
            { "sleep", new[] { "我歇一会儿。想找我时，轻轻碰一下就好。", "海风太舒服了，容我小睡片刻。" } },
            { "idle", new[] { "我醒了。你刚才想和我说什么？", "刚梦见月光落进海里了。" } }
        };

        private static readonly Dictionary<string, string[]> XiaozhiLines = new Dictionary<string, string[]>
        {
            { "hello", new[] { "{pet}来啦！我给你的这一页夹了枚星星书签。", "在这里！今天也想陪你写点什么。" } },
            { "spontaneous", new[] { "刚想到一个好点子，第一个就想告诉你。", "书上留了个空位。我想把今天和你一起做的事写进去。" } },
            { "wave", new[] { "看这边，{pet}在跟你打招呼！", "看到你啦，给你挥个手。" } },
            { "heart", new[] { "把六瓣丝带绕在一起……这颗心送给你。", "今天的第一颗小爱心，夹在你的书里啦。" } },
            { "hug", new[] { "书先放下，给你一个抱抱。", "过来一点，我把暖乎乎的拥抱留给你。" } },
            { "pat", new[] { "唔，头上的丝带都轻轻晃了一下。", "好舒服，我眯一会儿眼睛。" } },
            { "snack", new[] { "咔嚓！读书的时候果然要配饼干。", "谢谢你。另一半我们分着吃吧。" } },
            { "think", new[] { "先把最难的地方圈起来……啊，我有个想法了！", "等一下，让我再想一小会儿。" } },
            { "tumble", new[] { "哎呀，书签飞走了！等我爬起来把它捡回来。", "翻车了……{pet}下一页再试一次！" } },
            { "drum", new[] { "咚、咚咚！给你的好消息配一段鼓点。", "听，这一拍是给你的。" } },
            { "write", new[] { "写到这一页，我想把你的点子记下来。", "慢慢说，我的笔已经准备好啦。" } },
            { "sleep", new[] { "把书合上，{pet}先打个小盹。", "叫我的时候轻轻碰一下就好。" } },
            { "idle", new[] { "醒啦！刚才梦里那道题差一点就解开了。", "{pet}回来了。我们接着上一页？" } }
        };

        private static readonly string[] NurseBreakLines = {
            "终于交完班了。我想光脚坐一会儿，陪我听听窗外的鸟叫吧。",
            "鞋子摆好了。来，坐我旁边，今天轮到你讲故事。",
            "今天走了好多路。把脚晃一晃，连晚风都是轻的。"
        };

        private string NextLine(string action)
        {
            var lines = animation.Look == CharacterLook.Xiaozhi ? XiaozhiLines : animation.MatureLook ? XiqiLines : Lines;
            string[] choices = lines[action];
            string voiceKey = animation.Look.Id() + "/" + action;
            if (action == "break" && animation.Outfit == XiqiOutfit.Nurse)
            {
                choices = NurseBreakLines;
                voiceKey = "nurse/break";
            }
            int index;
            if (!nextLines.TryGetValue(voiceKey, out index)) index = random.Next(choices.Length);
            nextLines[voiceKey] = (index + 1) % choices.Length;
            return Voice(choices[index]);
        }

        private string Voice(string line) { return line.Replace("{pet}", names.Name(animation.Look)); }

        private void Interact(string action)
        {
            if (!animation.CanPlay(action)) return;
            ScheduleAffection();
            Play(action);
            Say(NextLine(action));
        }

        private void Say(string line)
        {
            ShowSpeech(names.AddressLine(line));
        }

        private void ShowSpeech(string line)
        {
            if (autoHidden) return;
            speech.Speak(this, line);
            hideSpeechAt = clock.ElapsedMilliseconds + Math.Max(5200L, Math.Min(14000L, line.Length * 165L));
        }

        private void ScheduleAffection()
        {
            greetingPending = false;
            nextAffectionAt = clock.ElapsedMilliseconds + random.Next(480000, 900001);
        }

        internal static object ReadPreference(string name)
        {
            try { return Registry.GetValue(PreferenceKey, name, null); }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
            catch (IOException) { return null; }
        }

        internal static bool SavePreference(string name, object value, RegistryValueKind kind)
        {
            try
            {
                Registry.SetValue(PreferenceKey, name, value, kind);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
            catch (IOException) { return false; }
        }

        private void Play(string action)
        {
            animation.Play(action);
            RenderFrame();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                const int layered = 0x00080000;
                const int toolWindow = 0x00000080;
                parameters.ExStyle |= layered | toolWindow;
                return parameters;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (clock.IsRunning) return;
            clock.Start();
            nextAffectionAt = clock.ElapsedMilliseconds + 1200;
            avoidance.Start();
            if (autoHidden) return;
            RenderFrame();
            frameTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            drawnFrame = null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            ScheduleAffection();
            pressedHead = e.Y < ClientSize.Height * (animation.MatureLook ? 0.28 : 0.5);
            pressPosition = Cursor.Position;
            dragOffset = new Point(pressPosition.X - Left, pressPosition.Y - Top);
            tracking = true;
            dragging = false;
            dragAction = null;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (tracking) TrackPointer(Cursor.Position);
        }

        private void TrackPointer(Point pointer)
        {
            if (!tracking) return;
            bool starting = !dragging;
            if (starting)
            {
                Size threshold = SystemInformation.DragSize;
                Rectangle clickArea = new Rectangle(pressPosition.X - threshold.Width / 2,
                    pressPosition.Y - threshold.Height / 2, threshold.Width, threshold.Height);
                if (clickArea.Contains(pointer)) return;
                dragging = true;
                steeringOriginX = Left;
                speech.Hide();
            }
            Location = FitInside(new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y),
                Screen.FromPoint(pointer).WorkingArea);
            int travel = Left - steeringOriginX;
            if (Math.Abs(travel) >= Math.Max(8, SystemInformation.DragSize.Width))
            {
                steeringOriginX = Left;
                if (animation.MatureLook) animation.DragTowards(Math.Sign(travel));
                else
                {
                    string next = travel < 0 ? "run-left" : "run-right";
                    if (next != dragAction)
                    {
                        dragAction = next;
                        animation.Play(next);
                    }
                }
            }
            else if (starting && animation.MatureLook) animation.DragTowards(0);
            if (starting) RenderFrame();
        }

        private Point FitInside(Point proposed, Rectangle workArea)
        {
            return new Point(
                Math.Max(workArea.Left, Math.Min(proposed.X, workArea.Right - Width)),
                Math.Max(workArea.Top, Math.Min(proposed.Y, workArea.Bottom - Height)));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!tracking || e.Button != MouseButtons.Left) return;
            bool wasDragging = dragging;
            tracking = false;
            dragging = false;
            Capture = false;
            if (wasDragging)
            {
                animation.EndDrag();
                RenderFrame();
            }
            else if (animation.PlayingScene)
            {
                if (!sceneAnswered)
                {
                    sceneAnswered = true;
                    Say(sceneReply);
                }
            }
            else if (animation.Sleeping) Interact("idle");
            else Interact(pressedHead ? "pat" : "wave");
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || !tracking) return;
            tracking = false;
            if (dragging && !Disposing && !IsDisposed)
            {
                animation.EndDrag();
                RenderFrame();
            }
            dragging = false;
        }

        private void RenderFrame()
        {
            Size size = ClientSize;
            Bitmap frame = animation.GetFrame(size.Width > WhaleAnimation.LogicalSize.Width);
            if (!IsHandleCreated || frame == null || Object.ReferenceEquals(frame, drawnFrame)) return;
            if (size != surfaceSize) CreateSurface(size);
            Rectangle bounds = new Rectangle(Point.Empty, size);
            Bitmap surfaceFrame = frame;
            if (frame.Size != size)
            {
                if (resizedFrame == null)
                    resizedFrame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                using (Graphics graphics = Graphics.FromImage(resizedFrame))
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.DrawImage(frame, bounds, 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel);
                }
                surfaceFrame = resizedFrame;
            }
            BitmapData data = surfaceFrame.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = size.Width * 4;
                if (data.Stride == rowBytes)
                {
                    Marshal.Copy(data.Scan0, pixelBuffer, 0, pixelBuffer.Length);
                }
                else
                {
                    for (int row = 0; row < size.Height; ++row)
                        Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixelBuffer, row * rowBytes, rowBytes);
                }
                Marshal.Copy(pixelBuffer, 0, pixels, pixelBuffer.Length);
            }
            finally { surfaceFrame.UnlockBits(data); }

            Point topLeft = Location;
            Point origin = Point.Empty;
            BlendFunction blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref topLeft, ref size, memoryDC,
                ref origin, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            drawnFrame = frame;
        }

        private void CreateSurface(Size size)
        {
            ReleaseSurface();
            BitmapInfoHeader info = new BitmapInfoHeader();
            info.Size = (uint)Marshal.SizeOf(typeof(BitmapInfoHeader));
            info.Width = size.Width;
            info.Height = -size.Height;
            info.Planes = 1;
            info.BitCount = 32;
            memoryDC = CreateCompatibleDC(IntPtr.Zero);
            if (memoryDC == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            dib = CreateDIBSection(memoryDC, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            previousObject = SelectObject(memoryDC, dib);
            if (previousObject == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            pixelBuffer = new byte[checked(size.Width * size.Height * 4)];
            surfaceSize = size;
        }

        private void ReleaseSurface()
        {
            if (previousObject != IntPtr.Zero) SelectObject(memoryDC, previousObject);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (memoryDC != IntPtr.Zero) DeleteDC(memoryDC);
            memoryDC = dib = previousObject = pixels = IntPtr.Zero;
            surfaceSize = Size.Empty;
            if (resizedFrame != null) resizedFrame.Dispose();
            resizedFrame = null;
            pixelBuffer = null;
            drawnFrame = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tracking = false;
                avoidance.Dispose();
                radio.Dispose();
                frameTimer.Dispose();
                focus.Dispose();
                treasure.Dispose();
                petMenu.Dispose();
                speech.Dispose();
                ReleaseSurface();
            }
            base.Dispose(disposing);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public uint Size;
            public int Width, Height;
            public ushort Planes, BitCount;
            public uint Compression, SizeImage;
            public int XPelsPerMeter, YPelsPerMeter;
            public uint ColorsUsed, ColorsImportant;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destinationDC,
            ref Point destination, ref Size size, IntPtr sourceDC, ref Point origin,
            uint colorKey, ref BlendFunction blend, uint flags);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr device);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapInfoHeader info,
            uint colorUsage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr device, IntPtr value);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr device);
    }
}
