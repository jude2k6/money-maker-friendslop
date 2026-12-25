using Downhill.Cars;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// Draws the dashboard's gauges out of plain shapes: a rev counter with the gear, a little car from the side and one
    /// from behind that stand as the real one does, and the warning lights. Everything it shows is CarReadings'.
    /// </summary>
    sealed class DashGauges
    {
        public static readonly Color Warning = new Color(1f, 0.35f, 0.3f), Calm = new Color(0.55f, 0.9f, 0.5f);
        static readonly Color Worn = new Color(1f, 0.75f, 0.25f), Lit = new Color(0.5f, 0.82f, 1f), Faint = new Color(1f, 1f, 1f, 0.25f);
        static readonly string[] Words = { "Brakes", "Engine", "Loose wheel", "Headlights", "Handbrake" };
        const int Bars = 14;

        GUIStyle gear, reading, dark, bright;
        Texture2D block, round;
        // Only put into words again when they change, not on every repaint.
        int slope = int.MinValue, roll = int.MinValue;
        string slopeSays, rollSays;

        public void Free()
        {
            if (block != null) Object.Destroy(block);
            if (round != null) Object.Destroy(round);
        }

        /// <summary>Call from OnGUI, on a repaint, once MenuStyle is ready.</summary>
        public void Draw(DashLayout at, CarReadings car)
        {
            if (gear == null || gear.font != MenuStyle.Text.font)
            {
                GUIStyle Plain(int size, FontStyle font, Color color)
                {
                    var style = new GUIStyle(MenuStyle.Text) { fontSize = size, fontStyle = font, wordWrap = false, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), margin = new RectOffset() };
                    style.normal.textColor = color;
                    return style;
                }
                gear = Plain(40, FontStyle.Bold, Color.white);
                reading = Plain(17, FontStyle.Normal, Color.white);
                dark = Plain(16, FontStyle.Normal, new Color(0.08f, 0.08f, 0.1f));
                bright = Plain(16, FontStyle.Normal, new Color(1f, 1f, 1f, 0.5f));
            }
            if (block == null) block = Block();
            if (round == null) round = RouteStrip.Disc();
            int up = Mathf.RoundToInt(car.Slope), right = Mathf.RoundToInt(car.Roll);
            if (up != slope) (slope, slopeSays) = (up, DashRules.SlopeWords(up));
            if (right != roll) (roll, rollSays) = (right, DashRules.RollWords(right));
            var tint = GUI.color;
            Revs(ToRect(at.revs), car);
            Stand(ToRect(at.slope), car.Slope, slopeSays, DashLight.Off, fromBehind: false);
            Stand(ToRect(at.roll), car.Roll, rollSays, car.Leaning, fromBehind: true);
            Light(at.lights[0], Words[0], car.Brakes);
            Light(at.lights[1], Words[1], car.EngineLight);
            Light(at.lights[2], Words[2], car.LooseWheel);
            Light(at.lights[3], Words[3], car.Headlights);
            Light(at.lights[4], Words[4], car.Handbrake);
            GUI.color = tint;
        }

        internal static Rect ToRect(in Box b) => new Rect(b.x, b.y, b.wide, b.tall);

        static Color ColorOf(DashLight light, Color off) => light == DashLight.Bad ? Warning : light == DashLight.Warn ? Worn : light == DashLight.On ? Lit : off;

        void Back(Rect at)
        {
            GUI.color = Color.white;
            GUI.Label(at, GUIContent.none, MenuStyle.Hud);
        }

        void Revs(Rect at, CarReadings car)
        {
            Back(at);
            const float gearWide = 48f, edge = 10f, gap = 2f;
            float wide = (at.width - gearWide - 2f * edge + gap) / Bars, tallest = at.height - 2f * edge, revs = car.Revs;
            for (int i = 0; i < Bars; i++)
            {
                float share = (i + 0.5f) / Bars, tall = tallest * (0.35f + 0.65f * i / (Bars - 1f));
                var on = share >= DashRules.Red ? Warning : Calm;
                GUI.color = revs >= share ? on : new Color(on.r, on.g, on.b, 0.22f);
                GUI.DrawTexture(new Rect(at.x + edge + i * wide, at.yMax - edge - tall, wide - gap, tall), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            GUI.Label(new Rect(at.xMax - gearWide - 4f, at.y, gearWide, at.height), car.Gear, gear);
        }

        /// <summary>A little car standing as steep as the real one, over a level line.</summary>
        void Stand(Rect at, float degrees, string says, DashLight light, bool fromBehind)
        {
            Back(at);
            const float wordsTall = 24f;
            var middle = new Vector2(at.center.x, at.y + 5f + (at.height - wordsTall - 5f) / 2f);
            GUI.color = Faint;
            GUI.DrawTexture(new Rect(at.x + 8f, middle.y - 0.75f, at.width - 16f, 1.5f), Texture2D.whiteTexture);

            var before = GUI.matrix;
            // Clockwise on the screen is leaning right from behind, and nose down when it faces right.
            GUI.matrix = before * Matrix4x4.TRS(middle, Quaternion.Euler(0f, 0f, fromBehind ? degrees : -degrees), Vector3.one);
            GUI.color = ColorOf(light, Color.white);
            if (fromBehind)
            {
                GUI.DrawTexture(new Rect(-12f, -14f, 24f, 11f), block);
                GUI.DrawTexture(new Rect(-17f, -4f, 34f, 11f), block);
                GUI.DrawTexture(new Rect(-17f, 5f, 8f, 9f), block);
                GUI.DrawTexture(new Rect(9f, 5f, 8f, 9f), block);
            }
            else
            {
                GUI.DrawTexture(new Rect(-13f, -13f, 22f, 11f), block);
                GUI.DrawTexture(new Rect(-23f, -4f, 46f, 10f), block);
                GUI.DrawTexture(new Rect(-19f, 2f, 12f, 12f), round);
                GUI.DrawTexture(new Rect(8f, 2f, 12f, 12f), round);
            }
            GUI.matrix = before;
            GUI.Label(new Rect(at.x, at.yMax - wordsTall, at.width, wordsTall), says, reading);
        }

        void Light(in Box at, string word, DashLight light)
        {
            var rect = ToRect(at);
            Back(rect);
            if (light != DashLight.Off)
            {
                GUI.color = ColorOf(light, Color.white);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            GUI.Label(rect, word, light == DashLight.Off ? bright : dark);
        }

        /// <summary>A white square with soft edges, so that one drawn at an angle has no steps in them.</summary>
        static Texture2D Block()
        {
            const int size = 16;
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, x == 0 || y == 0 || x == size - 1 || y == size - 1 ? 0f : 1f));
            picture.Apply();
            return picture;
        }
    }
}
