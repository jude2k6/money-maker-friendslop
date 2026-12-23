using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.World;
using UnityEditor;
using UnityEngine;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Generates several mountains and looks over their props and camps. The first is also put into Unity's own terrain,
    /// to compare with the heights Unity stores. Nothing is drawn or driven on.
    /// </summary>
    static class CheckMountains
    {
        // The gentlest, the steepest, and two between.
        static readonly (ulong seed, int number)[] Which = { (12345, 1), (7, 8), (99, 4), (2026, 2) };
        const string Generator = "The generator has a bug: note the seed and number. See StageProps, StageGround and MountainConfig";

        internal static void Run(CheckReport report)
        {
            var kinds = (CoverKind[])Enum.GetValues(typeof(CoverKind));
            for (int i = 0; i < Which.Length; i++)
            {
                var (seed, number) = Which[i];
                string name = $"Mountain {number}, seed {seed}";
                EditorUtility.DisplayProgressBar("Check Everything", $"Mountains: {name}...", (i + 1f) / (Which.Length + 1f));

                var clock = Stopwatch.StartNew();
                var layout = MountainGenerator.Build(seed, number);
                double planning = clock.Elapsed.TotalSeconds;
                clock.Restart();
                var ground = layout.Stages.Select(s => new StageGround(layout, s)).ToArray();
                double sampling = clock.Elapsed.TotalSeconds;
                clock.Restart();
                var props = ground.Select(g => StageProps.For(layout, g, rockslides: true)).ToArray();
                long cover = 0;
                foreach (var g in ground)
                    foreach (var kind in kinds)
                        foreach (int n in GroundCover.For(layout, g, kind)) cover += n;
                double placing = clock.Elapsed.TotalSeconds;
                report.Note(name, $"{MountainRules.Describe(props.SelectMany(p => p).ToList(), cover)}. Worked out in {planning + sampling + placing:0.0} s, {sampling:0.0} of it heights, before Unity's own part");

                if (i > 0) { Look(report, name, layout, props, (stage, x, z) => ground[stage].HeightAt(x, z), "the generated ground"); continue; }

                var terrains = new List<TerrainData>();
                try
                {
                    clock.Restart();
                    foreach (var g in ground) terrains.Add(Terrain(g));
                    report.Note(name + ": Unity's part of the heights", $"{clock.Elapsed.TotalSeconds:0.0} s for {terrains.Count} stages in one go. The game spreads it over many frames");
                    Look(report, name, layout, props, (stage, x, z) =>
                    {
                        var on = layout.Stages[stage];
                        return ground[stage].BaseY + terrains[stage].GetInterpolatedHeight((float)(x / on.SizeX), (float)((z - on.MinZ) / on.SizeZ));
                    }, "the ground as Unity stores it");
                    Seams(report, name, ground, terrains);
                }
                finally { foreach (var t in terrains) UnityEngine.Object.DestroyImmediate(t); }
            }
        }

        static void Look(CheckReport report, string name, MountainLayout layout, List<Prop>[] props, MountainRules.GroundHeight height, string what)
        {
            var off = new List<string>();
            for (int stage = 0; stage < props.Length; stage++)
            {
                double gap = MountainRules.WorstFooting(layout, stage, props[stage], height, out string worst);
                if (!(gap < 0.3)) off.Add($"{worst} is {gap * 100:0} cm off it");
            }
            report.Judge($"{name}: props stand on {what}, to within 30 cm", props.Sum(p => p.Count), off, Generator);
            var steep = new List<string>();
            for (int stop = 0; stop < layout.Camps.Length; stop++)
            {
                double slope = MountainRules.Steepest(layout, stop, height);
                if (!(slope < 0.04)) steep.Add($"camp {stop} slopes {slope:P0}");
            }
            report.Judge($"{name}: camps are level", layout.Camps.Length, steep, Generator);
            var all = props.SelectMany(p => p).ToList();
            report.Judge($"{name}: camps are clear where cars and cargo are put down, and no tree or rock is on the trail", all.Count,
                MountainRules.InTheWay(layout, all).Concat(MountainRules.OnTheTrail(layout, all)).ToList(), Generator);
        }

        /// <summary>One stage's heights, set as MountainBuilder does.</summary>
        static TerrainData Terrain(StageGround ground)
        {
            var data = new TerrainData { hideFlags = HideFlags.HideAndDontSave };
            data.heightmapResolution = ground.HeightResolution;
            data.size = new Vector3((float)ground.Stage.SizeX, (float)ground.SizeY, (float)ground.Stage.SizeZ);
            for (int i = 0; i < ground.Heights.Length; i++) data.SetHeightsDelayLOD(0, i * StageGround.BandRows, ground.Heights[i]);
            data.SyncHeightmap();
            return data;
        }

        static void Seams(CheckReport report, string name, StageGround[] ground, List<TerrainData> terrains)
        {
            var wrong = new List<string>();
            for (int i = 1; i < terrains.Count; i++)
            {
                int size = terrains[i].heightmapResolution;
                float[,] above = terrains[i - 1].GetHeights(0, size - 1, size, 1), below = terrains[i].GetHeights(0, 0, size, 1);
                double worst = 0;
                for (int x = 0; x < size; x++)
                    worst = Math.Max(worst, Math.Abs(ground[i - 1].BaseY + above[0, x] * ground[i - 1].SizeY - ground[i].BaseY - below[0, x] * ground[i].SizeY));
                if (worst > 0.002) wrong.Add($"stages {i} and {i + 1} are up to {worst * 1000:0} mm apart");
            }
            report.Judge($"{name}: stages meet at the same height all along their seams, as Unity stores them", terrains.Count - 1, wrong, Generator);
        }
    }
}
