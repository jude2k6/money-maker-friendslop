using Downhill.CameraRig;
using Downhill.Replay;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Shows a smashed windshield: the glass on the model turns milky, and whoever is driving gets cracks across
    /// part of their view. Follows CarDamageState.windshield, so syncing and repairs need nothing more.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class Windshield : MonoBehaviour
    {
        [Tooltip("How solid the cracks over the driver's view are. 0 leaves the view clear.")]
        [Range(0f, 1f)] public float viewBlocked = 1f;
        [Tooltip("Colour of badly smashed glass. Its alpha is how much it hides, which must leave a driver looking out through it a view.")]
        public Color smashedGlass = new Color(0.88f, 0.92f, 0.95f, 0.4f);

        const int Width = 480, Height = 270;

        CarController car;
        Renderer glass;
        int glassMaterial;
        float shown;
        Texture2D cracks;
        float drawn = -1f;

        void Awake()
        {
            car = GetComponent<CarController>();
            useGUILayout = false;
            if (TryGetComponent(out CarBody body)) body.Changed += FindGlass;
            FindGlass();
        }

        void FindGlass()
        {
            glass = null;
            shown = -1f; // this glass may show an earlier crash
            foreach (var r in CarBody.Parts<Renderer>(this))
            {
                if (r.name != "Windshield") continue;
                int i = System.Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith("Glass"));
                if (i >= 0) (glass, glassMaterial) = (r, i);
            }
        }

        void OnDestroy() { if (cracks != null) Destroy(cracks); }

        void LateUpdate()
        {
            float severity = Mathf.Clamp01(car.damage.windshield);
            if (glass == null || Mathf.Approximately(severity, shown)) return;
            shown = severity;
            var block = new MaterialPropertyBlock();
            glass.GetPropertyBlock(block, glassMaterial);
            block.SetColor("_BaseColor", Color.Lerp(glass.sharedMaterials[glassMaterial].GetColor("_BaseColor"), smashedGlass, severity));
            glass.SetPropertyBlock(block, glassMaterial);
        }

        void OnGUI()
        {
            GUI.depth = 100; // behind every panel
            float severity = Mathf.Clamp01(car.damage.windshield);
            if (severity < 0.01f || viewBlocked <= 0f || Event.current.type != EventType.Repaint) return;
            if (CrashTheatre.OnScreen != null) return; // another view, which isn't through this glass
            if (car.Driverless) return;
            var view = FollowCamera.Following(car.Body);
            if (view == null || view.LooksAside) return;
            if (Mathf.Abs(severity - drawn) > 0.01f) Draw(severity);
            GUI.color = new Color(1f, 1f, 1f, viewBlocked);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), cracks, ScaleMode.StretchToFill);
            GUI.color = Color.white;
        }

        void Draw(float severity)
        {
            drawn = severity;
            if (cracks == null) cracks = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                pixels[y * Width + x] = new Color32(225, 235, 240, (byte)(255f * CrackPattern.At((x + 0.5f) / Width, (y + 0.5f) / Height, severity)));
            cracks.SetPixels32(pixels);
            cracks.Apply();
        }
    }
}
