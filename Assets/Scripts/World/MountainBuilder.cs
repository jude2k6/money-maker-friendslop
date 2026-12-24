using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Mountain;
using Downhill.Settings;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Downhill.World
{
    /// <summary>
    /// Builds a whole mountain from a seed, on every machine alike: one terrain per stage, top stage first,
    /// with its props. The sums run on other threads, and Unity gets the results a little each frame.
    /// World position is the layout's own: x across, z downhill, heights in metres above the base.
    /// </summary>
    public class MountainBuilder : MonoBehaviour
    {
        public MountainCatalogue catalogue;
        [Tooltip("Same seed and number, same mountain.")]
        public ulong seed = 12345;
        [Tooltip("1 is the first mountain of a run. Later ones are steeper and more hazardous."), Min(1)]
        public int mountainNumber = 1;
        [Tooltip("Added to whatever the seed rolls, for trying them out.")]
        public MountainModifiers extraModifiers;
        public bool buildOnStart = true;
        [Tooltip("Milliseconds per frame spent placing things while building.")]
        public float frameBudget = 6f;
        [Tooltip("How far away grass, stones and ferns are drawn, metres.")]
        public float coverDistance = 90f;

        public MountainLayout Layout { get; private set; }
        /// <summary>What this mountain has, or None before it is planned.</summary>
        public MountainModifiers Modifiers => Layout == null ? MountainModifiers.None : Layout.Modifiers | extraModifiers;
        /// <summary>How many stages can be driven on so far, counting from the top.</summary>
        public int StagesReady { get; private set; }
        /// <summary>A stage has its ground and all its props. Gives its index.</summary>
        public event Action<int> StageReady;

        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>(); // assets made here, which Unity doesn't clean up
        readonly Stopwatch frame = new Stopwatch();
        Terrain above;
        Mesh rampShape;
        TerrainLayer[] layers;

        void Awake()
        {
            // Here rather than in the scene, so that every mountain has its animals and hazards.
            if (!TryGetComponent(out MountainLife _)) gameObject.AddComponent<MountainLife>();
        }

        void Start()
        {
            if (buildOnStart) Build(seed, mountainNumber);
        }

        void OnEnable() => CarController.SurfaceUnder = SurfaceUnder;

        void OnDisable()
        {
            // Unless another mountain has already taken over.
            if (CarController.SurfaceUnder == SurfaceUnder) { CarController.SurfaceUnder = null; CarController.Icy = false; }
        }

        void OnDestroy() => FreeAssets();

        /// <summary>
        /// What a wheel is on. Things standing on the mountain, such as ramps, grip like its trail. Null for anything
        /// that isn't part of it, such as the slope where players wait, which must stay dry when the mountain is icy, or that
        /// has gone since the wheel felt it, such as a crate.
        /// </summary>
        Surface? SurfaceUnder(RaycastHit hit)
        {
            if (Layout == null || hit.collider == null || !hit.collider.transform.IsChildOf(transform)) return null;
            if (!(hit.collider is TerrainCollider)) return Surface.Trail;
            Vector3 p = transform.InverseTransformPoint(hit.point);
            return Layout.SurfaceAt(p.x, p.z);
        }

        /// <summary>
        /// Whether this place is on the mountain, or will be once it is built. Only goes by how far across it is,
        /// which is enough to tell it from the slope where players wait.
        /// </summary>
        public bool Covers(Vector3 world)
        {
            const float margin = 200f; // a camera can be a little way outside
            float x = transform.InverseTransformPoint(world).x, width = (float)(Layout?.Config ?? DefaultConfig).width;
            return x > -margin && x < width + margin;
        }

        static readonly MountainConfig DefaultConfig = new MountainConfig();
        /// <summary>How wide mountains are, before one is planned.</summary>
        internal double DefaultWidth => DefaultConfig.width;

        /// <summary>Whether the stage at this place has been built. Only means anything where Covers is true.</summary>
        public bool HasGroundAt(Vector3 world) =>
            Layout != null && StagesReady > 0 && (StagesReady == Layout.Stages.Length || transform.InverseTransformPoint(world).z < Layout.Stages[StagesReady - 1].MaxZ);

        /// <summary>Starts building, replacing any mountain that is already there.</summary>
        public void Build(ulong newSeed, int number)
        {
            StopAllCoroutines();
            foreach (Transform child in transform) Destroy(child.gameObject);
            FreeAssets();
            above = null;
            Layout = null;
            StagesReady = 0;
            seed = newSeed;
            mountainNumber = number;

            string problem = catalogue == null ? "there is none" : catalogue.Problem();
            if (problem != null)
            {
                Debug.LogError($"Can't build a mountain from this catalogue: {problem}. Run Downhill > Build Mountain Scene.", this);
                return;
            }
            StartCoroutine(BuildAll());
        }

        void FreeAssets()
        {
            foreach (var asset in made) Destroy(asset);
            made.Clear();
        }

        IEnumerator BuildAll()
        {
            var clock = Stopwatch.StartNew();
            ulong forSeed = seed;
            int number = mountainNumber;
            var planning = Task.Run(() => MountainGenerator.Build(forSeed, number));
            while (!planning.IsCompleted) yield return null;
            if (Failed(planning)) yield break;
            var layout = Layout = planning.Result;

            rampShape = RampShape();
            made.Add(rampShape);
            bool icy = (Modifiers & MountainModifiers.Ice) != 0;
            CarController.Icy = icy;
            layers = icy ? Array.ConvertAll(catalogue.layers, Frosted) : catalogue.layers;

            bool rockslides = (Modifiers & MountainModifiers.Rockslides) != 0;
            foreach (var stage in layout.Stages)
            {
                var sampling = Task.Run(() =>
                {
                    var g = new StageGround(layout, stage);
                    return (ground: g, props: StageProps.For(layout, g, rockslides), cover: Array.ConvertAll(CoverKinds, k => GroundCover.For(layout, g, k)));
                });
                while (!sampling.IsCompleted) yield return null;
                if (Failed(sampling)) yield break;

                var root = new GameObject("Stage" + (stage.Index + 1)).transform;
                root.SetParent(transform, false);
                yield return BuildTerrain(sampling.Result.ground, sampling.Result.cover, root);
                AddWalls(layout, sampling.Result.ground, root);
                yield return PlaceProps(sampling.Result.props, root);

                StagesReady = stage.Index + 1;
                Debug.Log($"Mountain {number} (seed {forSeed}): stage {StagesReady} of {layout.Stages.Length} ready after {clock.Elapsed.TotalSeconds:F1} s.");
                StageReady?.Invoke(stage.Index);
            }
        }

        bool Failed(Task task)
        {
            if (!task.IsFaulted) return false;
            Debug.LogException(task.Exception, this);
            return true;
        }

        // ---------- Ground ----------

        static readonly CoverKind[] CoverKinds = (CoverKind[])Enum.GetValues(typeof(CoverKind));

        IEnumerator BuildTerrain(StageGround ground, int[][,] cover, Transform root)
        {
            var stage = ground.Stage;
            // Taken from where the next stage starts, so that rounding to floats can't open a gap.
            float startZ = (float)stage.MinZ, endZ = (float)stage.MaxZ;

            var data = new TerrainData { name = root.name };
            made.Add(data);
            data.heightmapResolution = ground.HeightResolution;
            data.alphamapResolution = ground.SurfaceResolution;
            data.size = new Vector3((float)stage.SizeX, (float)ground.SizeY, endZ - startZ); // after the resolution, which resets it
            for (int i = 0; i < ground.Heights.Length; i++)
            {
                data.SetHeightsDelayLOD(0, i * StageGround.BandRows, ground.Heights[i]);
                yield return null;
            }
            data.SyncHeightmap();
            yield return null;

            data.terrainLayers = layers;
            for (int i = 0; i < ground.Surfaces.Length; i++)
            {
                data.SetAlphamaps(0, i * StageGround.BandRows, ground.Surfaces[i]);
                yield return null;
            }

            AddCover(data, cover);
            yield return null;

            // Only now, so that the collider is made once, from the finished heights.
            var go = new GameObject("Terrain");
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, (float)ground.BaseY, startZ);
            var terrain = go.AddComponent<Terrain>();
            terrain.allowAutoConnect = false; // the neighbours are set here
            terrain.materialTemplate = catalogue.terrainMaterial;
            // Instanced drawing is faster, but five layers need a second, hidden shader, and a build
            // could strip the instanced version of that one.
            terrain.drawInstanced = false;
            terrain.terrainData = data;
            terrain.detailObjectDistance = coverDistance * GraphicsQuality.Look.coverShare;
            var collider = go.AddComponent<TerrainCollider>();
            collider.sharedMaterial = catalogue.groundPhysics;
            collider.terrainData = data;

            // Keeps the level of detail the same on both sides of the seam. Unity's "top" is +z, so downhill.
            if (above != null)
            {
                above.SetNeighbors(null, terrain, null, above.bottomNeighbor);
                terrain.SetNeighbors(null, null, null, above);
            }
            above = terrain;
            yield return null;
        }

        /// <summary>
        /// Grass, stones and ferns. Unity draws them in batches near the camera only, with no objects or colliders, so
        /// hundreds of thousands cost little.
        /// </summary>
        void AddCover(TerrainData data, int[][,] cover)
        {
            var kinds = new List<DetailPrototype>();
            var counts = new List<int[,]>();
            for (int i = 0; i < cover.Length && i < catalogue.cover.Length; i++)
            {
                if (catalogue.cover[i] == null) continue;
                var kind = new DetailPrototype
                {
                    prototype = catalogue.cover[i], usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = 0.8f, maxWidth = 1.5f, minHeight = 0.8f, maxHeight = 1.4f, noiseSpread = 0.1f, alignToGround = 0.7f, positionJitter = 1f,
                    healthyColor = Color.white, dryColor = Color.white,
                };
                if (!kind.Validate(out string problem))
                {
                    Debug.LogWarning($"The mountain has no {CoverKinds[i]}: {problem}", catalogue);
                    continue;
                }
                kinds.Add(kind);
                counts.Add(cover[i]);
            }
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            data.SetDetailResolution(GroundCover.Resolution, GroundCover.PerPatch);
            data.detailPrototypes = kinds.ToArray();
            for (int i = 0; i < counts.Count; i++) data.SetDetailLayer(0, 0, i, counts[i]);
        }

        /// <summary>Invisible walls, because nothing else stops a car driving off the edge of the terrain.</summary>
        void AddWalls(MountainLayout layout, StageGround ground, Transform root)
        {
            const float thick = 10f, extra = 200f; // well above the highest ground
            var stage = ground.Stage;
            float width = (float)stage.SizeX, length = (float)stage.SizeZ, height = (float)ground.SizeY + extra;
            float middleZ = (float)stage.MinZ + length / 2f, middleY = (float)ground.BaseY + height / 2f;
            var walls = new GameObject("Walls");
            walls.transform.SetParent(root, false);
            void Wall(float x, float z, float sizeX, float sizeZ)
            {
                var box = walls.AddComponent<BoxCollider>();
                box.center = new Vector3(x, middleY, z);
                box.size = new Vector3(sizeX, height, sizeZ);
            }
            Wall(-thick / 2f, middleZ, thick, length);
            Wall(width + thick / 2f, middleZ, thick, length);
            if (stage.Index == 0) Wall(width / 2f, (float)stage.MinZ - thick / 2f, width, thick);
            if (stage.Index == layout.Stages.Length - 1) Wall(width / 2f, (float)stage.MaxZ + thick / 2f, width, thick);
        }

        /// <summary>A paler, bluer copy of a layer, so an icy mountain looks it. A texture that can't be read stays as it is.</summary>
        TerrainLayer Frosted(TerrainLayer layer)
        {
            var from = layer.diffuseTexture;
            if (from == null || !from.isReadable) return layer;
            var pixels = from.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                float alpha = pixels[i].a; // the terrain shader reads it as shininess
                pixels[i] = Color.Lerp(pixels[i], new Color(0.86f, 0.93f, 1f), 0.6f);
                pixels[i].a = alpha;
            }
            var texture = new Texture2D(from.width, from.height, TextureFormat.RGBA32, true) { name = from.name + "Icy" };
            texture.SetPixels(pixels);
            texture.Apply();
            made.Add(texture);
            var icy = Instantiate(layer);
            icy.diffuseTexture = texture;
            made.Add(icy);
            return icy;
        }

        // ---------- Props ----------

        IEnumerator PlaceProps(List<Prop> props, Transform root)
        {
            var parent = new GameObject("Props").transform;
            parent.SetParent(root, false);
            var missing = new HashSet<PropKind>();
            frame.Restart();
            foreach (var prop in props)
            {
                Place(prop, parent, missing);
                if (frame.Elapsed.TotalMilliseconds < frameBudget) continue;
                yield return null;
                frame.Restart();
            }
            foreach (var kind in missing) Debug.LogWarning($"The catalogue has no model for {kind}, so it can be hit but not seen.", catalogue);
        }

        void Place(in Prop prop, Transform parent, HashSet<PropKind> missing)
        {
            var model = catalogue.Pick(prop.Kind, prop.Look);
            if (model == null) missing.Add(prop.Kind);
            var go = model != null ? Instantiate(model, parent) : new GameObject();
            if (model == null) go.transform.SetParent(parent, false);
            go.name = prop.Kind.ToString();

            Stand(go.transform, prop, Layout.Config);
            // Only what draws them: the preset stops the camera drawing this layer far off.
            if (prop.Kind == PropKind.Tree)
                foreach (var part in go.GetComponentsInChildren<Renderer>(true)) part.gameObject.layer = GraphicsQuality.SceneryLayer;
            AddCollider(go, prop.Kind);
        }

        /// <summary>Puts a prop's model where it goes, in the mountain's own space. The crash replay uses it too.</summary>
        internal static void Stand(Transform model, in Prop prop, MountainConfig config)
        {
            var forward = new Vector3((float)prop.DirX, (float)prop.RiseAhead, (float)prop.DirZ);
            var right = new Vector3((float)prop.DirZ, (float)prop.RiseRight, -(float)prop.DirX);
            model.localPosition = new Vector3((float)prop.X, (float)prop.Y, (float)prop.Z);
            model.localRotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
            // The ramp model is as long and wide as the default config's ramp.
            model.localScale = prop.Kind == PropKind.Ramp ? new Vector3((float)config.rampHalfWidth * 2f / RampWidth, 1f, (float)config.rampLength / RampLength)
                : Vector3.one * (float)prop.Size;
        }

        /// <summary>Simple shapes that match the models, in the model's own metres. Signs and markers only notice being hit, so cars knock them flat without slowing.</summary>
        void AddCollider(GameObject go, PropKind kind)
        {
            switch (kind)
            {
                case PropKind.Tree:
                    Post(go, 0f, 0.25f, 5f);
                    var branches = go.AddComponent<Branches>();
                    float size = go.transform.localScale.y;
                    branches.reach = Downhill.Cargo.CargoSnag.BranchReach * size;
                    branches.from = 1.2f * size;
                    branches.to = 5f * size;
                    break;
                case PropKind.Boulder:
                    // Scaled to the layout's radius. The models are lumpy and mostly a little smaller than that, and
                    // clipping the edge of a rock feels fairer than hitting thin air.
                    go.AddComponent<SphereCollider>().radius = 0.8f;
                    break;
                case PropKind.Ramp:
                    // A new MeshCollider takes the model's own mesh first, which a build can't read and complains about.
                    var look = go.GetComponent<MeshFilter>();
                    Mesh shown = look != null ? look.sharedMesh : null;
                    if (look != null) look.sharedMesh = null;
                    var ramp = go.AddComponent<MeshCollider>();
                    ramp.convex = true;
                    ramp.sharedMesh = rampShape;
                    if (look != null) look.sharedMesh = shown;
                    break;
                case PropKind.Arch:
                    foreach (float x in new[] { -7f, 7f })
                    {
                        Post(go, x, 0.25f, 8f);
                        var foot = go.AddComponent<BoxCollider>(); // the drum and tyre round it
                        foot.center = new Vector3(x + Mathf.Sign(x) * 0.2f, 0.4f, 0f);
                        foot.size = new Vector3(1.4f, 1f, 0.9f);
                    }
                    break;
                case PropKind.Tent:
                    var tent = go.AddComponent<BoxCollider>();
                    tent.center = new Vector3(0f, 0.7f, 0f);
                    tent.size = new Vector3(1.8f, 1.4f, 3f);
                    break;
                case PropKind.TrailMarker:
                case PropKind.CliffFlag:
                    KnockOver.AddTo(go, 0.15f, 1.6f);
                    break;
                case PropKind.SignJump:
                case PropKind.SignDanger:
                case PropKind.SignLeft:
                case PropKind.SignRight:
                    KnockOver.AddTo(go, 0.6f, 2.4f);
                    break;
                case PropKind.Campfire:
                    if (go.transform.childCount > 0) go.AddComponent<CampfireAnimator>();
                    break;
                default:
                    CampShapes.AddTo(go, kind);
                    break;
            }
        }

        /// <summary>An upright capsule that starts a little underground.</summary>
        static void Post(GameObject go, float x, float radius, float height)
        {
            const float buried = 0.5f;
            var post = go.AddComponent<CapsuleCollider>();
            post.radius = radius;
            post.height = height + buried;
            post.center = new Vector3(x, (height - buried) / 2f, 0f);
        }

        const float RampWidth = 5f, RampLength = 7f, RampRise = 1.7f; // as in Tools/blender/scenery.py

        /// <summary>A solid wedge under the ramp model's deck. It carries on underground, so there is no step on to it.</summary>
        static Mesh RampShape()
        {
            const float x = RampWidth / 2f, z = RampLength / 2f, under = -0.6f;
            var mesh = new Mesh { name = "RampCollider" };
            mesh.vertices = new[]
            {
                new Vector3(-x, 0f, -z), new Vector3(x, 0f, -z), new Vector3(-x, RampRise, z), new Vector3(x, RampRise, z),
                new Vector3(-x, under, -z), new Vector3(x, under, -z), new Vector3(-x, under, z), new Vector3(x, under, z),
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 1, 2, 3, // deck
                4, 5, 6, 5, 7, 6, // underneath
                0, 1, 4, 1, 5, 4, // back
                2, 6, 3, 3, 6, 7, // front
                0, 4, 2, 2, 4, 6, // left
                1, 3, 5, 3, 7, 5, // right
            };
            return mesh;
        }
    }
}
