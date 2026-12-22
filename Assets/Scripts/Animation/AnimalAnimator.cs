using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>Walks, gallops, grazes and panics the Goat, Cow and Pig, which share one skeleton. Only for looks.</summary>
    public class AnimalAnimator : MonoBehaviour
    {
        static readonly string[] LegNames = { "FL", "FR", "RL", "RR" };

        [Tooltip("Walk on the spot at this speed, m/s. Below 0 it follows how the object really moves.")]
        public float fixedSpeed = -1f;
        [Tooltip("How far the neck goes down to graze: 1 is the joint's limit.")]
        [Range(0f, 1f)] public float grazeReach = 0.85f;

        /// <summary>Head up, mouth open, ears everywhere.</summary>
        public bool Panicking { get; set; }
        /// <summary>Set false to stop it grazing when it stands still.</summary>
        public bool Hungry { get; set; } = true;

        ModelJoint neck, head, jaw, earL, earR, tail, bell;
        readonly ModelJoint[] legs = new ModelJoint[4], shins = new ModelJoint[4];
        Vector3 lastPosition;
        float legLength = 0.6f, phase, speed, graze, panic, clock;

        void Awake()
        {
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
            {
                switch (joint.name)
                {
                    case "Neck": neck = joint; break;
                    case "Head": head = joint; break;
                    case "Jaw": jaw = joint; break;
                    case "Ear_L": earL = joint; break;
                    case "Ear_R": earR = joint; break;
                    case "Tail": tail = joint; break;
                    case "Bell": bell = joint; break;
                }
                for (int i = 0; i < 4; i++)
                {
                    if (joint.name == "Leg_" + LegNames[i]) legs[i] = joint;
                    if (joint.name == "Shin_" + LegNames[i]) shins[i] = joint;
                }
            }
            if (legs[0] != null) legLength = Mathf.Max(0.1f, transform.InverseTransformPoint(legs[0].transform.position).y);
            clock = Random.value * 50f;
        }

        void OnEnable() => lastPosition = transform.position;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            clock += dt;
            float now = fixedSpeed >= 0f ? fixedSpeed : Vector3.ProjectOnPlane(transform.position - lastPosition, transform.up).magnitude / dt;
            lastPosition = transform.position;
            if (now < 20f) speed = Mathf.Lerp(speed, now, 1f - Mathf.Exp(-8f * dt));

            // Grazes for a while, then looks up to chew.
            bool eating = Hungry && !Panicking && speed < 0.1f && Mathf.Repeat(clock, 14f) < 9f;
            graze = Mathf.MoveTowards(graze, eating ? 1f : 0f, dt * 0.9f);
            panic = Mathf.MoveTowards(panic, Panicking ? 1f : 0f, dt * 5f);
            float nose = Mathf.SmoothStep(0f, 1f, graze), wave = Mathf.Sin(clock * 13f);

            float swing = Mathf.Lerp(10f, 38f, speed / 5f), gallop = Mathf.InverseLerp(3f, 5f, speed);
            phase = Mathf.Repeat(phase + AnimalGait.StepRate(speed, legLength, swing) * dt, 1f);
            float moving = Mathf.InverseLerp(0.05f, 0.4f, speed);
            for (int i = 0; i < 4; i++)
            {
                AnimalGait.Leg(i, phase, swing, gallop, out float hip, out float shin);
                Set(legs[i], 0, hip * moving);
                Set(shins[i], 0, shin * moving);
            }

            float nod = Mathf.Sin(phase * 4f * Mathf.PI) * 4f * moving;
            Amount(neck, 0, Mathf.Sin(clock * 0.5f) * 0.3f * (1f - nose) + wave * 0.3f * panic);
            Amount(neck, 1, Mathf.Lerp(nose * grazeReach + nod * 0.02f, -0.8f, panic));
            Amount(head, 0, Mathf.Sin(clock * 0.8f) * 0.25f * (1f - nose) + Mathf.Sin(clock * 9f) * 0.5f * panic);
            Amount(head, 1, Mathf.Lerp(nose * 0.2f, -0.6f, panic));
            Amount(head, 2, wave * 0.3f * panic);
            float chew = Mathf.Max(0f, Mathf.Sin(clock * 7f)) * 0.35f;
            Amount(jaw, 0, Mathf.Lerp(speed < 0.1f ? chew : 0f, 0.9f, panic));
            float flick = Mathf.Max(0f, Mathf.Sin(clock * 1.3f) - 0.9f) * 10f * Mathf.Sin(clock * 30f);
            Amount(earL, 0, Mathf.Lerp(flick, wave, panic));
            Amount(earR, 0, Mathf.Lerp(flick * 0.5f, -wave, panic));
            Amount(tail, 0, Mathf.Sin(clock * Mathf.Lerp(2.5f, 14f, panic)) * 0.7f);
            Amount(tail, 1, panic * 0.8f);
            // A bell hangs straight down whatever the neck does.
            if (bell != null && neck != null && neck.axes.Length > 1) Set(bell, 0, -neck.axes[1].value + nod);
        }

        static void Set(ModelJoint joint, int axis, float value)
        {
            if (joint != null && axis < joint.axes.Length) joint.Set(value, axis);
        }

        static void Amount(ModelJoint joint, int axis, float value)
        {
            if (joint != null && axis < joint.axes.Length) joint.SetAmount(Mathf.Clamp(value, -1f, 1f), axis);
        }
    }
}
