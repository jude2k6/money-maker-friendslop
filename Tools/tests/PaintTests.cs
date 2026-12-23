// Tests for packed paint jobs (Assets/Scripts/Cars/PaintJob.cs).
using System;
using System.Linq;
using Downhill.Cars;

static class PaintTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Paint jobs");
        var panels = (PaintPanel[])Enum.GetValues(typeof(PaintPanel));
        Check(panels.Length == PaintJob.PanelCount && PaintJob.Palette.Length < 255, "every panel and colour fits in the packed number");
        var job = new PaintJob();
        Check(panels.All(p => job[p] == 0), "a new car is all default colours");
        foreach (var p in panels) job[p] = (int)p + 3;
        Check(panels.All(p => job[p] == (int)p + 3), "panels keep their own colours");
        job[PaintPanel.Roof] = 16;
        Check(job[PaintPanel.Roof] == 16 && job[PaintPanel.Bonnet] == 4 && job[PaintPanel.Boot] == 6, "repainting one leaves its neighbours alone");
        Check(new PaintJob(job.packed).Equals(job), "it survives being saved as a number");
        var bad = new PaintJob(0xFF_00_00_00_00_00_11_05UL).Checked();
        Check(bad[PaintPanel.RightRear] == 0 && bad[PaintPanel.Bonnet] == 0 && bad[PaintPanel.Body] == 5, "colours that don't exist go back to the default");
        var random = PaintJob.Random(new Random(3));
        Check(panels.Select(p => random[p]).Distinct().Count() == panels.Length && random.Checked().Equals(random), "a random job uses a different real colour on every panel");
        PaintPanel panel;
        Check(PaintJob.TryPanel("Paint", out panel) && panel == PaintPanel.Body && PaintJob.TryPanel("Paint_LeftDoor (Instance)", out panel) && panel == PaintPanel.LeftDoor
              && PaintJob.TryPanel("Paint_RightRear", out panel) && panel == PaintPanel.RightRear && !PaintJob.TryPanel("Primer", out _), "material names map to panels");
        foreach (var p in panels) random.SetFinish(p, PaintFinish.Factory);
        bool old = true;
        for (int colour = 0; colour <= PaintJob.Palette.Length; colour++)
        {
            var saved = new PaintJob((ulong)colour * 0x0101010101010101UL).Checked();
            old &= panels.All(p => saved[p] == colour && saved.Finish(p) == PaintFinish.Factory);
        }
        Check(old, "paint saved before there were finishes loads as it was");
        var finished = new PaintJob();
        finished[PaintPanel.Roof] = 16;
        finished.SetFinish(PaintPanel.Roof, PaintFinish.Rusty);
        finished.SetFinish(PaintPanel.Boot, PaintFinish.Chrome);
        finished[PaintPanel.Boot] = 2;
        Check(finished[PaintPanel.Roof] == 16 && finished.Finish(PaintPanel.Roof) == PaintFinish.Rusty
              && finished[PaintPanel.Boot] == 2 && finished.Finish(PaintPanel.Boot) == PaintFinish.Chrome
              && finished.Finish(PaintPanel.Bonnet) == PaintFinish.Factory, "colour and finish change apart from each other");
        Check(finished.Checked().Equals(finished) && PaintJob.Finishes.Length == PaintJob.FinishCount
              && Enum.GetValues(typeof(PaintFinish)).Length == PaintJob.FinishCount && PaintJob.FinishCount <= 8 && PaintJob.Palette.Length <= 31,
              "every finish and colour is kept and fits");
        var wrong = new PaintJob(0xE0_C1UL).Checked();
        Check(wrong[PaintPanel.Body] == 1 && wrong.Finish(PaintPanel.Body) == PaintFinish.Factory && wrong.Finish(PaintPanel.Bonnet) == PaintFinish.Factory,
              "finishes that don't exist go back to the factory one, keeping the colour");

        int rusted = 0, outside = 0;
        float seam = 0f;
        for (int y = 0; y < 100; y++)
        for (int x = 0; x < 100; x++)
        {
            float amount = RustPattern.At(x / 100f, y / 100f);
            if (amount > 0.5f) rusted++;
            if (amount < 0f || amount > 1f) outside++;
            seam = Math.Max(seam, Math.Abs(RustPattern.At(0f, y / 100f) - RustPattern.At(1f, y / 100f)));
            seam = Math.Max(seam, Math.Abs(RustPattern.At(x / 100f, 0f) - RustPattern.At(x / 100f, 1f)));
        }
        Check(outside == 0 && rusted > 1500 && rusted < 6000, $"rust covers some of a panel and not all of it ({rusted / 100}%)");
        Check(seam < 0.001f, "the rust repeats without a seam");
        return failures;
    }
}
