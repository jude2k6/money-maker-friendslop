// Tests for where the storm is, how it seems from there, and what it sounds like (the Unity-free half of MountainStorm).
using System;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.World;

static class StormTests
{
    static int failures;
    static readonly StormConfig Config = new StormConfig();

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Storm in the world");
        Places();
        Effects();
        Weather();
        Views();
        Words();
        Sounds();
        return failures;
    }

    static void Places()
    {
        bool starts = true, sweeps = true, waits = true, forward = true, behindDriver = true, clearCamp = true;
        foreach (var m in new[] { MountainGenerator.Build(12345, 1), MountainGenerator.Build(7, 8) })
        foreach (var stage in m.Stages)
        {
            float storm = (float)stage.DriveSeconds * 1.375f; // as EconomyConfig has it
            double At(float seconds) => StormMath.StationAt(stage, seconds, storm, Config);
            starts &= Math.Abs(At(0f) - (stage.StartStation - Config.headStart)) < 1e-6;
            sweeps &= At(storm * 0.999f) < stage.EndStation && Math.Abs(At(storm) - stage.EndStation) < 1e-6;
            waits &= At(storm * 3f) == At(storm) && StormMath.ZAt(m.Trail, At(storm)) <= m.Camps[stage.Index + 1].StartZ + 1e-6;
            // Even a car at the very top of the camp sets off without any storm fog.
            clearCamp &= StormMath.Seen(m.Camps[stage.Index].StartZ - StormMath.ZAt(m.Trail, At(0f)), 1f, Config).Fog == 0f;
            double last = StormMath.ZAt(m.Trail, At(0f)) - 1;
            for (float s = 0f; s <= storm; s += 1f)
            {
                double z = StormMath.ZAt(m.Trail, At(s));
                forward &= z > last && z - last < 25;
                last = z;
                double driver = Math.Min(stage.EndStation, stage.StartStation + s / stage.DriveSeconds * stage.TrailLength);
                behindDriver &= At(s) < driver || s >= storm;
            }
        }
        Check(starts && clearCamp, "it starts behind the camp the team leaves, clear of everyone in it");
        Check(sweeps, "it has swept the stage exactly when the rules say so");
        Check(waits, "then it waits at the edge of the next camp");
        Check(forward, "it only ever comes down, and smoothly");
        Check(behindDriver, "a driver at an average speed stays ahead all the way");
        var top = MountainGenerator.Build(12345, 1).Trail;
        Check(Math.Abs(StormMath.ZAt(top, -100) - (top.Points[0].Z - 100)) < 1e-9 && Math.Abs(StormMath.ZAt(top, 0) - StormMath.ZAt(top, -1e-9)) < 1e-6, "above the top of the trail it carries on straight up");
        Check(StormMath.StationAt(new Stage { StartStation = 0, EndStation = 9 }, 5f, 0f, Config) == 9, "a stage without a time is no sum with infinity in it");
    }

    static void Effects()
    {
        bool inRange = true, grows = true;
        var last = default(StormEffect);
        for (double ahead = 2000; ahead > -500; ahead -= 5)
        {
            var e = StormMath.Seen(ahead, 1f, Config);
            inRange &= new[] { e.Sky, e.Fog, e.Snow, e.Wind, e.Wall }.All(v => v >= 0f && v <= 1f);
            grows &= e.Sky >= last.Sky && e.Fog >= last.Fog && e.Snow >= last.Snow && e.Wind >= last.Wind;
            last = e;
        }
        Check(inRange && grows, "sky, fog, snow and wind only grow as it closes in");
        Check(last.Sky == 1f && last.Fog == 1f && last.Snow == 1f && last.Wind == 1f && last.Wall == 0f, "inside, all but the wall are at their full strength");
        var far = StormMath.Seen(600, 1f, Config);
        Check(far.Wall == 1f && far.Sky == 0f && far.Fog == 0f && far.Snow == 0f, "from far off there is only a wall of cloud");
        Check(StormMath.Seen(3000, 1f, Config).Wall == 0f, "which isn't seen from further than the camera reaches");
        Check(StormMath.Seen(-100, 0f, Config).Equals(default(StormEffect)), "no strength means nothing at all, even inside");
    }

    static void Weather()
    {
        double Sight(float density) => Math.Sqrt(-Math.Log(0.02)) / density;
        float fog = WeatherMath.FogDensity(80f), thick = WeatherMath.FogDensity(30f);
        Check(WeatherMath.WithStorm(0f, 0f, Config) == 0f && WeatherMath.WithStorm(fog, 0f, Config) == fog, "without a storm the mountain's own fog is exactly as it was");
        Check(Math.Abs(Sight(WeatherMath.WithStorm(0f, 1f, Config)) - Config.sight) < 0.01, "inside, you can see as far as the config says");
        double both = Sight(WeatherMath.WithStorm(fog, 1f, Config));
        Check(both < Config.sight && both >= Config.leastSight - 0.01, $"on a foggy mountain less, but still enough to drive by ({both:F0} m)");
        Check(WeatherMath.WithStorm(thick, 1f, Config) == thick, "and it never thins fog that was thicker already");
        double Through(float density, double metres) => Math.Exp(-Math.Pow(density * metres, 2));
        Check(Math.Abs(Through(WeatherMath.Together(0.01f, 0.02f), 40) - Through(0.01f, 40) * Through(0.02f, 40)) < 1e-5, "two fogs let through what one does of what the other does");
    }

    static void Views()
    {
        const float dt = 1f / 60f;
        var host = new StormView();
        var late = new StormView();
        double worst = 0, before = -300;
        bool smooth = true;
        for (int i = 0; i < 60 * 60; i++)
        {
            float t = i * dt;
            host.Step(true, t * 11, 1f, dt);
            if (i < 60 * 40) continue;
            // A client's clock runs a little slow and is put right once a second, a quarter of a second at a time.
            late.Step(true, (t - t % 1f * 0.25) * 11, 1f, dt);
            if (i > 60 * 41) smooth &= Math.Abs(late.Station - before) < 0.6;
            if (i > 60 * 45) worst = Math.Max(worst, Math.Abs(late.Station - host.Station));
            before = late.Station;
        }
        Check(late.Strength == 1f && worst < 4, $"someone who joins late sees it in the same place, within {worst:F1} m");
        Check(smooth, "and corrections to their clock don't make it jump");

        // The next stage starts with the storm somewhere else.
        double old = host.Station;
        bool neverSeenMoving = true;
        for (int i = 0; i < 60 * 8; i++)
        {
            host.Step(true, 3000, 1f, dt);
            neverSeenMoving &= Math.Abs(host.Station - old) < 1 || host.Strength < 0.1f || Math.Abs(host.Station - 3000) < 1;
        }
        Check(neverSeenMoving && Math.Abs(host.Station - 3000) < 1 && host.Strength == 1f, "when it has to be elsewhere, it fades out here and in there");

        for (int i = 0; i < 60 * 3 + 2; i++) host.Step(false, host.Station, 1f, dt);
        Check(host.Strength == 0f && StormMath.Seen(-50, host.Strength, Config).Equals(default(StormEffect)), "in a camp all of it is gone within seconds");
        Check(StormMath.Gathered(0f, Config) == 0f && StormMath.Gathered(Config.gatherSeconds, Config) == 1f, "it builds up as a stage starts");
    }

    static void Words()
    {
        var all = (StormWarning[])Enum.GetValues(typeof(StormWarning));
        Check(all.All(w => (StormMath.Text(w, 50) == null) == (w == StormWarning.None)), "every warning has words");
        StormWarning At(double ahead) => StormMath.Warning(ahead, 1f, Config);
        Check(At(500) == StormWarning.None && At(150) == StormWarning.Behind && At(50) == StormWarning.Close && At(-1) == StormWarning.Inside, "they come in order as it closes in");
        Check(StormMath.Warning(-1, 0.1f, Config) == StormWarning.None, "and none for a storm that has all but gone");
        Check(StormMath.Rounded(43.2) == 50 && StormMath.Rounded(0.5) == 10, "distances are in whole tens, and never zero");
    }

    static void Sounds()
    {
        const int rate = 22050;
        var wind = StormSound.Wind(rate, 6);
        double Loudness(int from) => Math.Sqrt(wind.Skip(from).Take(rate).Average(v => (double)v * v));
        double step = 0;
        for (int i = 1; i < wind.Length; i++) step = Math.Max(step, Math.Abs(wind[i] - wind[i - 1]));
        Check(wind.All(v => Math.Abs(v) <= 0.901f) && wind.Max(v => Math.Abs(v)) > 0.89f, "the wind is loud enough and isn't clipped");
        Check(Math.Abs(wind[0] - wind[^1]) <= step, "it loops without a click");
        double[] loud = Enumerable.Range(0, 6).Select(s => Loudness(s * rate)).ToArray();
        Check(loud.Min() > 0.05 && loud.Max() < loud.Min() * 4, $"it rises and falls, but never dies away ({loud.Min():F2} to {loud.Max():F2})");
        Check(wind.SequenceEqual(StormSound.Wind(rate, 6)), "and is the same on every machine");

        bool range = true, tiles = true;
        float least = 1f, most = 0f, jump = 0f, seam = 0f;
        for (int y = 0; y < StormCloud.Size; y++)
        for (int x = 0; x < StormCloud.Size; x++)
        {
            float v = StormCloud.Thickness(x, y);
            range &= v >= 0.35f && v <= 1f;
            least = Math.Min(least, v);
            most = Math.Max(most, v);
            jump = Math.Max(jump, Math.Abs(v - StormCloud.Thickness(x + 1, y)));
            if (x == 0) seam = Math.Max(seam, Math.Abs(v - StormCloud.Thickness(StormCloud.Size - 1, y)));
            tiles &= Math.Abs(v - StormCloud.Thickness(x + StormCloud.Size, y + StormCloud.Size)) < 1e-6;
        }
        Check(range && tiles && seam <= jump + 1e-6 && most - least > 0.4f, "the cloud has thick and thin parts, and repeats without a seam");
    }
}
