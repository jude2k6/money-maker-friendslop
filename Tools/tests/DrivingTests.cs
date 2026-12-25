// Tests for flipping (Cars/FlipRules.cs), the handbrake (Cars/HandbrakeMath.cs), steering with keys (KeyRamp in
// Controls/DriveMath.cs), the driving camera (CameraRig/ViewMath.cs) and the dashboard (Menus/DamageWords.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Menus;
using Downhill.Rules;
using Downhill.Settings;

static class DrivingTests
{
    const float Dt = 0.02f, Frame = 1 / 60f;
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b, float by = 1e-3f) => Math.Abs(a - b) < by;

    public static int Run()
    {
        failures = 0;
        Flipping();
        Handbrake();
        Stopping();
        Keys();
        Camera();
        Jumps();
        Dashboard();
        return failures;
    }

    static void Flipping()
    {
        Console.WriteLine("Flipping upright");
        FlipRules On(int wheels, float seconds)
        {
            var f = new FlipRules();
            for (float t = 0f; t < seconds; t += Dt) f.Tick(wheels, Dt);
            return f;
        }
        Check(On(4, 10f).Ask(1f, 0f) == FlipAnswer.NotTipped && On(3, 10f).Ask(0.6f, 0f) == FlipAnswer.NotTipped, "not a car that stands on its wheels");
        Check(On(0, 0.1f).Ask(-1f, 0f) == FlipAnswer.Ok && On(4, 9f).Ask(0.49f, 0f) == FlipAnswer.Ok, "one on its roof or side, at once");
        Check(On(2, 1.5f).Ask(0.9f, 0f) == FlipAnswer.NotTipped && On(2, 2.1f).Ask(0.9f, 0f) == FlipAnswer.Ok, "and one hung up on two wheels, after a while");
        Check(On(0, 9f).Ask(-1f, 3f) == FlipAnswer.TooFast && On(0, 9f).Ask(-1f, 2.9f) == FlipAnswer.Ok, "never at speed, so it can't cancel a crash");
        Check(On(0, 9f).Ask(-1f, float.NaN) == FlipAnswer.TooFast, "or at a broken speed");

        var car = On(0, 3f);
        car.Flipped();
        Check(car.Ask(-1f, 0f) == FlipAnswer.TooSoon && Near(car.Wait, 5f), "not again right away");
        for (int i = 0; i < 245; i++) car.Tick(0, Dt);
        bool early = car.Ask(-1f, 0f) == FlipAnswer.TooSoon;
        for (int i = 0; i < 10; i++) car.Tick(0, Dt);
        Check(early && car.Ask(-1f, 0f) == FlipAnswer.Ok, "but again after five seconds, so nobody stays on their roof");

        // Pressing it all the time on a slope, with the car upright.
        int flips = 0;
        var masher = new FlipRules();
        for (int i = 0; i < 3000; i++)
        {
            masher.Tick(4, Dt);
            if (masher.Ask(0.8f, 0f) == FlipAnswer.Ok) { flips++; masher.Flipped(); }
        }
        Check(flips == 0 && masher.Wait == 0f, "mashing it doesn't climb anything, and a refusal starts no wait");
    }

    /// <summary>
    /// A car pointing straight down a slope with its handbrake on, for 20 seconds, pulled further down by a rope. Gives
    /// its speed and how far it went in the last half.
    /// </summary>
    static (float speed, float moved) Held(float degrees, float kg, float rope = 0f, float from = 0f, Func<float, float> pull = null)
    {
        const float brakes = 14000f, most = brakes * HandbrakeMath.RearShare;
        float v = from, crept = 0f, moved = 0f;
        float weight = kg * 9.81f * (float)Math.Sin(degrees * Math.PI / 180);
        for (int i = 0; i < 1000; i++)
        {
            bool holding = Math.Abs(v) < HandbrakeMath.HoldsBelow;
            crept = holding ? HandbrakeMath.Creep(crept, v, most * 2f, Dt) : 0f;
            float push = holding ? (weight + HandbrakeMath.PullBack * crept) / 2f : 0f;
            float force = weight + rope + (pull?.Invoke(i * Dt) ?? 0f) + 2f * HandbrakeMath.Hold(v, most, push, most);
            v += force / kg * Dt;
            if (i >= 500) moved += v * Dt;
        }
        return (v, moved);
    }

    static void Handbrake()
    {
        Console.WriteLine("Handbrake");
        bool Stands((float speed, float moved) car) => Math.Abs(car.speed) < 0.005f && Math.Abs(car.moved) < 0.02f;
        Check(Stands(Held(0f, 1200f)) && Stands(Held(20f, 1200f)) && Stands(Held(35f, 1200f)), "holds an empty car still on a slope of up to 35 degrees");
        Check(Stands(Held(25f, 1600f)), "and one with 400 kg on it at 25");
        Check(Held(45f, 1200f).speed > 1f, "but not on a cliff");
        Check(Stands(Held(20f, 1200f, from: 5f)), "and stops a slow one there first");
        Check(Stands(Held(15f, 1200f, rope: 3000f)), "a rope with a car hanging on it doesn't drag it along");
        Check(Held(15f, 1200f, rope: 9000f).speed > 1f, "a car pulling as hard as it can does");
        Check(Stands(Held(15f, 1200f, pull: t => t < 5f ? 3500f * (float)Math.Abs(Math.Sin(t * 9f)) : 0f)), "jerks on the rope don't set it rocking");
        Check(HandbrakeMath.Hold(float.NaN, 1f, 0f, 1f) == 0f && HandbrakeMath.Creep(0f, float.NaN, 1f, Dt) == 0f, "broken numbers do nothing");
    }

    static void Stopping()
    {
        Console.WriteLine("Stopping and staying there");
        var s = new StopHold();
        void Do(float throttle, float speed, bool handbrake = false, bool free = false) => s.Tick(throttle, handbrake, speed, Math.Abs(speed), free);
        Do(-1f, 10f);
        bool early = s.On;
        Do(-1f, 0.5f);
        Check(!early && s.On && s.Braking, "braking to a stop holds the car");
        for (int i = 0; i < 100; i++) Do(-1f, 0f);
        Check(s.On && s.Braking, "and holding the pedal doesn't back up");
        Do(0f, 0f);
        Check(s.On && !s.Braking, "it stays with the pedal let go");
        Do(-1f, 0f);
        Check(!s.On && !s.Braking, "pressing it again reverses");
        Do(-1f, -4f);
        Check(!s.On && !s.Braking, "and goes on reversing");
        Do(0f, 0f, handbrake: true);
        Do(0f, 0f);
        Check(s.On, "so does a stop on the handbrake");
        Do(0.02f, 0f);
        bool resting = s.On;
        Do(0.5f, 0f);
        Check(resting && !s.On, "until the gas, but a resting trigger isn't gas");
        Do(1f, 0.2f, handbrake: true);
        Check(!s.On, "gas and handbrake together don't hold it");
        Do(0f, 0f);
        Check(!s.On, "coasting to a stop doesn't either");
        Do(0f, 12f, handbrake: true);
        Do(0f, 12f);
        Check(!s.On, "nor a handbrake turn");
        Do(-1f, 5f, free: true);
        Do(-1f, 0f, free: true);
        Check(!s.On && s.Braking, "nor braking in the air or on a rope, though it doesn't reverse there");
        s = new StopHold { On = true };
        Do(0f, 0f);
        Check(s.On, "a car just put down waits");
        Do(-1f, 0.2f);
        Do(-1f, 3f);
        Check(s.Braking, "the pedal brakes once the car rolls forwards, whenever it was pressed");
        Do(float.NaN, float.NaN);
        Check(!s.On && !s.Braking, "broken numbers do nothing");
    }

    static void Keys()
    {
        Console.WriteLine("Driving with keys");
        // Seconds until the wheel is where the key puts it.
        float Time(float from, float to, float speed)
        {
            var r = new KeyRamp();
            if (from != 0f) for (int i = 0; i < 100; i++) r.Tick(from, true, 0f, false, 0f, 0.01f);
            for (int i = 1; i < 1000; i++)
            {
                r.Tick(to, to != 0f, 0f, false, speed, 0.001f);
                if (r.Steer == to) return i * 0.001f;
            }
            return -1f;
        }
        Check(Near(Time(0f, 1f, 0f), 0.2f, 0.003f) && Near(Time(0f, -1f, 0f), 0.2f, 0.003f), "to full lock in a fifth of a second when slow");
        Check(Near(Time(0f, 1f, 25f), 1f / 3.5f, 0.003f) && Near(Time(0f, 1f, -25f), 1f / 3.5f, 0.003f), "and slower at speed");
        Check(Near(Time(1f, 0f, 25f), 0.125f, 0.003f), "letting go springs back faster at any speed");
        Check(Near(Time(-1f, 1f, 0f), 0.325f, 0.005f), "from one side to the other goes back first");

        var ramp = new KeyRamp();
        ramp.Tick(0.7f, false, 0.4f, false, 20f, Frame);
        Check(ramp.Steer == 0.7f && ramp.Throttle == 0.4f && !ramp.ByKeys, "a stick and a trigger pass straight through");
        ramp.Tick(0f, false, 0f, false, 20f, Frame);
        Check(ramp.Steer == 0f, "and so does letting go of them");
        ramp.Tick(1f, true, 1f, true, 0f, 0.05f);
        Check(ramp.ByKeys && Near(ramp.Throttle, 1f / 3f), "the accelerator key eases in");
        ramp.Tick(1f, true, 1f, true, 0f, 0.2f);
        bool full = ramp.Throttle == 1f;
        ramp.Tick(1f, true, 0f, false, 0f, Frame);
        Check(full && ramp.Throttle == 0f, "and lets go at once");
        ramp.Tick(0f, true, -1f, true, 20f, Frame);
        Check(ramp.Throttle == -1f, "the brake key is instant");
        ramp.Reset();
        ramp.Tick(0f, false, 1f, true, -5f, Frame);
        Check(ramp.Throttle == 1f, "and so is the accelerator when it is the brake, rolling backwards");
        ramp.Tick(1f, true, 0f, false, 0f, 0.1f);
        ramp.Reset();
        Check(ramp.Steer == 0f && !ramp.ByKeys, "a menu puts it all back");
    }

    static void Camera()
    {
        Console.WriteLine("Driving camera");
        const float usual = 17.4f;
        Check(ViewMath.Elevate(usual, 0f) == usual && ViewMath.Elevate(85f, 0f) == 85f, "left alone it is where it always was, even over a falling car");
        Check(Near(ViewMath.Elevate(usual, 10f), 27.4f) && ViewMath.Elevate(usual, 90f) == 50f && ViewMath.Elevate(usual, -90f) == -10f, "it can be looked round from -10 to 50 degrees");
        Check(ViewMath.Elevate(85f, 5f) == 85f && ViewMath.Elevate(-40f, -5f) == -40f, "and looking round never makes it jump");
        Check(Near(usual + ViewMath.ChaseTip(500f, usual), 50f) && Near(usual + ViewMath.ChaseTip(-500f, usual), -10f), "pushing on past the end doesn't have to be undone");
        Check(ViewMath.Widening(0f) == 0f && ViewMath.Widening(8f) == 0f && ViewMath.Widening(30f) == 8f && ViewMath.Widening(99f) == 8f && ViewMath.Widening(float.NaN) == 0f, "speed widens the view by up to 8 degrees");

        const float wanted = 8f;
        var room = new CameraRoom();
        Check(room.Tick(wanted, wanted, Frame) == wanted && room.Tick(9f, 9f, Frame) == 9f && !room.Blocked, "with nothing in the way it only follows");
        float at = room.Tick(wanted, 3f, Frame);
        Check(at > 5f, "a wall doesn't make it jump");
        for (int i = 0; i < 12; i++) at = room.Tick(wanted, 3f, Frame);
        Check(at < 3.3f && at >= 3f, $"but brings it in within a fifth of a second (to {at:0.0} m of 3)");
        for (int i = 0; i < 15; i++) at = room.Tick(wanted, wanted, Frame);
        float waited = at;
        for (int i = 0; i < 30; i++) at = room.Tick(wanted, wanted, Frame);
        Check(waited < 3.3f && at > 4.5f && at < 7f, "and it goes out again after a moment, slowly");
        for (int i = 0; i < 90; i++) at = room.Tick(wanted, wanted, Frame);
        Check(at == wanted && !room.Blocked, "all the way");
        room.Reset();
        Check(room.Tick(wanted, 3f, Frame) == 3f, "put next to a wall it starts in front of it");

        // Trees passing every quarter of a second, each in the way for two frames.
        room.Reset();
        var path = new List<float>();
        for (int i = 0; i < 600; i++) path.Add(room.Tick(wanted, i % 15 < 2 ? 4f : wanted, Frame));
        int turns = 0;
        for (int i = 302; i < path.Count; i++) if ((path[i] - path[i - 1]) * (path[i - 1] - path[i - 2]) < -1e-6f) turns++;
        float swing = path.Skip(300).Max() - path.Skip(300).Min();
        Check(turns == 0 && swing < 0.05f, $"a row of trees doesn't make it pump ({turns} turns, {swing * 100:0} cm)");
        Check(Near(ViewMath.Ease(0f, 1f, 10f, 1f, 99f), 1f) && ViewMath.Ease(0f, 1f, 10f, 1f, 0.05f) > 1f - ViewMath.Ease(1f, 0f, 10f, 1f, 0.05f), "raised quickly and lowered slowly");
    }

    static void Jumps()
    {
        Console.WriteLine("Being put somewhere else");
        // Frames at a steady speed, and how many of them were taken for a jump.
        int Drive(JumpWatch w, float speed, float seconds, float dt)
        {
            int n = 0;
            for (float t = 0f; t < seconds; t += dt) if (w.Tick(speed * dt, dt)) n++;
            return n;
        }
        foreach (float fps in new[] { 20f, 60f, 240f })
        {
            float dt = 1f / fps;
            var w = new JumpWatch();
            Drive(w, 0f, 3f, dt);
            bool rescued = w.Tick(6f, dt);
            Drive(w, 1.9f, 3f, dt);
            Check(rescued && w.Tick(7f, dt) && !w.Tick(0f, dt), $"a rescue of 6 or 7 m cuts, once, at {fps} frames a second");
            Check(!w.Tick(2f, dt), "a shove of 2 m doesn't");

            w.Reset();
            int cuts = Drive(w, 48f, 3f, dt); // the fastest a car goes, from nothing in one frame
            for (float v = 0f; v < 60f; v += 9.81f * dt) if (w.Tick(v * dt, dt)) cuts++;
            Check(cuts == 0, "nor does full speed or a long fall");

            // Nothing arrives for a while, and then the car is where it should be by now, or catches up over some frames.
            foreach (float lost in new[] { 0.1f, 0.4f, 0.9f })
            {
                w.Reset();
                cuts = Drive(w, 30f, 2f, dt) + Drive(w, 0f, lost, dt);
                if (w.Tick(30f * (lost + dt), dt)) cuts++;
                cuts += Drive(w, 30f, 1f, dt) + Drive(w, 0f, lost, dt);
                for (float left = 30f * lost; left > 0f; left -= 90f * dt) if (w.Tick(Math.Min(left, 90f * dt), dt)) cuts++;
                Check(cuts == 0, $"nor does catching up after {lost} s of silence");
            }
            w.Reset();
            Drive(w, 30f, 2f, dt);
            Check(!w.Tick(30f * 0.8f, 0.8f), "nor does a slow frame");
            Drive(w, 30f, 2f, dt);
            Drive(w, 0f, 3f, dt);
            Check(w.Tick(8f, dt), "a car that has come to a stop can be rescued again");
            Drive(w, 60f, 2f, dt);
            Check(w.Tick(51f, 1f), "and 50 m is always a jump");
        }
    }

    static void Dashboard()
    {
        Console.WriteLine("Dashboard");
        string Say(Action<CarDamageState> hurt, CarPanels held = CarPanels.None)
        {
            var d = new CarDamageState();
            hurt(d);
            return string.Join("|", DamageWords.Of(d, held));
        }
        Check(Say(d => { }) == "" && Say(d => d.axleBend = 0.03f) == "", "nothing to say about a sound car");
        Check(Say(d => d.axleBend = -0.3f) == "Axle bent: pulls left" && Say(d => d.axleBend = 0.9f) == "Axle badly bent: pulls hard right", "which way a bent axle pulls");
        Check(Say(d => d.steeringJam = 0.4f) == "Steering stiff: turns right badly" && Say(d => d.steeringJam = -1f) == "Steering jammed: hardly turns left", "which way it won't turn");
        Check(Say(d => d.brakeFade = 0.3f) == "Brakes weak", "weak brakes");
        Check(Say(d => d.wheelLoose[0] = 0.3f) == "Front left wheel loose" && Say(d => d.wheelLoose[3] = 1f) == "Rear right wheel about to come off", "loose wheels");
        Check(Say(d => { d.wheelLoose[1] = 1f; d.wheelDetached[1] = true; }) == "Front right wheel gone", "a lost wheel isn't loose as well");
        Check(Say(d => d.loosePanels = CarPanels.LeftDoor) == "Left door open: catches on trees" && Say(d => d.loosePanels = CarPanels.LeftDoor, CarPanels.LeftDoor) == "", "a loose door, unless a roll cage holds it shut");
        Check(Say(d => d.loosePanels = d.tornPanels = CarPanels.RightDoor) == "Right door gone", "a door torn off doesn't catch on anything");
        Check(Say(d => d.loosePanels = CarPanels.FrontBumper | CarPanels.Boot) == "", "not what makes no difference");

        void Everything(CarDamageState d)
        {
            d.axleBend = d.steeringJam = d.brakeFade = d.windshield = 1f;
            d.wheelLoose = new[] { 1f, 1f, 1f, 1f };
            d.wheelDetached[2] = true;
            d.loosePanels = CarPanels.All;
        }
        var all = Say(Everything).Split('|');
        Check(all.Length == DamageWords.MostLines && all[0] == "Rear left wheel gone" && all.Last() == "and 5 more", "a wreck gets the worst first and the rest counted: " + string.Join(", ", all));

        // The junk car: 1200 kg with its balance in the middle, wheels 0.8 m out and 1.3 m ahead and behind.
        string Load(params Weight[] on) => DamageWords.Load(LoadBalance.Combine(new LoadBalance { mass = 1200f, y = 0.15f }, on), 0f, 0f, 0.8f, 1.3f, -1.3f);
        Check(Load() == null && Load(new Weight(75f, 0.4f, 0.8f, 0f)) == null, "an empty car or one passenger isn't worth a mention");
        Check(Load(new Weight(300f, -0.8f, 0.8f, 0f)) == "Heavy on the left" && Load(new Weight(300f, 0.8f, 0.8f, 0f)) == "Heavy on the right", "a load on one side is");
        Check(Load(new Weight(250f, 0f, 1.4f, -1.7f)) == "Heavy at the back" && Load(new Weight(300f, 0f, 1.1f, 1.5f)) == "Heavy at the front", "and a piano in the boot, or something on the bonnet");
        Check(Load(new Weight(300f, -0.8f, 1f, 0f), new Weight(300f, 0.8f, 1f, 0f)) == null, "loads that balance each other aren't");
        Check(DamageWords.Load(new LoadBalance { mass = 1200f }, 0f, 0f, 0.8f, 1.3f, -2f) == null, "an empty long car isn't front-heavy, whatever its axles");
        Check(DamageWords.Load(default, 0f, 0f, 0f, 0f, 0f) == null, "no wheels, no words");

        Check(SettingsRules.SpeedNumber(10f, false) == "36" && SettingsRules.SpeedNumber(-10f, true) == "22" && SettingsRules.SpeedNumber(float.NaN, false) == "0", "speed in km/h or mph");
        var tags = new TagConfig();
        Check(TagRules.OwnCar(14f, tags) == null && TagRules.OwnCar(120f, tags) == "Your car  120 m", "a player on foot is shown the way to their car");
    }
}
