using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using UnityEditor;
using UnityEngine;

namespace Downhill.EditorTools
{
    /// <summary>
    /// Puts each body's model and measurements (CarBodyData) on the car prefabs. It edits the prefabs as they are, so
    /// nothing else on them changes, and an asset that exists is never written to.
    /// </summary>
    public static class CarBodies
    {
        public const string Folder = "Assets/CarBodies";
        internal const string Menu = "Downhill/Update Car Bodies";
        static readonly string[] Prefabs = { TowTestSceneBuilder.PrefabPath, TowTestSceneBuilder.NetPrefabPath };

        /// <summary>Every body a car can have. Null is the player's own.</summary>
        public static IEnumerable<LoanerBody?> All => Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody?>().Prepend(null);

        public static string NameOf(LoanerBody? which) => which is LoanerBody loaner ? RunText.Loaner(loaner) : "own car";

        [MenuItem(Menu, true)]
        static bool CanUpdate() => !EditorApplication.isPlayingOrWillChangePlaymode;

        /// <summary>For after giving a body another model. Makes missing assets, and changes only prefabs that need it.</summary>
        [MenuItem(Menu)]
        public static void Update()
        {
            foreach (string path in Prefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || !prefab.TryGetComponent(out CarBody body)) { Debug.LogWarning($"{path} has no car to update. Run Downhill > Build Test Scenes."); continue; }
                if (FillIn(body, null)) PrefabUtility.SavePrefabAsset(prefab);
                var old = All.Where(which => IsOutdated(body, which)).ToList();
                if (old.Count > 0) Swap(path, old);
                Debug.Log($"{prefab.name}: {(old.Count == 0 ? "has every body's model already" : "new model for the " + string.Join(", ", old.Select(NameOf)))}.");
            }
        }

        // ---------- The assets ----------

        /// <summary>Points a car at the asset of each body where it points at none. Those of the car it replaces come first.</summary>
        /// <returns>True if that changed anything.</returns>
        internal static bool FillIn(CarBody body, CarBody before)
        {
            bool changed = false;
            CarBodyData For(LoanerBody? which)
            {
                if (body.DataOf(which) is CarBodyData its && its != null) return its;
                changed = true;
                var was = before != null ? before.DataOf(which) : null;
                return was != null ? was : Asset(which);
            }
            var own = For(null);
            var loaners = All.Skip(1).Select(For).ToArray();
            (body.ownData, body.loanerData) = (own, loaners);
            if (changed) EditorUtility.SetDirty(body);
            return changed;
        }

        /// <summary>A body's asset, made with today's numbers if there is none.</summary>
        static CarBodyData Asset(LoanerBody? which)
        {
            var usual = BodyShape.Of(which);
            string path = $"{Folder}/{usual.model}.asset";
            var data = AssetDatabase.LoadAssetAtPath<CarBodyData>(path);
            if (data != null) return data;
            if (File.Exists(path)) { Debug.LogError($"{path} can't be read, and is left alone. Until it is put right the {NameOf(which)} has its usual measurements."); return null; }
            TowTestSceneBuilder.EnsureFolder("Assets", Path.GetFileName(Folder));
            data = ScriptableObject.CreateInstance<CarBodyData>();
            data.model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models.Folder}/Vehicles/{usual.model}.fbx");
            data.shape = usual.Copy();
            AssetDatabase.CreateAsset(data, path);
            return data;
        }

        // ---------- The models ----------

        /// <summary>Adds a body's model under a parent, or null if there is none.</summary>
        internal static GameObject AddModel(CarBody body, LoanerBody? which, Transform parent)
        {
            var data = body.DataOf(which);
            GameObject model;
            if (data != null && data.model != null)
            {
                model = (GameObject)PrefabUtility.InstantiatePrefab(data.model, parent);
                model.name = data.model.name;
            }
            else model = Models.Add("Vehicles/" + BodyShape.Of(which).model, parent);
            // The car, its radio and its driver move these themselves, and wipers stay on the glass.
            if (model != null && which != null) model.AddComponent<RattleAnimator>().leaveOut = new[] { "SteeringWheel", "CBMic", "Antenna", "Wiper" };
            return model;
        }

        /// <summary>The model that is on the car: whatever of the body isn't one of its colliders.</summary>
        internal static GameObject ModelOn(CarBody body, LoanerBody? which)
        {
            IEnumerable<GameObject> parts = body.own;
            if (which is LoanerBody loaner)
            {
                var holder = (int)loaner < body.loaners.Length ? body.loaners[(int)loaner] : null;
                parts = holder == null ? new GameObject[0] : holder.transform.Cast<Transform>().Select(t => t.gameObject);
            }
            return parts.LastOrDefault(p => p != null && !p.TryGetComponent(out BoxCollider _));
        }

        /// <summary>The body's asset has another model than the car.</summary>
        internal static bool IsOutdated(CarBody body, LoanerBody? which)
        {
            var data = body.DataOf(which);
            if (data == null || data.model == null) return false;
            var on = ModelOn(body, which);
            return on == null || PrefabUtility.GetCorrespondingObjectFromOriginalSource(on) != data.model;
        }

        static void Swap(string path, List<LoanerBody?> which)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var body = root.GetComponent<CarBody>();
                foreach (var one in which) Swap(body, one);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            // The network's id for a prefab is worked out on import.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        static void Swap(CarBody body, LoanerBody? which)
        {
            var old = ModelOn(body, which);
            Transform parent = which is LoanerBody loaner ? body.loaners[(int)loaner].transform : body.transform;

            // What CarParts points at on the old model, to find it on the new one if that has the same parts.
            var pointed = new List<(string field, Type type, string at, string name)>();
            var parts = body.GetComponent<CarParts>();
            if (old != null && parts != null)
            {
                using var from = new SerializedObject(parts);
                var p = from.GetIterator();
                while (p.Next(true))
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue is Component part && part.transform.IsChildOf(old.transform))
                        pointed.Add((p.propertyPath, part.GetType(), AnimationUtility.CalculateTransformPath(part.transform, old.transform), part.name));
            }

            int place = old != null ? old.transform.GetSiblingIndex() : parent.childCount;
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var model = AddModel(body, which, parent);
            model.transform.SetSiblingIndex(place);
            if (which == null) body.own = body.own.Where(p => p != null).Append(model).ToArray();

            if (pointed.Count == 0) return;
            using var to = new SerializedObject(parts);
            foreach (var (field, type, at, name) in pointed)
            {
                var now = model.transform.Find(at);
                if (now == null) now = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name); // it may hang from another part
                var part = now != null ? now.GetComponent(type) : null;
                if (part == null) Debug.LogWarning($"{body.name}'s CarParts pointed at {name} for {field}, which the new model doesn't have. Point it at the part that does its job.");
                to.FindProperty(field).objectReferenceValue = part;
            }
            to.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
