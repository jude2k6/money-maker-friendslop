using System;

namespace Downhill.Settings
{
    /// <summary>Saved by number, so only add to the end.</summary>
    public enum QualityPreset { Low, Medium, High, SteamDeck }

    /// <summary>
    /// What a preset changes. All of it is drawing: nothing here may reach physics, grip, the mountain or its
    /// checksum, and nothing may show further through fog or storm.
    /// </summary>
    public sealed class QualityLook
    {
        /// <summary>No more than this, in metres and counts. The render pipeline's own settings stay where they are lower.</summary>
        public float shadowDistance;
        public int shadowCascades, antiAliasing;
        /// <summary>Shares of the usual: resolution, how far grass and stones are drawn, and flakes of snow.</summary>
        public float renderScale, coverShare, snowShare;
        /// <summary>Trees further off than this, metres, aren't drawn. 0 draws them all.</summary>
        public float treeDistance;
        /// <summary>Stop the game's camera drawing while the replay's covers it.</summary>
        public bool restMainCamera;
        /// <summary>Share of the usual puffs of dust and smoke, each bigger to make up for it.</summary>
        public float puffShare;
        /// <summary>How many pieces of skid mark there are for all cars together, about 0.4 m each.</summary>
        public int skidPieces;
    }

    /// <summary>The presets, and which one a machine starts with. Placeholder numbers. Free of Unity, so tested.</summary>
    public static class QualityRules
    {
        /// <summary>
        /// Trees are never culled nearer than this, or they would open a view that others don't have. Far beyond
        /// what a car needs to stop in, and beyond what fog shows.
        /// </summary>
        public const float LeastTreeDistance = 250f;

        // Cascades stay at 2 or more: a build strips the shader variant for one cascade when the settings use four.
        public static QualityLook For(QualityPreset preset)
        {
            switch (preset)
            {
                case QualityPreset.Low:
                    return new QualityLook { shadowDistance = 50f, shadowCascades = 2, antiAliasing = 1, renderScale = 0.75f, coverShare = 0.5f, snowShare = 0.4f, treeDistance = LeastTreeDistance, restMainCamera = true, puffShare = 0.45f, skidPieces = 400 };
                case QualityPreset.Medium:
                    return new QualityLook { shadowDistance = 90f, shadowCascades = 2, antiAliasing = 2, renderScale = 0.9f, coverShare = 0.75f, snowShare = 0.7f, treeDistance = 400f, restMainCamera = true, puffShare = 0.75f, skidPieces = 900 };
                case QualityPreset.SteamDeck:
                    return new QualityLook { shadowDistance = 60f, shadowCascades = 2, antiAliasing = 2, renderScale = 0.9f, coverShare = 0.65f, snowShare = 0.6f, treeDistance = 300f, restMainCamera = true, puffShare = 0.6f, skidPieces = 600 };
                case QualityPreset.High: // as the project is set up
                    return new QualityLook { shadowDistance = float.MaxValue, shadowCascades = 4, antiAliasing = 8, renderScale = 1f, coverShare = 1f, snowShare = 1f, puffShare = 1f, skidPieces = 1500 };
                default: throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        public static string Name(QualityPreset preset) => preset == QualityPreset.SteamDeck ? "Steam Deck" : preset.ToString();

        /// <param name="steamVariable">The SteamDeck environment variable, which Steam sets to 1 on one.</param>
        /// <param name="deviceModel">The machine's product name. The Deck's are Jupiter and Galileo.</param>
        public static bool IsSteamDeck(string steamVariable, string deviceModel) =>
            steamVariable == "1" || deviceModel != null && (deviceModel.Contains("Jupiter") || deviceModel.Contains("Galileo"));

        /// <summary>The preset until the player picks one.</summary>
        /// <param name="graphicsMemoryMb">0 or less if unknown.</param>
        public static QualityPreset FirstRun(bool steamDeck, int graphicsMemoryMb)
        {
            if (steamDeck) return QualityPreset.SteamDeck;
            if (graphicsMemoryMb <= 0) return QualityPreset.Medium;
            // A little under 2 and 4 GB, as cards report a bit less than they are sold as.
            return graphicsMemoryMb < 1900 ? QualityPreset.Low : graphicsMemoryMb < 3900 ? QualityPreset.Medium : QualityPreset.High;
        }
    }
}
