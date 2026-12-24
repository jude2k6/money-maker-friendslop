using System;
using Downhill.Cars;
using Downhill.OnFoot;
using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>
    /// Moves the player model (Characters/Player). On foot it walks, runs, jumps and lands by itself to match how the
    /// object moves (WalkerMotion, WalkerPoser). Set the properties for the rest. Only for looks, so it runs separately on
    /// every machine.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the car has moved its steering wheel
    public partial class PlayerAnimator : MonoBehaviour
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
        [Tooltip("Which way, for that: x is to the right and z forwards.")]
        public Vector3 fixedStep = Vector3.forward;

        /// <summary>Holding something big in both arms.</summary>
        public bool Carrying { get; set; }
        /// <summary>What it weighs, kg.</summary>
        public float HeldKg { get; set; }
        /// <summary>Wishing the car, or whatever else they sit on, wasn't in the air. On foot it is worked out from Gap.</summary>
        public bool Falling { get; set; }
        public bool Talking { get; set; }
        /// <summary>Just knocked, and nearly over.</summary>
        public bool Stumbling { get; set; }
        /// <summary>From the feet down to the ground, metres. Infinity for none in sight. The rest is about that ground.</summary>
        public float Gap { get; set; }
        public bool TooSteep { get; set; }
        public bool OnIce { get; set; }
        /// <summary>They stand on something that moves.</summary>
        public bool OnVehicle { get; set; }
        /// <summary>What they are doing to be seen, on foot or as a passenger, and a number that changes when it starts again.</summary>
        public Emote Emote { get; set; }
        public int EmoteSerial { get; set; }

        /// <summary>Sitting with the hips on this transform. Null when on foot.</summary>
        public Transform Seat { get; set; }
        /// <summary>On foot: how much the hands are on what they hold, 0 to 1. The points are leftHand and rightHand.</summary>
        [NonSerialized] public float grip;
        /// <summary>On foot: what they hold is on its way up or down, so they bend to it.</summary>
        [NonSerialized] public bool reaching;
        /// <summary>World points for the hands, and while sitting for the feet.</summary>
        [NonSerialized] public Vector3 leftHand, rightHand, leftFoot, rightFoot;
        /// <summary>While sitting: how far the body is thrown to the right and forwards, and how far the head turns, in degrees.</summary>
        [NonSerialized] public float leanRight, leanForward, lookRight;
        /// <summary>How fast whatever they stand on is moving, so riding on a roof doesn't look like running.</summary>
        [NonSerialized] public Vector3 groundVelocity;

        /// <summary>This machine's player looks out through these eyes.</summary>
        public bool SeenFromInside { get; private set; }

        readonly WalkerMotion motion = new WalkerMotion();
        readonly WalkerPoser poser = new WalkerPoser();
        readonly PlayerPose pose = new PlayerPose(), target = new PlayerPose(), emoting = new PlayerPose();
        Emote shown; // the one being blended in, or out
        int shownSerial;
        float emoteTime, emoteWeight;
        readonly ModelJoint[] joints = new ModelJoint[Slots.Length];
        /// <summary>What this machine makes of their movement: steps, jumps, landings. Anything else that needs those should ask here.</summary>
        public WalkerMotion Motion => motion;
        Transform hips, chest;
        Vector3 lastPosition, lastForward, hipsRest;
        float clock;
        bool ready, moved, sat; // moved: lastPosition and lastForward are from the frame before
        Lying lying;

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

        // Also after being knocked over.
        void OnEnable()
        {
            moved = sat = false;
            motion.Reset();
            poser.Reset();
            emoteWeight = 0f;
            if (lying != null) Play(PlayerMove.GetUp);
        }

        void OnDisable() => (lying, step) = (null, null);

        /// <summary>Does something once, for a moment. Everyone who should see it has to be told to start it.</summary>
        public void Play(PlayerMove move) => poser.Play(move, lastKg);
        float lastKg; // of what they hold, or held last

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
            if (HeldKg > 0f) lastKg = HeldKg;
            Vector3 ahead = transform.forward, step = transform.position - lastPosition - groundVelocity * dt;
            float turned = Vector3.SignedAngle(lastForward, ahead, transform.up);
            if (!moved) (step, turned, moved) = (Vector3.zero, 0f, true);
            lastPosition = transform.position;
            lastForward = ahead;
            step = fixedSpeed >= 0f ? fixedStep.normalized * (fixedSpeed * dt) : transform.InverseTransformDirection(step);
            motion.Tick(new MotionSample
            {
                dt = dt, right = step.x, up = step.y, forward = step.z, turned = turned,
                gap = Gap, steep = TooSteep, ice = OnIce, shaky = OnVehicle, climbing = poser.Move == PlayerMove.Mantle, carrying = Carrying, kg = HeldKg,
                balance = CarryMath.Handling(HeldKg).balance,
            });

            if (sat) poser.StartFrom(pose);
            sat = false;
            float emote = BlendEmote(dt);
            if (emote > 0f)
            {
                emoting.Stand(clock);
                emoting.Perform(shown, emoteTime);
            }
            poser.Tick(dt, clock, motion, new WalkerState
            {
                carrying = Carrying, kg = HeldKg, stumbling = Stumbling, falling = Falling, inside = SeenFromInside,
                grip = grip, reaching = reaching, leftHand = InModel(leftHand), rightHand = InModel(rightHand),
                emote = emoting, emoteShare = emote,
            });
            if (Talking) poser.Shown.Talk(clock);
            pose.CopyFrom(poser.Shown); // sitting down goes on from here
            if (Stepping(false, dt)) ApplyMovingOut();
            else Apply();
            if (lying != null && !lying.Rise(transform, poser)) lying = null;
        }

        System.Numerics.Vector3 InModel(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world);
            return new System.Numerics.Vector3(p.x, p.y, p.z);
        }

        /// <summary>Notes where the ragdoll left each part, to stand up from there once this is switched on again.</summary>
        internal void GetUpFrom(Transform hips, Transform[] rest)
        {
            if (ready) lying = new Lying(hips, rest);
        }

        /// <summary>How a ragdoll lay when it got up, to move from that into standing.</summary>
        sealed class Lying
        {
            const float Farthest = 1.5f; // metres. Someone who was put somewhere else just stands there

            readonly Transform hips;
            readonly Transform[] rest;
            readonly Vector3[] at;
            readonly Quaternion[] turn;
            Vector3 hipsAt;
            Quaternion hipsTurn;
            bool started;

            public Lying(Transform hips, Transform[] rest)
            {
                this.hips = hips;
                this.rest = rest;
                (hipsAt, hipsTurn) = (hips.position, hips.rotation);
                at = Array.ConvertAll(rest, t => t.localPosition);
                turn = Array.ConvertAll(rest, t => t.localRotation);
            }

            /// <summary>After the pose has been applied. False once it is over.</summary>
            public bool Rise(Transform model, WalkerPoser poser)
            {
                if (!started)
                {
                    started = true;
                    if ((hips.position - hipsAt).sqrMagnitude > Farthest * Farthest)
                    {
                        if (poser.Move == PlayerMove.GetUp) poser.Play(PlayerMove.None);
                        return false;
                    }
                    hipsAt = model.InverseTransformPoint(hipsAt);
                    hipsTurn = Quaternion.Inverse(model.rotation) * hipsTurn;
                }
                float up = poser.Move == PlayerMove.GetUp ? Mathf.SmoothStep(0f, 1f, poser.Through / 0.6f) : 1f;
                if (up >= 1f) return false;
                hips.SetPositionAndRotation(Vector3.Lerp(model.TransformPoint(hipsAt), hips.position, up), Quaternion.Slerp(model.rotation * hipsTurn, hips.rotation, up));
                for (int i = 0; i < rest.Length; i++)
                    rest[i].SetLocalPositionAndRotation(Vector3.Lerp(at[i], rest[i].localPosition, up), Quaternion.Slerp(turn[i], rest[i].localRotation, up));
                return true;
            }
        }

        /// <summary>How much of the pose is the emote's, from 0 to 1.</summary>
        float BlendEmote(float dt)
        {
            if (Emote != Emote.None && (Emote != shown || EmoteSerial != shownSerial))
            {
                (shown, shownSerial, emoteTime) = (Emote, EmoteSerial, 0f);
            }
            if (Seat != null ? Falling || Carrying : Falling || Carrying || motion.Airborne) return emoteWeight = 0f;
            emoteTime += dt;
            bool on = Emote != Emote.None && emoteTime < EmoteRules.Seconds(shown) - EmoteRules.FadeSeconds;
            emoteWeight = Mathf.MoveTowards(emoteWeight, on ? 1f : 0f, dt / EmoteRules.FadeSeconds);
            return Mathf.SmoothStep(0f, 1f, emoteWeight);
        }

        void Sit(float dt)
        {
            transform.rotation = Seat.rotation;
            transform.position = Seat.position - transform.rotation * Vector3.Scale(hipsRest, transform.localScale);
            Vector3 handL = leftHand, handR = rightHand, footL = leftFoot, footR = rightFoot;
            float duck = Stepping(true, dt) ? MoveIn(ref handL, ref handR, ref footL, ref footR) : 0f;
            // Getting off is neither a landing nor a run.
            motion.Reset();
            moved = false;
            sat = true;
            lying = null;
            pose[PlayerJoint.HipsTurn] = 0f;

            target.Clear();
            target[PlayerJoint.ChestPitch] = 4f + leanForward + Mathf.Sin(clock * 1.6f);
            target[PlayerJoint.ChestRoll] = -leanRight;
            target[PlayerJoint.HeadRoll] = -leanRight * 0.6f;
            target[PlayerJoint.HeadPitch] = -leanForward * 0.5f;
            target[PlayerJoint.HeadTurn] = lookRight;
            target[PlayerJoint.ChestPitch] += BoardingMoves.DuckChest * duck;
            target[PlayerJoint.HeadPitch] += BoardingMoves.DuckHead * duck;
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
            ReachFrom(true, true, handL);
            ReachFrom(true, false, handR);
            ReachFrom(false, true, footL);
            ReachFrom(false, false, footR);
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
            // The model has no joint for this. The hips were set from scratch just now, so it doesn't add up.
            float twist = pose[PlayerJoint.HipsTurn];
            if (twist != 0f) hips.localRotation = Quaternion.AngleAxis(twist, Vector3.up) * hips.localRotation;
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
            SeenFromInside = hide;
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
