// Tests for the checks behind Downhill > Check Everything: that they pass on what is right, on the real models and
// mountains where they can, and that they do notice when something is wrong.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Downhill.Cars;
using Downhill.EditorTools.Checks;
using Downhill.Rules;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.World;

static class CheckTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static string ModelFolder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../Assets/Art/Models");
    static FbxFile Model(string name) => FbxFile.Read(File.ReadAllBytes(Path.Combine(ModelFolder(), name + ".fbx")));

    public static int Run()
    {
        Report();
        ModelFiles();
        Wheels();
        Stances();
        Boxes();
        Scenes();
        Motion();
        Mountains();
        return failures;
    }

    static void Report()
    {
        Console.WriteLine("The check report");
        var r = new CheckReport();
        r.Run("Cars", () => { r.Pass("wheels"); r.Fail("doors", "one\nis\tgone", "rebuild"); });
        r.Run("Broken", () => { r.Pass("before"); throw new InvalidOperationException("oh no"); });
        r.Run("After", () => r.Judge("things", 0, new string[0], "do"));
        r.Judge("others", 3, new[] { "a", "b", "a", "c", "d", "e", "f", "g" }, "do", CheckResult.Warn);
        r.Judge("fine", 3, new string[0], "do");
        Check(r.Count(CheckResult.Fail) == 2 && r.lines.Any(l => l.area == "Broken" && l.detail.Contains("oh no")), "a check that breaks is a failure, and the rest carry on");
        Check(r.lines.Single(l => l.what == "things").result == CheckResult.Skipped, "looking at nothing is not a pass");
        Check(r.lines.Single(l => l.what == "others").detail == "a; b; c; d; e; and 2 more", "long lists are cut short, without repeats");
        Check(r.lines.Where(l => l.result == CheckResult.Fail || l.result == CheckResult.Warn).All(l => l.todo.Length > 0), "every problem says what to do");
        string text = r.Text("Title", "Footer");
        Check(text.IndexOf("FAILED") < text.IndexOf("WARNINGS") && text.IndexOf("WARNINGS") < text.IndexOf("NOT CHECKED") && text.IndexOf("NOT CHECKED") < text.IndexOf("PASSED") && text.Contains("-> rebuild"), "the worst comes first");
        Check(CheckReport.Unpack(r.Pack()).Text("Title", "Footer") == text && CheckReport.Unpack("").lines.Count == 0 && CheckReport.Unpack(null).lines.Count == 0, "it survives being packed");
    }

    static void ModelFiles()
    {
        Console.WriteLine("Model files");
        var parts = new List<string>();
        var facing = new List<string>();
        var sizes = new List<string>();
        int count = 0, joints = 0;
        foreach (string path in Directory.GetFiles(ModelFolder(), "*.fbx", SearchOption.AllDirectories))
        {
            count++;
            string name = Path.GetFileNameWithoutExtension(path), category = Path.GetFileName(Path.GetDirectoryName(path));
            var file = FbxFile.Read(File.ReadAllBytes(path));
            joints += file.parts.Count(p => p.joint != null);
            if (file.parts.Count(p => p.parent == null) != 1) parts.Add(name + " has no single root");
            parts.AddRange(ModelRules.Parts(name).Where(p => file.Find(p) == null).Select(p => $"{name} has no {p}"));
            parts.AddRange(ModelRules.Materials(name).Where(m => !file.materials.Any(f => f.StartsWith(m))).Select(m => $"{name} has no {m} material"));
            facing.AddRange(ModelRules.FacingProblems(name, file.parts.Select(p => new ModelRules.Place(p.name, p.x, p.y, p.z))));
            if (!file.Bounds(out var low, out var high)) { sizes.Add(name + " is empty"); continue; }
            if (ModelRules.SizeProblem(category, name, high[0] - low[0], high[1] - low[1], high[2] - low[2]) is string odd) sizes.Add(odd);
        }
        void Say(List<string> wrong, string what) => Check(wrong.Count == 0, wrong.Count == 0 ? what : $"{what}: {CheckReport.Examples(wrong)}");
        Check(count > 60 && joints > 150, $"every model file can be read ({count}, with {joints} joints)");
        Say(parts, "every part and material the game looks for is in its model");
        Say(facing, "they face the right way");
        Say(sizes, "they are about life-size");

        var car = Model("Vehicles/JunkCar");
        Check(ModelRules.FacingProblems("JunkCar", car.parts.Select(p => new ModelRules.Place(p.name, -p.x, p.y, p.z))).Any(), "a mirrored car is noticed");
        Check(ModelRules.FacingProblems("JunkCar", car.parts.Select(p => new ModelRules.Place(p.name, -p.x, p.y, -p.z))).Count > 4, "and one that is back to front");
        car.Bounds(out var a, out var b);
        Check(ModelRules.SizeProblem("Vehicles", "JunkCar", (b[0] - a[0]) * 100, (b[1] - a[1]) * 100, (b[2] - a[2]) * 100) != null
            && ModelRules.SizeProblem("Vehicles", "JunkCar", b[0] - a[0], b[2] - a[2], b[1] - a[1]) != null, "so is one 100 times too big, or lying on its side");
        CarModels();
        bool threw = false;
        try { FbxFile.Read(new byte[100]); } catch (FormatException) { threw = true; }
        Check(threw, "a file that isn't a model is refused");
        Check(ModelRules.IsRequired("CarFitter", "modModels") && !ModelRules.IsRequired("FollowCamera", "target"), "only a few references may be empty");
    }

    /// <summary>What CheckModels sees of a part, read straight from the file.</summary>
    static ModelRules.Seen Seen(FbxFile file, string name)
    {
        var part = file.Find(name);
        if (part == null) return default;
        var seen = new ModelRules.Seen { there = true, look = part.triangles.Length > 0 };
        if (part.joint == null) return seen;
        var axes = part.joint.Split(';').Select(a => a.Trim().Split(' ')).ToArray();
        double N(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        seen.axes = axes.Length;
        seen.widest = axes[0][0].ToLowerInvariant() == "spin" ? 360 : Math.Max(Math.Abs(N(axes[0][4])), Math.Abs(N(axes[0][5])));
        return seen;
    }

    static void CarModels()
    {
        Console.WriteLine("What a car model is missing");
        foreach (var shape in Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody>().Select(BodyShape.Of).Prepend(BodyShape.Own))
        {
            var file = Model("Vehicles/" + shape.model);
            var wrong = ModelRules.Missing(ModelRules.BodyParts, shape.panels, name => Seen(file, name));
            Check(wrong.Count == 0, $"nothing on the {shape.model}{(wrong.Count == 0 ? "" : ": " + CheckReport.Examples(wrong))}");
        }
        var mods = new[] { "ModWinch", "ModRocketBooster", "ModLiftKit" }.Select(m => Model("Vehicles/" + m)).ToArray();
        ModelRules.Seen OnMod(string name) => mods.Select(m => Seen(m, name)).FirstOrDefault(s => s.there);
        Check(ModelRules.Missing(ModelRules.ModParts, CarPanels.None, OnMod).Count == 0, "nor on the mods");

        var car = Model("Vehicles/JunkCar");
        List<string> Without(string part, Func<ModelRules.Seen, ModelRules.Seen> change, CarPanels panels = CarPanels.All) =>
            ModelRules.Missing(ModelRules.BodyParts, panels, name => name == part ? change(Seen(car, name)) : Seen(car, name));
        Check(Without("Door_L", s => default).Single().StartsWith("no left door (Door_L)"), "a missing door is said plainly");
        Check(Without("Door_L", s => new ModelRules.Seen { there = true, look = true }).Single().StartsWith("no left door hinge"), "and so is a door without a hinge");
        Check(Without("Door_R", s => { s.widest = 10; return s; }).Single().Contains("right door hinge (Door_R) only opens 10"), "one that hardly opens is noticed");
        Check(Without("Door_L", s => default, CarPanels.None).Count == 0, "a body in one piece needs no doors");
        Check(Without("Antenna2", s => { s.axes = 1; return s; }).Single().Contains("bends 1 way and needs 2"), "an aerial has to bend both ways");
        Check(Without("CBLamp", s => { s.look = false; return s; }).Single().StartsWith("nothing to see of the CB radio lamp"), "a lamp has to be something that can be lit");
        Check(ModelRules.Missing(ModelRules.BodyParts, CarPanels.All, _ => default).Count == ModelRules.BodyParts.Length, "an empty model lacks everything");
        Check(ModelRules.MissingMaterials(true, true, true, true).Count == 0 && ModelRules.MissingMaterials(false, false, false, false).Count == 4, "so do its materials");
        Check(!ModelRules.IsRequired("CarParts", "own") && ModelRules.IsRequired("CarFitter", "stockWheels"), "CarParts may be left empty");
    }

    static readonly GarageConfig Config = new GarageConfig();

    /// <summary>Every build without a loaner's body, with up to two mods.</summary>
    static IEnumerable<CarBuild> Builds()
    {
        foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
        {
            var bare = new CarBuild { Wheelbase = w };
            yield return bare;
            for (int i = 0; i < Config.mods.Length; i++)
            for (int k = i; k < Config.mods.Length; k++)
                yield return bare.With(Config.mods[i].kind).With(Config.mods[k].kind);
        }
    }

    static (StretchMap body, CarBuildStats stats, float front, float rear) Fitted(CarBuild build)
    {
        var stock = new CarBuildStats();
        var stats = Config.Stats(build, stock);
        var shape = BodyShape.Of(build);
        var map = build.Loaner != null ? default : new StretchMap(1.3f, -1.3f, stats.wheelbase / stock.wheelbase, -0.35f);
        return build.Loaner != null ? (map, stats, shape.axle, -shape.axle) : (map, stats, map.Map(1.3f), map.Map(-1.3f));
    }

    /// <summary>As the game bends it: a part moves as one, and its corners go where the map puts them.</summary>
    static WheelArch Arch(FbxFile model, StretchMap map, double x, double hub, double z)
    {
        var arch = new WheelArch(x, hub, z, 0.14);
        foreach (var p in model.parts)
        for (int i = 0; i + 2 < p.triangles.Length; i += 3)
        {
            double C(int corner, int axis) { double v = p.vertices[p.triangles[i + corner] * 3 + axis]; return axis == 2 ? map.Map((float)v) : v; }
            arch.Add(C(0, 0), C(0, 1), C(0, 2), C(1, 0), C(1, 1), C(1, 2), C(2, 0), C(2, 1), C(2, 2));
        }
        return arch;
    }

    static void Wheels()
    {
        Console.WriteLine("Wheels and arches");
        var wrong = new List<string>();
        var builds = new[] { Wheelbase.Short, Wheelbase.Medium, Wheelbase.Long }.Select(w => new CarBuild { Wheelbase = w })
            .Concat(((LoanerBody[])Enum.GetValues(typeof(LoanerBody))).Select(CarBuild.Of));
        foreach (var build in builds)
        {
            var (map, _, front, rear) = Fitted(build);
            string name = build.Loaner?.ToString() ?? build.Wheelbase.ToString();
            var model = Model("Vehicles/" + BodyShape.Of(build).model);
            foreach (double z in new double[] { front, rear })
            foreach (double x in new[] { -0.95, 0.95 })
            {
                var arch = Arch(model, map, x, 0.25, z);
                if (x > 0) Console.WriteLine($"        {name} at {z:0.00}: {arch.Front:0.00} m to the front of the arch, {arch.Top:0.00} up, {arch.Back:0.00} back");
                if (arch.Problem(0.42) is string p) wrong.Add($"{name}: {p}");
            }
        }
        Check(wrong.Count == 0, "even the big tyres fit every body's arches" + (wrong.Count == 0 ? "" : ": " + CheckReport.Examples(wrong)));
        var car = Model("Vehicles/JunkCar");
        Check(Arch(car, default, 0.95, 0.25, 1.69).Problem(0.35) != null && Arch(car, default, 0.95, 0.25, 1.04).Problem(0.35) != null, "axles moved without the body are noticed");
        Check(Arch(car, default, 0.95, 0.25, 1.15).Problem(0.35) != null, "even by 15 cm");
        Check(Arch(car, default, 0.95, 0.25, 6).Problem(0.35) != null, "and a wheel with no car round it");
    }

    static void Stances()
    {
        Console.WriteLine("How cars stand");
        var wrong = new List<string>();
        double lowest = 1;
        int count = 0;
        foreach (var build in Builds().Concat(((LoanerBody[])Enum.GetValues(typeof(LoanerBody))).Select(CarBuild.Of)))
        {
            var (map, stats, front, rear) = Fitted(build);
            var balance = stats.Balance();
            var stance = new CarStance(balance.mass, balance.z, front, rear, 0.5, stats.restLength, stats.springStiffness, stats.wheelRadius);
            var box = BodyShape.Of(build).boxes[0];
            lowest = Math.Min(lowest, box.Bottom - Math.Max(stance.GroundAt(map.Map(box.Back)), stance.GroundAt(map.Map(box.Front))));
            if (stance.Problem(box.Bottom, map.Map(box.Back), map.Map(box.Front)) is string p) wrong.Add($"{build.packed:X}: {p}");
            count++;
        }
        Check(wrong.Count == 0, $"every build stands clear of the ground ({count}, the lowest by {lowest * 100:0} cm)" + (wrong.Count == 0 ? "" : ": " + CheckReport.Examples(wrong)));
        var stock = new CarStance(1200, 0, 1.3, -1.3, 0.5, 0.45, 15000, 0.35);
        Check(Math.Abs(stock.Front - 0.1962) < 1e-3 && Math.Abs(stock.GroundAt(0) + 0.1038) < 1e-3, "springs carry a quarter of the car each");
        Check(new CarStance(1200, 1.5, 1.3, -1.3, 0.5, 0.45, 15000, 0.35).Problem(0.3, -2, 2).Contains("tips"), "a car that can't stand is noticed");
        Check(new CarStance(4000, 0, 1.3, -1.3, 0.5, 0.45, 15000, 0.35).Problem(0.3, -2, 2).Contains("flat"), "so are springs too weak for it");
        Check(stock.Problem(-0.1, -2, 2).Contains("off the ground"), "and a body on the ground");
    }

    static void Boxes()
    {
        Console.WriteLine("Cargo boxes");
        var a = new CarBox("a", 0, 1, 0, 1, 1, 1);
        CarBox At(double x, double y, double z) => new CarBox("b", x, y, z, 1, 1, 1);
        Check(Math.Abs(a.Overlap(At(0.9, 1, 0)) - 0.1) < 1e-9 && a.Overlap(At(0, 1, 1.2)) < 0 && Math.Abs(a.Overlap(At(0.5, 1.7, 0.2)) - 0.3) < 1e-9, "overlap is the quickest way out");
        Check(CarBox.Clashes(new[] { a, At(0.97, 1, 0) }, new[] { new CarBox("roof", 0, 0, 0, 2, 1, 4) }, 0.05).Count == 0, "a squeeze is allowed, and so is standing on the roof");
        Check(CarBox.Clashes(new[] { a, At(0.8, 1, 0) }, new[] { new CarBox("roof", 0, 0.1, 0, 2, 1, 4) }, 0.05).Count == 3, "more than that is not, and nor is sinking into it");
    }

    static void Scenes()
    {
        Console.WriteLine("Fog in a saved scene");
        const string start = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!29 &1\nOcclusionCullingSettings:\n  m_Fog: 7\n--- !u!104 &2\nRenderSettings:\n  m_ObjectHideFlags: 0\n";
        Check(SceneText.TryFog(start + "  m_Fog: 1\n  m_FogColor: {r: 0.5, g: 0.5, b: 0.5, a: 1}\n  m_FogMode: 3\n--- !u!1 &3\nGameObject:\n", out bool on, out int mode) && on && mode == SceneText.ExponentialSquared, "is read from its own section");
        Check(SceneText.TryFog(start + "  m_Fog: 0\n  m_FogMode: 1\n", out on, out mode) && !on && mode == 1, "on or off, and which kind");
        Check(!SceneText.TryFog(start, out _, out _) && !SceneText.TryFog("binary", out _, out _) && !SceneText.TryFog(null, out _, out _), "and not guessed when it isn't there");
    }

    static void Motion()
    {
        Console.WriteLine("Watching physics");
        MotionWatch Seen(params (double y, double speed, double spin, double ground)[] looks)
        {
            var w = new MotionWatch("car");
            foreach (var (y, speed, spin, ground) in looks) w.See(0, y, 0, speed, spin, ground);
            return w;
        }
        Check(Seen((10, 0, 0, 9), (9.8, 3, 1, 9.5), (9, 30, 5, double.NaN)).Problem() == null, "a car settling is fine");
        Check(Seen((10, 0, 0, 9), (double.NaN, 0, 0, 9)).Problem().Contains("isn't a number") && Seen((0, double.PositiveInfinity, 0, 0)).Broken, "broken numbers are noticed");
        Check(Seen((10, 0, 0, 9), (8, 9, 0, 9)).Problem().Contains("below the ground"), "falling through the ground");
        Check(Seen((10, 200, 0, 9)).Problem().Contains("thrown") && Seen((10, 0, 49, 9)).Problem().Contains("spun"), "and being flung or spun");
        Check(Math.Abs(Seen((10, 0, 0, 9), (9.5, 0, 0, 9)).Wander - 0.5) < 1e-9 && new MotionWatch("nothing").Wander == 0, "how far something moved is kept");
        var frames = new FrameTimes();
        for (int i = 0; i < 100; i++) frames.Add(i < 90 ? 0.01 : 0.05);
        Check(Math.Abs(frames.Average - 0.014) < 1e-9 && frames.Slow == 0.05 && new FrameTimes().Describe() == "no frames", "frame times add up");
    }

    static void Mountains()
    {
        Console.WriteLine("Looking over mountains");
        double footing = 0, steepest = 0;
        var wrong = new List<string>();
        foreach (var (seed, number) in new[] { (12345UL, 1), (7UL, 8), (99UL, 4) })
        {
            var m = MountainGenerator.Build(seed, number);
            var ground = m.Stages.Select(s => new StageGround(m, s, surfaceResolution: 64)).ToArray();
            double Height(int stage, double x, double z) => ground[stage].HeightAt(x, z);
            foreach (var g in ground)
            {
                var props = StageProps.For(m, g, rockslides: true);
                footing = Math.Max(footing, MountainRules.WorstFooting(m, g.Stage.Index, props, Height, out _));
                wrong.AddRange(MountainRules.InTheWay(m, props));
                wrong.AddRange(MountainRules.OnTheTrail(m, props));
            }
            for (int stop = 0; stop < 4; stop++) steepest = Math.Max(steepest, MountainRules.Steepest(m, stop, Height));
        }
        Check(footing < 0.3, $"props stand on the ground (worst {footing * 100:0} cm, at a ramp's way on)");
        Check(steepest < 0.03, $"camps are level (steepest {steepest:0.000})");
        Check(wrong.Count == 0, "camps and the trail are clear" + (wrong.Count == 0 ? "" : ": " + CheckReport.Examples(wrong)));

        var one = MountainGenerator.Build(12345, 1);
        var top = new StageGround(one, one.Stages[0], 513, 64);
        var listed = StageProps.For(one, top);
        Check(MountainRules.WorstFooting(one, 0, listed, (s, x, z) => top.HeightAt(x, z) + (z > 500 ? 1 : 0), out string which) >= 1 && which.Length > 0, "a step in the ground is noticed");
        Check(double.IsNaN(MountainRules.WorstFooting(one, 0, listed, (s, x, z) => double.NaN, out _)), "and so is ground that isn't there");
        Check(MountainRules.Steepest(one, 0, (s, x, z) => x * 0.1) > 0.09, "and a sloping camp");
        var camp = one.Camps[0];
        Prop At(PropKind kind, double x, double z, double size = 1) => new Prop { Kind = kind, X = x, Z = z, Size = size, DirZ = 1 };
        Check(MountainRules.InTheWay(one, new[] { At(PropKind.Boulder, camp.X + 5, camp.StartZ + 40), At(PropKind.Shack, camp.X - 5, camp.StartZ + 20) }).Count >= 2, "and a rock or a shack in the way");
        var on = one.Trail.PointAt(500);
        Check(MountainRules.OnTheTrail(one, new[] { At(PropKind.Tree, on.X, on.Z) }).Count == 1, "and a tree on the trail");
    }
}
