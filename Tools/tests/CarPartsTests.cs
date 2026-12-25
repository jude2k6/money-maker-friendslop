// Tests for what the car does with its parts: the body on other wheelbases, cargo places, the winch, broken glass,
// torn doors, driving with loose ones and the rocket.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Rules.Garage;
using Downhill.Towing;

static class CarPartsTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b, float by = 1e-4f) => Math.Abs(a - b) < by;

    static readonly GarageConfig Config = new GarageConfig();

    /// <summary>The junk car's body with this wheelbase, as CarFitter works it out.</summary>
    static StretchMap Body(Wheelbase w)
    {
        var stock = new CarBuildStats();
        float stretch = Config.Stats(new CarBuild { Wheelbase = w }, stock).wheelbase / stock.wheelbase;
        return new StretchMap(1.3f, -1.3f, stretch, -0.35f);
    }

    static IEnumerable<CarBuild> Builds()
    {
        foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
            foreach (bool rack in new[] { false, true })
            {
                var build = new CarBuild { Wheelbase = w };
                yield return rack ? build.With(ModKind.CargoRack) : build;
            }
    }

    public static int Run()
    {
        Wheelbases();
        Places();
        LoanerBodies();
        Measurements();
        WinchPull();
        Glass();
        Doors();
        LooseOnes();
        Rocket();
        return failures;
    }

    static void Wheelbases()
    {
        Console.WriteLine("The body on other wheelbases");
        Check(new[] { default, Body(Wheelbase.Medium) }.All(m => m.IsStock && m.Map(1.23f) == 1.23f && m.ToStock(-0.7f) == -0.7f), "medium is the car as modelled");
        foreach (var (w, half) in new[] { (Wheelbase.Short, 1.04f), (Wheelbase.Long, 1.69f) })
        {
            var m = Body(w);
            Check(Near(m.Map(1.3f), half) && Near(m.Map(-1.3f), -half), w + ": the arches are at the axles");
            Check(new[] { 1.3f, -1.3f }.All(axle => new[] { -0.45f, -0.2f, 0.45f }.All(d => Near(m.Map(axle + d) - m.Map(axle), d))), w + ": and keep their shape");
            Check(Near(m.Map(2.05f) - m.Map(1.3f), 0.75f) && Near(m.Map(-1.3f) - m.Map(-2.05f), 0.75f), w + ": so do the nose and tail");
            bool rising = true, back = true;
            for (float z = -2.6f; z < 2.6f; z += 0.01f)
            {
                rising &= m.Map(z + 0.01f) > m.Map(z);
                back &= Near(m.ToStock(m.Map(z)), z, 1e-3f);
            }
            Check(rising && back, w + ": nothing folds over, and it can be undone");
            float cabin = (m.Map(0.765f) - m.Map(-0.29f)) / (0.765f + 0.29f);
            Check(cabin > 0.75f && cabin < 1.2f, $"{w}: the doors still look like doors ({cabin:P0} as long)");
        }
        Check(new StretchMap(1.3f, -1.3f, 1.3f, float.MinValue).Map(-0.8f) < 0f, "a cabin that ends nowhere sensible is kept between the arches");
    }

    static void Places()
    {
        Console.WriteLine("Cargo places");
        bool enough = true, apart = true, order = true;
        foreach (var build in Builds())
        {
            var open = Enumerable.Range(0, CargoPlaces.Count).Where(p => CargoPlaces.IsOpen(p, build)).ToList();
            enough &= open.Count >= Config.Stats(build, new CarBuildStats()).cargoCapacity;
            order &= open.SequenceEqual(Enumerable.Range(0, open.Count));
            var body = Body(build.Wheelbase);
            var roof = open.Where(p => p != CargoPlaces.Boot).Select(p => CargoPlaces.OnRoof(p, build, body)).ToList();
            foreach (var a in roof)
                foreach (var b in roof)
                    // A crate is 0.86 by 0.84, and CarCargo allows a squeeze of 5 cm.
                    if (a != b) apart &= Math.Abs(a.x - b.x) >= 0.81f || Math.Abs(a.z - b.z) >= 0.79f;
            // The front edge of the boot place: nothing on the roof reaches back over it.
            apart &= roof.All(p => p.z - 0.42f > body.Map(-1.28f));
        }
        Check(enough, "every build has a place for all it may carry");
        Check(order, "places open in order, so numbers mean the same on every build");
        Check(apart, "crates fit side by side in every place");
        CarBuild stock = default;
        Check(CargoPlaces.OnRoof(CargoPlaces.Roof, stock, Body(Wheelbase.Medium)) == (0f, -0.38f), "the stock car's roof place is in the middle");
        var hauler = new CarBuild { Wheelbase = Wheelbase.Long }.With(ModKind.CargoRack);
        Check(Enumerable.Range(0, CargoPlaces.Count).All(p => CargoPlaces.IsOpen(p, hauler)) && !CargoPlaces.IsOpen(2, stock), "a long car with a rack opens them all, and the stock car only two");
    }

    static void LoanerBodies()
    {
        Console.WriteLine("Loaner bodies");
        var stock = new CarBuildStats();
        var bodies = (LoanerBody[])Enum.GetValues(typeof(LoanerBody));
        bool packs = true, axles = true, whole = true, places = true, clear = true, fits = true;
        foreach (var body in bodies)
        {
            var build = CarBuild.Of(body);
            var stats = Config.Stats(build, stock);
            var shape = BodyShape.Of(build);
            packs &= build.Loaner == body && build.ModCount == 0 && build.Wheelbase == Wheelbase.Medium && build.Checked(Config).Equals(build)
                && build.With(ModKind.Winch).Checked(Config).Equals(build);
            axles &= Near(stats.wheelbase, 2f * shape.axle);
            whole &= shape != BodyShape.Own && shape.panels == CarPanels.None && shape.frontHitch > shape.boxes[0].Front && shape.rearHitch < shape.boxes[0].Back;
            var open = Enumerable.Range(0, CargoPlaces.Count).Where(p => CargoPlaces.IsOpen(p, build)).Select(p => CargoPlaces.OnLoaner(p, body)).ToList();
            places &= open.Count == stats.cargoCapacity;
            float top = shape.boxes.Max(b => b.Top);
            clear &= open.All(p => p.name != null && p.y > top && p.y < top + 0.1f);
            // Two crates, one behind the other.
            if (open.Count == 2) fits &= open[0].frontEdge && open[1].z - 0.42f > open[0].z;
        }
        Check(BodyShape.Own.passengerSeat && BodyShape.Of(CarBuild.Of(LoanerBody.Hearse)).passengerSeat && BodyShape.Of(CarBuild.Of(LoanerBody.GolfCart)).passengerSeat
            && !BodyShape.Of(CarBuild.Of(LoanerBody.MilkFloat)).passengerSeat, "every body has a passenger's seat except the milk float");
        Check(packs, "each one survives being packed, and can't have mods");
        Check(axles, "the wheels go where the models have them");
        Check(whole, "ropes tie on clear of the colliders, and no panel can come loose");
        Check(places && clear && fits, "cargo has a place for all each may carry, just above the roof and clear of the rest");
        Check(new CarBuild(0xF0000000).Checked(Config).packed == 0 && default(CarBuild).Loaner == null && BodyShape.Of(default(CarBuild)) == BodyShape.Own,
            "a body that doesn't exist is the stock car");
        Check(Near(stock.wheelbase, 2f * BodyShape.Own.axle), "and the stock car's wheels are where its model has them");
    }

    /// <summary>Every number of a body, by name, as plain text.</summary>
    static string All(BodyShape shape)
    {
        string N(object v) => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        return string.Join(" ", typeof(BodyShape).GetFields().Where(f => !f.IsStatic && f.Name != "boxes").Select(f => f.Name + "=" + N(f.GetValue(shape))))
            + string.Concat(shape.boxes.Select(b => $" {b.name}({string.Join(",", new[] { b.y, b.z, b.width, b.height, b.length }.Select(v => N(v)))})"));
    }

    static void Measurements()
    {
        Console.WriteLine("A body's measurements, as its asset gives them");
        var all = Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody?>().Prepend(null).Select(BodyShape.Of).ToList();
        var none = new List<string>();
        Check(all.All(usual => All(usual.Copy().Checked(usual, none)) == All(usual)) && none.Count == 0, "today's numbers come through untouched" + (none.Count == 0 ? "" : ": " + string.Join("; ", none)));
        Check(all.All(usual => { var copy = usual.Copy(); copy.boxes[0].width = 9f; copy.seat = 9f; return usual.boxes[0].width < 2f && usual.seat < 1f; }), "changing a copy changes nothing else");

        bool safe = true;
        foreach (var usual in all)
        {
            var said = new List<string>();
            var blank = new BodyShape().Checked(usual, said);
            // These may well be 0, none or no.
            (blank.seat, blank.eyeLift, blank.roofMiddle, blank.passengerSeat, blank.panels) = (usual.seat, usual.eyeLift, usual.roofMiddle, usual.passengerSeat, usual.panels);
            safe &= All(blank) == All(usual.Checked(usual, none)) && said.Contains("no rear axle position") && said.Contains("no collider boxes") && said.Contains("no back line");
        }
        Check(safe, "an empty asset says what it lacks and gives the usual car");

        var milk = BodyShape.Of(LoanerBody.MilkFloat);
        (BodyShape got, List<string> said) With(Action<BodyShape> change, BodyShape of = null)
        {
            var (shape, said) = ((of ?? milk).Copy(), new List<string>());
            change(shape);
            return (shape.Checked(of ?? milk, said), said);
        }
        var (got, wrong) = With(s => { s.rearAxle = 0f; s.frontAxle = 1.6f; });
        Check(wrong.SequenceEqual(new[] { "no rear axle position" }) && got.frontAxle == 1.3f && got.rearAxle == -1.3f, "without one axle both are the usual ones, and it says which is missing");
        (got, wrong) = With(s => { s.rearAxle = 1.3f; s.grip = float.NaN; s.seat = float.PositiveInfinity; s.lampZ = 2f; });
        Check(wrong.Count == 4 && All(got) == All(milk), "nor does one in front, or a number that isn't one, get through");
        foreach (var change in new Action<BodyShape>[] { s => s.boxes[1].height = 0f, s => s.boxes[0].z = 80f, s => s.boxes[2].length = float.NaN, s => s.boxes = s.boxes.Take(1).ToArray(), s => s.boxes = null })
        {
            (got, wrong) = With(change);
            safe &= wrong.Count == 1 && All(got) == All(milk);
        }
        Check(safe, "a box without a size, or miles away, or a body without a cabin, gives the usual boxes");
        (got, wrong) = With(s => s.frontHitch = 1.5f);
        Check(wrong.Count == 1 && got.frontHitch == 1.5f, "what is only odd is said, but used");
        (got, wrong) = With(s => { s.frontAxle = 1.5f; s.rearAxle = -1.7f; s.boxes = s.boxes.Append(new BodyShape.Box("Bottle", 2.3f, 0f, 0.4f, 0.5f, 0.4f)).ToArray(); s.roofHeight = 2.6f; });
        Check(wrong.Count == 0 && got.boxes.Length == 4 && got.frontAxle == 1.5f && got.rearAxle == -1.7f && Near(got.axle, 1.6f), "a changed body is used as it is");
        Check(CargoPlaces.OnLoaner(CargoPlaces.Roof, LoanerBody.MilkFloat, got).y == 2.6f && CargoPlaces.OnLoaner(CargoPlaces.Boot, LoanerBody.GolfCart, got).name == null, "and its cargo goes on its own roof");
        (got, wrong) = With(s => s.panels = (CarPanels)255, BodyShape.Own);
        Check(wrong.Count == 0 && got.panels == CarPanels.All, "every panel is every panel there is");
    }

    static void WinchPull()
    {
        Console.WriteLine("Winch");
        Check(WinchMath.Pull(0f, 1.6f, 18000f) == 18000f && WinchMath.Pull(-3f, 1.6f, 18000f) == 18000f, "it pulls its hardest when stuck or slipping back, and no harder");
        Check(WinchMath.Pull(1.6f, 1.6f, 18000f) == 0f && WinchMath.Pull(9f, 1.6f, 18000f) == 0f && WinchMath.Pull(float.NaN, 1.6f, 18000f) == 0f, "it never pushes");

        // Up a 45 degree ditch wall with the wheels dragging, at the game's 50 steps a second.
        foreach (float mass in new[] { 600f, 1300f, 1700f })
        {
            float speed = 0f, moved = 0f, fastest = 0f;
            for (int i = 0; i < 50 * 10; i++)
            {
                float pull = WinchMath.Pull(speed, 1.6f, 18000f);
                speed += (pull / mass - 9.81f * 0.707f) * 0.02f;
                moved += speed * 0.02f;
                fastest = Math.Max(fastest, speed);
            }
            Check(moved > 3f && fastest < 1.7f, $"hauls {mass} kg up a steep bank without a jerk ({moved:F1} m in 10 s)");
        }
        Check(WinchMath.Score(45f, 5f, 0.1f) > WinchMath.Score(0f, 18f, 0.9f), "a tree off to the side beats bare ground");
        Check(WinchMath.Score(5f, 8f, 0.1f) > WinchMath.Score(40f, 12f, 0.1f), "of two trees, the one ahead");
        Check(WinchMath.Score(0f, 15f, 0.9f) > WinchMath.Score(0f, 5f, 0.9f), "on bare ground, further is better");
    }

    static void Glass()
    {
        Console.WriteLine("Smashed windshield");
        double Hidden(float severity, float x0 = 0f, float x1 = 1f)
        {
            double sum = 0;
            int n = 0;
            for (float x = x0 + 0.0025f; x < x1; x += 0.005f)
                for (float y = 0.0025f; y < 1f; y += 0.005f, n++) sum += CrackPattern.At(x, y, severity);
            return sum / n;
        }
        Check(Hidden(0f) == 0 && Hidden(float.NaN) == 0, "whole glass hides nothing");
        double some = Hidden(0.4f), all = Hidden(1f);
        Check(some > 0.005 && all > some * 2, $"the worse it is, the more it hides ({some:P1}, then {all:P1})");
        Check(all < 0.35 && Hidden(1f, 0f, 0.5f) < 0.06, "but the driver can always see most of the road");
        bool sane = true;
        for (float x = 0; x <= 1f; x += 0.01f) for (float y = 0; y <= 1f; y += 0.01f) sane &= CrackPattern.At(x, y, 5f) is >= 0f and <= 1f;
        Check(sane, "always a proper opacity");

        Check(CarPanelHits.Windshield(0.6f, 1.9f, 0.2f) == 0f && CarPanelHits.Windshield(0.6f, 1.9f, 0.7f) > 0.3f, "a hard hit on the nose smashes it and a bump doesn't");
        Check(CarPanelHits.Windshield(0.6f, -1.9f, 1f) == 0f && CarPanelHits.Windshield(1.6f, -0.3f, 0.5f) > 0f, "nothing from behind, but landing on the roof counts");
    }

    static void Doors()
    {
        Console.WriteLine("Torn doors and broken off mods");
        Check(CarPanelHits.TornOff(-0.9f, 0f, 0.5f, CarPanels.None) == CarPanels.None, "a shut door is only sprung");
        Check(CarPanelHits.TornOff(-0.9f, 0f, 0.5f, CarPanels.All) == CarPanels.LeftDoor, "a loose one that is hit again comes off");
        Check(CarPanelHits.TornOff(0.9f, 0f, 0.5f, CarPanels.LeftDoor) == CarPanels.None && CarPanelHits.TornOff(-0.9f, 0f, 0.1f, CarPanels.All) == CarPanels.None, "but not from the other side, or from a scrape");
        Check(CarPanelHits.TornOff(0f, 1.9f, 0.9f, CarPanels.All) == CarPanels.Doors, "a really bad crash takes every loose door, and only doors");

        CarBuild all = default;
        foreach (var spec in Config.mods) all = all.With(spec.kind);
        Check(Config.BrokenOff(all, 0.5f, 1.9f, 0.5f) == null && Config.BrokenOff(all, 0.5f, 1.9f, float.NaN) == null, "an ordinary hit breaks no mod off");
        Check(Config.BrokenOff(default(CarBuild).With(ModKind.Winch), 0.5f, 1.9f, 0.7f) == ModKind.Winch, "the winch comes off the nose");
        Check(Config.BrokenOff(default(CarBuild).With(ModKind.Winch), 0.5f, -1.9f, 1f) == null, "but not from a hit behind");
        Check(Config.BrokenOff(default(CarBuild).With(ModKind.CargoRack), 1.6f, 0f, 0.7f) == ModKind.CargoRack, "the rack comes off when the car lands on it");
        var never = Config.mods.Where(m => m.mount == ModMount.BoltedIn).Aggregate(default(CarBuild), (b, m) => b.With(m.kind));
        Check(new[] { -1.9f, 0f, 1.9f }.All(z => Config.BrokenOff(never, 1.6f, z, 9f) == null) && never.ModCount == 6, "what is built into the car never does");
    }

    static void LooseOnes()
    {
        Console.WriteLine("Driving with a loose door or bonnet");
        var c = PanelEffects.Config;
        Check(PanelEffects.Swinging(CarPanels.All, CarPanels.LeftDoor, CarPanels.Bonnet) == (CarPanels.RightDoor | CarPanels.Boot | CarPanels.FrontBumper | CarPanels.RearBumper),
            "a door that has gone, or a bonnet held down by a mod, does nothing");
        Check(PanelEffects.Drag(c.windFrom, c.doorDrag, c) == 0f && PanelEffects.Drag(-20f, c.doorDrag, c) == 0f && PanelEffects.Drag(float.NaN, c.doorDrag, c) == 0f,
            "nothing when slow or in reverse");
        Check(PanelEffects.Drag(25f, c.doorDrag, c) > PanelEffects.Drag(15f, c.doorDrag, c) && PanelEffects.Drag(48f, c.doorDrag, c) == PanelEffects.Drag(c.windUpTo, c.doorDrag, c),
            "it grows with speed, up to a limit");

        // The stock car's numbers (CarTuning): engine, rolling resistance, and tyres that resist turning about the middle.
        const float mass = 1200f, motor = 9000f, most = 30f, rolling = 0.05f, grip = 9f, axle = 1.3f;
        float Top(float drag)
        {
            float v = 0f;
            for (int i = 0; i < 50 * 120; i++) v += (motor * (1f - v / most) - v * mass * rolling - PanelEffects.Drag(v, drag, c)) / mass * 0.02f;
            return v;
        }
        float top = Top(0f), slowed = Top(c.bonnetDrag);
        Check(slowed < top * 0.95f && slowed > top * 0.8f, $"an open bonnet takes a little off the top speed ({top * 3.6f:F0} to {slowed * 3.6f:F0} km/h)");
        float turn = PanelEffects.Drag(25f, c.doorDrag, c) * c.doorOut / (mass * grip * axle * axle) * 180f / (float)Math.PI;
        Check(turn > 1.5f && turn < 6f, $"an open door pulls to its side, but a touch of steering holds it ({turn:F1} degrees a second at 90 km/h)");

        float Bite(float speed, float gap) => CargoSnag.Bite(speed, gap, c.doorReach);
        Check(PanelEffects.Tug(Bite(4f, 0f), c) == 0f && PanelEffects.Tug(float.NaN, c) == 0f, "creeping through trees is safe");
        float jerk = PanelEffects.Tug(100f, c), inertia = mass * (3.9f * 3.9f + 1.8f * 1.8f) / 12f;
        Check(jerk / mass < 0.5f && jerk * c.doorOut / inertia is > 0.1f and < 0.6f, $"the worst snag jerks the car round but never stops it ({jerk * c.doorOut / inertia * 180f / Math.PI:F0} degrees a second)");
        Check(Bite(10f, 0f) < c.tearsDoor && Bite(20f, 0.1f) > c.tearsDoor && Bite(20f, 0.5f) < c.tearsDoor, "only passing close at speed takes the door off");
    }

    static void Rocket()
    {
        Console.WriteLine("Rocket");
        var s = default(RocketState).Next(throttle: true, cutOut: false, bang: false);
        Check(s.Burning && !s.CutOut && s.Bangs == 0, "throttle lights it");
        s = s.Next(true, true, false);
        Check(!s.Burning && s.CutOut, "it dies");
        s = s.Next(true, false, true);
        Check(s.Burning && s.Bangs == 1 && new RocketState(s.packed).Equals(s), "it relights with a bang, all in one byte");
        Check(!s.Next(false, true, false).CutOut, "no cough with the throttle off");
        for (int i = 0; i < 63; i++) s = s.Next(true, false, true);
        Check(s.Bangs == 0 && s.Burning, "the count goes round without touching the rest");

        foreach (var (name, sound) in new[] { ("roar", RocketSound.Roar(22050, 2f)), ("cough", RocketSound.Cough(22050)), ("bang", RocketSound.Bang(22050)) })
        {
            float peak = sound.Max(Math.Abs);
            Check(sound.All(v => !float.IsNaN(v)) && peak > 0.5f && peak <= 1f, $"the {name} is loud enough and never clips");
        }
        var roar = RocketSound.Roar(22050, 2f);
        float step = roar.Zip(roar.Skip(1), (a, b) => Math.Abs(a - b)).Max();
        Check(Math.Abs(roar[0] - roar[^1]) <= step, "the roar loops without a click");
        double Loud(int from) => Math.Sqrt(roar.Skip(from).Take(4000).Average(v => (double)v * v));
        Check(Loud(0) > Loud(20000) * 0.6 && Loud(0) < Loud(20000) * 1.7, "or a dip in the volume");
        Check(Math.Abs(RocketSound.Bang(22050)[^1]) < 0.01f && Math.Abs(RocketSound.Cough(22050)[^1]) < 0.01f, "the others end in silence");
    }
}
