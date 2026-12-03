using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace WhaleCompanion
{
    internal sealed class HandGame
    {
        private static readonly string[] Hands = { "石头", "布", "剪刀" };
        private static readonly string[] Poses = { "rock", "paper", "scissors" };
        private readonly ToolStripMenuItem menu = new ToolStripMenuItem("和我猜拳");
        private readonly ToolStripMenuItem score = new ToolStripMenuItem();
        private readonly Stopwatch reveal = new Stopwatch();
        private readonly Action<string, string> respond;
        private readonly Random random = new Random();
        private int playerHand, whaleHand, playerWins, whaleWins;
        private string opponentName = "大肥鱼";

        internal HandGame(Action<string, string> respond)
        {
            this.respond = respond;
            score.Enabled = false;
            menu.DropDownItems.Add(score);
            menu.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < Hands.Length; i++)
            {
                int hand = i;
                menu.DropDownItems.Add("出" + Hands[hand], null, delegate { StartRound(hand); });
            }
            RefreshScore();
        }

        internal ToolStripMenuItem Menu { get { return menu; } }
        internal bool Busy { get { return reveal.IsRunning; } }
        private bool MatchOver { get { return playerWins == 2 || whaleWins == 2; } }

        internal void SetOpponentName(string name)
        {
            opponentName = name;
            RefreshScore();
        }

        private void StartRound(int hand)
        {
            if (Busy) return;
            if (MatchOver) playerWins = whaleWins = 0;
            playerHand = hand;
            whaleHand = random.Next(Hands.Length);
            reveal.Restart();
            RefreshScore();
            respond("think", "石头、剪刀、布……一起亮牌！");
        }

        internal void Tick(bool maySpeak)
        {
            if (!Busy || !maySpeak || reveal.ElapsedMilliseconds < 950) return;
            reveal.Reset();
            int result = (playerHand - whaleHand + Hands.Length) % Hands.Length;
            string outcome;
            if (result == 0)
            {
                outcome = "平手啦，再来一拳？";
            }
            else if (result == 1)
            {
                playerWins++;
                outcome = MatchOver ? "你先赢两局！这场你是冠军。" : "你赢一局！";
            }
            else
            {
                whaleWins++;
                outcome = MatchOver ? "我先赢两局啦！再来一场？" : "这一局我赢啦！";
            }
            RefreshScore();
            respond(Poses[whaleHand], "你出" + Hands[playerHand] + "，我出" + Hands[whaleHand] + "。" + outcome);
        }

        private void RefreshScore()
        {
            string rule = MatchOver ? "再出拳开新场" : "先赢两局";
            score.Text = Busy ? "准备亮牌…" : rule + "　你 " + playerWins + " ∶ " + whaleWins + " " + PetNames.MenuText(opponentName);
            for (int i = 2; i < menu.DropDownItems.Count; i++)
                menu.DropDownItems[i].Enabled = !Busy;
        }
    }
}
