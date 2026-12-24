using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Downhill.Cars;
using Downhill.Rules.Mountain;
using Downhill.Settings;
using Downhill.World;
using UnityEngine;

namespace Downhill.Replay
{
    /// <summary>
    /// Shows a crash on this machine only, on a copy of the ground it happened on, far away from the game. Nothing here
    /// has a collider, body or network object, and it has a camera of its own, so the game carries on untouched. Destroy
    /// it to stop.
    /// </summary>
    public class CrashTheatre : MonoBehaviour
    {
        /// <summary>Out of sight of everything else, and not over the mountain (see MountainBuilder.Covers).</summary>
        static readonly Vector3 Place = new Vector3(-3000f, 1000f, 0f);
        const float CameraDistance = 11f, CameraHeight = 4.5f, OverGround = 1.5f, Turn = 5f; // metres, and degrees a second
        const float FrameBudget = 4f; // milliseconds spent building in each frame
        const float GiveUpAfter = 30f; // seconds

        /// <summary>The one that covers the game's own view now, or null.</summary>
        public static CrashTheatre OnScreen { get; private set; }
        /// <summary>It is on the screen. Before that it is being built.</summary>
        public bool Playing { get; private set; }
        /// <summary>It is over, or couldn't be built.</summary>
        public bool Done { get; private set; }

        readonly List<Object> made = new List<Object>(); // which Unity doesn't clean up
        readonly List<GhostCar> cars = new List<GhostCar>();
        readonly List<(ReplayPart part, Transform ghost)> parts = new List<(ReplayPart, Transform)>();
        GhostTruck truck;
        CrashClip clip;
        ReplayConfig config;
        ReplayGround ground;
        Camera view, rested;
        int restedDraws; // the rested camera's culling mask
        float building, watched, angle, lastFrame;
        Vector3 lookAt;

        /// <param name="known">The mountain that is there now, which saves planning it again if it is the same one.</param>
        public static CrashTheatre Show(CrashClip clip, ReplayConfig config, GameObject carPrefab, MountainCatalogue catalogue, MountainLayout known)
        {
            var theatre = new GameObject("Crash replay").AddComponent<CrashTheatre>();
            theatre.transform.position = Place;
            theatre.clip = clip;
            theatre.config = config;
            theatre.StartCoroutine(theatre.Build(carPrefab, catalogue, known));
            return theatre;
        }

        /// <summary>Gives the screen and the weather back at once, as Destroy waits for the end of the frame.</summary>
        void OnDisable()
        {
            if (OnScreen == this) OnScreen = null;
            if (rested != null) rested.cullingMask = restedDraws;
            rested = null;
        }

        void OnDestroy()
        {
            foreach (var thing in made) Destroy(thing);
        }

        IEnumerator Build(GameObject carPrefab, MountainCatalogue catalogue, MountainLayout known)
        {
            var planning = Task.Run(() => new ReplayGround(clip, known));
            while (!planning.IsCompleted) yield return null;
            if (planning.IsFaulted)
            {
                Debug.LogException(planning.Exception, this);
                Done = true;
                yield break;
            }
            ground = planning.Result;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var car in clip.cars) cars.Add(new GhostCar(carPrefab, car, transform));
            foreach (var part in clip.parts)
            {
                var ghost = part.kind == ReplayPart.Rock ? CopyRock(catalogue, part.index) : cars[part.car].CopyPart((PartKind)part.kind, part.index, transform);
                if (ghost != null) parts.Add((part, ghost));
            }
            if (clip.truck != null && catalogue != null) truck = new GhostTruck(clip.truck, new TruckRoute(ground.Layout), catalogue, transform, OnMountain);
            yield return null;
            LayGround(PaintMaterial(carPrefab));
            yield return null;

            var stage = new GameObject("Props").transform;
            stage.SetParent(transform, false);
            stage.localPosition = -Origin;
            clock.Restart();
            var blocks = new List<System.Numerics.Vector2>();
            foreach (var prop in ground.Props)
            {
                if (prop.Kind == PropKind.Tree || prop.Kind == PropKind.Boulder) blocks.Add(new System.Numerics.Vector2((float)prop.X - clip.origin.X, (float)prop.Z - clip.origin.Z));
                var model = catalogue != null ? catalogue.Pick(prop.Kind, prop.Look) : null;
                if (model == null) continue;
                MountainBuilder.Stand(Ghost.Copy(model.transform, stage), prop, ground.Layout.Config);
                if (clock.Elapsed.TotalMilliseconds < FrameBudget) continue;
                yield return null;
                clock.Restart();
            }
            angle = ReplayView.BestAngle(clip, blocks, CameraDistance);

            view = new GameObject("Replay camera").AddComponent<Camera>();
            var usual = Camera.main;
            if (usual != null) view.CopyFrom(usual);
            view.targetTexture = null;
            view.clearFlags = CameraClearFlags.Skybox; // MountainWeather makes it a clear day while this is on
            view.fieldOfView = 50f;
            view.depth = (usual != null ? usual.depth : 0f) + 10f; // drawn over it
            view.transform.SetParent(transform, false);
            GraphicsQuality.Cull(view);
            // This one covers it, so drawing both is wasted work.
            if (usual != null && GraphicsQuality.Look.restMainCamera)
            {
                rested = usual;
                restedDraws = usual.cullingMask;
                usual.cullingMask = 0;
            }
            lastFrame = 0f;
            PoseAll(0f, snap: true);
            Playing = true;
            OnScreen = this;
        }

        Vector3 Origin => new Vector3(clip.origin.X, clip.origin.Y, clip.origin.Z);

        /// <summary>The layout's own height, as the truck is long enough to reach past the piece of ground that is shown.</summary>
        Vector3 OnMountain(double x, double z) => new Vector3((float)x, (float)ground.Layout.HeightAt(x, z), (float)z) - Origin;

        Transform CopyRock(MountainCatalogue catalogue, int number)
        {
            var (model, radius) = catalogue != null ? SlidingRocks.LookOf(ground.Layout, catalogue, number) : default;
            if (model == null) return null;
            var holder = new GameObject("Ghost rock").transform;
            holder.SetParent(transform, false);
            holder.gameObject.SetActive(false);
            Ghost.Copy(model.transform, holder).localScale = Vector3.one * radius;
            return holder;
        }

        /// <summary>Any material with URP's Lit shader will do, and the car's paint is sure to be in a build.</summary>
        static Material PaintMaterial(GameObject carPrefab)
        {
            foreach (var r in carPrefab.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && PaintJob.TryPanel(m.name, out _)) return m;
            return null;
        }

        void LayGround(Material like)
        {
            const int n = ReplayGround.Corners;
            var corners = new Vector3[n * n];
            var uv = new Vector2[n * n];
            var triangles = new int[(n - 1) * (n - 1) * 6];
            for (int i = 0, t = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                int at = i * n + j;
                uv[at] = new Vector2(j / (n - 1f), i / (n - 1f));
                corners[at] = new Vector3((float)(ground.X + ground.Size * uv[at].x), ground.Heights[i, j], (float)(ground.Z + ground.Size * uv[at].y)) - Origin;
                if (i == n - 1 || j == n - 1) continue;
                triangles[t++] = at; triangles[t++] = at + n; triangles[t++] = at + 1;
                triangles[t++] = at + 1; triangles[t++] = at + n; triangles[t++] = at + n + 1;
            }
            var mesh = new Mesh { name = "Replay ground", vertices = corners, uv = uv, triangles = triangles }; // few enough corners for 16-bit indices
            made.Add(mesh);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var picture = new Texture2D(ReplayGround.Pixels, ReplayGround.Pixels, TextureFormat.RGB24, true) { name = "Replay ground", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            made.Add(picture);
            picture.SetPixelData(ground.Colors, 0);
            picture.Apply(true, true);

            var go = new GameObject("Ground");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var look = go.AddComponent<MeshRenderer>();
            if (like == null) return;
            var material = new Material(like) { name = "Replay ground" };
            made.Add(material);
            material.SetTexture("_BaseMap", picture);
            material.SetTextureScale("_BaseMap", Vector2.one);
            material.SetTextureOffset("_BaseMap", Vector2.zero);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0f);
            look.sharedMaterial = material;
        }

        void Update()
        {
            if (!Playing && (building += Time.unscaledDeltaTime) > GiveUpAfter) Done = true;
            if (!Playing || Done) return;
            watched += Time.unscaledDeltaTime;
            if (watched >= ReplayView.Length(clip, config)) Done = true; // stays on the last frame until it is destroyed
            PoseAll(ReplayView.ClipSecond(clip, watched, config) * clip.samplesPerSecond, snap: false);
        }

        void PoseAll(float frame, bool snap)
        {
            float seconds = (frame - lastFrame) / clip.samplesPerSecond;
            lastFrame = frame;
            foreach (var car in cars) car.Pose(frame, HeightAt);
            truck?.Pose(frame);
            foreach (var (part, ghost) in parts)
            {
                bool here = part.TryPose(frame, out var pose);
                if (ghost.gameObject.activeSelf != here) ghost.gameObject.SetActive(here);
                if (!here) continue;
                ghost.localPosition = new Vector3(pose.at.X, pose.at.Y, pose.at.Z);
                ghost.localRotation = new Quaternion(pose.turn.X, pose.turn.Y, pose.turn.Z, pose.turn.W);
            }

            // Stays on the last place its car was, if that has gone.
            if (clip.Star.TryPose(Mathf.Clamp(frame, clip.Star.first, clip.Star.Last), out var star))
            {
                var at = new Vector3(star.at.X, star.at.Y + 0.8f, star.at.Z);
                lookAt = snap ? at : Vector3.Lerp(lookAt, at, 1f - Mathf.Exp(-14f * seconds));
            }
            float around = angle + Turn * Mathf.Deg2Rad * watched;
            Vector3 from = lookAt + new Vector3(Mathf.Sin(around) * CameraDistance, CameraHeight, Mathf.Cos(around) * CameraDistance);
            from.y = Mathf.Max(from.y, HeightAt(from) + OverGround);
            view.transform.localPosition = from;
            view.transform.localRotation = Quaternion.LookRotation(lookAt - from);
        }

        /// <summary>The ground at this place, all measured from the clip's origin.</summary>
        float HeightAt(Vector3 at) => ground.HeightAt(at.x + clip.origin.X, at.z + clip.origin.Z) - clip.origin.Y;
    }
}
