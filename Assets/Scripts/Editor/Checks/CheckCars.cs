using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Downhill.Animation;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Fits every build and loaner to a copy of the junk car, with the game's own code, and measures the result: wheels
    /// against arches and ground, cargo against cargo and roof. Nothing moves here. CheckInPlayMode sets them on real ground.
    /// </summary>
    static class CheckCars
    {
        const string Rules = "Compare the body's measurements in Assets/CarBodies, StretchMap and GarageConfig with the models. For an old prefab, run Downhill > Build Test Scenes";

        internal static void Run(CheckReport report)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CheckFiles.Car);
            if (prefab == null) { report.Skip("Every build and loaner", "there is no JunkCar prefab", CheckFiles.BuildScenes); return; }
            var cargo = CheckFiles.CargoModels.Select(m => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Cargo{m}.prefab")).Where(c => c != null).ToList();

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var wheels = new List<string>();
                var stance = new List<string>();
                var colliders = new List<string>();
                var shown = new List<string>();
                var stowed = new List<string>();
                var room = new List<string>();
                int builds = 0, loads = 0;
                double lowest = double.MaxValue;

                var items = cargo.Where(c => c.TryGetComponent(out WorldCargo w) && CargoCatalogue.All.Any(t => t.id == w.item.typeId && !t.twoCar))
                    .Select(c => (c.name, copies: Enumerable.Range(0, CargoPlaces.Count).Select(_ => Item(c, scene)).ToArray())).ToList();

                var own = Fit(prefab, scene, default);
                List<Vector3> body = null;
                StretchMap bodyIs = default;
                foreach (var build in AllBuilds())
                {
                    // A loaner gets a fresh car, because swapping bodies on one that is awake is for play mode.
                    var car = build.Loaner == null ? own : Fit(prefab, scene, build);
                    var fitter = car.GetComponent<CarFitter>();
                    fitter.Build = build;
                    string name = Describe(build);
                    builds++;
                    if (!fitter.Build.Equals(build)) { shown.Add($"{name} couldn't be fitted"); continue; }

                    if (body == null || build.Loaner != null || !bodyIs.Equals(fitter.Body)) { body = Triangles(car, build); bodyIs = fitter.Body; }
                    var boxes = Boxes(car);
                    string bodyBox = CarBody.ShapeOf(car).boxes[0].name;
                    var hull = boxes.FirstOrDefault(b => b.name == bodyBox);
                    var w = car.wheels;
                    var balance = fitter.Stats.Balance();
                    var stand = new CarStance(balance.mass, balance.z, w[0].localPosition.z, w[2].localPosition.z, w[0].localPosition.y, car.restLength, car.springStiffness, car.wheelRadius);
                    if (hull.length <= 0) stance.Add(name + " has no body to hit");
                    else
                    {
                        double back = hull.z - hull.length / 2, front = hull.z + hull.length / 2, bottom = hull.y - hull.height / 2;
                        if (stand.Problem(bottom, back, front) is string p) stance.Add($"{name}: {p}");
                        lowest = Math.Min(lowest, bottom - Math.Max(stand.GroundAt(back), stand.GroundAt(front)));
                    }
                    for (int i = 0; i < w.Length; i++)
                    {
                        var arch = new WheelArch(w[i].localPosition.x, i < 2 ? stand.FrontHub : stand.RearHub, w[i].localPosition.z, 0.14);
                        for (int t = 0; t + 2 < body.Count; t += 3)
                            arch.Add(body[t].x, body[t].y, body[t].z, body[t + 1].x, body[t + 1].y, body[t + 1].z, body[t + 2].x, body[t + 2].y, body[t + 2].z);
                        if (arch.Problem(car.wheelRadius) is string p) wheels.Add($"{name}, {w[i].name}: {p}");
                    }
                    colliders.AddRange(CheckFiles.BadColliders(car.gameObject).Select(c => $"{name}: {c}"));
                    shown.AddRange(WrongMods(fitter, build).Select(m => $"{name}: {m}"));

                    var places = car.GetComponent<CarCargo>();
                    Wake(places);
                    foreach (var (kind, copies) in items)
                    {
                        loads++;
                        Wake(places); // empties it
                        var on = new List<CarBox>();
                        Vector3 behind = car.transform.TransformPoint(0f, 0.5f, -4f);
                        foreach (var item in copies)
                        {
                            if (!places.FindRoom(item, behind, out int slot)) break;
                            item.PutOnCar(places, slot);
                            Vector3 foot = places.StowPoint(slot, item), size = item.Box.size;
                            on.Add(new CarBox($"the {kind} on the {places.NameOf(slot)}", foot.x, foot.y + size.y / 2f, foot.z, size.x, size.y, size.z));
                        }
                        stowed.AddRange(CarBox.Clashes(on, boxes, 0.06).Select(c => $"{name}: {c}"));
                        if (kind == "CargoCrate" && on.Count != fitter.Stats.cargoCapacity) room.Add($"{name} takes {on.Count} crates and should take {fitter.Stats.cargoCapacity}");
                    }
                }

                report.Judge("Wheels sit in their arches, on every build and loaner", builds, wheels, Rules);
                report.Judge("Every build stands on its springs with its body clear of flat ground (worked out)", builds, stance, Rules);
                if (stance.Count == 0) report.Note("Least room under a car at rest", $"{lowest * 100:0} cm, with no cargo on");
                report.Judge("Every build has valid colliders", builds, colliders, Rules);
                report.Judge("Each build shows its own mods, wheels and body, and no others", builds, shown, "Look at CarFitter.ShowMods and CarBody. " + Rules);
                if (items.Count == 0) report.Skip("Cargo in its places", "there are no cargo prefabs", CheckFiles.BuildScenes);
                else
                {
                    report.Judge("Stowed cargo doesn't overlap or sink into the car, with one kind at a time and as much as fits", loads, stowed, Rules);
                    report.Judge("Each build has room for as many crates as it should", builds, room, Rules);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        /// <summary>Every wheelbase with every pair of mods, then the loaners.</summary>
        static IEnumerable<CarBuild> AllBuilds()
        {
            var mods = CarFitter.Config.mods;
            foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
            {
                var bare = new CarBuild { Wheelbase = w };
                yield return bare;
                for (int i = 0; i < mods.Length; i++)
                    for (int k = i; k < mods.Length; k++) yield return bare.With(mods[i].kind).With(mods[k].kind);
            }
            foreach (LoanerBody body in Enum.GetValues(typeof(LoanerBody))) yield return CarBuild.Of(body);
        }

        internal static string Describe(CarBuild build)
        {
            if (build.Loaner is LoanerBody body) return body.ToString();
            var mods = CarFitter.Config.mods.Where(m => build.Has(m.kind)).Select(m => m.kind.ToString()).ToList();
            return build.Wheelbase + (mods.Count == 0 ? "" : " with " + string.Join(" and ", mods));
        }

        /// <summary>A copy of the car that has only been fitted out. The rest of its scripts stay asleep, as they do in the editor.</summary>
        static CarController Fit(GameObject prefab, Scene scene, CarBuild build)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var fitter = go.GetComponent<CarFitter>();
            fitter.Build = build; // before it wakes, so that a loaner's body goes on as if it always had it
            Wake(fitter);
            return go.GetComponent<CarController>();
        }

        static WorldCargo Item(GameObject prefab, Scene scene)
        {
            var item = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<WorldCargo>();
            Wake(item);
            return item;
        }

        /// <summary>Unity doesn't call Awake outside play mode, and these scripts measure the car there.</summary>
        static void Wake(MonoBehaviour script)
        {
            var awake = script.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (awake == null) throw new MissingMethodException(script.GetType().Name, "Awake");
            awake.Invoke(script, null);
        }

        /// <summary>The model of the body it has on, in the car's space, three corners a triangle.</summary>
        static List<Vector3> Triangles(CarController car, CarBuild build)
        {
            var body = car.GetComponent<CarBody>();
            var roots = build.Loaner is LoanerBody loaner ? new[] { body.loaners[(int)loaner] } : body.own;
            var corners = new List<Vector3>();
            foreach (var filter in roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<MeshFilter>()))
            {
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                Matrix4x4 toCar = car.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = filter.sharedMesh.vertices;
                foreach (int i in filter.sharedMesh.triangles) corners.Add(toCar.MultiplyPoint3x4(vertices[i]));
            }
            return corners;
        }

        /// <summary>The car's own colliders. They are all boxes square to it.</summary>
        static List<CarBox> Boxes(CarController car)
        {
            var boxes = new List<CarBox>();
            foreach (var box in car.GetComponentsInChildren<BoxCollider>())
            {
                if (!box.enabled) continue;
                Vector3 middle = car.transform.InverseTransformPoint(box.transform.TransformPoint(box.center)), size = Vector3.Scale(box.size, box.transform.lossyScale);
                boxes.Add(new CarBox(box.name, middle.x, middle.y, middle.z, size.x, size.y, size.z));
            }
            return boxes;
        }

        static IEnumerable<string> WrongMods(CarFitter fitter, CarBuild build)
        {
            foreach (var mod in fitter.modModels)
                if (mod.model != null && mod.model.activeSelf != build.Has(mod.kind)) yield return mod.kind + (build.Has(mod.kind) ? " isn't shown" : " is shown");
            if (fitter.stockWheels.Any(w => w != null && w.activeSelf == build.Has(ModKind.BigTires))) yield return "it has the wrong wheels on";
            var body = fitter.GetComponent<CarBody>();
            if (body.own.Any(p => p != null && p.activeSelf != (build.Loaner == null))) yield return "its own body is " + (build.Loaner == null ? "hidden" : "still there");
            for (int i = 0; i < body.loaners.Length; i++)
                if (body.loaners[i] != null && body.loaners[i].activeSelf != (build.Loaner == (LoanerBody)i)) yield return $"the {(LoanerBody)i} is {(body.loaners[i].activeSelf ? "showing" : "hidden")}";
        }
    }
}
