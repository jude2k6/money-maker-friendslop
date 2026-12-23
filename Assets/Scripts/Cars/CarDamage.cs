using System;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Turns hard impacts into handling damage, depending on where the car was hit.
    /// Front corner hits bend the axle and can jam steering, rear hits fade the brakes,
    /// and any hit near a wheel loosens it. A hit on a fully loose wheel knocks it off, one on a loose door tears
    /// that off, and a hard one can break off a mod. Hits on the nose or roof smash the windshield.
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(Windshield), typeof(LoosePanels))]
    public class CarDamage : MonoBehaviour
    {
        [Tooltip("Change in the car's speed from one hit, m/s, below which nothing breaks.")]
        public float minImpact = 4f;
        [Tooltip("Change in speed, m/s, that counts as the worst possible hit.")]
        public float maxImpact = 16f;
        public float hitCooldown = 0.25f;

        [Header("Hooks for mods")]
        [Tooltip("Stripped interior raises this; a roll cage lowers it.")]
        public float damageMultiplier = 1f;
        [Tooltip("Reinforced axles raise this. 1 is stock, 3 is much harder to bend.")]
        public float axleResistance = 1f;

        public event Action<float> Damaged;
        /// <summary>Every noticeable hit, damaging or not, as the change in speed in m/s. For rumble and sound.</summary>
        public event Action<float> Impact;

        CarController car;
        CarFitter fitter;
        CarAnimator animator;
        float lastHitTime = -10f;

        void Awake()
        {
            car = GetComponent<CarController>();
            fitter = GetComponent<CarFitter>();
            animator = GetComponent<CarAnimator>();
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!car.Simulate) return; // only the machine simulating the car decides damage
            if (Time.time - lastHitTime < hitCooldown) return;
            if (collision.contactCount == 0) return;

            float deltaV = collision.impulse.magnitude / car.Body.mass;
            if (deltaV > 1f) Impact?.Invoke(deltaV);
            if (deltaV < minImpact) return;
            lastHitTime = Time.time;

            float severity = Mathf.Clamp01((deltaV - minImpact) / (maxImpact - minImpact)) * damageMultiplier;
            ApplyHit(collision.GetContact(0).point, severity);
        }

        /// <summary>Apply a hit at a world point. Severity 0..1 (more if mods amplify damage).</summary>
        public void ApplyHit(Vector3 worldPoint, float severity)
        {
            if (severity <= 0f) return;
            var d = car.damage;
            d.EnsureArrays();

            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (fitter != null) local.z = fitter.Body.ToStock(local.z); // which part of the car it is, however long the car
            float side = local.x < 0f ? -1f : 1f;
            bool front = local.z > 0f;
            int wheel = (front ? 0 : 2) + (side < 0f ? 0 : 1);

            if (!d.wheelDetached[wheel])
            {
                if (d.wheelLoose[wheel] >= 1f && severity > 0.15f) car.DetachWheel(wheel);
                else d.wheelLoose[wheel] = Mathf.Clamp01(d.wheelLoose[wheel] + severity * 0.7f);
            }

            float bend = severity / Mathf.Max(0.1f, axleResistance);
            if (front)
            {
                d.axleBend = Mathf.Clamp(d.axleBend + side * bend * 0.5f, -1f, 1f);
                if (severity > 0.4f) d.steeringJam = Mathf.Clamp(d.steeringJam + side * severity * 0.5f, -1f, 1f);
            }
            else
            {
                d.axleBend = Mathf.Clamp(d.axleBend + side * bend * 0.25f, -1f, 1f);
                d.brakeFade = Mathf.Clamp01(d.brakeFade + severity * 0.3f);
            }

            var torn = CarPanelHits.TornOff(local.x, local.z, severity, d.loosePanels);
            if (animator != null) torn &= ~animator.HeldShut;
            TearOff(torn);
            d.loosePanels |= CarPanelHits.Sprung(local.x, local.z, severity) & CarBody.ShapeOf(this).panels;
            d.windshield = Mathf.Clamp01(d.windshield + CarPanelHits.Windshield(local.y, local.z, severity));
            if (fitter != null && CarFitter.Config.BrokenOff(fitter.Build, local.y, local.z, severity) is ModKind mod) fitter.BreakOff(mod);

            Damaged?.Invoke(severity);
        }

        /// <summary>Tears doors right off, and throws a copy of each. Network clients call it too, for doors the host says have just gone.</summary>
        public void TearOff(CarPanels doors)
        {
            var d = car.damage;
            doors &= CarPanels.Doors & ~d.tornPanels & CarBody.ShapeOf(this).panels;
            if (doors == CarPanels.None) return;
            d.tornPanels |= doors;
            d.loosePanels |= doors;
            if (animator != null) animator.Throw(doors);
        }

        public void RepairAll() => car.damage.Repair();
    }
}
