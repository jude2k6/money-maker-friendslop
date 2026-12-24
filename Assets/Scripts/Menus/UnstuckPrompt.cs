using Downhill.Controls;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// Holding the flip button to get back to the trail, driving or on foot: counts the seconds, asks the host, and
    /// shows its answer. Someone who has been in a ravine for a while is told about it. NetworkRun adds it.
    /// </summary>
    public class UnstuckPrompt : MonoBehaviour
    {
        const float AnswerSeconds = 4f, ShowsAfter = 0.4f; // so that a tap, which flips the car, shows nothing

        public NetworkRun run;

        HoldTimer hold, inRavine;
        bool hint, onFoot;
        string answer;
        float answeredAt;
        GUIStyle style;

        void Start() => run.Unstuck += OnAnswer;
        void OnDestroy() { if (run != null) run.Unstuck -= OnAnswer; }

        void OnAnswer(UnstuckAnswer said, int secondsLeft)
        {
            answer = UnstuckRules.Words(said, secondsLeft);
            answeredAt = Time.unscaledTime;
        }

        void Update()
        {
            var layout = run.Mountain != null ? run.Mountain.Layout : null;
            var own = layout != null ? run.CarOf(run.LocalPlayer) : null;
            NetworkCar mine = null;
            MapPoint at = default;
            bool here = own != null && own.TryGetComponent(out mine);
            if (here)
            {
                at = run.Mountain.ToMap(mine.VoicePoint);
                here = UnstuckRules.IsOn(layout, at);
                onFoot = mine.Driven == null;
            }
            if (hold.Tick(here && DriverControls.FlipHeld, UnstuckRules.HoldSeconds, Time.unscaledDeltaTime)) NetworkCar.AskToBeUnstuck();
            bool down = here && UnstuckRules.InRavine(layout, at);
            inRavine.Tick(down, UnstuckRules.HintAfter, Time.unscaledDeltaTime);
            hint = down && inRavine.Held >= UnstuckRules.HintAfter;
        }

        string Text()
        {
            if (hold.Waiting && hold.Held > ShowsAfter) return $"Getting back to the trail in {Mathf.CeilToInt(UnstuckRules.HoldSeconds - hold.Held)}";
            if (answer != null && Time.unscaledTime - answeredAt < AnswerSeconds) return answer;
            if (hint && !DriverControls.MenuOpen)
                return $"Stuck? Hold {DriverControls.FlipHelp()} to get back to the trail" + (onFoot ? ". What you carry stays here" : "");
            return null;
        }

        void OnGUI()
        {
            string text = Text();
            if (text == null) return;
            // As LocalWalkerInput's prompt, and above it.
            float scale = Mathf.Max(0.75f, Screen.height / 1080f);
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            style.fontSize = Mathf.RoundToInt(24f * scale);
            style.normal.textColor = Color.white;
            var content = new GUIContent(text);
            float width = Mathf.Min(style.CalcSize(content).x + 44f * scale, Screen.width * 0.9f), height = style.CalcHeight(content, width) + 20f * scale;
            GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.68f - height * 0.5f, width, height), content, style);
        }
    }
}
