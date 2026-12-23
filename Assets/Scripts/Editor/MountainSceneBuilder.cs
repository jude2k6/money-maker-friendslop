using System.Linq;
using Downhill.CameraRig;
using Downhill.Cars;
using Downhill.Debugging;
using Downhill.Rules.Mountain;
using Downhill.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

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
            (PropKind.CliffFlag, new[] { "Scenery/CliffFlag" }),
            (PropKind.CargoBoard, new[] { "Camp/CargoBoard" }),
            (PropKind.RepairBench, new[] { "Camp/RepairBench" }),
            (PropKind.CampLantern, new[] { "Camp/CampLantern" }),
            (PropKind.OilDrum, new[] { "Camp/OilDrum" }),
            (PropKind.Generator, new[] { "Camp/Generator" }),
            (PropKind.TyreStack, new[] { "Camp/TyreStack" }),
            (PropKind.ScrapPile, new[] { "Camp/ScrapPile" }),
            (PropKind.Shack, new[] { "Camp/Shack" }),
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
                Layer(Surface.Trail), Layer(Surface.Grass), Layer(Surface.Scree), Layer(Surface.Trees), Layer(Surface.Cliff),
            };
            catalogue.cover = new[] { Model("Scenery/GrassTuft"), Model("Scenery/ScreeStones"), Model("Scenery/Fern") }; // in the order of CoverKind
            catalogue.animals = new[] { Model("Rides/Goat"), Model("Rides/Cow"), Model("Rides/Pig") }; // in the order of AnimalKind
            catalogue.truck = Model("Vehicles/LoggingTruck");
            catalogue.trailer = Model("Vehicles/LoggingTrailer");
            catalogue.stormMaterial = LoadOrMake($"{Folder}/Storm.mat", StormMaterial);
            EditorUtility.SetDirty(catalogue);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Blended over what is behind it, tinted by its vertices and seen from both sides. An asset rather than made in
        /// play, because a build only keeps the see-through version of the shader if a material in it uses that.
        /// </summary>
        static Material StormMaterial()
        {
            var m = new Material(RenderPipelineSetup.Find(RenderPipelineSetup.ParticleShader));
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            foreach (string pass in new[] { "DepthOnly", "DepthNormalsOnly", "ShadowCaster" }) m.SetShaderPassEnabled(pass, false);
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        static GameObject Model(string name)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models.Folder}/{name}.fbx");
            if (model == null) Debug.LogWarning($"No model {Models.Folder}/{name}.fbx. See Tools/build-models.sh.");
            return model;
        }

        /// <summary>One kind of ground, with the texture GroundPaint makes for it.</summary>
        static TerrainLayer Layer(Surface surface)
        {
            // Not the old "Checker" names, so that a project with those gets these instead.
            var texture = LoadOrMake($"{Folder}/Mountain{surface}Ground.asset", () =>
            {
                const int size = GroundPaint.Size;
                var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { anisoLevel = 4 };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    GroundPaint.Pixel(surface, x, y, out float r, out float g, out float b);
                    t.SetPixel(x, y, new Color(r, g, b, 0f)); // the terrain shader reads alpha as shininess
                }
                t.Apply();
                return t;
            });
            return LoadOrMake($"{Folder}/Mountain{surface}Ground.terrainlayer", () => new TerrainLayer { diffuseTexture = texture, tileSize = Vector2.one * GroundPaint.TileSize(surface) });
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
