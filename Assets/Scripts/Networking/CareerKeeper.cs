using System.IO;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Adds each mountain to the career totals of the player on this machine, from their own copy of the run, so
    /// nothing more is sent. NetworkRun adds this to itself. CareerWatch says what counts.
    /// </summary>
    public class CareerKeeper : MonoBehaviour
    {
        const float LookEvery = 0.5f;

        /// <summary>One career on a machine, for whoever plays on it.</summary>
        public static string SavePath => Path.Combine(Application.persistentDataPath, "career.txt");

        public NetworkRun run;

        readonly CareerWatch watch = new CareerWatch();
        /// <summary>A mountain just added, whose report isn't here yet. -1 for none.</summary>
        int awaitingReport = -1;
        float nextLook;

        void Start()
        {
            run.Changed += Look;
            run.StuntPaid += OnStunt;
            Look(); // someone who rejoins at the garage gets no news of the payday, only the run as it is
        }

        void OnDestroy()
        {
            if (run == null) return;
            run.Changed -= Look;
            run.StuntPaid -= OnStunt;
        }

        void Update()
        {
            if (Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + LookEvery;
            Look(); // who we are can arrive after the run does
        }

        void OnStunt(int player, StyleMove move, int dollars)
        {
            if (player == run.LocalPlayer) watch.Stunt(dollars);
        }

        void Look()
        {
            if (!run.IsSpawned || run.Run == null) return;
            var mountain = watch.Look(run.Run, run.LocalPlayer);
            if (mountain != null)
            {
                bool added = false;
                Keep(book => added = book.Add(mountain));
                awaitingReport = added ? mountain.mountain : -1;
            }
            if (awaitingReport < 0 || run.ReportOf(awaitingReport) is not IncidentReport report) return;
            awaitingReport = -1;
            int worst = CareerWatch.WorstCrash(report, run.LocalPlayer);
            Keep(book =>
            {
                if (worst <= book.totals.worstCrash) return false;
                book.totals.worstCrash = worst;
                return true;
            });
        }

        void Keep(System.Func<CareerBook, bool> change)
        {
            string problem = new CareerFile(SavePath).Update(change);
            if (problem != null) Debug.LogWarning("Career totals not saved: " + problem, this);
        }
    }
}
