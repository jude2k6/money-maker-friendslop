using Downhill.Animation;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Steps, jumps and landings of one player, from how their model moves on this machine, so nothing is sent. PlayerWalker
    /// adds it to itself. The model's WalkerMotion decides about jumps and landings, FootWatch about steps, and FootNoise
    /// what it all sounds like.
    /// </summary>
    [DefaultExecutionOrder(150)] // once the model has taken its step
    public class FootSounds : MonoBehaviour
    {
        const float Up = 0.9f, Radius = 0.25f, Deep = 0.5f; // the same ball that PlayerWalker feels for the ground with
        const float NearGround = 1f; // metres. Knocked down lower than this, it was the landing that did it

        readonly FootWatch watch = new FootWatch();
        PlayerWalker walker;
        int jumps, landings;
        bool wasLimp;

        void Awake() => walker = GetComponent<PlayerWalker>();
        void OnEnable() => StartAgain();

        void StartAgain()
        {
            watch.Reset();
            var motion = walker.model != null ? walker.model.Motion : null;
            if (motion != null) (jumps, landings) = (motion.Jumps, motion.Landings);
        }

        void LateUpdate()
        {
            var model = walker.model;
            if (model == null) return;
            bool fellOver = walker.Limp && !wasLimp;
            wasLimp = walker.Limp;
            // The model stops watching while they are limp, so this is still how they were falling when it began.
            if (fellOver && model.Motion.Airborne && model.Gap < NearGround) Land(model.Motion.FallSpeed);
            if (walker.Limp || walker.Riding) { StartAgain(); return; }

            WalkerMotion motion = model.Motion;
            bool jumped = motion.Jumps != jumps, landed = motion.Landings != landings && motion.LandedAt >= FootNoise.LeastLanding;
            (jumps, landings) = (motion.Jumps, motion.Landings);
            bool stepped = watch.Tick(Time.deltaTime, motion.Phase, motion.Pace, motion.Airborne, landed);

            float kg = walker.HeldKg;
            if (landed) Land(motion.LandedAt);
            if (jumped) SoundStage.Play(SoundId.JumpScuff, transform, FootNoise.StepLoudness(5f, kg), FootNoise.StepFar, FootNoise.Pitch(kg));
            if (stepped || landed) Step(FootNoise.StepLoudness(landed ? 7f : motion.Pace, kg), kg);
        }

        void Land(float speed)
        {
            if (speed < FootNoise.LeastLanding) return;
            SoundStage.Play(SoundId.LandThud, transform, FootNoise.LandLoudness(speed, walker.HeldKg), FootNoise.LandFar, FootNoise.Pitch(walker.HeldKg));
        }

        void Step(float loudness, float kg)
        {
            if (!Physics.SphereCast(transform.position + Vector3.up * Up, Radius, Vector3.down, out var ground, Up - Radius + Deep, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore)) return;
            Surface? surface = CarController.SurfaceUnder?.Invoke(ground);
            // On the mountain, anything that isn't its terrain is a rock, a ramp or a building.
            bool hard = ground.rigidbody != null || surface != null && !(ground.collider is TerrainCollider);
            SoundStage.Play(FootNoise.Step(surface, hard, CarController.Icy), transform, loudness, FootNoise.StepFar, FootNoise.Pitch(kg));
        }
    }
}
