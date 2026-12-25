using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Settings;
using Downhill.World;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.EditorTools.Checks
{
    /// <summary>What the scene builders make: whether it is all there, up to date, whole, and ready for the network.</summary>
    static class CheckFiles
    {
        internal const string NetTest = "Assets/Scenes/NetTest.unity", TowTest = "Assets/Scenes/TowTest.unity", MountainTest = "Assets/Scenes/MountainTest.unity";
        internal const string Car = "Assets/Prefabs/JunkCar.prefab", NetCar = "Assets/Prefabs/JunkCarNet.prefab", Run = "Assets/Prefabs/RunNet.prefab", Catalogue = "Assets/Generated/MountainCatalogue.asset";
        internal const string BuildScenes = "Run Downhill > Build Test Scenes, then Downhill > Build Mountain Scene";
        const string Editor = "Assets/Scripts/Editor/";

        internal static readonly string[] CargoModels = { "Crate", "China", "Fridge", "WeddingCake", "Piano", "PigCrate", "Log", "Sofa" };

        static IEnumerable<string> PrefabPaths()
        {
            foreach (string name in new[] { "JunkCar", "PlayerOnFoot", "LoosePart" }.Concat(CargoModels.Select(m => "Cargo" + m)))
            {
                yield return $"Assets/Prefabs/{name}.prefab";
                yield return $"Assets/Prefabs/{name}Net.prefab";
            }
            yield return Run;
        }

        static readonly string[] ScenePaths = { NetTest, TowTest, MountainTest };

        // ---------- There, and up to date ----------

        internal static void Assets(CheckReport report)
        {
            var wanted = ScenePaths.Concat(PrefabPaths()).Append(Catalogue).ToList();
            var missing = wanted.Where(p => AssetDatabase.LoadMainAssetAtPath(p) == null).ToList();
            report.Judge("Every scene, prefab and catalogue the builders make is there", wanted.Count, missing, BuildScenes);

            // Goes by the files' times. Git gives a pulled script the time of the pull, so what was built before then shows up.
            string tow = Editor + "TowTestSceneBuilder.cs", mountain = Editor + "MountainSceneBuilder.cs", models = Editor + "Models.cs";
            string camp = "Assets/Scripts/World/CampShapes.cs";
            var old = new List<string>();
            void Compare(string made, params string[] by)
            {
                if (!File.Exists(made)) return; // reported above
                var newest = by.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (newest != null && File.GetLastWriteTimeUtc(newest) > File.GetLastWriteTimeUtc(made)) old.Add($"{Path.GetFileName(made)} is older than {Path.GetFileName(newest)}");
            }
            foreach (string prefab in PrefabPaths()) Compare(prefab, tow, models);
            Compare(TowTest, tow, models);
            Compare(NetTest, tow, mountain, models, camp);
            Compare(MountainTest, mountain);
            report.Judge("They were made since the scripts that build them last changed (by file times)", wanted.Count - missing.Count, old,
                BuildScenes + ". Build Mountain Scene alone doesn't remake the car", CheckResult.Warn);

            var listed = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            var wrong = ScenePaths.Where(p => !listed.Contains(p)).Select(p => Path.GetFileName(p) + " isn't in it").ToList();
            if (listed.Count > 0 && listed[0] != NetTest) wrong.Insert(0, $"it starts with {Path.GetFileName(listed[0])}, not NetTest");
            report.Judge("The build has all three scenes, NetTest first", listed.Count + wrong.Count, wrong, BuildScenes);

            // Never saved by its builder, so it can only be looked at while it is open.
            var row = CheckEverything.OpenScenes().Where(s => s.isLoaded).SelectMany(s => s.GetRootGameObjects()).FirstOrDefault(g => g.name == "Moving");
            if (row == null)
            {
                report.Skip("The model gallery", "it isn't a saved scene, and it isn't open. The models themselves are checked below", "To include it, run Downhill > Build Model Gallery and then this again");
                return;
            }
            Whole(report, "The open model gallery", row.scene.GetRootGameObjects());
            Hats(report, "The open model gallery", row.scene.GetRootGameObjects());
        }

        // ---------- Whole ----------

        internal static void Prefabs(CheckReport report)
        {
            var prefabs = PrefabPaths().Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p => p != null).ToList();
            Whole(report, "Prefabs", prefabs);
            Hats(report, "Prefabs", prefabs);

            Bodies(report);
            foreach (string path in new[] { Car, NetCar })
            {
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (car == null) report.Skip(Path.GetFileName(path) + "'s parts", "there is no such prefab", BuildScenes);
                else report.Judge($"{car.name} has every body, mod, wheel, hitch and cargo place", 1, MissingFromCar(car),
                    "Run Downhill > Build Test Scenes. If it stays, a model is missing: see Tools/build-models.sh");
            }

            var run = AssetDatabase.LoadAssetAtPath<GameObject>(Run);
            if (run == null) report.Skip("The run prefab's parts", "there is no such prefab", BuildScenes);
            else
            {
                var without = new[] { typeof(NetworkRun), typeof(NetworkMountain), typeof(NetworkMountainLife), typeof(NetworkCrashReplay) }
                    .Where(t => run.GetComponent(t) == null).Select(t => "no " + t.Name).ToList();
                report.Judge("The run prefab has the run, its mountain, what lives on it and the crash replay", 1, without, "Run Downhill > Build Test Scenes");
            }

            var wrong = new List<string>();
            int parts = 0;
            foreach (var prefab in prefabs)
            {
                if (prefab.TryGetComponent(out WorldCargo cargo))
                {
                    parts++;
                    if (!CargoCatalogue.All.Any(t => t.id == cargo.item.typeId)) wrong.Add($"{prefab.name} is a kind of cargo that doesn't exist, '{cargo.item.typeId}'");
                }
                if (prefab.TryGetComponent(out LoosePart part))
                {
                    parts++;
                    if (part.rides.Length != Enum.GetValues(typeof(RideKind)).Length) wrong.Add($"{prefab.name} has {part.rides.Length} things to ride");
                }
                if (!prefab.TryGetComponent(out PlayerWalker walker)) continue;
                parts++;
                if (walker.model == null || walker.GetComponentInChildren<PlayerRagdoll>(true) == null) wrong.Add($"{prefab.name} has no player model or ragdoll");
            }
            report.Judge("Cargo, loose parts and people have what they need", parts, wrong, "Run Downhill > Build Test Scenes");
            report.Judge("Colliders in the prefabs are valid", prefabs.Sum(p => p.GetComponentsInChildren<Collider>(true).Length), prefabs.SelectMany(BadColliders).ToList(),
                "Run Downhill > Build Test Scenes. If it stays, TowTestSceneBuilder makes them wrong");
        }

        /// <summary>Each body's measurements, in words, and whether both cars have the model that goes with them.</summary>
        static void Bodies(CheckReport report)
        {
            var cars = new[] { Car, NetCar }.Select(AssetDatabase.LoadAssetAtPath<GameObject>).Select(p => p != null ? p.GetComponent<CarBody>() : null).Where(b => b != null).ToList();
            var measured = new List<string>();
            var models = new List<string>();
            foreach (var which in CarBodies.All)
            {
                string name = CarBodies.NameOf(which);
                foreach (var data in cars.Select(c => c.DataOf(which)).Where(d => d != null).Distinct())
                {
                    var wrong = new List<string>();
                    data.Check(BodyShape.Of(which), wrong);
                    measured.AddRange(wrong.Select(w => $"{name}: {w}"));
                    if (data.model == null) models.Add($"{name}: no model in {data.name}");
                }
                foreach (var car in cars)
                {
                    if (car.DataOf(which) == null) measured.Add($"{name}: no measurements on {car.name}");
                    if (CarBodies.IsOutdated(car, which)) models.Add($"{name}: {car.name} doesn't have the model in {car.DataOf(which).name} yet");
                }
                if (cars.Select(c => c.DataOf(which)).Distinct().Count() > 1) measured.Add($"{name}: the two car prefabs use different measurements");
            }
            report.Judge("Every car body's measurements are there and make sense", cars.Count * CarBodies.All.Count(), measured,
                $"Put it right in {CarBodies.Folder}. If an asset is missing, run Downhill > Update Car Bodies. Until then the usual number is used for whatever is missing or makes no sense");
            report.Judge("Both cars have the model that each body's measurements name", cars.Count * CarBodies.All.Count(), models, "Run Downhill > Update Car Bodies");
        }

        static List<string> MissingFromCar(GameObject prefab)
        {
            var wrong = new List<string>();
            void Need(bool ok, string what) { if (!ok) wrong.Add(what); }

            if (prefab.TryGetComponent(out CarBody body))
            {
                Need(body.own.Length >= 2 && body.own.All(p => p != null), "its own body isn't whole"); // how many boxes there are is up to its measurements
                var kinds = (LoanerBody[])Enum.GetValues(typeof(LoanerBody));
                foreach (var kind in kinds)
                {
                    var loaner = (int)kind < body.loaners.Length ? body.loaners[(int)kind] : null;
                    Need(loaner != null, $"no {kind}");
                    if (loaner == null) continue;
                    Need(!loaner.activeSelf, $"the {kind} is switched on");
                }
            }
            else wrong.Add("no CarBody, so it is from before loaners had bodies");

            if (prefab.TryGetComponent(out CarFitter fitter))
            {
                foreach (ModKind kind in Enum.GetValues(typeof(ModKind)))
                    Need(fitter.modModels.Count(m => m.kind == kind && m.model != null) == (kind == ModKind.BigTires ? 4 : 1), $"no {kind} model, or too many");
                Need(fitter.stockWheels.Count(w => w != null) == 4, "its four wheels aren't listed");
            }
            else wrong.Add("no CarFitter");

            if (prefab.TryGetComponent(out CarController car))
            {
                Need(car.wheels.Length == 4 && car.wheels.All(w => w != null && w.visual != null), "a wheel has nothing to show");
                Need(car.frontHitch != null && car.rearHitch != null, "a hitch is missing");
            }
            else wrong.Add("no CarController");
            Need(prefab.TryGetComponent(out CarCargo cargo) && cargo.slots.Length == CargoPlaces.Count, $"it doesn't have {CargoPlaces.Count} places for cargo");
            Need(prefab.TryGetComponent(out CarParts _), "no CarParts, so parts are only found by their names"); // CheckModels goes through them
            Need(prefab.TryGetComponent(out LoosePanels _), "no LoosePanels, so loose doors and bonnets do nothing");
            Need(prefab.TryGetComponent(out CarHorn _) && prefab.TryGetComponent(out CarSound _), "no CarHorn or CarSound, so it is silent");
            Need(prefab.TryGetComponent(out CarDriver driver) && driver.driver != null, "nobody is in the driver's seat");
            return wrong;
        }

        internal static IEnumerable<string> BadColliders(GameObject root)
        {
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                string name = CheckEverything.PathOf(c.transform);
                Vector3 s = c.transform.lossyScale;
                bool flat = c is BoxCollider b && Mathf.Min(b.size.x * s.x, Mathf.Min(b.size.y * s.y, b.size.z * s.z)) <= 0f
                    || c is SphereCollider ball && ball.radius <= 0f || c is CapsuleCollider post && post.radius <= 0f;
                if (flat || !(Mathf.Min(s.x, Mathf.Min(s.y, s.z)) > 0f)) yield return name + " has no size, or is inside out";
                if (!(c is MeshCollider mesh)) continue;
                if (mesh.sharedMesh == null) yield return name + " has no mesh";
                else if (!mesh.convex && c.GetComponentInParent<Rigidbody>(true) is Rigidbody rb && !rb.isKinematic) yield return name + " is a hollow mesh on something that moves";
            }
        }

        /// <summary>No missing scripts, and no reference that is broken or was never set.</summary>
        static void Whole(CheckReport report, string what, IReadOnlyCollection<GameObject> roots)
        {
            var scripts = new List<string>();
            var broken = new List<string>();
            var empty = new List<string>();
            int objects = 0, components = 0;
            foreach (var t in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
            {
                objects++;
                int lost = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (lost > 0) scripts.Add(CheckEverything.PathOf(t));
                foreach (var component in t.GetComponents<Component>())
                {
                    if (component == null || component is Transform) continue;
                    components++;
                    bool ours = component is MonoBehaviour && component.GetType().Namespace is string space && space.StartsWith("Downhill");
                    using var data = new SerializedObject(component);
                    var p = data.GetIterator();
                    while (p.NextVisible(true))
                    {
                        if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue != null || p.name == "m_Script") continue;
                        string name = $"{CheckEverything.PathOf(t)}: {component.GetType().Name}.{p.propertyPath}";
                        if (p.objectReferenceEntityIdValue != EntityId.None) broken.Add(name);
                        else if (ours && ModelRules.IsRequired(component.GetType().Name, p.propertyPath.Split('.')[0])) empty.Add(name);
                    }
                }
            }
            report.Judge(what + " have no missing scripts", objects, scripts, BuildScenes + ". If it stays, a script was renamed or didn't compile");
            report.Judge(what + " have no broken references", components, broken, BuildScenes + ". What they point to was deleted or made again");
            report.Judge(what + ": our scripts have every reference filled in", components, empty, BuildScenes + ". If it stays, the builder never sets it. If it may be empty, add it to ModelRules.MayBeEmpty");
        }

        static void Hats(CheckReport report, string what, IEnumerable<GameObject> roots)
        {
            var wrong = new List<string>();
            int people = 0;
            foreach (var head in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "Head"))
            {
                var hats = head.Cast<Transform>().Where(t => t.name.StartsWith("Hat_")).ToList();
                if (hats.Count == 0) continue; // an animal
                people++;
                int on = hats.Count(h => h.gameObject.activeSelf);
                if (on != 1) wrong.Add($"{CheckEverything.PathOf(head)} shows {on}");
            }
            report.Judge(what + ": every player model shows exactly one hat", people, wrong, "Build it again from the Downhill menu");
        }

        // ---------- Scenes ----------

        internal static void Scenes(CheckReport report)
        {
            foreach (string path in ScenePaths)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!File.Exists(path)) { report.Skip(name, "it hasn't been built", BuildScenes); continue; }
                // Beside the open scenes, so those stay as they are, unsaved changes and all.
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try { Look(report, name, scene); }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        static void Look(CheckReport report, string name, Scene scene)
        {
            Whole(report, name + "'s objects", scene.GetRootGameObjects());
            var wrong = new List<string>();
            void Need(bool ok, string what) { if (!ok) wrong.Add(what); }
            Need(CheckEverything.In<Camera>(scene).Count == 1 && CheckEverything.In<AudioListener>(scene).Count == 1 && CheckEverything.In<FollowCamera>(scene).Count == 1, "it needs one camera, following a car");
            // FollowCamera takes its lens from the object it is on, and the usual setting has to look like the scene.
            foreach (var follow in CheckEverything.In<FollowCamera>(scene))
                Need(follow.TryGetComponent(out Camera lens) && Mathf.Abs(lens.fieldOfView - SettingsRules.UsualThirdPersonFov) < 0.5f, $"its camera doesn't have the usual field of view, {SettingsRules.UsualThirdPersonFov}");
            Need(CheckEverything.In<Light>(scene).Any(l => l.type == LightType.Directional), "no sun");
            var cars = CheckEverything.In<CarController>(scene);
            if (name == "TowTest")
            {
                Need(cars.Count == 2 && cars.Count(c => c.GetComponent<LocalCarInput>() != null) == 1, "it needs a car to drive and a wreck");
                Need(CheckEverything.In<WorldCargo>(scene).Count == CargoModels.Length, "it needs one of each cargo");
                Need(CheckEverything.In<LoosePart>(scene).Count == 3, "it needs three things to ride");
            }
            else
            {
                var mountain = CheckEverything.In<MountainBuilder>(scene).FirstOrDefault();
                Need(mountain != null && mountain.GetComponent<MountainWeather>() != null, "no mountain, or no weather on it");
                if (mountain != null) Need(mountain.buildOnStart == (name == "MountainTest"), mountain.buildOnStart ? "the mountain doesn't wait for the host" : "the mountain won't build itself");
            }
            if (name == "MountainTest") Need(cars.Count == 1 && !cars[0].gameObject.activeSelf && CheckEverything.In<MountainTestDrive>(scene).Count == 1, "it needs one car, switched off until there is ground");
            if (name == "NetTest") Need(cars.Count == 0, "a car is already in it");
            report.Judge(name + " has what the game needs in it", 1, wrong, BuildScenes);

            if (name == "MountainTest") return; // its ground is made in play
            var terrain = CheckEverything.In<Terrain>(scene).FirstOrDefault();
            if (terrain == null || terrain.terrainData == null) { report.Fail(name + " has ground to stand on", "there is no terrain", BuildScenes); return; }
            var ground = terrain.terrainData;
            var unpainted = new List<string>();
            if (!AssetDatabase.Contains(ground)) unpainted.Add("its ground isn't saved");
            if (ground.terrainLayers.Length != 2 || ground.terrainLayers.Any(l => l == null || l.diffuseTexture == null)) unpainted.Add("it needs grass and a trail, each with a picture");
            if (ground.alphamapTextureCount != 1 || ground.alphamapTextures.Any(t => t == null || !AssetDatabase.Contains(t))) unpainted.Add("where the trail goes isn't saved with it");
            report.Judge(name + "'s ground is painted, and that is saved", 1, unpainted, "Run Downhill > Build Test Scenes", CheckResult.Warn);
            var standing = new List<(Transform what, float low, float high)>();
            foreach (var c in cars) standing.Add((c.transform, 0.5f, 2f));
            foreach (var c in CheckEverything.In<WorldCargo>(scene)) standing.Add((c.transform, -0.1f, 0.6f));
            foreach (var p in CheckEverything.In<LoosePart>(scene)) standing.Add((p.transform, -0.1f, 0.6f));
            foreach (var s in CheckEverything.In<NetSession>(scene))
            {
                foreach (var p in s.spawnPoints.Append(s.wreckPoint)) if (p != null) standing.Add((p, 0.5f, 2f));
                foreach (var p in s.cargoPoints) if (p != null) standing.Add((p, -0.1f, 0.6f));
            }
            var garage = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Garage");
            if (garage != null) foreach (Transform prop in garage.transform) standing.Add((prop, -0.1f, 0.1f));
            var off = new List<string>();
            foreach (var (what, low, high) in standing)
            {
                float up = what.position.y - terrain.transform.position.y - terrain.SampleHeight(what.position);
                if (!(up >= low && up <= high)) off.Add($"{what.name} is {up:0.0} m above it");
            }
            report.Judge($"{name}: cars, cargo, rides, spawn points and the garage start just on the ground", standing.Count, off, BuildScenes);
        }

        // ---------- Network ----------

        internal static void Network(CheckReport report)
        {
            var wrong = new List<string>();
            var ids = new Dictionary<uint, string>();
            int count = 0;
            foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || !prefab.TryGetComponent(out NetworkObject net)) continue;
                count++;
                if (net.PrefabIdHash == 0) wrong.Add(prefab.name + " has no network id");
                else if (ids.TryGetValue(net.PrefabIdHash, out string other)) wrong.Add($"{prefab.name} has the same id as {other}");
                else ids[net.PrefabIdHash] = prefab.name;
            }
            report.Judge("Every network prefab has an id of its own", count, wrong, "Right-click the prefab > Reimport, then run Downhill > Build Test Scenes again");

            if (!File.Exists(NetTest)) { report.Skip("What NetTest spawns", "it hasn't been built", BuildScenes); return; }
            var scene = EditorSceneManager.OpenPreviewScene(NetTest);
            try
            {
                var bad = new List<string>();
                int spawned = 0;
                void Need(bool ok, string what) { if (!ok) bad.Add(what); }
                void Spawns<T>(GameObject prefab, string what) where T : Component
                {
                    spawned++;
                    if (prefab == null) bad.Add($"no {what} prefab");
                    else if (!AssetDatabase.Contains(prefab) || !prefab.TryGetComponent(out NetworkObject _) || !prefab.TryGetComponent(out T _)) bad.Add($"{prefab.name} isn't a network {what} prefab");
                }
                var manager = CheckEverything.In<NetworkManager>(scene).FirstOrDefault();
                var session = CheckEverything.In<NetSession>(scene).FirstOrDefault();
                if (manager == null || session == null || manager.NetworkConfig == null) bad.Add("no NetworkManager with a NetSession and settings");
                else
                {
                    Need(manager.NetworkConfig.NetworkTransport != null, "no transport");
                    Need(manager.NetworkConfig.ConnectionApproval, "connection approval is off, so there is no player cap");
                    Spawns<NetworkCar>(manager.NetworkConfig.PlayerPrefab, "car");
                    Spawns<NetworkWalker>(session.walkerPrefab, "walker");
                    Spawns<NetworkRun>(session.runPrefab, "run");
                    Spawns<NetworkLoosePart>(session.partPrefab, "loose part");
                    foreach (var cargo in session.cargoPrefabs) Spawns<NetworkCargo>(cargo, "cargo");
                    Need(session.cargoPrefabs.Length == CargoModels.Length && session.cargoPoints.Length == CargoModels.Length, "it needs one of each cargo and a place for each");
                    Need(session.cargoPrefabs.All(p => p == null || !p.TryGetComponent(out WorldCargo its) || its.item.Type.live == p.TryGetComponent(out LiveCargo _)), "live cargo has no LiveCargo, so it can't break out or be heard");
                    Need(session.cargoPrefabs.Where(p => p != null).Distinct().Count() == session.cargoPrefabs.Length, "a cargo prefab is in it twice");
                    Need(session.spawnPoints.Length == NetSession.MaxPlayers, $"it needs {NetSession.MaxPlayers} spawn points");
                }
                report.Judge("NetTest hands NetSession everything it registers and spawns", spawned, bad, "Run Downhill > Build Test Scenes");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
