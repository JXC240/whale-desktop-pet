using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("大肥鱼互动桌宠")]
[assembly: AssemblyDescription("大肥鱼、汐绮和小知的 Windows 互动桌宠。大肥鱼原角色画稿来自 gmskywalker 的 DeepSeek 大肥鱼同人桌宠。")]
[assembly: AssemblyVersion("1.14.1.0")]

namespace WhaleCompanion
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool isFirstInstance;
            using (var lifetime = new Mutex(false, @"Local\DaFeiYuInteractivePet_28C0B1C5", out isFirstInstance))
            {
                if (!isFirstInstance)
                    return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                try
                {
                    using (var animation = LoadAnimation())
                    using (var pet = new PetWindow(animation))
                        Application.Run(pet);
                }
                catch (Exception error)
                {
                    MessageBox.Show("大肥鱼暂时无法显示。\n" + error.Message, "大肥鱼互动桌宠",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static WhaleAnimation LoadAnimation()
        {
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("WhaleCompanion.Whale.png"))
            using (var atlas = new Bitmap(stream))
            using (Stream gestures = typeof(Program).Assembly.GetManifestResourceStream("WhaleCompanion.Affection.png"))
            using (var affection = new Bitmap(gestures))
            using (Stream gameArt = typeof(Program).Assembly.GetManifestResourceStream("WhaleCompanion.Games.png"))
            using (var games = new Bitmap(gameArt))
                return new WhaleAnimation(atlas, affection, games,
                    XiqiOutfit.FromId(PetWindow.ReadPreference(XiqiOutfit.PreferenceKey) as string));
        }
    }
}
