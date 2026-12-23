using System;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// The models and materials a mountain is built from. AssetDatabase doesn't exist in a build, and Unity
    /// only ships what something refers to, so everything a mountain needs is listed here. Filled in by
    /// Downhill > Build Mountain Scene.
    /// </summary>
    public class MountainCatalogue : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public PropKind kind;
            [Tooltip("One is picked at random for each prop. List one twice to see it twice as often.")]
            public GameObject[] models;
        }

        public Entry[] props = new Entry[0];

        [Tooltip("Must use a terrain shader. Without it a build would leave the shader out.")]
        public Material terrainMaterial;
        [Tooltip("One per surface, in this order: trail, grass, scree, trees, cliff.")]
        public TerrainLayer[] layers = new TerrainLayer[0];
        public PhysicsMaterial groundPhysics;
        [Tooltip("What grows or lies on the ground, one per CoverKind, in order. Each must be a single mesh with a single, instanced material.")]
        public GameObject[] cover = new GameObject[0];
        [Tooltip("One per AnimalKind, in order: goat, cow, pig.")]
        public GameObject[] animals = new GameObject[0];
        public GameObject truck, trailer;
        [Tooltip("See-through and unlit. The storm's wall, sky and snow are copies of it.")]
        public Material stormMaterial;

        /// <summary>The model for a prop, or null if there is none.</summary>
        public GameObject Pick(PropKind kind, double look)
        {
            foreach (var entry in props)
                if (entry.kind == kind && entry.models != null && entry.models.Length > 0)
                    return entry.models[Math.Min(entry.models.Length - 1, (int)(look * entry.models.Length))];
            return null;
        }

        /// <summary>What is missing, in words, or null if it can build a mountain.</summary>
        public string Problem()
        {
            if (terrainMaterial == null) return "it has no terrain material";
            int surfaces = Enum.GetValues(typeof(Surface)).Length;
            if (layers.Length != surfaces || Array.Exists(layers, l => l == null)) return $"it needs {surfaces} terrain layers";
            return null;
        }
    }
}
