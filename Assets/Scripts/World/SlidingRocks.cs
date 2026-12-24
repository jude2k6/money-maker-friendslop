using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// The rocks of one rockslide. They are only there from when it goes off until everyone has left. The host rolls
    /// them as real bodies, and clients show where they are. MountainLife runs it.
    /// </summary>
    public class SlidingRocks : MonoBehaviour
    {
        const float KgPerSquareMetre = 900f; // by radius squared. Much lighter than rock, or one would end a run
        const float Forgotten = 6f;          // seconds without news before a client takes a rock away

        sealed class Rock
        {
            public GameObject go;
            public Rigidbody body;
            public Transform look;
            public float radius;
            public bool trembling;
            public LifeTrack track;
        }

        public Rockslide Slide { get; private set; }
        public int FirstId { get; private set; }
        public int Count => rocks.Length;
        readonly SlideClock clock = new SlideClock();
        MountainLife life;
        Rock[] rocks;
        AudioSource sound;
        int gone; // how many of them the host has let go

        public static SlidingRocks Make(MountainLife life, MountainCatalogue catalogue, Transform parent, Rockslide slide, int firstId)
        {
            var go = new GameObject("Rockslide");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = life.Ground(slide.Source);
            var rocks = go.AddComponent<SlidingRocks>();
            rocks.life = life;
            rocks.Slide = slide;
            rocks.FirstId = firstId;
            rocks.rocks = new Rock[slide.Radii.Length];
            for (int i = 0; i < rocks.rocks.Length; i++) rocks.rocks[i] = rocks.MakeRock(catalogue, parent, i);
            rocks.sound = life.AddSound(go, life.Rumble, 160f);
            return rocks;
        }

        Rock MakeRock(MountainCatalogue catalogue, Transform parent, int i)
        {
            float radius = (float)Slide.Radii[i];
            var go = new GameObject("FallingRock");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.AddComponent<SphereCollider>().radius = radius * 0.8f; // as for boulders
            var body = go.AddComponent<Rigidbody>();
            body.mass = KgPerSquareMetre * radius * radius;
            body.isKinematic = true;
            body.maxAngularVelocity = 60f;
            body.angularDamping = 0.2f;
            Transform look = null;
            var model = Model(catalogue, i);
            if (model != null)
            {
                look = Instantiate(model, go.transform).transform;
                look.localScale = Vector3.one * radius;
            }
            return new Rock { go = go, body = body, look = look, radius = radius };
        }

        static GameObject Model(MountainCatalogue catalogue, int i) => catalogue.Pick(PropKind.Boulder, (i * 0.37) % 1);

        /// <summary>What one of a mountain's rocks looks like, for a replay. Counts through all its slides, as MountainLife does.</summary>
        public static (GameObject model, float radius) LookOf(MountainLayout layout, MountainCatalogue catalogue, int number)
        {
            foreach (var stage in layout.Stages)
            foreach (var slide in stage.Rockslides)
            {
                if (number < slide.Radii.Length) return (Model(catalogue, number), (float)slide.Radii[number]);
                number -= slide.Radii.Length;
            }
            return default;
        }

        /// <summary>This rock, or null while it isn't there.</summary>
        public Transform Rolling(int i) => rocks[i].go.activeSelf ? rocks[i].go.transform : null;

        // ---------- On the host ----------

        /// <summary>Someone is near enough to keep the rocks there, and someone is coming down the trail to them.</summary>
        public void Tick(float dt, bool someoneNear, bool someoneComing)
        {
            var before = clock.Now;
            clock.Step(dt, rocks.Length, someoneComing);
            if (clock.Now == SlideClock.Phase.Trembling && before != SlideClock.Phase.Trembling)
                for (int i = 0; i < rocks.Length; i++) Perch(i);
            while (gone < clock.Released) Let(gone++);
            if (!someoneNear && clock.Now != SlideClock.Phase.Falling && clock.Now != SlideClock.Phase.Trembling)
                foreach (var rock in rocks) if (rock.go.activeSelf) rock.go.SetActive(false);
        }

        /// <summary>Back at the top, shaking.</summary>
        void Perch(int i)
        {
            gone = 0;
            var rock = rocks[i];
            double across = rocks.Length > 1 ? (i / (rocks.Length - 1.0) * 2 - 1) * life.Layout.Config.slideHalfWidth * 0.8 : 0;
            rock.body.isKinematic = true;
            rock.body.interpolation = RigidbodyInterpolation.None;
            rock.go.transform.localPosition = life.Ground(new MapPoint(Slide.Source.X + across, Slide.Source.Z - i % 2 * 2)) + Vector3.up * rock.radius * 0.8f;
            rock.trembling = true;
            rock.go.SetActive(true);
        }

        void Let(int i)
        {
            var rock = rocks[i];
            rock.trembling = false;
            rock.body.isKinematic = false;
            rock.body.interpolation = RigidbodyInterpolation.Interpolate;
            rock.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 down = life.transform.forward;
            rock.body.linearVelocity = down * SlideClock.RollSpeed + life.transform.right * Random.Range(-0.7f, 0.7f) + Vector3.up;
            rock.body.angularVelocity = Vector3.Cross(Vector3.up, down) * (SlideClock.RollSpeed / rock.radius);
        }

        /// <summary>Whether this rock is there to tell clients about, and whether it is moving.</summary>
        public bool Report(int i, out LifeEntry entry, out bool moving)
        {
            var rock = rocks[i];
            Vector3 p = rock.go.transform.localPosition;
            entry = new LifeEntry { id = (ushort)(FirstId + i), x = p.x, y = p.y, z = p.z, state = rock.trembling ? LifeEntry.Trembling : (byte)0 };
            moving = rock.trembling || !rock.body.isKinematic && !rock.body.IsSleeping() && rock.body.linearVelocity.sqrMagnitude > 0.01f;
            return rock.go.activeSelf;
        }

        // ---------- Everywhere ----------

        public void Hear(int i, in LifeEntry entry)
        {
            var rock = rocks[i];
            rock.track.Hear(entry, Time.time);
            rock.trembling = (entry.state & LifeEntry.Trembling) != 0;
            rock.go.transform.localPosition = new Vector3(rock.track.x, rock.track.y, rock.track.z);
            rock.go.SetActive(true);
        }

        void Update()
        {
            float loudest = 0f;
            foreach (var rock in rocks)
            {
                if (!rock.go.activeSelf) continue;
                if (MountainLife.Remote) Follow(rock, ref loudest);
                else loudest = Mathf.Max(loudest, rock.body.linearVelocity.magnitude / 8f);
                if (rock.trembling) loudest = Mathf.Max(loudest, 0.7f);
                if (rock.look != null) rock.look.localPosition = rock.trembling ? Random.insideUnitSphere * 0.07f : Vector3.zero;
            }
            MountainLife.Play(sound, loudest > 0.08f, Mathf.Clamp01(loudest));
        }

        void Follow(Rock rock, ref float loudest)
        {
            if (Time.time - rock.track.heard > Forgotten) { rock.go.SetActive(false); return; }
            Vector3 was = rock.go.transform.localPosition;
            rock.track.Step(Time.deltaTime);
            var now = new Vector3(rock.track.x, rock.track.y, rock.track.z);
            Vector3 moved = now - was;
            rock.go.transform.localPosition = now;
            // Rolls as far as it went, rather than sending how it is turned.
            Vector3 axis = Vector3.Cross(Vector3.up, moved);
            if (axis.sqrMagnitude > 1e-8f)
                rock.go.transform.localRotation = Quaternion.AngleAxis(moved.magnitude / rock.radius * Mathf.Rad2Deg, axis) * rock.go.transform.localRotation;
            loudest = Mathf.Max(loudest, moved.magnitude / Mathf.Max(1e-4f, Time.deltaTime) / 8f);
            if (sound != null) sound.transform.localPosition = now;
        }
    }
}
