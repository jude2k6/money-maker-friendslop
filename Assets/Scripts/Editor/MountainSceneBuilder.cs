using System.Linq;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Debugging;
using Downhill.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Makes MountainTest, a scene that builds a generated mountain when you press Play and puts a car at the
    /// top. Also fills in the catalogue that lets a build do the same. Run from Downhill > Build Mountain Scene.
    /// </summary>
    public static class MountainSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/MountainTest.unity";
        const string Folder = "Assets/Generated";
        const string CataloguePath = Folder + "/MountainCatalogue.asset";

        // Repeats make a model more common.
        static readonly (PropKind kind, string[] models)[] PropModels =
        {
            (PropKind.Tree, new[] { "Scenery/TreePineA", "Scenery/TreePineA", "Scenery/TreePineB", "Scenery/TreePineB", "Scenery/TreeRound", "Scenery/TreeDead" }),
            (PropKind.Boulder, new[] { "Scenery/BoulderA", "Scenery/BoulderB", "Scenery/BoulderC" }),
            (PropKind.Ramp, new[] { "Scenery/Ramp" }),
            (PropKind.TrailMarker, new[] { "Scenery/TrailMarker" }),
            (PropKind.SignJump, new[] { "Scenery/SignJump" }),
            (PropKind.SignDanger, new[] { "Scenery/SignDanger" }),
            (PropKind.SignLeft, new[] { "Scenery/SignArrowLeft" }),
            (PropKind.SignRight, new[] { "Scenery/SignArrowRight" }),
            (PropKind.Arch, new[] { "Scenery/CheckpointArch" }),
            (PropKind.Tent, new[] { "Camp/Tent" }),
            (PropKind.Campfire, new[] { "Camp/Campfire" }),
        };

        [MenuItem("Downhill/Build Mountain Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RenderPipelineSetup.Ensure();
            TowTestSceneBuilder.EnsureFolder("Assets", "Generated");
            TowTestSceneBuilder.EnsureFolder("Assets", "Scenes");
            FillCatalogue();
            GameObject carPrefab = TowTestSceneBuilder.JunkCarPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mountain = new GameObject("Mountain").AddComponent<MountainBuilder>();
            mountain.catalogue = AssetDatabase.LoadAssetAtPath<MountainCatalogue>(CataloguePath); // loaded now, as a new scene can unload it

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var weather = mountain.gameObject.AddComponent<MountainWeather>();
            weather.sun = sun;
            // MountainWeather sets the real fog. Builds only keep the fog shaders if a scene is saved using them.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0f;

            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.name = "Player";
            car.SetActive(false); // MountainTestDrive switches it on
            PrefabUtility.RecordPrefabInstancePropertyModifications(car);
            car.AddComponent<LocalCarInput>();

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.farClipPlane = 1500f;
            camGo.AddComponent<AudioListener>();

            var drive = mountain.gameObject.AddComponent<MountainTestDrive>();
            drive.mountain = mountain;
            drive.car = car.GetComponent<Rigidbody>();
            drive.follow = camGo.AddComponent<FollowCamera>();

            var debug = new GameObject("DebugHud");
            debug.AddComponent<CarDebugHud>().debugCar = car.GetComponent<CarController>();
            debug.AddComponent<TuningPanel>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            // Last, so that the build still opens into NetTest.
            if (EditorBuildSettings.scenes.All(s => s.path != ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = mountain.gameObject;
            Debug.Log($"Built {ScenePath}. Set the seed and number on Mountain, then press Play.");
        }

        /// <summary>
        /// Puts a mountain in the open scene that waits to be told what to build, for the online game. It is well clear
        /// of the test slope, and centred on the origin lengthways, as positions far from there are less exact.
        /// </summary>
        internal static void AddForOnline(Light sun)
        {
            FillCatalogue();
            var mountain = new GameObject("Mountain").AddComponent<MountainBuilder>();
            mountain.transform.position = new Vector3(2000f, 0f, -4000f);
            mountain.catalogue = AssetDatabase.LoadAssetAtPath<MountainCatalogue>(CataloguePath);
            mountain.buildOnStart = false;
            mountain.gameObject.AddComponent<MountainWeather>().sun = sun;
            // As in Build: the scene has to be saved with fog on, or a build leaves the fog shaders out.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0f;
        }

        /// <summary>Lists the models again each time. Materials and layers are only made if missing, so you can edit them.</summary>
        static void FillCatalogue()
        {
            var catalogue = LoadOrMake(CataloguePath, () => ScriptableObject.CreateInstance<MountainCatalogue>());
            catalogue.props = PropModels.Select(p => new MountainCatalogue.Entry { kind = p.kind, models = p.models.Select(Model).Where(m => m != null).ToArray() }).ToArray();
            catalogue.terrainMaterial = LoadOrMake($"{Folder}/MountainTerrain.mat", () => new Material(RenderPipelineSetup.Find(RenderPipelineSetup.TerrainShader)));
            catalogue.terrainMaterial.shader = RenderPipelineSetup.Find(RenderPipelineSetup.TerrainShader); // one made before the switch to URP
            EditorUtility.SetDirty(catalogue.terrainMaterial);
            catalogue.groundPhysics = LoadOrMake($"{Folder}/MountainGround.asset", () => new PhysicsMaterial { dynamicFriction = 0.6f, staticFriction = 0.6f, bounciness = 0f });
            catalogue.layers = new[] // in the order of Rules.Mountain.Surface
            {
                Layer("Trail", new Color(0.55f, 0.43f, 0.3f)),
                Layer("Grass", new Color(0.36f, 0.56f, 0.25f)),
                Layer("Scree", new Color(0.62f, 0.6f, 0.56f)),
                Layer("Trees", new Color(0.18f, 0.32f, 0.16f)),
                Layer("Cliff", new Color(0.33f, 0.31f, 0.33f)),
            };
            EditorUtility.SetDirty(catalogue);
            AssetDatabase.SaveAssets();
        }

        static GameObject Model(string name)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models.Folder}/{name}.fbx");
            if (model == null) Debug.LogWarning($"No model {Models.Folder}/{name}.fbx. See Tools/build-models.sh.");
            return model;
        }

        /// <summary>A checker of two shades, so speed and slope read clearly before there is real art.</summary>
        static TerrainLayer Layer(string name, Color color)
        {
            var texture = LoadOrMake($"{Folder}/Mountain{name}Checker.asset", () =>
            {
                var t = new Texture2D(64, 64, TextureFormat.RGBA32, true);
                Color dark = color * 0.88f;
                dark.a = color.a = 0f; // the terrain shader reads alpha as shininess
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                    t.SetPixel(x, y, (x / 32 + y / 32) % 2 == 0 ? color : dark);
                t.Apply();
                return t;
            });
            return LoadOrMake($"{Folder}/Mountain{name}.terrainlayer", () => new TerrainLayer { diffuseTexture = texture, tileSize = new Vector2(6f, 6f) });
        }

        static T LoadOrMake<T>(string path, System.Func<T> make) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = make();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
