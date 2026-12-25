// Tests for the dashboard: when its lights come on, its gauges, and where it all goes on the screen
// (Assets/Scripts/Cars/DashRules.cs, Assets/Scripts/Menus/DashLayout.cs).
using System;
using System.Linq;
using Downhill.Cars;
using Downhill.Menus;
using Downhill.Settings;

static class DashTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b, float by = 0.01f) => Math.Abs(a - b) < by;

    public static int Run()
    {
        failures = 0;
        Lights();
        Gauges();
        Layout();
        return failures;
    }

    static void Lights()
    {
        Console.WriteLine("Dashboard: warning lights");
        var d = new CarDamageState();
        Check(DashRules.Brakes(d) == DashLight.Off && DashRules.Wheels(d) == DashLight.Off && DashRules.Engine(CarNoise.EngineWear(d), false) == DashLight.Off, "a whole car lights none");
        d.brakeFade = 0.05f;
        bool least = DashRules.Brakes(d) == DashLight.Off;
        d.brakeFade = 0.2f;
        bool warns = DashRules.Brakes(d) == DashLight.Warn;
        d.brakeFade = 0.7f;
        Check(least && warns && DashRules.Brakes(d) == DashLight.Bad, "brakes: nothing you can't feel, then worn, then bad");
        foreach (float fade in new[] { 0f, 0.05f, 0.08f, 0.3f, 0.6f, 1f })
            if (DashRules.Light(fade) != DashLight.Off != DamageWords.Of(new CarDamageState { brakeFade = fade }, CarPanels.None).Any()) Check(false, $"the light and the words disagree at {fade}");

        d = new CarDamageState();
        d.wheelLoose[2] = 0.3f;
        warns = DashRules.Wheels(d) == DashLight.Warn;
        d.wheelLoose[3] = 0.9f;
        bool bad = DashRules.Wheels(d) == DashLight.Bad;
        d = new CarDamageState();
        d.wheelDetached[0] = true;
        Check(warns && bad && DashRules.Wheels(d) == DashLight.Bad, "the worst wheel counts, and one that has gone is bad");
        Check(DashRules.Engine(0.3f, false) == DashLight.Warn && DashRules.Engine(0.5f, false) == DashLight.Bad && DashRules.Engine(0f, true) == DashLight.Bad, "the engine's comes on as it starts to miss beats, and a wreck's is bad");
        Check(DashRules.Handbrake(Lamps.None) == DashLight.Off && DashRules.Handbrake(Lamps.Held) == DashLight.On && DashRules.Handbrake(Lamps.Handbrake) == DashLight.On && DashRules.Handbrake(Lamps.Brake) == DashLight.Off,
            "the handbrake's shows it pulled or holding the car, and not the brake pedal");
        Check(DashRules.Headlights(Lamps.Headlights | Lamps.Brake) == DashLight.On && DashRules.Headlights(Lamps.Brake) == DashLight.Off, "the headlights' shows them on");
        Check(DashRules.Leaning(-10f) == DashLight.Off && DashRules.Leaning(-30f) == DashLight.Warn && DashRules.Leaning(170f) == DashLight.Bad, "leaning over warns, either way");
        Check(DashRules.Wheels(new CarDamageState { wheelLoose = null, wheelDetached = null }) == DashLight.Off, "damage that was never filled in is none");
    }

    static void Gauges()
    {
        Console.WriteLine("Dashboard: gauges");
        float Sin(float degrees) => (float)Math.Sin(degrees * Math.PI / 180);
        float Cos(float degrees) => (float)Math.Cos(degrees * Math.PI / 180);
        Check(Near(DashRules.Slope(Sin(20f)), 20f) && Near(DashRules.Slope(Sin(-35f)), -35f) && DashRules.Slope(1.01f) == 90f && DashRules.Slope(float.NaN) == 0f, "the slope is the nose's, up or down");
        // On a slope of 40 degrees the lean is still the lean.
        Check(new[] { 0f, 15f, -15f, 80f, 150f, -170f }.All(r => Near(DashRules.Roll(-Sin(r) * Cos(40f), Cos(r) * Cos(40f)), r)), "the lean is right on a slope, and upside down");
        Check(DashRules.Roll(0f, 0.01f) == 0f && DashRules.Roll(float.NaN, 1f) == 0f, "standing on its nose there is none");

        float shown = 170f;
        bool inRange = true;
        for (int i = 0; i < 200; i++) { shown = DashRules.Follow(shown, -170f, 0.02f); inRange &= Math.Abs(shown) >= 170f && Math.Abs(shown) <= 180f; }
        Check(inRange && Near(shown, -170f), "it goes the short way round over the roof");
        Check(Near(DashRules.Follow(0f, 10f, 10f), 10f) && DashRules.Follow(5f, 10f, 0f) == 5f && DashRules.Follow(float.NaN, 3f, 0.1f) == 3f && DashRules.Follow(3f, float.NaN, 0.1f) == 0f, "and gets there, whatever it is given");
        Check(DashRules.SlopeWords(0.3f) == "level" && DashRules.SlopeWords(12.4f) == "12° up" && DashRules.SlopeWords(-7.6f) == "8° down" && DashRules.RollWords(-9f) == "9° left" && DashRules.RollWords(9f) == "9° right", "they read in words");

        Check(DashRules.Needle(false, 0.5f, false) == 0f && Near(DashRules.Needle(true, 0f, false), DashRules.Idle) && DashRules.Needle(true, 0f, true) == 0f && DashRules.Needle(true, 1f, false) == 1f && DashRules.Needle(true, 1f, true) == 1f,
            "the needle rests with the engine off, and idles unless it is electric");
        Check(DashRules.Gear(true, false, 0, 4) == "1" && DashRules.Gear(true, false, 3, 4) == "4" && DashRules.Gear(true, true, 0, 4) == "R" && DashRules.Gear(true, false, 0, 1) == "D" && DashRules.Gear(false, true, 2, 4) == "-" && DashRules.Gear(true, false, 9, 12) == "6", "gears read as on a lever");
    }

    static void Layout()
    {
        Console.WriteLine("Dashboard: where it goes");
        // As much as it ever says: DamageWords.MostLines, the load, a rope in reach, the handbrake and the microphone.
        const float MostWords = (DamageWords.MostLines + 4) * 24f + 20f;
        foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (2560, 1440), (1440, 1080), (1280, 800), (960, 540), (3440, 1440) })
        foreach (float text in new[] { 1f, 1.5f })
        {
            float scale = SettingsRules.UiScale(w, h, text), wide = w / scale, tall = h / scale;
            var at = new DashLayout(wide, tall, true, MostWords);
            var boxes = new[] { at.speed, at.revs, at.slope, at.roll, at.strain, at.words }.Concat(at.lights).ToArray();
            bool apart = true;
            for (int i = 0; i < boxes.Length; i++)
            for (int k = 0; k < i; k++) apart &= !boxes[i].Overlaps(boxes[k]);
            bool inside = boxes.All(b => b.wide > 0f && b.tall > 0f && b.x >= at.all.x - 0.01f && b.y >= at.all.y - 0.01f && b.x + b.wide <= at.all.x + at.all.wide + 0.01f && b.y + b.tall <= at.all.y + at.all.tall + 0.01f);
            // The hint at the top right is four lines at most, and what the run says is at the top in the middle.
            bool fits = at.all.y > 14f + 110f && at.all.x > wide / 2f;
            float stunt = 700f;
            float left = DashLayout.Beside(wide, ref stunt, 420f);
            bool beside = left >= 92f && left + stunt <= at.all.x && stunt >= 420f; // the route strip is 92 wide
            // A prompt wider than there is room for, as MenuStyle.Prompt places it, and a hint moved beside the dashboard.
            float prompt = 1000f, promptLeft = DashLayout.Beside(wide, ref prompt, 0.35f * wide);
            beside &= promptLeft >= 0f && promptLeft + prompt <= at.all.x && prompt >= 0.35f * wide - 0.01f && at.all.x - DashLayout.Gap - 260f >= 92f;
            if (!apart || !inside || !fits || !beside) Check(false, $"at {w}x{h} with {text:P0} text: apart {apart}, inside {inside}, fits {fits}, pop-ups beside it {beside}");
        }
        Check(true, "nothing overlaps and all of it fits, on seven screens at both text sizes");
        var bare = new DashLayout(1920f, 1080f, false, 0f);
        Check(bare.all.tall <= 170f - DashLayout.Margin && bare.strain.tall == 0f && bare.words.tall == 0f, "without a rope or damage it stays under where the name tags stop");
        var net = new Box(10f, 600f, 430f, 110f);
        Check(Near(DashLayout.Over(new Box(260f, 480f, 340f, 160f), net) + 160f + DashLayout.Gap, 600f), "a prompt that would run into the connection box goes over it");
        Check(DashLayout.Over(new Box(450f, 480f, 340f, 160f), net) == 480f && DashLayout.Over(new Box(260f, 480f, 340f, 160f), default) == 480f, "one beside it, or without a box, stays where it was");
        float narrow = 200f;
        Check(Near(DashLayout.Beside(1920f, ref narrow, 200f), 860f) && narrow == 200f, "what is clear of it anyway stays in the middle");
    }
}
