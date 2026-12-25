// Rides for tests: something from SledMath with a rider on it, doing what Sled does with the sums. Used by RideTests and TrolleyTests.
using System;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;

/// <summary>On a map, or on an endless slope. The rider's keys or stick go the same way as in the game. The physics adds gravity after each step.</summary>
sealed class RideSim
{
    public const float G = 9.81f, Step = 0.02f, Width = 0.67f, Height = 1.04f, Saddle = 0.6f; // a trolley, about the size of the model

    public readonly RideKind Kind;
    readonly SledSpec spec;
    public RideWeight Weight;
    public TrolleyState State;
    public double X, Z, Yaw, VX, VZ;
    public float Load, Dt = Step, MaxLean, MaxShake, RopeX, RopeZ, Surface = 1f;
    public bool Icy;

    public RideSim(RideKind kind) { Kind = kind; spec = SledSpec.Of(kind); }

    public bool Over => Math.Abs(State.lean) > TrolleyMath.Lost;
    public float Speed => (float)Math.Sqrt(VX * VX + VZ * VZ);
    public double Travel => Math.Atan2(VX, VZ);
    public bool Sane => !double.IsNaN(X + Z + Yaw + VX + VZ + State.lean + State.leanRate + State.shake + State.swing + Weight.side + Weight.along + Weight.turning) && Speed < 40f;

    static readonly float[] Keys = { -1f, 0f, 1f };
    /// <summary>The nearest a keyboard has.</summary>
    public static float Key(float wanted) => Keys[wanted > 0.5f ? 2 : wanted < -0.5f ? 0 : 1];

    /// <summary>One step on ground that rises this much to the right on the map, and up it. The keys are as seen from the ride.</summary>
    public void Tick(double gx, double gz, float right, float forward)
    {
        double n = 1 + gx * gx + gz * gz, fx = Math.Sin(Yaw), fz = Math.Cos(Yaw), ax = -G * gx / n, az = -G * gz / n;
        float along = (float)(VX * fx + VZ * fz), across = (float)(VX * fz - VZ * fx), pullAlong = (float)(ax * fx + az * fz), pullAcross = (float)(ax * fz - az * fx), press = (float)(G / Math.Sqrt(n));
        WalkMath.Limit(ref right, ref forward);
        WeightMath.Shift(spec, ref Weight, right, forward, along, Dt);
        float turn = WeightMath.Turn(spec, ref Weight, Speed, (float)-Math.Atan2(across, along), pullAcross, pullAlong, press, (float)(RopeX * fz - RopeZ * fx), (float)(RopeX * fx + RopeZ * fz), Dt, Surface);
        if (Kind == RideKind.ShoppingCart)
            turn += TrolleyMath.Ride(spec, ref State, ref along, ref across, pullAlong, pullAcross, press, Weight, TrolleyMath.HalfTrack(Width), TrolleyMath.CentreHeight(spec.weight, Height, Saddle, 75f, Load), Dt, Surface);
        else SledMath.Slide(spec, ref along, ref across, pullAlong, pullAcross, press, Weight.Tuck, Weight.Brake, Dt, WeightMath.Grip(spec, Weight), surface: Surface);
        Move(along, across, ax, az, turn);
    }

    /// <summary>The same with nobody in it, for a trolley.</summary>
    public void Roll(double gx, double gz, float rolled)
    {
        double n = 1 + gx * gx + gz * gz, fx = Math.Sin(Yaw), fz = Math.Cos(Yaw), ax = -G * gx / n, az = -G * gz / n;
        float along = (float)(VX * fx + VZ * fz), across = (float)(VX * fz - VZ * fx);
        float turn = TrolleyMath.Roll(ref along, ref across, (float)(ax * fx + az * fz), (float)(ax * fz - az * fx), (float)(G / Math.Sqrt(n)), rolled, Dt, Surface);
        Move(along, across, ax, az, turn);
    }

    void Move(float along, float across, double ax, double az, float turn)
    {
        double fx = Math.Sin(Yaw), fz = Math.Cos(Yaw);
        VX = along * fx + across * fz + ax * Dt;
        VZ = along * fz - across * fx + az * Dt;
        Yaw += turn * Dt;
        X += VX * Dt;
        Z += VZ * Dt;
        MaxLean = Math.Max(MaxLean, Math.Abs(State.lean));
        MaxShake = Math.Max(MaxShake, State.shake);
    }

    /// <summary>One step on a real mountain.</summary>
    public void Tick(MountainLayout m, float right, float forward)
    {
        const double e = 0.5;
        Surface = SurfaceGrip.On(m.SurfaceAt(X, Z), 1f, Icy);
        Tick(m.HeightAt(X + e, Z) - m.HeightAt(X - e, Z), m.HeightAt(X, Z + e) - m.HeightAt(X, Z - e), right, forward);
    }
}
