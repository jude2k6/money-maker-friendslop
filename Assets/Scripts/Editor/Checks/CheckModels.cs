using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Garage;
using UnityEditor;
using UnityEngine;

namespace Downhill.EditorTools.Checks
{
    /// <summary>Compares each model with its .fbx file, to see that Unity's import kept it all: parts, joints, size, side and materials.</summary>
    static class CheckModels
    {
        const string Reimport = "Right-click Assets/Art/Models > Reimport, then run this again";

        internal static void Run(CheckReport report)
        {
            var paths = AssetDatabase.FindAssets("t:Model", new[] { Models.Folder }).Select(AssetDatabase.GUIDToAssetPath).Distinct().ToList();
            var settings = new List<string>();
            var parts = new List<string>();
            var joints = new List<string>();
            var shape = new List<string>();
            var facing = new List<string>();
            var materials = new List<string>();
            var readable = new List<string>();
            int jointCount = 0, bendable = 0;

            foreach (string path in paths)
            {
                string name = Path.GetFileNameWithoutExtension(path), category = Path.GetFileName(Path.GetDirectoryName(path));
                bool vehicle = category == "Vehicles";
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root == null) { parts.Add(name + " didn't import at all"); continue; }

                if (AssetImporter.GetAtPath(path) is ModelImporter importer)
                {
                    if (importer.importAnimation || importer.animationType != ModelImporterAnimationType.None || importer.importCameras || importer.importLights
                        || importer.isReadable != vehicle || importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) settings.Add(name);
                }
                else settings.Add(name + " has no model importer");

                FbxFile file;
                try { file = FbxFile.Read(File.ReadAllBytes(path)); }
                catch (Exception e) when (e is FormatException || e is IOException || e is InvalidOperationException)
                {
                    parts.Add($"{name} can't be compared with its file ({e.Message})");
                    continue;
                }

                if (Quaternion.Angle(root.transform.localRotation, Quaternion.identity) > 0.1f || (root.transform.localScale - Vector3.one).magnitude > 0.001f)
                    shape.Add($"{name} is turned or scaled at its root");

                var found = new Dictionary<string, Transform>();
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) found[t.name] = t;
                foreach (var part in file.parts)
                {
                    if (part.parent == null) continue; // Unity gives the root the file's name
                    if (!found.TryGetValue(part.name, out var t)) { parts.Add($"{name} lost {part.name}"); continue; }
                    Vector3 at = root.transform.InverseTransformPoint(t.position);
                    if ((at - new Vector3((float)part.x, (float)part.y, (float)part.z)).magnitude > 0.005f) shape.Add($"{name}'s {part.name} is at {at}, not ({part.x:0.00}, {part.y:0.00}, {part.z:0.00})");
                    if (part.joint == null) continue;
                    jointCount++;
                    if (JointProblem(t, part.joint) is string p) joints.Add($"{name}'s {part.name} {p}");
                }
                if (!ModelRules.IsOnCar(name)) parts.AddRange(ModelRules.Parts(name).Where(p => !found.ContainsKey(p)).Select(p => $"{name} has no {p}"));
                if (!ModelRules.Cars.Contains(name)) facing.AddRange(ModelRules.FacingProblems(name, found.Values.Select(t =>
                {
                    Vector3 p = root.transform.InverseTransformPoint(t.position);
                    return new ModelRules.Place(t.name, p.x, p.y, p.z);
                })));

                if (Size(root) is Bounds b && file.Bounds(out var low, out var high))
                {
                    var from = new Vector3((float)low[0], (float)low[1], (float)low[2]);
                    var to = new Vector3((float)high[0], (float)high[1], (float)high[2]);
                    if ((b.min - from).magnitude > 0.02f || (b.max - to).magnitude > 0.02f) shape.Add($"{name} is {b.size} in Unity, and {to - from} in its file or on the other side");
                    if (ModelRules.SizeProblem(category, name, b.size.x, b.size.y, b.size.z) is string odd) shape.Add(odd);
                }
                else shape.Add(name + " has nothing to see");

                var used = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToList();
                if (used.Any(m => m == null)) materials.Add(name + " has a part with no material");
                var names = used.Where(m => m != null).Select(m => m.name).Distinct().ToList();
                if (!ModelRules.Cars.Contains(name)) materials.AddRange(ModelRules.Materials(name).Where(m => !names.Any(n => n.StartsWith(m))).Select(m => $"{name} has no {m}"));

                if (!vehicle) continue;
                foreach (var mesh in root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m != null))
                {
                    bendable++;
                    if (!mesh.isReadable) readable.Add($"{name}'s {mesh.name} can't be read");
                    else if (mesh.uv.Length != mesh.vertexCount) readable.Add($"{name}'s {mesh.name} has no coordinates for rust");
                }
            }

            string script = Reimport + ". If it stays, see ModelImportSettings in Models.cs";
            report.Judge("Models have our import settings", paths.Count, settings, script);
            report.Judge("Every part in the model files is there, with every part the game looks for on anything but a car", paths.Count, parts, script + ", and Tools/build-models.sh");
            report.Judge("Every joint came through, with its limits", jointCount, joints, script);
            report.Judge("Models are the size, and the way round, that their files say, and about life-size", paths.Count, shape, "Check Scale Factor and Convert Units on the model. " + script);
            report.Judge("Animals and people face forwards (by where their parts are)", paths.Count, facing, script);
            report.Judge("Models have the materials that get painted or lit, apart from cars", paths.Count, materials, script);
            report.Judge("Vehicle meshes can be bent to a wheelbase and have coordinates for rust", bendable, readable, script);
            Cars(report);
        }

        /// <summary>
        /// What each body and the mods are missing, by what the car's CarParts finds: the parts it points at, or else today's
        /// names. So a new model may call its parts anything.
        /// </summary>
        static void Cars(CheckReport report)
        {
            const string Fix = "Add it to the model, or point CarParts on Assets/Prefabs/JunkCar and JunkCarNet at the part that does its job";
            var bodies = Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody?>().Prepend(null).ToList();
            var prefabs = new[] { CheckFiles.Car, CheckFiles.NetCar }.Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p => p != null && p.TryGetComponent(out CarBody _)).ToList();
            if (prefabs.Count == 0) { report.Skip("What the car models are missing", "there is no car with a body", CheckFiles.BuildScenes); return; }

            // One line for each body, with all of it, as a new model may be missing a lot.
            void Say(string what, Func<GameObject, List<string>> look)
            {
                var wrong = prefabs.SelectMany(p => look(p).Select(w => (car: p.name, w))).GroupBy(f => f.w)
                    .Select(g => g.Select(f => f.car).Distinct().Count() == prefabs.Count ? g.Key : $"{g.Key} (only on {g.First().car})").ToList();
                report.Judge(what, prefabs.Count, wrong.Count == 0 ? wrong : new List<string> { string.Join("; ", wrong) }, Fix);
            }
            foreach (var which in bodies)
            {
                Say($"The {CarBodies.NameOf(which)} ({CarBody.ShapeOf(prefabs[0].transform, which).model}) has every part the game moves, lights or puts people at, the right way round", prefab => Problems(prefab, which, CarBody.ShapeOf(prefab.transform, which)));
            }
            Say("The mods have the parts that move or burn", prefab =>
            {
                var mods = CarParts.ModsOf(prefab.transform);
                var found = new Dictionary<string, Component> { [CarPartNames.WinchDrum] = mods.winchDrum, [CarPartNames.RocketNozzle] = mods.rocketNozzle };
                for (int i = 0; i < CarPartNames.Wheels.Length; i++) found[CarPartNames.Spring + CarPartNames.Wheels[i]] = mods.Spring(i);
                return ModelRules.Missing(ModelRules.ModParts, CarPanels.None, name => See(found[name], name, prefab.GetComponentsInChildren<Transform>(true)));
            });
        }

        internal static List<string> Problems(GameObject prefab, LoanerBody? which, BodyShape shape)
        {
            var parts = CarParts.Of(prefab.transform, which);
            var here = CarBody.Parts<Transform>(prefab.transform, which);
            var found = parts.All().ToDictionary(p => p.name, p => p.part);
            var wrong = ModelRules.Missing(ModelRules.BodyParts, shape.panels, name => See(found[name], name, here));
            wrong.AddRange(found.Where(p => p.Value != null && !here.Contains(p.Value.transform)).Select(p => $"CarParts points at {CheckEverything.PathOf(p.Value.transform)} for its {p.Key}, which isn't on this body"));

            var used = CarBody.Parts<Renderer>(prefab.transform, which).Where(r => r != parts.radioLamp).SelectMany(r => r.sharedMaterials).Where(m => m != null).ToList();
            wrong.AddRange(ModelRules.MissingMaterials(used.Any(m => PaintJob.TryPanel(m.name, out _)), used.Any(parts.IsHeadlight), used.Any(parts.IsTaillight),
                parts.windshield == null || parts.windshield.sharedMaterials.Any(parts.IsGlass))); // without a windscreen it has been said

            // By their usual names, whatever they are called on this model.
            wrong.AddRange(ModelRules.FacingProblems(shape.model, found.Where(p => p.Value != null).Select(p =>
            {
                Vector3 at = prefab.transform.InverseTransformPoint(p.Value.transform.position);
                return new ModelRules.Place(p.Key, at.x, at.y, at.z);
            })));
            return wrong;
        }

        /// <summary>A part that lacks what makes it work isn't in CarParts, so then it is looked for by its name.</summary>
        static ModelRules.Seen See(Component part, string name, IEnumerable<Transform> here)
        {
            var at = part != null ? part.transform : here.LastOrDefault(t => t.name == name);
            if (at == null) return default;
            var seen = new ModelRules.Seen { there = true, look = at.TryGetComponent(out Renderer _) };
            if (!at.TryGetComponent(out ModelJoint joint) || joint.axes.Length == 0) return seen;
            seen.axes = joint.axes.Length;
            // A spin has no limits.
            seen.widest = joint.axes[0].kind == ModelJoint.Kind.Spin ? 360 : Mathf.Max(Mathf.Abs(joint.axes[0].low), Mathf.Abs(joint.axes[0].high));
            return seen;
        }

        static string JointProblem(Transform part, string text)
        {
            if (!part.TryGetComponent(out ModelJoint joint)) return "has no joint";
            var wanted = ModelJoint.Parse(text);
            if (joint.axes.Length != wanted.Length) return $"has {joint.axes.Length} joints and needs {wanted.Length}";
            for (int i = 0; i < wanted.Length; i++)
            {
                var (a, b) = (joint.axes[i], wanted[i]);
                if (a.kind != b.kind || (a.direction - b.direction).magnitude > 0.001f || Mathf.Abs(a.low - b.low) > 0.001f || Mathf.Abs(a.high - b.high) > 0.001f) return "moves differently from its file";
            }
            if ((joint.RestPosition - part.localPosition).magnitude > 0.001f || Quaternion.Angle(joint.RestRotation, part.localRotation) > 0.1f) return "doesn't rest where it was modelled";
            return null;
        }

        static Bounds? Size(GameObject root)
        {
            Bounds? all = null;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                Bounds b = filter.sharedMesh.bounds; // no part is turned, so this stays a snug box
                foreach (var corner in new[] { b.min, b.max })
                {
                    Vector3 p = root.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (all is Bounds sum) { sum.Encapsulate(p); all = sum; }
                    else all = new Bounds(p, Vector3.zero);
                }
            }
            return all;
        }
    }
}
