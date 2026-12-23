using System;
using System.Collections.Generic;
using System.Globalization;
using Downhill.Animation;
using Downhill.OnFoot;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Colours the car's panels: the materials called Paint and Paint_*. A panel shows the colour picked for it,
    /// or else its default colour, which for most panels is the player's own colour. Also keeps how this car's
    /// player looks, and dresses the driver.
    /// </summary>
    public class CarPaint : MonoBehaviour
    {
        public const string MaterialName = "Paint";

        [SerializeField] Color color = new Color(0.75f, 0.15f, 0.12f);
        PaintJob job;
        PlayerLook look;
        const string SaveKey = "PaintJob", LookKey = "PlayerLook";
        const int RustSize = 256;

        // One for each colour that has been rusty, shared by every car and never freed. There are only a few colours.
        static readonly Dictionary<int, Texture2D> rust = new Dictionary<int, Texture2D>();

        /// <summary>Raised when the player using this machine repaints the car.</summary>
        public event Action<PaintJob> Repainted;
        /// <summary>Raised when the player using this machine changes how they look.</summary>
        public event Action<PlayerLook> Redressed;
        /// <summary>Raised whenever the colours or the look may have changed, so that the player on foot can match.</summary>
        public event Action Changed;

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

        /// <summary>How the car's player looks. Use <see cref="Dress"/> to save and send it too.</summary>
        public PlayerLook Look
        {
            get => look;
            set { look = value.Checked(); Apply(); }
        }

        /// <summary>This machine's player owns the car, so the paint screen can change it.</summary>
        public bool IsMine { get; private set; }

        void Awake() => Apply();

        /// <summary>Makes the car paintable here and puts on the paint job and look saved on this machine.</summary>
        public void Claim()
        {
            IsMine = true;
            ulong.TryParse(PlayerPrefs.GetString(SaveKey), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong saved);
            job = new PaintJob(saved).Checked();
            ulong.TryParse(PlayerPrefs.GetString(LookKey), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out saved);
            Look = new PlayerLook(saved);
        }

        public void Dress(PlayerLook newLook)
        {
            Look = newLook;
            if (IsMine) PlayerPrefs.SetString(LookKey, look.packed.ToString("X16", CultureInfo.InvariantCulture));
            Redressed?.Invoke(look);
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
            seat.driver.Dress(wearing.look, wearing.color);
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
                    // Nothing else sets anything on the paint, and starting empty takes an old finish off.
                    block.Clear();
                    Finish(block, ColorOf(panel), job.Finish(panel));
                    r.SetPropertyBlock(block, i);
                }
            }
            Changed?.Invoke();
        }

        // Only numbers and a texture that URP's Lit shader always reads, so there are no shader variants for a build to strip.
        static void Finish(MaterialPropertyBlock block, Color color, PaintFinish finish)
        {
            if (finish == PaintFinish.Rusty)
            {
                // The colour is in the texture, as rust over it can't be got by tinting.
                block.SetTexture("_BaseMap", Rusted(color));
                color = Color.white;
            }
            else if (finish == PaintFinish.Chrome) color = Color.Lerp(color, Color.white, 0.35f);
            block.SetColor("_BaseColor", color);
            if (finish == PaintFinish.Factory) return;
            var (_, metallic, smoothness) = PaintJob.Finishes[(int)finish];
            block.SetFloat("_Metallic", metallic);
            block.SetFloat("_Smoothness", smoothness);
        }

        static Texture2D Rusted(Color color)
        {
            Color32 paint = color;
            int key = paint.r << 16 | paint.g << 8 | paint.b;
            if (rust.TryGetValue(key, out var texture) && texture != null) return texture;

            Color32 dark = FromRgb(0x4A2412), light = FromRgb(0x9A5524);
            var pixels = new Color32[RustSize * RustSize];
            for (int y = 0; y < RustSize; y++)
            for (int x = 0; x < RustSize; x++)
            {
                float u = (x + 0.5f) / RustSize, v = (y + 0.5f) / RustSize;
                float amount = RustPattern.At(u, v);
                pixels[y * RustSize + x] = amount > 0f ? Color32.Lerp(paint, Color32.Lerp(light, dark, RustPattern.Shade(u, v)), amount) : paint;
            }
            texture = new Texture2D(RustSize, RustSize, TextureFormat.RGBA32, true) { name = "Rust", wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return rust[key] = texture;
        }
    }
}
