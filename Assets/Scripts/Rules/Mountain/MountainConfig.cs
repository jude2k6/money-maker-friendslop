using System;

namespace Downhill.Rules.Mountain
{
    /// <summary>
    /// Every tuning value for generated mountains. All defaults are PLACEHOLDERS: none has been
    /// playtested. Metres and seconds. Slopes and grades are drop per metre (0.3 = 30 cm per metre).
    /// Host and clients must use the same config as well as the same seed.
    /// </summary>
    [Serializable]
    public class MountainConfig
    {
        // Stage length. Trail metres = seconds x speed.
        public double averageTrailSpeed = 14;   // about 50 km/h, just under half the junk car's 30 m/s top speed
        public int minStageSeconds = 200, maxStageSeconds = 280; // inside the spec's 3-5 minutes

        // Terrain area. Every stage has the same width; its length follows from the trail.
        public double width = 560;
        public double trailMaxOffset = 150;     // the trail turns back once it's this far from the middle
        public double edgeWallWidth = 45, edgeWallHeight = 45; // cliffs that keep players on the mountain

        // Trail.
        public double trailHalfWidth = 6;
        public double trailBlend = 16;          // width of the bank between trail and natural ground
        public double minTurnRadius = 26;       // must be above trailHalfWidth + trailBlend, or banks collide inside a bend
        public double minLegLength = 30, maxLegLength = 190;
        public double minHeading = 0.25, maxHeading = 0.72; // tan(angle / 2) from straight downhill: about 28 and 72 degrees
        public double sameSideChance = 0.2;     // chance that a bend tightens or opens instead of switching back

        // Camps: the start at the top, two checkpoints, and the base.
        public double campLength = 80, campHalfWidth = 30;
        public double campGrade = 0.01;         // not zero, so the trail never stops descending
        public double campClearance = 40;       // no hazard or shortcut this close to a camp

        // Difficulty: "Start" values apply on mountain 1 and "Cap" values from capMountain on.
        public int capMountain = 8;
        public double steepnessStart = 0.13, steepnessCap = 0.24; // average downhill grade between camps
        public double steepnessVariation = 0.4; // each stretch is up to this fraction steeper or gentler
        public double bouldersPerKmStart = 15, bouldersPerKmCap = 45;
        public double ravinesPerKmStart = 1.5, ravinesPerKmCap = 4;
        public double treeShareStart = 0.2, treeShareCap = 0.35;  // share of off-road patches
        public double screeShareStart = 0.2, screeShareCap = 0.35;
        public double extraModifierChanceStart = 0.1, extraModifierChanceCap = 0.6;
        public int maxModifiers = 3;

        // Natural ground.
        public double hillSize = 70, hillHeight = 8;
        public double bumpSize = 22, bumpHeight = 4;
        public double rubbleSize = 3, rubbleHeight = 0.4;
        public double patchSize = 85;           // surface patches, big enough to read at speed
        public double treeSpacing = 8;
        public double cliffRim = 2;             // bare rock showing around a ravine, so its edge can be seen from above

        // Shortcuts.
        public int minShortcutsPerStage = 2, maxShortcutsPerStage = 4;
        public double minSkippedTrail = 150, maxSkippedTrail = 480;
        public double maxShortcutRatio = 0.75;  // shortcut length / skipped trail length
        public double jumpHalfWidth = 5, trickyHalfWidth = 2.5, carKillerHalfWidth = 4;
        public double trickyBend = 10;          // how far a tricky line swings to each side
        public double jumpGapHalfWidth = 5, jumpGapHalfLength = 18;
        public double ledgeSpacing = 14, ledgeHeight = 1.2; // the drops that wreck cars on a car-killer
        public double minVisibility = 0, maxVisibility = 1;

        // Hazards and trail jumps.
        public double minRavineHalfWidth = 5, maxRavineHalfWidth = 9, ravineDepth = 25;
        public double minRavineHalfLength = 25, maxRavineHalfLength = 65;
        public double minBoulderRadius = 0.5, maxBoulderRadius = 1.6;
        public double boulderTrailGap = 2;      // clear space between trail edge and boulder
        public int minTrailRamps = 1, maxTrailRamps = 3; // per stage
        public double rampHalfWidth = 2.5, rampLength = 7;
        public double rampSideOffset = 3.2;     // off-centre, so there is a clear lane past the ramp

        // Animals. The spec only wants them on farm biomes, but there are no biomes yet, so they are everywhere.
        public double herdsPerKm = 0.9;
        public int minHerd = 2, maxHerd = 5;
        public double herdSpread = 9;           // how far from the middle of the herd each one starts
        public double minHerdOffset = 18, maxHerdOffset = 60; // from the trail: near enough to see, clear of traffic

        // Rockslides.
        public double rockslidesPerKmStart = 0.8, rockslidesPerKmCap = 1.6;
        public int minSlideRocks = 4, maxSlideRocks = 7;
        public double minSlideRock = 0.45, maxSlideRock = 0.9; // radius
        public double minSlideRun = 30, maxSlideRun = 48;      // from the waiting rocks down to the trail
        public double minSlideDrop = 4;         // height lost on the way, or they would never reach it
        public double slideHalfWidth = 5;
        public double slideSpacing = 150;       // along the trail

        /// <summary>The steepest the trail, or the ground's general lie, can be.</summary>
        public double MaxSlope => steepnessCap * (1 + steepnessVariation);

        /// <summary>Beyond this distance from the centreline the trail no longer shapes the ground.</summary>
        public double TrailReach => trailHalfWidth + trailBlend;

        /// <summary>0 on mountain 1, rising to 1 at capMountain and staying there.</summary>
        public double Difficulty(int mountainNumber) =>
            capMountain <= 1 ? 1 : Math.Min(1, (mountainNumber - 1) / (double)(capMountain - 1));

        public void Validate()
        {
            if (minTurnRadius <= TrailReach) throw new ArgumentException("minTurnRadius must be above trailHalfWidth + trailBlend.");
            if (trailMaxOffset + 2 * minTurnRadius + TrailReach > width / 2 - edgeWallWidth)
                throw new ArgumentException("width is too small for trailMaxOffset, the turns and the edge walls.");
            if (maxHeading >= 1) throw new ArgumentException("maxHeading must be below 1, or the trail runs uphill.");
            if (campGrade <= 0 || steepnessVariation >= 1) throw new ArgumentException("The trail must always descend.");
            if (rampSideOffset + rampHalfWidth > trailHalfWidth) throw new ArgumentException("Trail ramps must fit on the trail.");
        }
    }
}
