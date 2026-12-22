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
        return failures;
    }
}
