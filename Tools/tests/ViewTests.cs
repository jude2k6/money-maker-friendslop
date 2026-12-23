// Tests for the first person view (Assets/Scripts/CameraRig/ViewMath.cs), and for what can be seen from each car's seats.
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.EditorTools.Checks;
using Downhill.OnFoot;
using Downhill.Rules.Garage;

static class ViewTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b, float by = 1e-3f) => Math.Abs(a - b) < by;

    public static int Run()
    {
        Console.WriteLine("First person");
        Check(ViewMath.SeatYaw(0f, 30f) == 30f && ViewMath.SeatYaw(100f, 200f) == 120f && ViewMath.SeatYaw(-100f, -500f) == -120f, "a flick of the mouse doesn't come out of the other side");
        Check(Near(ViewMath.SeatYaw(350f, 0f), -10f) && Near(ViewMath.SeatYaw(-725f, 0f), -5f), "a compass direction becomes one from straight ahead");
        Check(ViewMath.SeatPitch(90f) < 90f && ViewMath.FootPitch(-200f) > -90f && ViewMath.FootPitch(200f) < 90f, "nobody looks past straight up or down");
        Check(ViewMath.OverLoad(0f) == 0f && Near(ViewMath.EyesAboveFeet + ViewMath.OverLoad(1.4f), 1.52f) && ViewMath.OverLoad(9f) < 1f, "the view rises to see over a tall load, within reason");
        Check(ViewMath.FieldsOfView[ViewMath.NearestField(ViewMath.UsualFieldOfView)] == ViewMath.UsualFieldOfView && ViewMath.NearestField(-5) == 0 && ViewMath.NearestField(999) == ViewMath.FieldsOfView.Length - 1, "a saved field of view is always one there is");
        bool faces = true;
        for (float yaw = -720f; yaw <= 720f; yaw += 0.7f)
            faces &= WalkMath.PackFacing(yaw) > 0 && WalkMath.TryFacing(WalkMath.PackFacing(yaw), out float back) && Math.Abs(ViewMath.Wrap(back - yaw)) <= 1.01f;
        Check(faces, "which way they face fits in a byte");
        Check(!WalkMath.TryFacing(0, out _) && !WalkMath.TryFacing(181, out _) && !WalkMath.TryFacing(255, out _), "and no facing, or a broken one, is left alone");
        Steady();
        Seats();
        return failures;
    }

    static void Steady()
    {
        const float dt = 1 / 60f;
        var eyes = new SteadyHeight();
        float low = 9f, high = -9f;
        for (int i = 0; i < 600; i++)
        {
            float at = eyes.Tick(0.02f * (float)Math.Sin(i * dt * 2 * Math.PI * 12), 0.04f, dt);
            if (i > 120) (low, high) = (Math.Min(low, at), Math.Max(high, at));
        }
        Check(high - low < 0.02f, $"a 40 mm shake at 12 Hz is felt as {(high - low) * 1000:0} mm");
        eyes.Reset();
        float gap = 0f, most = 0f;
        for (int i = 0; i < 300; i++) { gap = Math.Abs(eyes.Tick(-8f * i * dt, 0.04f, dt) + 8f * i * dt); most = Math.Max(most, gap); }
        Check(gap < 0.002f && most <= 0.0401f, "going downhill at speed doesn't leave the eyes behind");
        Check(eyes.Tick(500f, 0.04f, dt) == 500f, "a teleport is followed at once");
        Check(eyes.Tick(500f, 0.04f, 0f) == 500f, "and a paused game is harmless");
    }

    static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../Assets/Art/Models/Vehicles");

    static void Seats()
    {
        foreach (var body in Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody>().Select(BodyShape.Of).Prepend(BodyShape.Own))
        {
            var file = FbxFile.Read(File.ReadAllBytes(Path.Combine(Folder(), body.model + ".fbx")));
            var seat = file.Find("DriverSeat");
            foreach (int side in body.passengerSeat ? new[] { 1, -1 } : new[] { 1 })
            {
                double[] eye = { seat.x * side, seat.y + ViewMath.EyesAboveHips + body.eyeLift, seat.z + ViewMath.EyesAhead };
                string who = $"{body.model}'s {(side > 0 ? "driver" : "passenger")}";
                string blocked = "";
                for (int down = -8; down <= 5; down++)
                {
                    double angle = down * Math.PI / 180;
                    double[] way = { 0, -Math.Sin(angle), Math.Cos(angle) };
                    foreach (var part in file.parts.Where(p => p.name != "Windshield" && !p.name.StartsWith("Wiper")))
                        if (Hits(part, eye, way)) blocked += $" {part.name} at {down}";
                }
                Check(blocked == "", $"{who} sees the road and the sky ahead{blocked}");
                Check(Hits(file.Find("Windshield"), eye, new double[] { 0, 0, 1 }), $"{who} looks out through the windscreen");
            }
        }
    }

    /// <summary>Whether a line from here meets a part's mesh, from either side.</summary>
    static bool Hits(FbxFile.Part part, double[] from, double[] way)
    {
        double[] Corner(int i) => new[] { part.vertices[part.triangles[i] * 3], part.vertices[part.triangles[i] * 3 + 1], part.vertices[part.triangles[i] * 3 + 2] };
        for (int i = 0; i < part.triangles.Length; i += 3)
        {
            double[] a = Corner(i), ab = Less(Corner(i + 1), a), ac = Less(Corner(i + 2), a), p = Cross(way, ac), t = Less(from, a), q = Cross(t, ab);
            double det = Dot(ab, p);
            if (Math.Abs(det) < 1e-12) continue;
            double u = Dot(t, p) / det, v = Dot(way, q) / det;
            if (u >= 0 && v >= 0 && u + v <= 1 && Dot(ac, q) / det > 0) return true;
        }
        return false;
    }

    static double[] Less(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    static double[] Cross(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}
