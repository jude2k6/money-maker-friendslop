using System;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Giving a teammate a hand, by holding Use where it has nothing else to do: up a ledge or a bank that is too steep to
    /// walk, or on to their feet when they have been knocked over. Only the machine simulating them decides. The others
    /// use it for the prompt, and see it as the two players' moves. PlayerWalker adds it.
    /// <para>
    /// It never pulls anyone anywhere but up, to right beside the helper. They go of their own accord as long as they stand
    /// still: a step away or a jump ends it. The bare rock round ravines and along the mountain's edges is left out, as it
    /// is meant to keep people where they are.
    /// </para>
    /// </summary>
    public class HelpingHand : MonoBehaviour
    {
        PlayerWalker walker;
        bool asked, lying, pulling;
        float askedAt, heldFor, noHandUntil = -10f;
        Vector3 stoodAt;

        /// <summary>Whose hand they have, and who has theirs. Only known where they are simulated.</summary>
        public PlayerWalker Helping { get; private set; }
        public HelpingHand HelpedBy { get; private set; }
        /// <summary>For how long, seconds.</summary>
        public float Seconds { get; private set; }
        public bool Busy => Helping != null || HelpedBy != null;

        void Awake() => walker = GetComponent<PlayerWalker>();
        void OnDisable() => Break();

        /// <summary>Use was pressed, and there was nothing to use. It has to stay down for a moment.</summary>
        internal void Ask()
        {
            if (!walker.Simulate || Busy) return;
            asked = true;
            askedAt = Time.time;
            heldFor = 0f;
        }

        /// <summary>Lets go, whichever of the two they are.</summary>
        internal void Break()
        {
            asked = false;
            LetGo(HelpMath.Again);
            if (HelpedBy != null) HelpedBy.LetGo(HelpMath.Again);
        }

        /// <summary>The one who is being helped doesn't want to be.</summary>
        internal void Refuse()
        {
            if (HelpedBy != null) HelpedBy.LetGo(HelpMath.AfterRefusal);
        }

        void LetGo(float wait)
        {
            if (ReferenceEquals(Helping, null)) return;
            var them = Helping;
            if (pulling && them != null) PassThrough(them, false);
            Helping = null;
            pulling = asked = false;
            walker.End(PlayerMove.Help);
            if (them == null) return; // they left the game
            them.Hand.HelpedBy = null;
            them.Hand.noHandUntil = Time.time + wait;
            them.StopPull();
            them.End(PlayerMove.Helped);
        }

        void FixedUpdate()
        {
            if (!walker.Simulate) return;
            if (!ReferenceEquals(Helping, null)) { Hold(); return; }
            if (!asked) return;
            // The news that the button is still down comes a little after the press.
            if (walker.HoldsUse) heldFor += Time.fixedDeltaTime;
            else if (heldFor > 0f || Time.time - askedAt > 0.3f) asked = false;
            if (!asked || heldFor < HelpMath.HoldFor) return;
            asked = false; // one press, one try
            if (!Find(out var them, out _, out _)) return;

            Helping = them;
            them.Hand.HelpedBy = this;
            them.Hand.asked = false;
            lying = them.Limp;
            pulling = false;
            Seconds = 0f;
            stoodAt = transform.position;
            walker.Emotes.Stop();
            walker.Act(PlayerMove.Help);
            if (lying) return;
            them.Emotes.Stop();
            them.Act(PlayerMove.Helped);
        }

        void Hold()
        {
            var them = Helping;
            Seconds += Time.fixedDeltaTime;
            if (them == null || !walker.HoldsUse || !CanHelp || them.InMenu || them.Riding || them.Rope.IsHeld || them.Limp != lying) { LetGo(HelpMath.Again); return; }
            Vector3 to = them.transform.position - transform.position;
            if (!HelpMath.Holds(Seconds, -to.y, Flat(to).magnitude, Vector3.Distance(stoodAt, transform.position), lying)) { LetGo(HelpMath.Again); return; }
            walker.TurnTo(Flat(to));
            if (lying) return; // PlayerWalker.Tumble asks how long they have had a hand
            if (pulling)
            {
                if (!them.Climbing) LetGo(HelpMath.Again); // they are up, or something got in the way
                return;
            }
            them.TurnTo(-Flat(to));
            if (Seconds < HelpMath.TakesHold) return;
            // Both may have moved a little since.
            if (!FindWayUp(them, out Vector3 place, out var ground)) { LetGo(HelpMath.Again); return; }
            pulling = true;
            PassThrough(them, true);
            them.PullUp(place, ground);
        }

        /// <summary>What they carry sweeps past the helper on the way up, and mustn't knock either of them.</summary>
        void PassThrough(PlayerWalker them, bool on)
        {
            var mine = GetComponent<CapsuleCollider>();
            if (!mine.enabled || !mine.gameObject.activeInHierarchy) return; // Unity can't be told about a collider that is switched off, and forgets by itself
            foreach (var theirs in them.GetComponentsInChildren<Collider>())
                if (theirs.enabled && theirs.gameObject.activeInHierarchy && theirs.attachedRigidbody == them.Body) Physics.IgnoreCollision(mine, theirs, on); // not the parts they tumble with
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>They stand steady, with both hands free.</summary>
        bool CanHelp => !walker.Limp && !walker.Riding && !walker.Rope.IsHeld && !walker.Climbing && !walker.Stumbling && !walker.InMenu
            && walker.Hands.Held == null && HelpedBy == null && StandsStill(walker);

        static bool StandsStill(PlayerWalker who) => who.Grounded && IsStill(who.StandingOn);
        static bool IsStill(Rigidbody body) => body == null || (body.TryGetComponent(out CarController car) ? car.Velocity : body.linearVelocity).magnitude < MantleMath.Still && body.angularVelocity.magnitude < MantleMath.Still;

        /// <summary>The teammate they could help from where they stand: whoever lies on the ground first, and then the nearest.</summary>
        bool Find(out PlayerWalker them, out Vector3 place, out Collider ground)
        {
            them = null;
            place = default;
            ground = null;
            if (!CanHelp) return false;
            float best = float.MaxValue;
            foreach (var other in PlayerWalker.All)
            {
                if (other == walker || other.Riding || other.Rope.IsHeld || other.InMenu || other.Hand.Busy || Time.time < other.Hand.noHandUntil) continue;
                Vector3 to = other.transform.position - transform.position;
                float across = Flat(to).magnitude, rank = across - (other.Limp ? 10f : 0f);
                if (across > HelpMath.Across || rank >= best || Vector3.Dot(Flat(to).normalized, transform.forward) < 0.2f) continue;
                if (other.Limp)
                {
                    if (across > HelpMath.AcrossLying || Mathf.Abs(to.y) > HelpMath.LevelLying || !Sees(other, 0.2f)) continue;
                }
                else if (!FindWayUp(other, out place, out ground)) continue;
                best = rank;
                them = other;
            }
            return them != null;
        }

        /// <summary>A place right beside the helper that this teammate can be pulled up to, if they are below and can't walk there.</summary>
        bool FindWayUp(PlayerWalker them, out Vector3 place, out Collider ground)
        {
            place = default;
            ground = null;
            Vector3 feet = transform.position, from = them.transform.position, to = Flat(from - feet);
            float across = to.magnitude;
            if (!HelpMath.InReach(feet.y - from.y, across) || !StandsStill(them) || them.Climbing || them.Stumbling || them.HeldKg >= HelpMath.TooHeavy || them.Hands.Charging) return false;
            if (them.PullsAway(feet) || !Sees(them, 1.5f)) return false;

            int count = Mathf.Min(heights.Length, Mathf.CeilToInt(across / 0.2f) + 1);
            float spacing = across / (count - 1);
            for (int i = 0; i < count; i++)
                if (!GroundAt(from + (feet - from + Vector3.up * (from.y - feet.y)) * (i / (count - 1f)), feet.y, them, out var under, out bool offLimits) || offLimits) return false;
                else heights[i] = under.point.y;
            if (!HelpMath.NeedsHand(heights, count, spacing, them.maxSlope)) return false;

            to /= across;
            foreach (float turn in Turns)
            {
                Vector3 at = feet + Quaternion.Euler(0f, turn, 0f) * to * HelpMath.Beside;
                if (!GroundAt(at, feet.y, them, out var top, out bool offLimits) || offLimits || !IsStill(top.rigidbody)) continue;
                if (Mathf.Abs(top.point.y - feet.y) > HelpMath.Level || top.point.y - from.y > HelpMath.Highest || Vector3.Angle(top.normal, Vector3.up) > them.maxSlope) continue;
                place = top.point + Vector3.up * 0.04f;
                if (!them.HasWayUpTo(place, walker)) continue;
                ground = top.collider;
                return true;
            }
            return false;
        }

        static readonly float[] Turns = { 0f, 45f, -45f, 90f, -90f }; // from right at the edge to either side of them
        static readonly float[] heights = new float[12];
        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>The highest thing here to stand on, apart from the two of them, from a little above the helper's feet down.</summary>
        /// <param name="offLimits">The mountain's bare rock is here, whatever may lie on it.</param>
        bool GroundAt(Vector3 at, float height, PlayerWalker them, out RaycastHit top, out bool offLimits)
        {
            top = default;
            offLimits = false;
            Vector3 over = new Vector3(at.x, height + 0.6f, at.z);
            int count = Physics.RaycastNonAlloc(over, Vector3.down, hits, HelpMath.Highest + 8f, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.rigidbody != null && (hit.rigidbody == walker.Body || hit.rigidbody == them.Body)) continue;
                if (hit.collider is TerrainCollider && CarController.SurfaceUnder?.Invoke(hit) == Surface.Cliff) offLimits = true;
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                top = hit;
            }
            return nearest < float.MaxValue && count < hits.Length;
        }

        /// <summary>Nothing between them, such as a wall.</summary>
        /// <param name="up">Where to look at them, metres above where they are.</param>
        bool Sees(PlayerWalker them, float up)
        {
            Vector3 from = transform.position + Vector3.up, to = them.transform.position + Vector3.up * up - from;
            int count = Physics.RaycastNonAlloc(from, to.normalized, hits, to.magnitude, WalkerHands.NotHeld, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody == null || hits[i].rigidbody != walker.Body && !them.IsOwnBody(hits[i].rigidbody)) return false;
            return true;
        }

        // ---------- For this machine's player ----------

        float lookedAt = -10f;
        bool found, foundLying;

        /// <summary>There is someone they could help. Looked up a few times a second, as it takes some looking.</summary>
        public bool CanSeeSomeone(out bool isLying)
        {
            if (Time.time - lookedAt > 0.15f || Time.time < lookedAt)
            {
                lookedAt = Time.time;
                found = Find(out var them, out _, out _);
                foundLying = found && them.Limp;
            }
            isLying = foundLying;
            return found;
        }

        /// <summary>What there is to say about it, or null. Use has nothing else to do.</summary>
        internal string Prompt()
        {
            if (walker.Actions.Current == PlayerMove.Help || !CanSeeSomeone(out bool isLying)) return null;
            return isLying ? "hold to help them up" : "hold to pull them up";
        }
    }
}
