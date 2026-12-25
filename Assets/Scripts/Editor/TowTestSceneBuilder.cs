using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Debugging;
using Downhill.Haptics;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Radio;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Towing;
using Downhill.World;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Builds the towing prototype from code: a test mountain with a trail, off-road bumps,
    /// trees, a ramp and a ravine; local and networked junk car prefabs; and two scenes:
    /// NetTest (host or join, one car each) and TowTest (one player, no
    /// networking). Both have a wreck to tow. Run from Downhill > Build Test Scenes.
    /// Re-running overwrites the generated assets.
    /// </summary>
    public static class TowTestSceneBuilder
    {
        const string GenFolder = "Assets/Generated";
        const string ScenePath = "Assets/Scenes/TowTest.unity";
        const string NetScenePath = "Assets/Scenes/NetTest.unity";
        internal const string PrefabPath = "Assets/Prefabs/JunkCar.prefab";
        internal const string NetPrefabPath = "Assets/Prefabs/JunkCarNet.prefab";
        const string WalkerPath = "Assets/Prefabs/PlayerOnFoot.prefab", NetWalkerPath = "Assets/Prefabs/PlayerOnFootNet.prefab";

        // Mountain shape, in metres.
        const float Width = 160f, Length = 600f, MaxHeight = 160f, TopHeight = 150f;
        const int HeightRes = 513, AlphaRes = 256;
        const float TrailHalfWidth = 6f, TrailBlend = 6f;

        [MenuItem("Downhill/Build Test Scenes")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RenderPipelineSetup.Ensure();

            EnsureFolder("Assets", "Generated");
            EnsureFolder("Assets", "Scenes");
            EnsureFolder("Assets", "Prefabs");

            var mats = new Materials();
            TerrainData mountain = BuildMountainData();
            GameObject localPrefab = BuildCarPrefab(mats, PrefabPath, BuildWalkerPrefab(mats, WalkerPath, network: false), network: false);
            GameObject netWalker = BuildWalkerPrefab(mats, NetWalkerPath, network: true);
            GameObject netPrefab = BuildCarPrefab(mats, NetPrefabPath, netWalker, network: true);

            BuildNetScene(mountain, mats, netPrefab, netWalker, BuildCargoPrefabs(mats, network: true), BuildRunPrefab(), BuildPartPrefab(network: true));
            BuildLocalScene(mountain, mats, localPrefab, BuildCargoPrefabs(mats, network: false), BuildPartPrefab(network: false));

            // NetTest first: it's what the Linux build opens into.
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(NetScenePath, true),
                new EditorBuildSettingsScene(ScenePath, true),
            };
            foreach (var other in EditorBuildSettings.scenes) // such as MountainTest
                if (other.path != NetScenePath && other.path != ScenePath) scenes.Add(other);
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            // Unity doesn't write a prefab that came out the same, and Check Everything would go on calling it out of date.
            foreach (string made in System.IO.Directory.GetFiles("Assets/Prefabs", "*.prefab")) System.IO.File.SetLastWriteTimeUtc(made, System.DateTime.UtcNow);
            Debug.Log($"Built {NetScenePath} and {ScenePath}. Open NetTest to host or join, or TowTest to drive alone.");
        }

        static Terrain BuildEnvironment(TerrainData mountain, Materials mats)
        {
            var go = Terrain.CreateTerrainGameObject(mountain);
            go.name = "TestMountain";
            go.GetComponent<TerrainCollider>().sharedMaterial = mats.ground;
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = mats.terrain;
            BuildProps(terrain, mats);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            return terrain;
        }

        static void BuildNetScene(TerrainData mountain, Materials mats, GameObject netPrefab, GameObject netWalker, GameObject[] cargo, GameObject run, GameObject part)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Terrain terrain = BuildEnvironment(mountain, mats);

            var points = new GameObject("SpawnPoints").transform;
            var spawns = new Transform[NetSession.MaxPlayers];
            for (int i = 0; i < spawns.Length; i++)
                spawns[i] = TrailMarker(terrain, points, "Spawn" + i, 24f - i * 7f, i % 2 == 0 ? -2f : 2f);
            Transform wreckPoint = TrailMarker(terrain, points, "WreckPoint", 150f, 4f);
            MountainSceneBuilder.AddForOnline(GameObject.Find("Sun").GetComponent<Light>());
            BuildGarage(terrain);

            var netGo = new GameObject("NetworkManager");
            var net = netGo.AddComponent<NetworkManager>();
            var transport = netGo.AddComponent<UnityTransport>();
            if (net.NetworkConfig == null) net.NetworkConfig = new NetworkConfig();
            net.NetworkConfig.NetworkTransport = transport;
            net.NetworkConfig.PlayerPrefab = netPrefab;
            net.NetworkConfig.ConnectionApproval = true;
            var session = netGo.AddComponent<NetSession>();
            session.spawnPoints = spawns;
            session.wreckPoint = wreckPoint;
            session.walkerPrefab = netWalker;
            session.cargoPrefabs = cargo;
            session.runPrefab = run;
            session.partPrefab = part;
            session.cargoPoints = CargoMarkers(terrain, points);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.farClipPlane = 1500f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<FollowCamera>(); // targets the local car once it spawns
            camGo.transform.SetPositionAndRotation(spawns[0].position + new Vector3(0f, 6f, -10f), Quaternion.Euler(20f, 0f, 0f));

            var debug = new GameObject("DebugHud");
            debug.AddComponent<CarDebugHud>();
            debug.AddComponent<TuningPanel>();

            EditorSceneManager.SaveScene(scene, NetScenePath);
        }

        // Where the crew starts a run, and waits while a mountain is built. Beside the trail, next to the spawn points.
        const float GarageZ = 14f, GarageOffset = -15f, GarageHalfSize = 6f, GarageBlend = 4f;

        /// <summary>The base garage at the top of the test slope. The same props stand at the bottom of every mountain (StageProps.AddGarage).</summary>
        static void BuildGarage(Terrain terrain)
        {
            var root = new GameObject("Garage").transform;
            float x = TrailCenterX(GarageZ) + GarageOffset;
            void Put(PropKind kind, float across, float along, float yaw)
            {
                var go = Models.Add("Camp/" + kind, root);
                if (go == null) go = new GameObject(kind.ToString());
                go.transform.SetParent(root);
                go.transform.SetPositionAndRotation(GroundPoint(terrain, x + across, GarageZ + along), Quaternion.Euler(0f, yaw, 0f));
                CampShapes.AddTo(go, kind);
            }
            Put(PropKind.Shack, -1.5f, 0f, 90f); // open towards the trail
            Put(PropKind.RepairBench, 3f, 4.5f, 180f);
            Put(PropKind.CampLantern, 5f, 4.5f, 180f);
            Put(PropKind.TyreStack, 2f, -4f, 90f);
            Put(PropKind.OilDrum, 3f, -4.5f, 90f);
            Put(PropKind.Generator, -1.5f, -4.5f, 90f);
        }

        static Transform TrailMarker(Terrain terrain, Transform parent, string name, float z, float xOffset)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent);
            Vector3 dir = new Vector3(TrailCenterX(z + 1f) - TrailCenterX(z), 0f, 1f).normalized;
            t.SetPositionAndRotation(GroundPoint(terrain, TrailCenterX(z) + xOffset, z) + Vector3.up * 1.2f, Quaternion.LookRotation(dir));
            return t;
        }

        static void BuildLocalScene(TerrainData mountain, Materials mats, GameObject prefab, GameObject[] cargo, GameObject part)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Terrain terrain = BuildEnvironment(mountain, mats);

            CarController player = SpawnCar(prefab, terrain, "Player", 20f, 0f, new Color(0.75f, 0.15f, 0.12f));
            CarController wreck = SpawnCar(prefab, terrain, "Wreck", 150f, 4f, new Color(0.45f, 0.3f, 0.18f));

            player.gameObject.AddComponent<LocalCarInput>();

            // The wreck starts broken so there is something worth towing.
            wreck.damage.EnsureArrays();
            wreck.damage.axleBend = 0.6f;
            wreck.damage.wheelLoose[0] = 0.8f;
            wreck.damage.wheelDetached[3] = true;
            wreck.damage.loosePanels = CarPanels.Bonnet | CarPanels.LeftDoor | CarPanels.FrontBumper;
            wreck.parked = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(wreck);
            if (wreck.TryGetComponent(out CarDriver nobody))
            {
                nobody.Occupied = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(nobody);
            }

            var seat = wreck.GetComponent<CarBoarding>();
            seat.Wrecked = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(seat);

            var points = CargoMarkers(terrain, new GameObject("Cargo").transform);
            for (int i = 0; i < cargo.Length; i++) PrefabUtility.InstantiatePrefab(cargo[i], points[i]);

            // One of each thing to ride, across the trail just below the start.
            var rides = new GameObject("Rides").transform;
            for (int i = 0; i < 3; i++) // the car door comes off a car
            {
                var ride = ((GameObject)PrefabUtility.InstantiatePrefab(part, TrailMarker(terrain, rides, "Ride" + i, 26f, (i - 1) * 2.5f))).GetComponent<LoosePart>();
                ride.transform.parent.position += Vector3.down * 1.05f;
                ride.kind = PartKind.Ride;
                ride.index = i;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ride);
            }

            BuildCamera(player);

            var debug = new GameObject("DebugHud");
            debug.AddComponent<CarDebugHud>().debugCar = player;
            debug.AddComponent<TuningPanel>();

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // ---------- Mountain ----------

        static float TrailCenterX(float z) => Width * 0.5f + 25f * Mathf.Sin(z / 70f) + 10f * Mathf.Sin(z / 23f + 1f);

        /// <summary>Height of the trail line: gentle at the top, steepest mid-mountain, flat run-out at the bottom.</summary>
        static float BaseHeight(float z)
        {
            float zc = Mathf.Min(z, Length - 40f);
            float drop = 0.12f * zc + 0.18f * Length / Mathf.PI * (1f - Mathf.Cos(Mathf.PI * zc / Length));
            return TopHeight - drop * 0.95f;
        }

        /// <summary>0 on the trail, 1 fully off-road.</summary>
        static float OffRoad(float x, float z) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TrailHalfWidth, TrailHalfWidth + TrailBlend, Mathf.Abs(x - TrailCenterX(z))));

        static float Height(float x, float z)
        {
            float off = OffRoad(x, z);
            float rolling = (Mathf.PerlinNoise(x / 18f + 10f, z / 18f + 10f) - 0.5f) * 5f;
            float scree = (Mathf.PerlinNoise(x / 3f + 50f, z / 3f + 50f) - 0.5f) * 0.6f;
            float h = BaseHeight(z) + off * (rolling + scree);

            // Ravine on the right side through the middle of the mountain: obvious death.
            float trail = TrailCenterX(z);
            float ravineX = trail + 28f;
            float along = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 190f, z)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(410f, 450f, z)));
            float across = 1f - Mathf.Clamp01(Mathf.Abs(x - ravineX) / 9f);
            h -= along * Mathf.SmoothStep(0f, 1f, across) * 30f;

            // Level ground for the garage, as high as the trail beside it.
            float away = Mathf.Max(Mathf.Abs(x - TrailCenterX(GarageZ) - GarageOffset), Mathf.Abs(z - GarageZ)) - GarageHalfSize;
            h = Mathf.Lerp(BaseHeight(GarageZ), h, Mathf.SmoothStep(0f, 1f, away / GarageBlend));

            return Mathf.Clamp(h, 0f, MaxHeight);
        }

        static TerrainData BuildMountainData()
        {
            var data = new TerrainData { heightmapResolution = HeightRes, alphamapResolution = AlphaRes };
            data.size = new Vector3(Width, MaxHeight, Length);

            var heights = new float[HeightRes, HeightRes];
            for (int zi = 0; zi < HeightRes; zi++)
            for (int xi = 0; xi < HeightRes; xi++)
            {
                float x = xi / (HeightRes - 1f) * Width;
                float z = zi / (HeightRes - 1f) * Length;
                heights[zi, xi] = Height(x, z) / MaxHeight;
            }
            data.SetHeights(0, 0, heights);

            // Before it is painted: Unity's own terrain tools warn that painting first can leave the paint in the wrong pictures.
            ReplaceAsset(data, $"{GenFolder}/TestMountain.asset");
            data.terrainLayers = new[]
            {
                MakeLayer("Grass", new Color(0.32f, 0.5f, 0.24f), new Color(0.28f, 0.45f, 0.2f)),
                MakeLayer("Trail", new Color(0.55f, 0.43f, 0.3f), new Color(0.5f, 0.38f, 0.26f)),
            };
            var alpha = new float[AlphaRes, AlphaRes, 2];
            for (int zi = 0; zi < AlphaRes; zi++)
            for (int xi = 0; xi < AlphaRes; xi++)
            {
                float off = OffRoad(xi / (AlphaRes - 1f) * Width, zi / (AlphaRes - 1f) * Length);
                alpha[zi, xi, 0] = off;
                alpha[zi, xi, 1] = 1f - off;
            }
            data.SetAlphamaps(0, 0, alpha);
            return data;
        }

        static TerrainLayer MakeLayer(string name, Color a, Color b)
        {
            // Checker texture so speed and slope read clearly before there is real art.
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = name + "Checker" };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                Color c = ((x / 32) + (y / 32)) % 2 == 0 ? a : b;
                c.a = 0f; // the terrain shader reads alpha as shininess
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            ReplaceAsset(tex, $"{GenFolder}/{name}Checker.asset");

            var layer = new TerrainLayer { diffuseTexture = tex, tileSize = new Vector2(6f, 6f) };
            ReplaceAsset(layer, $"{GenFolder}/{name}.terrainlayer");
            return layer;
        }

        static Vector3 GroundPoint(Terrain t, float x, float z)
        {
            var p = new Vector3(x, 0f, z) + t.GetPosition();
            p.y = t.SampleHeight(p) + t.GetPosition().y;
            return p;
        }

        static void BuildProps(Terrain terrain, Materials mats)
        {
            var root = new GameObject("Props").transform;
            var rng = new System.Random(1234);
            var looks = new System.Random(5678); // separate, so changing the models never moves the props
            string[] treeModels = { "TreePineA", "TreePineA", "TreePineB", "TreePineB", "TreeRound", "TreeDead" };
            string[] boulderModels = { "BoulderA", "BoulderB", "BoulderC" };

            // Tree lines: tight slaloms off the trail.
            var trees = new GameObject("Trees").transform;
            trees.SetParent(root);
            for (int i = 0; i < 400; i++)
            {
                float z = (float)rng.NextDouble() * (Length - 60f) + 30f;
                float x = (float)rng.NextDouble() * Width;
                float clearance = Mathf.Abs(x - TrailCenterX(z));
                if (clearance < TrailHalfWidth + 4f) continue;
                if (Mathf.PerlinNoise(x / 30f, z / 30f) < 0.45f) continue; // cluster trees into groves

                var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.name = "Tree";
                trunk.transform.SetParent(trees);
                float h = 3f + (float)rng.NextDouble() * 2f;
                trunk.transform.localScale = new Vector3(0.5f, h, 0.5f);
                trunk.transform.position = GroundPoint(terrain, x, z) + Vector3.up * (h - 0.3f);
                trunk.GetComponent<Renderer>().sharedMaterial = mats.bark;
                trunk.isStatic = true;
                var branches = trunk.AddComponent<Branches>(); // from the middle of the trunk, which stands h - 0.3 up
                branches.reach = CargoSnag.BranchReach * h / 4f;
                branches.from = 1.2f * h / 4f - (h - 0.3f);
                branches.to = 5f * h / 4f - (h - 0.3f);

                var model = Models.Add("Scenery/" + treeModels[looks.Next(treeModels.Length)], trees);
                if (model == null) continue;
                Models.HideShape(trunk);
                model.transform.SetPositionAndRotation(GroundPoint(terrain, x, z), RandomYaw(looks));
                model.transform.localScale = Vector3.one * (h / 4f); // h runs from 3 to 5
                Models.SetStatic(model);
            }

            // A jump on the trail and a few boulders.
            AddRamp(terrain, root, 230f, mats.wood);
            AddRamp(terrain, root, 420f, mats.wood);
            for (int i = 0; i < 40; i++)
            {
                float z = (float)rng.NextDouble() * (Length - 60f) + 30f;
                float x = TrailCenterX(z) + (rng.Next(2) == 0 ? -1f : 1f) * (TrailHalfWidth + 3f + (float)rng.NextDouble() * 20f);
                var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                rock.name = "Boulder";
                rock.transform.SetParent(root);
                float s = 1f + (float)rng.NextDouble() * 2f;
                rock.transform.localScale = new Vector3(s, s * 0.7f, s);
                rock.transform.position = GroundPoint(terrain, x, z);
                rock.GetComponent<Renderer>().sharedMaterial = mats.rock;
                rock.isStatic = true;

                var model = Models.Add("Scenery/" + boulderModels[looks.Next(boulderModels.Length)], root);
                if (model == null) continue;
                Models.HideShape(rock);
                model.transform.SetPositionAndRotation(rock.transform.position, RandomYaw(looks));
                model.transform.localScale = new Vector3(s, s * 0.7f, s) * 0.5f; // models have radius 1, the sphere has 0.5
                Models.SetStatic(model);
            }
        }

        static Quaternion RandomYaw(System.Random rng) => Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

        static void AddRamp(Terrain terrain, Transform parent, float z, Material mat)
        {
            float x = TrailCenterX(z);
            Vector3 ground = GroundPoint(terrain, x, z);
            Vector3 dir = new Vector3(TrailCenterX(z + 1f) - x, 0f, 1f).normalized;
            Vector3 normal = terrain.terrainData.GetInterpolatedNormal(x / Width, z / Length);

            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "Ramp";
            ramp.transform.SetParent(parent);
            ramp.transform.localScale = new Vector3(5f, 0.6f, 7f);
            Quaternion onSlope = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, normal), normal);
            ramp.transform.rotation = onSlope * Quaternion.Euler(-14f, 0f, 0f);
            ramp.transform.position = ground + normal * 0.6f;
            ramp.GetComponent<Renderer>().sharedMaterial = mat;
            ramp.isStatic = true;

            var model = Models.Add("Scenery/Ramp", parent);
            if (model == null) return;
            Models.HideShape(ramp);
            model.transform.SetPositionAndRotation(ground, onSlope);
            Models.SetStatic(model);
        }

        // ---------- Car ----------

        /// <summary>
        /// The offline junk car, built if it isn't there yet. An existing one is left alone, because building it
        /// again replaces materials that the networked car shares.
        /// </summary>
        internal static GameObject JunkCarPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            RenderPipelineSetup.Ensure();
            EnsureFolder("Assets", "Generated");
            EnsureFolder("Assets", "Prefabs");
            var mats = new Materials();
            return BuildCarPrefab(mats, PrefabPath, BuildWalkerPrefab(mats, WalkerPath, network: false), network: false);
        }

        static GameObject BuildCarPrefab(Materials mats, string path, GameObject walker, bool network)
        {
            var root = new GameObject(network ? "JunkCarNet" : "JunkCar");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1200f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var shape = AddBodies(root, path, mats).ShapeWith(null);
            var paint = root.AddComponent<CarPaint>();

            var car = root.AddComponent<CarController>();
            car.emptyMass = rb.mass;
            string[] names = { "FL", "FR", "RL", "RR" };
            car.wheels = new CarController.Wheel[4];
            for (int i = 0; i < 4; i++)
            {
                var pos = CarFitter.WheelMount(shape, default, i);
                var pivot = new GameObject("Wheel_" + names[i]).transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = pos - Vector3.up * car.restLength;

                var mesh = Part(pivot, "Mesh", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.7f, 0.125f, 0.7f), mats.tire);
                mesh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                mesh.GetComponent<Collider>().enabled = false; // turned on only if the wheel is knocked off
                if (Models.Add("Vehicles/Wheel", pivot) != null) Models.HideShape(mesh);

                car.wheels[i] = new CarController.Wheel
                {
                    name = names[i],
                    localPosition = pos,
                    steers = i < 2,
                    driven = true,
                    visual = pivot,
                };
            }

            car.frontHitch = Marker(root.transform, "FrontHitch", new Vector3(0f, shape.hitchHeight, shape.frontHitch));
            car.rearHitch = Marker(root.transform, "RearHitch", new Vector3(0f, shape.hitchHeight, shape.rearHitch));

            root.AddComponent<CarDamage>();
            root.AddComponent<CarLoad>();
            root.AddComponent<CarCargo>();
            root.AddComponent<CarLights>();
            root.AddComponent<CarRadio>();
            root.AddComponent<CarHaptics>();
            root.AddComponent<CarAnimator>();
            var player = Models.Add("Characters/Player", root.transform);
            if (player != null) root.AddComponent<CarDriver>().driver = player.AddComponent<PlayerAnimator>();

            root.AddComponent<CarBoarding>().walkerPrefab = walker.GetComponent<PlayerWalker>();

            var ropeGo = new GameObject("TowRopeLine");
            ropeGo.transform.SetParent(root.transform, false);
            var line = ropeGo.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = 0.07f;
            line.sharedMaterial = mats.rope;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.enabled = false;
            root.AddComponent<TowRope>().line = line;
            root.AddComponent<CarHorn>();
            root.AddComponent<CarSound>();

            AddMods(car);
            AddParts(root, path);

            if (TryReadProjectTuning(out var tuning)) tuning.ApplyTo(car);

            if (network)
            {
                AddNetworkBody(root);
                var netCar = root.AddComponent<NetworkCar>();
                netCar.paint = paint;
            }

            return SavePrefab(root, path, network);
        }

        /// <summary>Puts the player's own body and every loaner on the car, with the loaners switched off. CarFitter shows the right one.</summary>
        static CarBody AddBodies(GameObject root, string path, Materials mats)
        {
            var body = root.AddComponent<CarBody>();
            // Whatever the prefab this replaces points at stays.
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            CarBodies.FillIn(body, old != null ? old.GetComponent<CarBody>() : null);
            body.own = AddBody(root.transform, body, null, mats).ToArray();

            var kinds = (LoanerBody[])System.Enum.GetValues(typeof(LoanerBody));
            body.loaners = new GameObject[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                var holder = new GameObject("Loaner" + BodyShape.Of(kinds[i]).model);
                holder.transform.SetParent(root.transform, false);
                AddBody(holder.transform, body, kinds[i], mats);
                holder.SetActive(false);
                body.loaners[i] = holder;
            }
            return body;
        }

        /// <summary>The model and its colliders. The boxes stay as the colliders; the model is only for looks.</summary>
        static System.Collections.Generic.List<GameObject> AddBody(Transform parent, CarBody body, LoanerBody? which, Materials mats)
        {
            var parts = new System.Collections.Generic.List<GameObject>();
            foreach (var box in body.ShapeWith(which).boxes)
            {
                var part = Part(parent, box.name, PrimitiveType.Cube, new Vector3(0f, box.y, box.z), new Vector3(box.width, box.height, box.length),
                    box.name == "Cabin" ? mats.glass : mats.paint);
                part.GetComponent<Collider>().sharedMaterial = mats.carBody;
                parts.Add(part);
            }
            var model = CarBodies.AddModel(body, which, parent);
            if (model == null) return parts;
            foreach (var part in parts) Models.HideShape(part);
            parts.Add(model);
            return parts;
        }

        /// <summary>
        /// The list of which parts of the models the car uses, empty at first, as they are found by name. What somebody has
        /// filled in on the prefab this replaces is put back, by where each part was and what it was called.
        /// </summary>
        internal static void AddParts(GameObject root, string path)
        {
            var parts = root.AddComponent<CarParts>();
            parts.loaners = new BodyParts[System.Enum.GetValues(typeof(LoanerBody)).Length];
            for (int i = 0; i < parts.loaners.Length; i++) parts.loaners[i] = new BodyParts();

            var old = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (old == null || !old.TryGetComponent(out CarParts before)) return;
            using var from = new SerializedObject(before);
            using var to = new SerializedObject(parts);
            var p = from.GetIterator();
            while (p.Next(true))
            {
                if (p.propertyPath.StartsWith("m_")) continue;
                var same = to.FindProperty(p.propertyPath);
                if (same == null) continue;
                if (p.propertyType == SerializedPropertyType.ArraySize) same.intValue = p.intValue;
                if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null) continue;
                var was = p.objectReferenceValue;
                if (was is Component part)
                {
                    var now = root.transform.Find(AnimationUtility.CalculateTransformPath(part.transform, old.transform));
                    was = now != null ? now.GetComponent(part.GetType()) : null;
                    if (was == null) Debug.LogWarning($"{root.name}'s CarParts pointed at {part.name} for {p.propertyPath}, which is gone. It is found by its usual name now.");
                }
                same.objectReferenceValue = was;
            }
            to.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Puts every mod on the car, hidden. CarFitter shows the fitted ones, since a build of the game can't
        /// load models by path. They are modelled in the car's own space, except the tyre, which goes on a wheel.
        /// </summary>
        static void AddMods(CarController car)
        {
            var models = new System.Collections.Generic.List<CarFitter.ModModel>();
            void Add(ModKind kind, Transform parent)
            {
                var model = Models.Add("Vehicles/Mod" + kind, parent);
                if (model == null) return;
                // The lift kit's springs follow the wheels instead.
                if (kind != ModKind.LiftKit && model.GetComponentInChildren<ModelJoint>(true) != null) model.AddComponent<RattleAnimator>();
                model.SetActive(false);
                models.Add(new CarFitter.ModModel { kind = kind, model = model });
            }

            foreach (ModKind kind in System.Enum.GetValues(typeof(ModKind)))
                if (kind != ModKind.BigTires) Add(kind, car.transform);

            var stockWheels = new System.Collections.Generic.List<GameObject>();
            foreach (var wheel in car.wheels)
            {
                Add(ModKind.BigTires, wheel.visual);
                var stock = wheel.visual.Find("Wheel");
                if (stock != null) stockWheels.Add(stock.gameObject);
            }

            var fitter = car.gameObject.AddComponent<CarFitter>();
            fitter.modModels = models.ToArray();
            fitter.stockWheels = stockWheels.ToArray();
        }

        /// <summary>A player out of their car: a capsule that gets about, with the player model inside it.</summary>
        static GameObject BuildWalkerPrefab(Materials mats, string path, bool network)
        {
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 75f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.height = 1.62f;
            capsule.radius = 0.28f;
            capsule.center = new Vector3(0f, 0.81f, 0f);
            capsule.sharedMaterial = mats.player;

            var walker = root.AddComponent<PlayerWalker>();
            var player = Models.Add("Characters/Player", root.transform);
            if (player != null)
            {
                walker.model = player.AddComponent<PlayerAnimator>();
                player.AddComponent<PlayerRagdoll>();
            }
            else
            {
                var shape = Part(root.transform, "Shape", PrimitiveType.Capsule, capsule.center, new Vector3(0.56f, 0.81f, 0.56f), mats.paint);
                Object.DestroyImmediate(shape.GetComponent<Collider>());
            }

            if (network)
            {
                AddNetworkBody(root);
                root.AddComponent<NetworkWalker>();
            }
            return SavePrefab(root, path, network);
        }

        // ---------- Cargo ----------

        // Each kind and its model. The last two go between two cars.
        static readonly (string type, string model)[] CargoKinds =
        {
            ("crate", "Crate"), ("china", "China"), ("fridge", "Fridge"), ("wedding_cake", "WeddingCake"), ("piano", "Piano"),
            ("pig", "PigCrate"), ("log", "Log"), ("sofa", "Sofa"),
        };

        static GameObject[] BuildCargoPrefabs(Materials mats, bool network)
        {
            var prefabs = new GameObject[CargoKinds.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                var (type, model) = CargoKinds[i];
                string path = $"Assets/Prefabs/Cargo{model}{(network ? "Net" : "")}.prefab";
                prefabs[i] = BuildCargoPrefab(mats, path, CargoCatalogue.Get(type), model, network);
            }
            return prefabs;
        }

        static GameObject BuildCargoPrefab(Materials mats, string path, CargoType type, string modelName, bool network)
        {
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = type.weightKg;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var look = Models.Add("Cargo/" + modelName, root.transform);
            if (look != null) look.AddComponent<RattleAnimator>();
            else
            {
                look = Part(root.transform, "Shape", PrimitiveType.Cube, Vector3.up * 0.4f, Vector3.one * 0.8f, mats.wood);
                Object.DestroyImmediate(look.GetComponent<Collider>());
            }
            var renderers = look.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds; // the prefab is at the origin, so these are local too
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var box = root.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;

            root.AddComponent<WorldCargo>().item = new CargoItem { typeId = type.id, value = type.value };
            if (type.live)
            {
                // Sideways, as the crate is modelled for. After the box, so that nothing sticking out counts.
                var pig = Models.Add("Rides/Pig", root.transform);
                if (pig != null)
                {
                    pig.transform.localScale *= 0.85f;
                    pig.transform.SetLocalPositionAndRotation(Vector3.up * 0.1f, Quaternion.Euler(0f, 90f, 0f));
                }
                var live = root.AddComponent<LiveCargo>();
                live.crate = look;
                live.animal = pig;
            }
            if (network)
            {
                AddNetworkBody(root);
                root.AddComponent<NetworkCargo>();
            }
            return SavePrefab(root, path, network);
        }

        /// <summary>Anything lying about that isn't cargo. LoosePart gives it its look and shape in play.</summary>
        static GameObject BuildPartPrefab(bool network)
        {
            string path = $"Assets/Prefabs/LoosePart{(network ? "Net" : "")}.prefab";
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            root.AddComponent<Rigidbody>().interpolation = RigidbodyInterpolation.Interpolate;
            root.AddComponent<BoxCollider>();
            root.AddComponent<Sled>();
            var rides = new GameObject[4]; // in RideKind order
            foreach (var (kind, model) in new[] { (RideKind.ShoppingCart, "ShoppingCart"), (RideKind.Sled, "Sled"), (RideKind.TeaTray, "TeaTray"), (RideKind.CarDoor, "CarDoorSled") })
                rides[(int)kind] = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models.Folder}/Rides/{model}.fbx");
            root.AddComponent<LoosePart>().rides = rides;
            if (network)
            {
                AddNetworkBody(root);
                root.AddComponent<NetworkLoosePart>();
            }
            return SavePrefab(root, path, network);
        }

        /// <summary>Places for one of each kind, along both sides of the trail just below the start.</summary>
        static Transform[] CargoMarkers(Terrain terrain, Transform parent)
        {
            var points = new Transform[CargoKinds.Length];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = TrailMarker(terrain, parent, "Cargo" + i, 30f + i / 2 * 3f, i % 2 == 0 ? -4.5f : 4.5f);
                points[i].position += Vector3.down * 1.05f; // markers are at car height, and a drop from there would chip the china
            }
            return points;
        }

        static GameObject BuildRunPrefab()
        {
            const string path = "Assets/Prefabs/RunNet.prefab";
            var root = new GameObject("RunNet");
            root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkRun>();
            root.AddComponent<NetworkMountain>();
            root.AddComponent<NetworkMountainLife>();
            root.AddComponent<NetworkCrashReplay>();
            return SavePrefab(root, path, network: true);
        }

        /// <summary>The host simulates it. Clients get its position through NetworkTransform, and NetworkRigidbody makes their copy kinematic.</summary>
        static void AddNetworkBody(GameObject root)
        {
            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;
            root.AddComponent<NetworkRigidbody>();
        }

        static GameObject SavePrefab(GameObject root, string path, bool network)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            if (network)
            {
                // NetworkObject computes its prefab hash in OnValidate on import. Spawning fails with a 0 hash.
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.GetComponent<NetworkObject>().PrefabIdHash == 0)
                    Debug.LogError($"{path} has no NetworkObject GlobalObjectIdHash. Right-click it > Reimport, then run Build Test Scenes again.");
            }
            return prefab;
        }

        static CarController SpawnCar(GameObject prefab, Terrain terrain, string name, float z, float xOffset, Color color)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            float x = TrailCenterX(z) + xOffset;
            Vector3 dir = new Vector3(TrailCenterX(z + 1f) - TrailCenterX(z), 0f, 1f).normalized;
            go.transform.SetPositionAndRotation(GroundPoint(terrain, x, z) + Vector3.up * 1.2f, Quaternion.LookRotation(dir));
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);

            var paint = go.GetComponent<CarPaint>();
            paint.Color = color;
            PrefabUtility.RecordPrefabInstancePropertyModifications(paint);
            return go.GetComponent<CarController>();
        }

        static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static Transform Marker(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        static void BuildCamera(CarController target)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.farClipPlane = 800f;
            go.AddComponent<AudioListener>();
            var follow = go.AddComponent<FollowCamera>();
            follow.target = target.GetComponent<Rigidbody>();
            follow.SnapToTarget();
        }

        // ---------- Tuning ----------

        static bool TryReadProjectTuning(out CarTuning tuning)
        {
            tuning = null;
            if (!System.IO.File.Exists(CarTuning.ProjectPath)) return false;
            tuning = CarTuning.FromJson(System.IO.File.ReadAllText(CarTuning.ProjectPath));
            Debug.Log($"Applied tuning from {CarTuning.ProjectPath}");
            return true;
        }

        [MenuItem("Downhill/Apply Saved Tuning To Car Prefab")]
        public static void ApplyTuningToPrefab()
        {
            if (!TryReadProjectTuning(out var tuning))
            {
                Debug.LogWarning($"No {CarTuning.ProjectPath} yet. Press Save in the F10 tuning panel during play first.");
                return;
            }
            foreach (string path in new[] { PrefabPath, NetPrefabPath })
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                tuning.ApplyTo(root.GetComponent<CarController>());
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                Debug.Log($"Applied saved tuning to {path}");
            }
        }

        // ---------- Assets ----------

        class Materials
        {
            public readonly Material paint = Mat(CarPaint.MaterialName, new Color(0.75f, 0.15f, 0.12f));
            public readonly Material glass = Mat("Glass", new Color(0.6f, 0.75f, 0.8f), seeThrough: true);
            public readonly Material tire = Mat("Tire", new Color(0.08f, 0.08f, 0.08f));
            public readonly Material rope = Mat("Rope", new Color(0.9f, 0.75f, 0.2f));
            public readonly Material bark = Mat("Bark", new Color(0.35f, 0.24f, 0.15f));
            public readonly Material rock = Mat("Rock", new Color(0.5f, 0.5f, 0.52f));
            public readonly Material wood = Mat("RampWood", new Color(0.7f, 0.55f, 0.3f));
            public readonly Material terrain = ReplaceAsset(new Material(RenderPipelineSetup.Find(RenderPipelineSetup.TerrainShader)), $"{GenFolder}/TestTerrain.mat");
            public readonly PhysicsMaterial carBody = PhysMat("CarBody", 0.25f, 0.1f);
            public readonly PhysicsMaterial ground = PhysMat("Ground", 0.6f, 0f);
            // Slippery against everything, so they don't stick to walls. PlayerWalker does its own gripping.
            public readonly PhysicsMaterial player = PhysMat("Player", 0f, 0f, PhysicsMaterialCombine.Minimum);
        }

        static Material Mat(string name, Color color, bool seeThrough = false)
        {
            var m = new Material(RenderPipelineSetup.Find(RenderPipelineSetup.LitShader)) { name = name, color = color };
            if (seeThrough) ModelImportSettings.MakeSeeThrough(m);
            return ReplaceAsset(m, $"{GenFolder}/{name}.mat");
        }

        static PhysicsMaterial PhysMat(string name, float friction, float bounce, PhysicsMaterialCombine combine = PhysicsMaterialCombine.Average)
        {
            var m = new PhysicsMaterial(name)
            {
                dynamicFriction = friction,
                staticFriction = friction,
                bounciness = bounce,
                frictionCombine = combine,
            };
            return ReplaceAsset(m, $"{GenFolder}/{name}PhysicsMaterial.asset");
        }

        static T ReplaceAsset<T>(T asset, string path) where T : Object
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        internal static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
        }

    }
}
