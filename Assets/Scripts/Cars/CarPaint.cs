using System;
using System.Globalization;
using Downhill.OnFoot;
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
        const string SaveKey = "PaintJob";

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
        public bool IsMine { get; private set; }

        void Awake() => Apply();

        /// <summary>Makes the car paintable here and puts on the paint job saved on this machine.</summary>
        public void Claim()
        {
            IsMine = true;
            ulong.TryParse(PlayerPrefs.GetString(SaveKey), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong saved);
            Job = new PaintJob(saved);
        }

        public void Repaint(PaintJob newJob)
        {
            Job = newJob;
            if (IsMine) PlayerPrefs.SetString(SaveKey, job.packed.ToString("X16", CultureInfo.InvariantCulture));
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

        /// <summary>
        /// Dresses the figure in the driver's seat as whoever is driving, going by the driver's own car and not this
        /// one. The only place that decides whose look it has. CarBoarding calls it when the driver changes.
        /// </summary>
        public void DressDriver()
        {
            if (!TryGetComponent(out CarDriver seat) || seat.driver == null) return;
            CarPaint wearing = this;
            if (TryGetComponent(out CarBoarding boarding) && boarding.Driver != null && boarding.Driver.TryGetComponent(out CarPaint theirs)) wearing = theirs;
            seat.driver.SetColor(wearing.color);
        }

        void Apply()
        {
            DressDriver();
            // Our player may be sitting in someone else's car.
            if (TryGetComponent(out CarBoarding us) && us.Driving != null && us.Driving != us && us.Driving.TryGetComponent(out CarPaint borrowed)) borrowed.DressDriver();
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !PaintJob.TryPanel(mats[i].name, out var panel)) continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", ColorOf(panel));
                    r.SetPropertyBlock(block, i);
                }
            }
        }
    }
}
