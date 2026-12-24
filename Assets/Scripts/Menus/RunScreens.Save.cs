using Downhill.Rules.Economy;
using Downhill.Rules.Run;

namespace Downhill.Menus
{
    // The run saved on the host's machine: going on with it, and not losing it by accident.
    public partial class RunScreens
    {
        RunMode? replacing; // what the host has been asked to confirm

        void DrawSaved()
        {
            if (!run.IsServer || run.Saved == null || !run.Saved.Any) return;
            gui.Heading("Your saved run");
            if (run.Saved.problem.Length > 0) gui.Warning(run.Saved.problem);
            if (run.Saved.saved == null) return;
            gui.Text(run.Saved.saved.Describe() + " Whoever isn't here can still join later, and nobody has to wait for them.");
            gui.Button("Continue", Continue, Narrow);
        }

        void Continue()
        {
            payoutUnread = false;
            if (run.ContinueRun()) pickingMode = false;
        }

        /// <summary>The host's button for starting a run that will be saved. It asks first if there is one already.</summary>
        void DrawStart(RunMode mode, string label)
        {
            if (!run.IsServer) return;
            if (replacing != mode)
            {
                gui.Button($"start{mode}", label, () =>
                {
                    if (run.ReplacesSaved(mode)) replacing = mode;
                    else StartRun(mode);
                }, Narrow);
                return;
            }
            gui.Warning("This replaces your saved run, and you can't get it back.");
            // Has the place and the focus of the button, so pressing twice by accident keeps the save.
            gui.Button($"start{mode}", "No, keep it", () => replacing = null, Narrow);
            gui.Button($"replace{mode}", "Yes, start a new one", () =>
            {
                replacing = null;
                StartRun(mode, replaceSaved: true);
            }, Narrow);
        }

        /// <summary>For the host at the garage.</summary>
        void DrawSaveNote()
        {
            if (!RunSave.Keeps(State.mode)) return;
            if (run.SaveFailed) gui.Warning("The run couldn't be saved on this computer. Is the disk full? It keeps trying.");
            else gui.Text("The run is saved here on your computer. If you leave, you can continue from the last garage you were in.");
        }
    }
}
