using System.Collections.Generic;
using Downhill.Cargo;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Loose cargo thumping about, and any cargo breaking. It goes by how each piece moves and what state it is in,
    /// which every machine knows, so nothing is sent. CarSound does what rattles on a car.
    /// </summary>
    public sealed class CargoNoise
    {
        const float Carries = 70f;
        const float Dent = 0.02f; // less damage than this isn't heard
        const float Smash = 0.35f; // in one go, that is as loud as it gets

        sealed class Piece
        {
            public readonly JoltWatch watch = new JoltWatch();
            public CargoStuff stuff;
            public float condition, weight;
            public int id;
            public string type;
            public bool uncrated;
        }

        readonly Dictionary<WorldCargo, Piece> pieces = new Dictionary<WorldCargo, Piece>();

        public void Update()
        {
            var all = WorldCargo.All;
            if (pieces.Count > all.Count + 8) pieces.Clear(); // most of them are gone
            for (int i = 0; i < all.Count; i++)
            {
                var cargo = all[i];
                if (!pieces.TryGetValue(cargo, out var piece)) pieces[cargo] = piece = new Piece { condition = cargo.item.condition, id = cargo.item.id };
                if (!ReferenceEquals(piece.type, cargo.item.typeId) || piece.uncrated != cargo.item.uncrated)
                {
                    piece.type = cargo.item.typeId;
                    piece.stuff = CarNoise.StuffOf(piece.type, piece.uncrated = cargo.item.uncrated);
                    piece.weight = cargo.Type.weightKg;
                }
                Hear(cargo, piece);
            }
        }

        static void Hear(WorldCargo cargo, Piece piece)
        {
            float lost = piece.condition - cargo.item.condition;
            bool same = piece.id == cargo.item.id;
            piece.condition = cargo.item.condition;
            piece.id = cargo.item.id;
            float heavy = Mathf.Clamp(Mathf.Pow(60f / Mathf.Max(1f, piece.weight), 0.15f), 0.75f, 1.2f); // lower the heavier it is
            if (same && lost > Dent)
                SoundStage.Play(SoundId.BreakWood + (int)piece.stuff, cargo.transform, 0.3f + 0.7f * Mathf.Clamp01(lost / Smash), Carries, heavy);

            // Held things move when their holder does, and jump when they are picked up or put down.
            if (!cargo.IsLoose) { piece.watch.Reset(); return; }
            Vector3 p = cargo.transform.position;
            float jolt = piece.watch.Step(Time.deltaTime, new System.Numerics.Vector3(p.x, p.y, p.z));
            if (jolt > 0f) SoundStage.Play(SoundId.ThumpWood + (int)piece.stuff, cargo.transform, 0.7f * Mathf.Clamp01(jolt / 6f), Carries, heavy);
        }
    }
}
