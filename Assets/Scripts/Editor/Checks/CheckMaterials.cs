using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Cars;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Whether materials will be pink, clear glass will be clear and lamps can glow, and whether a build is asked to
    /// keep the shaders it needs. That is as near as it gets without building: a build strips shaders in its own way.
    /// </summary>
    static class CheckMaterials
    {
        const string Transparent = "_SURFACE_TYPE_TRANSPARENT", Premultiplied = "_ALPHAPREMULTIPLY_ON", Emission = "_EMISSION";
        const string Reimport = "Right-click Assets/Art/Models > Reimport while URP is active";

        static List<string> BuildScenes() => EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToList();

        /// <summary>Every material in these files.</summary>
        static List<Material> MaterialsIn(IEnumerable<string> paths) => paths
            .Where(p => p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Material>().Distinct().ToList();

        static List<Material> ModelMaterials() =>
            MaterialsIn(AssetDatabase.FindAssets("t:Model", new[] { Models.Folder }).Select(AssetDatabase.GUIDToAssetPath).Distinct());

        /// <summary>Everything the scenes in the build use, which is what a build takes along.</summary>
        static List<Material> BuildMaterials()
        {
            var scenes = BuildScenes();
            return scenes.Count == 0 ? new List<Material>() : MaterialsIn(AssetDatabase.GetDependencies(scenes.ToArray(), true));
        }

        static string Name(Material m) => $"{m.name} in {Path.GetFileName(AssetDatabase.GetAssetPath(m))}";

        internal static void Run(CheckReport report)
        {
            var models = ModelMaterials();
            var all = models.Concat(BuildMaterials()).Distinct().ToList();

            var pink = new List<string>();
            foreach (var m in all)
            {
                if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader") pink.Add(Name(m) + " has no shader");
                else if (!m.shader.name.StartsWith("Universal Render Pipeline/")) pink.Add($"{Name(m)} uses {m.shader.name}");
                else if (ShaderUtil.ShaderHasError(m.shader)) pink.Add($"{Name(m)}: {m.shader.name} has errors");
            }
            report.Judge("No material is pink: they all have a URP shader without errors", all.Count, pink, Reimport + ". For ones in Assets/Generated, " + CheckFiles.BuildScenes);

            // By name, and whatever CarParts has been pointed at.
            var assigned = Assigned();
            var glass = all.Where(m => m.name.StartsWith(CarPartNames.Glass)).Concat(assigned.SelectMany(p => p.glass)).Where(m => m != null && m.HasProperty("_BaseColor")).Distinct().ToList();
            var solid = new List<string>();
            foreach (var m in glass)
            {
                float alpha = m.GetColor("_BaseColor").a;
                if (m.renderQueue < (int)RenderQueue.Transparent || m.GetFloat("_Surface") != 1f || m.GetFloat("_ZWrite") != 0f || !m.IsKeywordEnabled(Transparent) || !m.IsKeywordEnabled(Premultiplied)
                    || m.GetFloat("_DstBlend") != (float)BlendMode.OneMinusSrcAlpha) solid.Add(Name(m) + " is set up as solid");
                else if (m.GetShaderPassEnabled("ShadowCaster")) solid.Add(Name(m) + " casts a solid shadow, so it is dark behind it");
                else if (alpha < 0.05f || alpha > 0.9f) solid.Add($"{Name(m)} is {alpha:P0} solid");
            }
            report.Judge("Glass is set up to be see-through", glass.Count, solid, Reimport + ". For ones in Assets/Generated, " + CheckFiles.BuildScenes);
            Windscreens(report);

            var lamps = models.Where(m => m.name.StartsWith(Glow.Headlight) || m.name.StartsWith(Glow.Taillight))
                .Concat(assigned.SelectMany(p => p.headlights.Concat(p.taillights))).Where(m => m != null).Distinct().ToList();
            report.Judge("Lamp lenses are set up to glow", lamps.Count,
                lamps.Where(m => !m.HasProperty("_EmissionColor") || !m.IsKeywordEnabled(Emission) || (m.globalIlluminationFlags & MaterialGlobalIlluminationFlags.RealtimeDirectEmission) == 0).Select(Name).ToList(), Reimport);

            var paint = models.Where(m => PaintJob.TryPanel(m.name, out _)).ToList();
            var numbers = new[] { "_BaseColor", "_BaseMap", "_Metallic", "_Smoothness" };
            report.Judge("Paint takes colours and finishes", paint.Count, paint.Where(m => numbers.Any(n => !m.HasProperty(n))).Select(Name).ToList(), Reimport);

            var wrong = new List<string>();
            if (!(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset)) wrong.Add("URP isn't the active pipeline");
            for (int i = 0; i < QualitySettings.names.Length; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) is RenderPipelineAsset own && !(own is UniversalRenderPipelineAsset)) wrong.Add($"quality level {QualitySettings.names[i]} has another pipeline");
            if (PlayerSettings.colorSpace != ColorSpace.Linear) wrong.Add("colours aren't linear, so they come out too dark");
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset urp) wrong.AddRange(RendererProblems(urp));
            report.Judge("URP is on, in linear colour, with Forward+ for all the headlights", 1, wrong, "See RenderPipelineSetup, Assets/Settings and Project Settings > Quality");
        }

        static List<BodyParts> Assigned() => new[] { CheckFiles.Car, CheckFiles.NetCar }.Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .Select(p => p != null && p.TryGetComponent(out CarParts parts) ? parts : null).Where(p => p != null).SelectMany(p => p.loaners.Append(p.own)).ToList();

        /// <summary>The pane itself: there on every body, drawn on both sides, still glass on the built cars, and never a white-out.</summary>
        static void Windscreens(CheckReport report)
        {
            var bodies = Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody?>().Prepend(null).ToList();
            var wrong = new List<string>();
            int panes = 0;
            foreach (string path in new[] { TowTestSceneBuilder.PrefabPath, TowTestSceneBuilder.NetPrefabPath })
            {
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (car == null) continue; // CheckFiles says so
                string name = Path.GetFileNameWithoutExtension(path);
                panes += bodies.Count;
                foreach (var body in bodies)
                    if (PaneProblem(CarParts.Of(car.transform, body)) is string problem) wrong.Add($"{name}: the {CarBody.ShapeOf(car.transform, body).model}'s {problem}");
                if (car.TryGetComponent(out Windshield smashed) && smashed.smashedGlass.a > 0.5f) wrong.Add($"{name}'s smashed glass is {smashed.smashedGlass.a:P0} solid, too much to drive behind");
            }
            report.Judge("Every windscreen is clear from inside and out, even smashed", panes, wrong, Reimport + ", then " + CheckFiles.BuildScenes);
        }

        static bool IsClear(Material m) => m.renderQueue >= (int)RenderQueue.Transparent && m.IsKeywordEnabled(Transparent);

        static string PaneProblem(BodyParts parts)
        {
            if (parts.windshield == null || !parts.windshield.TryGetComponent(out MeshFilter pane) || pane.sharedMesh == null) return "windscreen is missing";
            int glass = Array.FindIndex(parts.windshield.sharedMaterials, m => parts.IsGlass(m) && IsClear(m));
            if (glass < 0 || glass >= pane.sharedMesh.subMeshCount) return "windscreen isn't clear";
            if (!pane.sharedMesh.isReadable) return "windscreen can't be read";
            var corners = pane.sharedMesh.vertices;
            var order = pane.sharedMesh.GetTriangles(glass);
            bool ahead = false, behind = false;
            for (int i = 0; i + 2 < order.Length; i += 3)
            {
                Vector3 way = pane.transform.TransformDirection(Vector3.Cross(corners[order[i + 1]] - corners[order[i]], corners[order[i + 2]] - corners[order[i]]).normalized);
                ahead |= way.z > 0.2f;
                behind |= way.z < -0.2f;
            }
            return ahead && behind ? null : "windscreen can only be seen from " + (ahead ? "outside" : "inside");
        }

        static IEnumerable<string> RendererProblems(UniversalRenderPipelineAsset urp)
        {
            using var settings = new SerializedObject(urp);
            var lights = settings.FindProperty("m_AdditionalLightsRenderingMode");
            if (lights == null) yield return "its lamp settings can't be read";
            else if (lights.intValue != 1) yield return "lamps aren't lit per pixel";
            var renderers = settings.FindProperty("m_RendererDataList");
            int count = renderers == null ? 0 : renderers.arraySize;
            if (count == 0) yield return "it has no renderer";
            for (int i = 0; i < count; i++)
            {
                if (!(renderers.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData data)) yield return "one of its renderers is missing";
                else if (data.renderingMode != RenderingMode.ForwardPlus) yield return $"{data.name} isn't Forward+, so only a few lamps reach each object";
            }
        }

        /// <summary>What is wrong with a material that has to blend over what is behind it, tinted by its vertices.</summary>
        static List<string> SolidProblems(Material m)
        {
            var wrong = new List<string>();
            if (m.shader == null || m.shader.name != RenderPipelineSetup.ParticleShader) wrong.Add("it doesn't have URP's particle shader");
            else if (!m.IsKeywordEnabled(Transparent) || m.GetFloat("_Surface") != 1f || m.GetFloat("_ZWrite") != 0f || m.renderQueue < (int)RenderQueue.Transparent
                || m.GetFloat("_DstBlend") != (float)BlendMode.OneMinusSrcAlpha) wrong.Add("it is set up as solid");
            return wrong;
        }

        // ---------- What a build keeps ----------

        internal static void Builds(CheckReport report)
        {
            var wrong = new List<string>();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64)) wrong.Add("this Unity can't build for Linux");
            report.Judge("This Unity can build for Linux", 1, wrong, "Add Linux Build Support (Mono) to it in Unity Hub");

            var font = Resources.Load<Font>(Menus.MenuFont.Path);
            bool shipped = font != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font)) is TrueTypeFontImporter letters && letters.includeFontData;
            report.Judge("The menus' font goes into a build, letters and all", 1, shipped ? new string[0] : new[] { font == null ? $"there is no Resources/{Menus.MenuFont.Path}" : "Include Font Data is off" },
                "Without it a build shows no text at all. Look at MenuFont");

            var puff = Resources.Load<Material>(DriveEffects.MaterialPath);
            report.Judge("The material of dust, smoke and skid marks is see-through, and in Resources for a build to keep", 1,
                puff == null ? new List<string> { $"there is no Resources/{DriveEffects.MaterialPath}" } : SolidProblems(puff), "Get Assets/Resources/Effects back from git");

            var scenes = BuildScenes();
            if (scenes.Count == 0) { report.Skip("Which shaders a build keeps", "no scenes are in the build", CheckFiles.BuildScenes); return; }
            var used = BuildMaterials();
            var needs = new[] { (Transparent, "see-through glass"), (Premultiplied, "shiny glass"), (Emission, "glowing lamps and the rocket's flame") };
            report.Judge("The scenes in the build use materials that ask it to keep glass and glowing lamps", used.Count,
                needs.Where(n => !used.Any(m => m.shader != null && m.shader.name == RenderPipelineSetup.LitShader && m.IsKeywordEnabled(n.Item1))).Select(n => $"nothing asks for {n.Item2} ({n.Item1})").ToList(), CheckFiles.BuildScenes + ", and " + Reimport);

            // Fog. The settings of a scene that isn't open can only be read from its file.
            using var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var fogStripping = graphics.FindProperty("m_FogStripping");
            var keepExp2 = graphics.FindProperty("m_FogKeepExp2");
            var instancing = graphics.FindProperty("m_InstancingStripping");
            if (fogStripping == null || keepExp2 == null) report.Skip("Fog in a build", "Unity's graphics settings have changed and can't be read");
            else if (fogStripping.intValue != 0)
                report.Judge("Fog shaders are kept in a build", 1, keepExp2.boolValue ? new string[0] : new[] { "Exponential Squared is ticked off" }, "Project Settings > Graphics > Fog Modes: tick Exponential Squared, or pick Automatic");
            else
            {
                var foggy = new List<string>();
                int unread = 0;
                foreach (string scene in scenes)
                {
                    if (!SceneText.TryFog(File.ReadAllText(scene), out bool on, out int mode)) unread++;
                    else if (on && mode == SceneText.ExponentialSquared) foggy.Add(scene);
                }
                if (foggy.Count > 0) report.Pass("A scene in the build is saved with the kind of fog the mountain uses, so its shaders are kept", string.Join(", ", foggy.Select(Path.GetFileNameWithoutExtension)));
                else if (unread > 0) report.Skip("Fog in a build", "a scene isn't saved as text, so its fog can't be read", "Project Settings > Editor > Asset Serialization: Force Text");
                else report.Fail("Fog shaders are kept in a build", "no scene in the build is saved with Exponential Squared fog on", CheckFiles.BuildScenes);
            }

            var scenery = MaterialsIn(AssetDatabase.FindAssets("t:Model", new[] { Models.Folder + "/Scenery" }).Select(AssetDatabase.GUIDToAssetPath).Distinct());
            var single = scenery.Where(m => !m.enableInstancing).Select(Name).ToList();
            if (instancing != null && instancing.intValue == 1) single.Insert(0, "Project Settings > Graphics strips all of it");
            if (!used.Any(m => m.enableInstancing)) single.Insert(0, "no material in the build asks for it");
            report.Judge("Trees and ground cover are set up to be drawn in batches, in a build too", scenery.Count, single, Reimport + ". Project Settings > Graphics > Instancing Variants must be Strip Unused");

            var catalogue = AssetDatabase.LoadAssetAtPath<MountainCatalogue>(CheckFiles.Catalogue);
            if (catalogue == null) { report.Skip("What mountains are made of", "there is no catalogue", "Run Downhill > Build Mountain Scene"); return; }
            var ground = new List<string>();
            var terrain = Shader.Find(RenderPipelineSetup.TerrainShader);
            if (catalogue.terrainMaterial == null || terrain == null || catalogue.terrainMaterial.shader != terrain) ground.Add("the catalogue's terrain material doesn't have URP's terrain shader");
            // Five kinds of ground are drawn in two goes, and the far ground from a picture of it. Each has a shader of its own that comes along with the first.
            else foreach (string other in new[] { "AddPassShader", "BaseMapShader", "BaseMapGenShader" }) if (terrain.GetDependency(other) == null) ground.Add($"the terrain shader has no {other}");
            if (!AssetDatabase.GetDependencies(scenes.ToArray(), true).Contains(CheckFiles.Catalogue)) ground.Add("no scene in the build has the catalogue");
            report.Judge("The terrain's shaders go into the build with the catalogue", 1, ground, "Run Downhill > Build Mountain Scene");

            var storm = catalogue.stormMaterial;
            var clear = storm == null ? new List<string> { "the catalogue has no storm material, so the storm would only be fog, light and wind" } : SolidProblems(storm);
            report.Judge("The storm's material is see-through, and in the catalogue for a build to keep", 1, clear,
                (storm == null ? "Run" : $"Delete {AssetDatabase.GetAssetPath(storm)} and run") + " Downhill > Build Mountain Scene");

            var missing = new List<string>();
            if (catalogue.Problem() is string problem) missing.Add(problem);
            foreach (PropKind kind in Enum.GetValues(typeof(PropKind)))
                if (!catalogue.props.Any(p => p.kind == kind && p.models != null && p.models.Length > 0 && p.models.All(m => m != null))) missing.Add($"no model for {kind}");
            if (catalogue.animals.Length != Enum.GetValues(typeof(AnimalKind)).Length || catalogue.animals.Any(a => a == null)) missing.Add("an animal is missing");
            if (catalogue.truck == null || catalogue.trailer == null) missing.Add("the logging truck is missing");
            foreach (var layer in catalogue.layers.Where(l => l != null))
                if (layer.diffuseTexture == null || !layer.diffuseTexture.isReadable) missing.Add($"{layer.name} has no picture, or none that can be iced over");
            if (catalogue.cover.Length != Enum.GetValues(typeof(CoverKind)).Length) missing.Add("a kind of ground cover is missing");
            foreach (var cover in catalogue.cover)
            {
                // As MountainBuilder.AddCover makes them.
                var detail = new DetailPrototype { prototype = cover, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit, minWidth = 0.8f, maxWidth = 1.5f, minHeight = 0.8f, maxHeight = 1.4f, noiseSpread = 0.1f };
                if (cover == null) missing.Add("a kind of ground cover is missing");
                else if (!detail.Validate(out string why)) missing.Add($"Unity won't grow {cover.name}: {why}");
            }
            report.Judge("The catalogue has everything a mountain is made of", 1, missing, "Run Downhill > Build Mountain Scene, and look for warnings about models");
        }
    }
}
