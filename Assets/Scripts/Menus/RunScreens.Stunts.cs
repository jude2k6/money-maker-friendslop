using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.Menus
{
    // What the drive itself earns: pop-ups for stunts, how the escorting is going, and the report of what went wrong.
    public partial class RunScreens
    {
        const float StuntSeconds = 2.5f, TillVolume = 0.6f;
        const int MostStunts = 3, TillRate = 22050;

        readonly List<Notice> stunts = new List<Notice>();
        AudioSource till;
        AudioClip kaChing;

        void StartStunts()
        {
            var samples = KaChing.Samples(TillRate);
            kaChing = AudioClip.Create("KaChing", samples.Length, 1, TillRate, false);
            kaChing.SetData(samples, 0);
            till = gameObject.AddComponent<AudioSource>();
            till.playOnAwake = false;
            till.spatialBlend = 0f; // everyone hears it, wherever they are
            run.StuntPaid += OnStunt;
        }

        void StopStunts()
        {
            if (run != null) run.StuntPaid -= OnStunt;
            if (kaChing != null) Destroy(kaChing);
        }

        void OnStunt(int player, StyleMove move, int dollars)
        {
            stunts.RemoveAll(n => Time.unscaledTime > n.until);
            if (stunts.Count == MostStunts) stunts.RemoveAt(0);
            stunts.Add(new Notice { text = RunText.Stunt(player, move, dollars, Me), until = Time.unscaledTime + StuntSeconds });
            till.PlayOneShot(kaChing, TillVolume * SoundStage.Others);
        }

        void DrawStunts(float width, float height)
        {
            stunts.RemoveAll(n => Time.unscaledTime > n.until);
            if (stunts.Count == 0) return;
            float across = MenuStyle.HudWidth, left = (width - across) / 2f;
            if (DriverHud.Taken.height > 0f) left = DashLayout.Beside(width, ref across, 420f);
            GUILayout.BeginArea(new Rect(left, height * 0.62f, across, 200f));
            var before = GUI.contentColor;
            GUI.contentColor = MenuStyle.Focus;
            GUILayout.Label(string.Join("\n", stunts.Select(n => n.text)), MenuStyle.Hud);
            GUI.contentColor = before;
            GUILayout.EndArea();
        }

        bool CanBeEscorted => State.players.Count(p => p.connected) > 1;

        /// <summary>A line for the dearest thing we carry, and one for the dearest we are escorting.</summary>
        void AddEscorts(List<string> lines)
        {
            if (State.phase != RunPhase.Driving || Player == null || Player.arrived || !CanBeEscorted) return;
            string mine = null, theirs = null;
            var news = run.Escorts;
            foreach (var item in State.cargo.OrderByDescending(c => c.Payout))
            {
                int i = System.Array.IndexOf(news.items, item.id);
                if (i < 0 || i >= news.percents.Length || i >= news.escorts.Length || item.carrierId == CargoItem.Nobody) continue;
                if (item.IsCarriedBy(Me)) mine ??= RunText.Escort(item, news.percents[i], news.escorts[i], State.config, Me);
                else if (news.escorts[i] == Me) theirs ??= RunText.Escort(item, news.percents[i], Me, State.config, Me);
            }
            if (mine != null) lines.Add(mine);
            if (theirs != null) lines.Add(theirs);
        }

        void DrawReport(int mountain)
        {
            var report = run.ReportOf(mountain);
            if (report == null) return;
            gui.Heading("Incident report");
            for (int i = 0; i < report.incidents.Count; i++)
            {
                gui.Text(RunText.Describe(report.incidents[i], Me));
                if (i == 0) gui.Text(RunText.Remark(report));
            }
            if (report.incidents.Count == 0) gui.Text(RunText.Remark(report));
            if (report.more > 0) gui.Text(RunText.More(report));
        }
    }
}
