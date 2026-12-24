using System.IO;
using Downhill.Animation;
using Downhill.Cars;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Finds and places the models made by Tools/blender. They are visuals only: the game keeps its
    /// own simple colliders, and falls back to plain shapes for any model that is missing.
    /// </summary>
    public static class Models
    {
        public const string Folder = "Assets/Art/Models";

        /// <summary>Adds a model such as "Vehicles/JunkCar" under a parent, at its origin. Null if there is no such file.</summary>
        public static GameObject Add(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.fbx");
            if (asset == null)
            {
                Debug.LogWarning($"No model {Folder}/{name}.fbx, so a plain shape is used. See Tools/build-models.sh.");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = Path.GetFileName(name);
            PlayerAnimator.ShowHat(go.transform, 0); // the player model has every hat on at once
            return go;
        }

        /// <summary>Stops a primitive from drawing but keeps its collider.</summary>
        public static void HideShape(GameObject primitive)
        {
            Object.DestroyImmediate(primitive.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(primitive.GetComponent<MeshFilter>());
        }

        public static void SetStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
        }

        [MenuItem("Downhill/Build Model Gallery")]
        public static void BuildGallery()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RenderPipelineSetup.Ensure();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            float z = 0f;
            foreach (string category in AssetDatabase.GetSubFolders(Folder))
            {
                var row = new GameObject(Path.GetFileName(category)).transform;
                row.gameObject.AddComponent<JointPreview>(); // press Play to see everything move
                float x = 0f, depth = 0f;
                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { category }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var go = Add($"{row.name}/{Path.GetFileNameWithoutExtension(path)}", row);
                    var renderers = go.GetComponentsInChildren<Renderer>();
                    if (renderers.Length == 0) continue;
                    Bounds b = renderers[0].bounds;
                    foreach (var r in renderers) b.Encapsulate(r.bounds);
                    go.transform.position = new Vector3(x - b.min.x, 0f, z - b.min.z);
                    x += b.size.x + 1.5f;
                    depth = Mathf.Max(depth, b.size.z);
                }
                z += depth + 3f;
            }
            BuildShow(z + 2f);
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>A last row of players, animals, cargo and loaner cars moving as they do in the game.</summary>
        static void BuildShow(float z)
        {
            var row = new GameObject("Moving").transform;
            // Something for the tumbling one to land on.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(row);
            floor.transform.localScale = new Vector3(64f, 1f, 6f);
            floor.transform.position = new Vector3(28f, -0.5f, z);

            float x = 0f;
            ModelShow Act(string model, string name)
            {
                var go = Add(model, row);
                if (go == null) return null;
                go.name = name;
                go.transform.position = new Vector3(x, 0f, z);
                x += model.StartsWith("Characters") ? 2f : 3f;
                if (model.StartsWith("Characters")) go.AddComponent<PlayerAnimator>();
                else go.AddComponent<AnimalAnimator>();
                return go.AddComponent<ModelShow>();
            }
            Act("Characters/Player", "Standing");
            if (Act("Characters/Player", "Talking") is ModelShow talk) talk.talk = true;
            if (Act("Characters/Player", "Walking") is ModelShow walk) walk.speed = 1.4f;
            if (Act("Characters/Player", "Running") is ModelShow run) run.speed = 4.5f;
            if (Act("Characters/Player", "Carrying") is ModelShow carry) { carry.speed = 1.1f; carry.carry = true; carry.kg = 40f; }
            if (Act("Characters/Player", "Straining") is ModelShow strain) { strain.speed = 1.1f; strain.carry = true; strain.kg = 250f; }
            if (Act("Characters/Player", "Sprinting") is ModelShow sprint) sprint.speed = 7f;
            if (Act("Characters/Player", "Sideways") is ModelShow sideways) { sideways.speed = 3f; sideways.way = Vector3.right; }
            if (Act("Characters/Player", "Turning") is ModelShow turning) turning.turn = 90f;
            if (Act("Characters/Player", "Jumping") is ModelShow jumping) jumping.jump = 0.9f;
            if (Act("Characters/Player", "Jumping with a crate") is ModelShow hopping) { hopping.jump = 0.9f; hopping.carry = true; hopping.kg = 40f; }
            if (Act("Characters/Player", "Falling") is ModelShow fall) fall.fall = true;
            if (Act("Characters/Player", "Tumbling") is ModelShow tumble) { tumble.tumble = true; tumble.gameObject.AddComponent<PlayerRagdoll>(); }
            Act("Rides/Goat", "Goat grazing");
            if (Act("Rides/Pig", "Pig walking") is ModelShow pig) pig.speed = 1f;
            if (Act("Rides/Cow", "Cow panicking") is ModelShow cow) { cow.speed = 4.5f; cow.panic = true; }

            var fire = Add("Camp/Campfire", row);
            if (fire != null)
            {
                fire.transform.position = new Vector3(x, 0f, z);
                fire.AddComponent<CampfireAnimator>();
            }
            x += 3f;
            foreach (string loose in new[] { "Cargo/WeddingCake", "Cargo/Fridge", "Cargo/Sofa", "Vehicles/GolfCart", "Vehicles/MilkFloat", "Vehicles/Hearse" })
            {
                var go = Add(loose, row);
                if (go == null) continue;
                go.transform.position = new Vector3(x, 0.3f, z);
                go.AddComponent<RattleAnimator>();
                go.AddComponent<ModelShow>().shake = true;
                x += loose.StartsWith("Cargo") ? 2.5f : 4f;
            }
        }
    }

    /// <summary>Import settings for the generated models: still meshes, nothing else.</summary>
    class ModelImportSettings : AssetPostprocessor
    {
        // Raise this when the settings change, or models that are already imported keep the old ones.
        public override uint GetVersion() => 4;
        // After URP's own (-980), which picks the shader and makes everything solid.
        public override int GetPostprocessOrder() => 0;

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = assetPath.StartsWith(Models.Folder + "/Vehicles/"); // BodyStretch bends them to the wheelbase
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; // the way that gives URP materials
        }

        // Switched on here, though black, so builds keep the glowing version of the shader. See Glow.
        // Not OnPostprocessMaterial, which Unity only calls for the older way of importing materials (ImportStandard).
        void OnPreprocessMaterialDescription(MaterialDescription description, Material material, AnimationClip[] clips)
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            if (!material.HasProperty("_BaseColor")) return; // imported before URP was on. RenderPipelineSetup imports it again
            string name = description.materialName;
            // A mountain has thousands of the same few trees, drawn together in batches. Builds only keep the
            // shader that does this if a material asks for it.
            if (assetPath.StartsWith(Models.Folder + "/Scenery/")) material.enableInstancing = true;
            if (name.StartsWith("Glass")) MakeSeeThrough(material);
            if (!name.StartsWith(Glow.Headlight) && !name.StartsWith(Glow.Taillight)) return;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
            // URP works the keyword out again from this flag after importing, and switches it off without it.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        }

        /// <summary>What URP's Lit inspector does when you pick Transparent.</summary>
        internal static void MakeSeeThrough(Material material)
        {
            Color c = material.GetColor("_BaseColor");
            c.a = 0.2f; // a driver in first person looks out through it
            material.SetColor("_BaseColor", c);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            // Premultiplied, so reflections stay bright however clear the glass is.
            foreach (string from in new[] { "_SrcBlend", "_SrcBlendAlpha" }) material.SetFloat(from, (float)UnityEngine.Rendering.BlendMode.One);
            foreach (string to in new[] { "_DstBlend", "_DstBlendAlpha" }) material.SetFloat(to, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false); // or it would be dark behind the glass
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        // The model kit stores each moving part's joints as a custom property called "joint".
        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] names, object[] values)
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            int i = System.Array.IndexOf(names, "joint");
            if (i >= 0) go.AddComponent<ModelJoint>().axes = ModelJoint.Parse((string)values[i]);
        }

        // Rusty paint is a texture, and the models are made without coordinates to lay one on. Each face takes them
        // from the two axes it lies across, so patches stay the same size everywhere. Added here, so they are still
        // there on meshes bent to a wheelbase.
        static void AddPaintCoordinates(GameObject root)
        {
            const float metres = 1.6f; // across one copy of the texture
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 toRoot = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3[] vertices = mesh.vertices, normals = mesh.normals;
                if (normals.Length != vertices.Length) continue;
                var uv = new Vector2[vertices.Length];
                for (int i = 0; i < uv.Length; i++)
                {
                    Vector3 p = toRoot.MultiplyPoint3x4(vertices[i]) / metres, n = toRoot.MultiplyVector(normals[i]);
                    n = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                    // Shifted from side to side, so the two sides of a car don't rust alike.
                    uv[i] = n.x >= n.y && n.x >= n.z ? new Vector2(p.z + p.x, p.y)
                        : n.y >= n.z ? new Vector2(p.x, p.z) : new Vector2(p.x + p.z, p.y);
                }
                mesh.uv = uv;
            }
        }

        void OnPostprocessModel(GameObject root)
        {
            if (assetPath.StartsWith(Models.Folder + "/Vehicles/")) AddPaintCoordinates(root);
            foreach (var joint in root.GetComponentsInChildren<ModelJoint>(true)) joint.CaptureRest();
        }
    }
}
