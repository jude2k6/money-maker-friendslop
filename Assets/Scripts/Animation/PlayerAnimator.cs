using System;
using Downhill.Cars;
using Downhill.OnFoot;
using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>
    /// Moves the player model (Characters/Player). On foot it walks or runs by itself to match how fast the object
    /// moves. Set the properties for the rest. Only for looks, so it runs separately on every machine.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the car has moved its steering wheel
    public class PlayerAnimator : MonoBehaviour
    {
        // The model's parts and axes, in PlayerJoint order. Mirrored axes are "out" on the left side.
        static readonly (string part, int axis, bool mirrored)[] Slots =
        {
            ("Hips", 0, false), ("Hips", 1, false), ("Hips", 2, false),
            ("Chest", 0, false), ("Chest", 1, false), ("Chest", 2, false),
            ("Head", 0, false), ("Head", 1, false), ("Head", 2, false), ("Jaw", 0, false),
            ("Arm_L", 0, false), ("Arm_L", 1, true), ("Forearm_L", 0, false), ("Hand_L", 0, false),
            ("Arm_R", 0, false), ("Arm_R", 1, false), ("Forearm_R", 0, false), ("Hand_R", 0, false),
            ("Leg_L", 0, false), ("Leg_L", 1, true), ("Shin_L", 0, false), ("Foot_L", 0, false),
            ("Leg_R", 0, false), ("Leg_R", 1, false), ("Shin_R", 0, false), ("Foot_R", 0, false),
        };

        [Tooltip("Walk on the spot at this speed, m/s. Below 0 it follows how the object really moves.")]
        public float fixedSpeed = -1f;

        /// <summary>Holding something big in both arms.</summary>
        public bool Carrying { get; set; }
        /// <summary>In the air, or wishing the car wasn't.</summary>
        public bool Falling { get; set; }
        public bool Talking { get; set; }
        /// <summary>What they are doing to be seen, on foot or as a passenger, and a number that changes when it starts again.</summary>
        public Emote Emote { get; set; }
        public int EmoteSerial { get; set; }

        /// <summary>Sitting with the hips on this transform. Null when on foot.</summary>
        public Transform Seat { get; set; }
        /// <summary>World points for the hands and feet while sitting.</summary>
        [NonSerialized] public Vector3 leftHand, rightHand, leftFoot, rightFoot;
        /// <summary>While sitting: how far the body is thrown to the right and forwards, and how far the head turns, in degrees.</summary>
        [NonSerialized] public float leanRight, leanForward, lookRight;
        /// <summary>How fast whatever they stand on is moving, so riding on a roof doesn't look like running.</summary>
        [NonSerialized] public Vector3 groundVelocity;

        readonly PlayerPose pose = new PlayerPose(), target = new PlayerPose(), emoting = new PlayerPose();
        Emote shown; // the one being blended in, or out
        int shownSerial;
        float emoteTime, emoteWeight;
        readonly ModelJoint[] joints = new ModelJoint[Slots.Length];
        Transform hips, chest;
        Vector3 lastPosition, hipsRest;
        float phase, speed, clock;
        /// <summary>Through the walk, as PlayerPose.Walk has it, and how fast it goes in m/s. For the sound of their steps.</summary>
        public float Phase => phase;
        public float Pace => Mathf.Abs(speed);
        bool ready;

        void Awake()
        {
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
            {
                for (int i = 0; i < Slots.Length; i++)
                    if (Slots[i].part == joint.name && Slots[i].axis < joint.axes.Length) joints[i] = joint;
                if (joint.name == "Hips") hips = joint.transform;
                if (joint.name == "Chest") chest = joint.transform;
            }
            ready = Array.TrueForAll(joints, j => j != null) && hips != null && chest != null;
            if (!ready) { Debug.LogWarning($"{name} is missing parts of the player model, so it won't move.", this); return; }
            hipsRest = transform.InverseTransformPoint(hips.position);
            clock = UnityEngine.Random.value * 50f; // so a crowd doesn't breathe in step
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            speed = 0f;
            emoteWeight = 0f; // after being knocked over
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!ready || dt <= 0f) return;
            clock += dt;
            if (Seat != null) Sit(dt);
            else OnFoot(dt);
        }

        void OnFoot(float dt)
        {
            Vector3 moved = transform.position - lastPosition - groundVelocity * dt;
            lastPosition = transform.position;
            // Backwards runs the walk backwards.
            Vector3 flat = Vector3.ProjectOnPlane(moved, transform.up) / dt;
            float now = flat.magnitude * (Vector3.Dot(flat, transform.forward) < -0.1f ? -1f : 1f);
            if (fixedSpeed >= 0f) now = fixedSpeed;
            else if (Mathf.Abs(now) > 20f) now = speed; // a teleport, not a sprint
            speed = Mathf.Lerp(speed, now, 1f - Mathf.Exp(-12f * dt));

            float pace = Mathf.Abs(speed);
            phase = Mathf.Repeat(phase + PlayerPose.StepRate(pace) * Mathf.Sign(speed) * dt, 1f);
            if (Falling) target.Fall(clock);
            else if (pace > 0.15f) target.Walk(phase, pace);
            else target.Stand(clock);
            if (Carrying && !Falling) target.Carry();
            float emote = BlendEmote(dt);
            if (emote > 0f)
            {
                emoting.Stand(clock);
                emoting.Perform(shown, emoteTime);
                target.MoveTowards(emoting, emote);
            }
            if (Talking) target.Talk(clock);
            // Quick enough that planted feet barely slide, slow enough to blend one move into the next.
            pose.MoveTowards(target, 1f - Mathf.Exp(-(Falling ? 10f : emote > 0f && pace < 0.15f ? 18f : 25f) * dt));
            Apply();
        }

        /// <summary>How much of the pose is the emote's, from 0 to 1.</summary>
        float BlendEmote(float dt)
        {
            if (Emote != Emote.None && (Emote != shown || EmoteSerial != shownSerial))
            {
                (shown, shownSerial, emoteTime) = (Emote, EmoteSerial, 0f);
            }
            if (Falling || Carrying) return emoteWeight = 0f;
            emoteTime += dt;
            bool on = Emote != Emote.None && emoteTime < EmoteRules.Seconds(shown) - EmoteRules.FadeSeconds;
            emoteWeight = Mathf.MoveTowards(emoteWeight, on ? 1f : 0f, dt / EmoteRules.FadeSeconds);
            return Mathf.SmoothStep(0f, 1f, emoteWeight);
        }

        void Sit(float dt)
        {
            transform.rotation = Seat.rotation;
            transform.position = Seat.position - transform.rotation * Vector3.Scale(hipsRest, transform.localScale);
            lastPosition = transform.position;

            target.Clear();
            target[PlayerJoint.ChestPitch] = 4f + leanForward + Mathf.Sin(clock * 1.6f);
            target[PlayerJoint.ChestRoll] = -leanRight;
            target[PlayerJoint.HeadRoll] = -leanRight * 0.6f;
            target[PlayerJoint.HeadPitch] = -leanForward * 0.5f;
            target[PlayerJoint.HeadTurn] = lookRight;
            float emote = BlendEmote(dt);
            if (emote > 0f)
            {
                emoting.Clear();
                emoting.Perform(shown, emoteTime);
                target.AddBody(emoting, emote);
            }
            if (Falling)
            {
                target[PlayerJoint.Jaw] = 24f;
                target[PlayerJoint.HeadPitch] -= 8f;
            }
            else if (Talking) target.Talk(clock);
            // Ease the body, but not the limbs: hands must stay on the wheel.
            float blend = 1f - Mathf.Exp(-14f * dt);
            for (int i = 0; i <= (int)PlayerJoint.Jaw; i++) pose.values[i] = Mathf.Lerp(pose.values[i], target.values[i], blend);
            Apply();
            ReachFrom(true, true, leftHand);
            ReachFrom(true, false, rightHand);
            ReachFrom(false, true, leftFoot);
            ReachFrom(false, false, rightFoot);
            if (emote > 0f) pose.TakeArms(emoting, shown, emote);
            Apply();
        }

        void ReachFrom(bool arm, bool left, Vector3 world)
        {
            var limb = joints[(int)(arm ? left ? PlayerJoint.ArmLPitch : PlayerJoint.ArmRPitch : left ? PlayerJoint.LegLPitch : PlayerJoint.LegRPitch)].transform;
            Transform body = arm ? chest : hips;
            Vector3 p = body.InverseTransformPoint(world) - body.InverseTransformPoint(limb.position);
            pose.Reach(arm, left, p.x, p.y, p.z);
        }

        void Apply()
        {
            for (int i = 0; i < Slots.Length; i++)
                joints[i].Set(Slots[i].mirrored ? -pose.values[i] : pose.values[i], Slots[i].axis);
        }

        /// <summary>Puts on a look. The team colour is for the scarf, and for the overalls if no other was picked.</summary>
        public void Dress(PlayerLook look, Color team)
        {
            ShowHat(transform, look[LookSlot.Hat]);
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !TryColor(mats[i].name, look, team, out Color? color)) continue;
                    if (color == null)
                    {
                        r.SetPropertyBlock(null, i); // as the model was made
                        continue;
                    }
                    block.SetColor("_BaseColor", color.Value);
                    r.SetPropertyBlock(block, i);
                }
            }
        }

        /// <summary>Leaves only the shadow of the head and hat, for a camera that is inside it.</summary>
        public void HideHead(bool hide)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Head")
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        /// <summary>Shows one of the model's hats and hides the rest.</summary>
        public static void ShowHat(Transform model, int hat)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Hat_", StringComparison.Ordinal)) t.gameObject.SetActive(t.name == "Hat_" + PlayerLook.HatParts[hat]);
        }

        // Which of the model's materials a look colours, and what. A null colour is the material's own.
        static bool TryColor(string material, PlayerLook look, Color team, out Color? color)
        {
            color = null;
            if (material.StartsWith("Outfit")) color = Picked(look[LookSlot.Overalls], PaintJob.Palette) ?? team;
            else if (material.StartsWith("TeamScarf")) color = team;
            else if (material.StartsWith("Skin")) color = Picked(look[LookSlot.Skin], PlayerLook.SkinTones);
            else if (material.StartsWith("Nose"))
            {
                Color? skin = Picked(look[LookSlot.Skin], PlayerLook.SkinTones);
                if (skin != null) color = Color.Lerp(skin.Value, CarPaint.FromRgb(0xEB8C9E), 0.45f);
            }
            else if (material.StartsWith("Hat")) color = Picked(look[LookSlot.HatColor], PaintJob.Palette);
            else if (material.StartsWith("Trim")) color = Picked(look[LookSlot.Trim], PaintJob.Palette);
            else if (material.StartsWith("Gloves")) color = Picked(look[LookSlot.Gloves], PaintJob.Palette);
            else if (material.StartsWith("Boots")) color = Picked(look[LookSlot.Boots], PaintJob.Palette);
            else return false;
            return true;
        }

        static Color? Picked(int pick, (string name, int rgb)[] colors) => pick > 0 ? CarPaint.FromRgb(colors[pick - 1].rgb) : (Color?)null;
    }
}
