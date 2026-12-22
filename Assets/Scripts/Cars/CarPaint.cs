using System;
using System.Globalization;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Colours the car's panels: the materials called Paint and Paint_*. A panel shows the colour picked for it,
    /// or else its default colour, which for most panels is the player's own colour.
    /// </summary>
    public class CarPaint : MonoBehaviour
    {
        public const string MaterialName = "Paint";

        [SerializeField] Color color = new Color(0.75f, 0.15f, 0.12f);
        PaintJob job;
        string saveKey;

        /// <summary>Raised when the player using this machine repaints the car.</summary>
        public event Action<PaintJob> Repainted;

        /// <summary>The player's own colour, which tells teammates apart.</summary>
        public Color Color
        {
            get => color;
            set { color = value; Apply(); }
        }

        /// <summary>Colours picked for the panels. Use <see cref="Repaint"/> to save and send them too.</summary>
        public PaintJob Job
        {
            get => job;
            set { job = value.Checked(); Apply(); }
        }

        /// <summary>This machine's player owns the car, so the paint screen can change it.</summary>
        public bool IsMine => saveKey != null;

        void Awake() => Apply();

        /// <summary>Makes the car paintable here and puts on the paint job saved for this player.</summary>
        public void Claim(string player)
        {
            saveKey = "PaintJob." + player;
            ulong.TryParse(PlayerPrefs.GetString(saveKey), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong saved);
            Job = new PaintJob(saved);
        }

        public void Repaint(PaintJob newJob)
        {
            Job = newJob;
            if (saveKey != null) PlayerPrefs.SetString(saveKey, job.packed.ToString("X16", CultureInfo.InvariantCulture));
            Repainted?.Invoke(job);
        }

        public Color ColorOf(PaintPanel panel)
        {
            int pick = job[panel];
            if (pick > 0) return FromRgb(PaintJob.Palette[pick - 1].rgb);
            // The two panels that came off other cars.
            if (panel == PaintPanel.RightDoor) return FromRgb(0x295CAD);
            if (panel == PaintPanel.RightRear) return FromRgb(0x858075);
            return color;
        }

        public static Color FromRgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        void Apply()
        {
            if (TryGetComponent(out CarDriver seat) && seat.driver != null) seat.driver.SetColor(color);
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !PaintJob.TryPanel(mats[i].name, out var panel)) continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_Color", ColorOf(panel));
                    r.SetPropertyBlock(block, i);
                }
            }
        }
    }
}
