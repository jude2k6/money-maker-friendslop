using System.IO;
using Downhill.Animation;
using Downhill.Cars;
using UnityEditor;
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
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    /// <summary>Import settings for the generated models: still meshes, nothing else.</summary>
    class ModelImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
        }

        // Switched on here, though black, so builds keep the glowing version of the shader. See Glow.
        void OnPostprocessMaterial(Material material)
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            if (material.name.StartsWith("Glass")) MakeSeeThrough(material);
            if (!material.name.StartsWith(Glow.Headlight) && !material.name.StartsWith(Glow.Taillight)) return;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        /// <summary>What the Standard shader's inspector does when you pick Transparent.</summary>
        static void MakeSeeThrough(Material material)
        {
            Color c = material.color;
            c.a = 0.35f;
            material.color = c;
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Mode", 3f);
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        // The model kit stores each moving part's joints as a custom property called "joint".
        void OnPostprocessGameObjectWithUserProperties(GameObject go, string[] names, object[] values)
        {
            if (!assetPath.StartsWith(Models.Folder + "/")) return;
            int i = System.Array.IndexOf(names, "joint");
            if (i >= 0) go.AddComponent<ModelJoint>().axes = ModelJoint.Parse((string)values[i]);
        }

        void OnPostprocessModel(GameObject root)
        {
            foreach (var joint in root.GetComponentsInChildren<ModelJoint>(true)) joint.CaptureRest();
        }
    }
}
