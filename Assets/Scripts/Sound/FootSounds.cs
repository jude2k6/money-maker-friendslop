using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Steps, jumps and landings of one player, from how their body moves on this machine, so nothing is sent. PlayerWalker
    /// adds it to itself. FootWatch decides what happened, and FootNoise what that sounds like.
    /// </summary>
    [DefaultExecutionOrder(150)] // once the model has taken its step
    public class FootSounds : MonoBehaviour
    {
        const float Up = 0.9f, Radius = 0.25f, Deep = 4f; // the same ball that PlayerWalker feels for the ground with, but further down

        readonly FootWatch watch = new FootWatch();
        PlayerWalker walker;

        void Awake() => walker = GetComponent<PlayerWalker>();
        void OnEnable() => watch.Reset();

        void LateUpdate()
        {
            if (walker.Riding) { watch.Reset(); return; }
            if (walker.Limp)
            {
                var fall = watch.GoLimp();
                if (fall.landed) Land(fall.landedAt);
                return;
            }
            Vector3 feet = transform.position;
            bool hit = Physics.SphereCast(feet + Vector3.up * Up, Radius, Vector3.down, out var ground, Up - Radius + Deep, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            float gap = hit ? ground.distance - (Up - Radius) : float.PositiveInfinity, kg = walker.HeldKg;
            var model = walker.model;
            var news = watch.Tick(Time.deltaTime, feet.x, feet.y, feet.z, gap, hit && ground.rigidbody != null, model != null ? model.Phase : 0f, model != null ? model.Pace : 0f);

            if (news.landed) Land(news.landedAt);
            if (news.jumped) SoundStage.Play(SoundId.JumpScuff, transform, FootNoise.StepLoudness(5f, kg), FootNoise.StepFar, FootNoise.Pitch(kg));
            if (news.stepped || news.landed) Step(ground, FootNoise.StepLoudness(news.landed ? 7f : model.Pace, kg), kg);
        }

        void Land(float speed) =>
            SoundStage.Play(SoundId.LandThud, transform, FootNoise.LandLoudness(speed, walker.HeldKg), FootNoise.LandFar, FootNoise.Pitch(walker.HeldKg));

        void Step(in RaycastHit ground, float loudness, float kg)
        {
            Surface? surface = CarController.SurfaceUnder?.Invoke(ground);
            // On the mountain, anything that isn't its terrain is a rock, a ramp or a building.
            bool hard = ground.rigidbody != null || surface != null && !(ground.collider is TerrainCollider);
            SoundStage.Play(FootNoise.Step(surface, hard, CarController.Icy), transform, loudness, FootNoise.StepFar, FootNoise.Pitch(kg));
        }
    }
}
