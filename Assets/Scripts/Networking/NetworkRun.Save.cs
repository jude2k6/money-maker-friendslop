using System;
using System.IO;
using System.Linq;
using Downhill.Cars;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Networking
{
    // Keeping a Season or Endless run on the host's own machine, so that it outlives the host quitting. It is saved at
    // the garage only: on getting there, and again after anything there changes. So whoever loads it is never halfway
    // through anything, and has neither lost nor kept the money for something they bought.
    public partial class NetworkRun
    {
        const float RetryAfter = 10f;

        /// <summary>There is one saved run on a machine.</summary>
        public static string SavePath => Path.Combine(Application.persistentDataPath, "season.save");

        /// <summary>On the host: what was saved when they started hosting, or when the last run ended. Null on clients.</summary>
        public RunSaveFile.Found Saved { get; private set; }
        /// <summary>On the host: the latest changes aren't saved.</summary>
        public bool SaveFailed { get; private set; }

        RunSaveFile saveFile;
        TeamRun inFile; // the run the file is about, once it is one played here
        TeamRun lookedAfter;
        byte[] lastSaved;
        float nextTry;

        void StartSave()
        {
            saveFile = new RunSaveFile(SavePath, CarFitter.Config);
            LookForSaved();
        }

        void LookForSaved()
        {
            Saved = saveFile.Look();
            if (Saved.problem.Length > 0) Debug.LogWarning(Saved.problem, this);
        }

        /// <summary>On the host: starting this would replace the saved run. The mountain of the day isn't saved, and leaves it alone.</summary>
        public bool ReplacesSaved(RunMode mode) => RunSave.Keeps(mode) && Saved != null && Saved.Any;

        /// <summary>
        /// On the host: goes on with the saved run, from the garage. Players in it who are here have what they had, those
        /// who come later get it then, and anyone else here joins as someone new. The file stays until the run ends.
        /// </summary>
        public bool ContinueRun()
        {
            if (!IsServer || Run != null && !Run.state.IsOver) return false;
            LookForSaved(); // it may have changed since
            var saved = Saved.saved;
            if (saved == null) return false;
            Roster.Restore(saved.seats);
            NetworkCar.RefreshColors();
            // Nobody is back until Check finds them. Until then they are like anyone who has dropped out.
            foreach (var player in saved.run.state.players.ToList()) saved.run.TryDisconnect(player.id);
            modsToPutBack = true;
            inFile = saved.run;
            lastSaved = null;
            Begin(saved.run);
            return true;
        }

        /// <summary>Called whenever the run may have changed. Saves it if it has, and lets go of the file once the run is over.</summary>
        void KeepSaved()
        {
            if (Run == null || saveFile == null) return;
            if (Run.state.IsOver)
            {
                if (lookedAfter == Run) return;
                lookedAfter = Run;
                SaveFailed = false;
                // Someone else's run, such as a season saved before a mountain of the day, stays.
                string trouble = inFile == Run ? saveFile.Delete() : null;
                if (trouble != null) Debug.LogWarning("Couldn't delete the saved season, which is over: " + trouble, this);
                inFile = null;
                lastSaved = null;
                LookForSaved();
                return;
            }
            if (!RunSave.CanSave(Run)) return;

            byte[] packed = RunSave.Pack(Run, Roster.Save(id => Run.garages.ContainsKey(id)));
            if (lastSaved != null && inFile == Run && packed.SequenceEqual(lastSaved)) return;
            if (SaveFailed && Time.unscaledTime < nextTry) return;
            string problem = saveFile.Write(RunSave.Write(packed, DateTime.UtcNow));
            if (problem != null)
            {
                if (!SaveFailed) Debug.LogWarning("Couldn't save the season: " + problem, this);
                SaveFailed = true;
                nextTry = Time.unscaledTime + RetryAfter;
                return;
            }
            SaveFailed = false;
            inFile = Run;
            lastSaved = packed;
        }
    }
}
