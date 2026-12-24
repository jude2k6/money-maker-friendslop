using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using Downhill.Haptics.Linux;
#endif

namespace Downhill.Haptics
{
    /// <summary>
    /// Mixes rumble from everything that wants it (crashes, rough ground, the tow rope) and
    /// sends one pair of motor speeds per gamepad to the hardware.
    /// <list type="bullet">
    /// <item><b>Linux:</b> the kernel's force feedback (evdev), since Unity's Input System has no rumble on Linux.</item>
    /// <item><b>Everywhere else:</b> the Input System's Gamepad.SetMotorSpeeds.</item>
    /// </list>
    /// Low is the heavy, low-frequency motor (left); high is the light, buzzy one (right).
    /// Player settings: <see cref="Enabled"/> and <see cref="Strength"/>, saved in PlayerPrefs.
    /// </summary>
    public static class Rumble
    {
        public const string EnabledPref = "rumble.enabled";
        public const string StrengthPref = "rumble.strength";

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledPref, 1) == 1;
            set { PlayerPrefs.SetInt(EnabledPref, value ? 1 : 0); if (!value) StopAll(); }
        }

        public static float Strength
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(StrengthPref, 1f));
            set => PlayerPrefs.SetFloat(StrengthPref, Mathf.Clamp01(value));
        }

#if ENABLE_INPUT_SYSTEM
        /// <summary>A short burst that fades out over its duration.</summary>
        public static void Pulse(Gamepad pad, float low, float high, float seconds)
        {
            if (pad == null || seconds <= 0f) return;
            Runner.Ensure().StateFor(pad).pulses.Add(new PulseState { low = low, high = high, start = Time.unscaledTime, length = seconds });
        }

        /// <summary>
        /// A steady rumble from one source (rough ground, a taut rope), held until set again.
        /// Set it every frame the effect is live, and to 0 when it stops. A source that stops
        /// updating fades out by itself after a moment.
        /// </summary>
        public static void SetContinuous(Gamepad pad, object source, float low, float high)
        {
            if (pad == null || source == null) return;
            var state = Runner.Ensure().StateFor(pad);
            state.continuous[source] = new ContinuousState { low = low, high = high, updated = Time.unscaledTime };
        }

        public static void StopAll() => Runner.Instance?.StopEverything();

        /// <summary>Which hardware path is in use, and which controllers it found. Shown in the F10 panel.</summary>
        public static string Describe() => Runner.Instance != null ? Runner.Instance.Describe() : "rumble idle";

        // ---------- Internals ----------

        struct PulseState { public float low, high, start, length; }
        struct ContinuousState { public float low, high, updated; }

        sealed class PadState
        {
            public readonly List<PulseState> pulses = new List<PulseState>();
            public readonly Dictionary<object, ContinuousState> continuous = new Dictionary<object, ContinuousState>();
            public float sentLow = -1f, sentHigh = -1f, sentAt;
        }

        interface IBackend : IDisposable
        {
            void Send(Gamepad pad, float low, float high);
            void Stop(Gamepad pad);
            void OnDevicesChanged();
            string Describe();
        }

        /// <summary>Updates rumble every frame, and owns the hardware so it's always released.</summary>
        sealed class Runner : MonoBehaviour
        {
            public static Runner Instance { get; private set; }

            const float SourceTimeout = 0.25f;   // continuous sources that stop updating fade out
            const float ResendInterval = 0.1f;   // keep-alive, and lets Linux effects expire on a hang

            readonly Dictionary<Gamepad, PadState> pads = new Dictionary<Gamepad, PadState>();
            readonly List<object> expired = new List<object>();
            IBackend backend;
            bool focused = true;

            public static Runner Ensure()
            {
                if (Instance != null) return Instance;
                var go = new GameObject("Rumble") { hideFlags = HideFlags.HideInHierarchy }; // not DontSave, or the editor would keep it, without its hardware, for the next play
                DontDestroyOnLoad(go);
                return go.AddComponent<Runner>();
            }

            void Awake()
            {
                Instance = this;
                backend = CreateBackend();
                InputSystem.onDeviceChange += OnDeviceChange;
            }

            static IBackend CreateBackend()
            {
                bool linux = Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.LinuxEditor;
                if (linux && IntPtr.Size == 8) return new LinuxBackend();
                return new InputSystemBackend();
            }

            public PadState StateFor(Gamepad pad)
            {
                if (!pads.TryGetValue(pad, out var s)) pads[pad] = s = new PadState();
                return s;
            }

            void OnDeviceChange(InputDevice device, InputDeviceChange change)
            {
                if (!(device is Gamepad pad)) return;
                if (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected) pads.Remove(pad);
                if (change == InputDeviceChange.Added || change == InputDeviceChange.Removed ||
                    change == InputDeviceChange.Reconnected || change == InputDeviceChange.Disconnected)
                    backend.OnDevicesChanged();
            }

            void OnApplicationFocus(bool hasFocus)
            {
                // The game keeps running in the background (for hosting), but shouldn't buzz a controller you've put down.
                focused = hasFocus;
                if (!hasFocus) StopEverything();
            }

            void Update()
            {
                float now = Time.unscaledTime;
                bool allowed = focused && Enabled;
                float strength = Strength;

                foreach (var pair in pads)
                {
                    Gamepad pad = pair.Key;
                    PadState s = pair.Value;
                    if (!pad.added) continue;

                    float low = 0f, high = 0f;

                    // Pulses add up, each fading out linearly.
                    for (int i = s.pulses.Count - 1; i >= 0; i--)
                    {
                        PulseState p = s.pulses[i];
                        float t = (now - p.start) / p.length;
                        if (t >= 1f) { s.pulses.RemoveAt(i); continue; }
                        float fade = 1f - t;
                        low += p.low * fade;
                        high += p.high * fade;
                    }

                    // Steady sources: the strongest one wins on each motor, so rough ground plus a taut rope doesn't max out.
                    float contLow = 0f, contHigh = 0f;
                    expired.Clear();
                    foreach (var c in s.continuous)
                    {
                        float age = now - c.Value.updated;
                        if (age > SourceTimeout) { expired.Add(c.Key); continue; }
                        contLow = Mathf.Max(contLow, c.Value.low);
                        contHigh = Mathf.Max(contHigh, c.Value.high);
                    }
                    foreach (var k in expired) s.continuous.Remove(k);

                    low = allowed ? Mathf.Clamp01((low + contLow) * strength) : 0f;
                    high = allowed ? Mathf.Clamp01((high + contHigh) * strength) : 0f;

                    bool changed = Mathf.Abs(low - s.sentLow) > 0.02f || Mathf.Abs(high - s.sentHigh) > 0.02f;
                    bool active = low > 0f || high > 0f;
                    if (changed || (active && now - s.sentAt >= ResendInterval))
                    {
                        if (active) backend.Send(pad, low, high);
                        else backend.Stop(pad);
                        s.sentLow = low;
                        s.sentHigh = high;
                        s.sentAt = now;
                    }
                }
            }

            public void StopEverything()
            {
                foreach (var pair in pads)
                {
                    pair.Value.pulses.Clear();
                    pair.Value.continuous.Clear();
                    pair.Value.sentLow = pair.Value.sentHigh = 0f;
                    if (pair.Key.added) backend?.Stop(pair.Key); // null once the game is quitting, which switches this off after
                }
            }

            public string Describe() => backend.Describe();

            void OnDisable() => StopEverything();

            void OnDestroy()
            {
                InputSystem.onDeviceChange -= OnDeviceChange;
                backend?.Dispose();
                backend = null;
                if (Instance == this) Instance = null;
            }

            void OnApplicationQuit()
            {
                StopEverything();
                backend?.Dispose();
                backend = null;
            }
        }

        /// <summary>Windows, macOS and the rest: Unity's own gamepad rumble.</summary>
        sealed class InputSystemBackend : IBackend
        {
            public void Send(Gamepad pad, float low, float high) => pad.SetMotorSpeeds(low, high);
            public void Stop(Gamepad pad) => pad.SetMotorSpeeds(0f, 0f);
            public void OnDevicesChanged() { }
            public string Describe() => "Input System rumble (" + Gamepad.all.Count + " gamepad(s))";
            public void Dispose() => InputSystem.ResetHaptics();
        }

        /// <summary>
        /// Linux: drive the kernel's force feedback directly. Each Unity gamepad is matched to an
        /// /dev/input/eventN device by name, falling back to plug-in order. With one controller
        /// (the usual case) there's nothing to get wrong.
        /// </summary>
        sealed class LinuxBackend : IBackend
        {
            const int EffectMs = 250; // longer than the resend interval, so it never gaps; short, so it dies with a hang

            readonly Dictionary<Gamepad, EvdevRumbleDevice> bound = new Dictionary<Gamepad, EvdevRumbleDevice>();
            List<EvdevDiscovery.Candidate> candidates = new List<EvdevDiscovery.Candidate>();
            string lastError;

            public LinuxBackend() => Rescan();

            public void OnDevicesChanged() => Rescan();

            void Rescan()
            {
                foreach (var dev in bound.Values) dev?.Dispose();
                bound.Clear();
                lastError = null;
                try { candidates = EvdevDiscovery.FindRumbleDevices(); }
                catch (Exception e) { candidates = new List<EvdevDiscovery.Candidate>(); lastError = e.Message; }
            }

            EvdevRumbleDevice DeviceFor(Gamepad pad)
            {
                if (bound.TryGetValue(pad, out var dev)) return dev;

                var used = new HashSet<int>();
                foreach (var d in bound.Values)
                    if (d != null) used.Add(candidates.FindIndex(c => c.EventPath == d.EventPath));

                int index = candidates.Count == 1 && used.Count == 0 ? 0 : EvdevDiscovery.MatchByName(candidates, pad.description.product, used);
                if (index < 0)
                {
                    // Names didn't match: fall back to order. Nth Unity gamepad = Nth free rumble device.
                    int nth = 0;
                    foreach (var g in Gamepad.all) { if (g == pad) break; nth++; }
                    for (int i = 0, free = 0; i < candidates.Count; i++)
                    {
                        if (used.Contains(i)) continue;
                        if (free++ == nth) { index = i; break; }
                    }
                }

                dev = null;
                if (index >= 0)
                {
                    var c = candidates[index];
                    dev = EvdevRumbleDevice.TryOpen(c.EventPath, c.Name, out string error);
                    if (dev == null) { lastError = error; Debug.LogWarning("Rumble: " + error); }
                }
                bound[pad] = dev; // remember failures too, so we don't retry every frame
                return dev;
            }

            public void Send(Gamepad pad, float low, float high)
            {
                var dev = DeviceFor(pad);
                // ff_rumble_effect: "strong" is the heavy low-frequency motor, "weak" the light one.
                if (dev != null && !dev.SetRumble(low, high, EffectMs) && !dev.IsOpen) bound.Remove(pad);
            }

            public void Stop(Gamepad pad)
            {
                if (bound.TryGetValue(pad, out var dev)) dev?.Stop();
            }

            public string Describe()
            {
                var s = new System.Text.StringBuilder("Linux kernel rumble (evdev): ");
                if (candidates.Count == 0) s.Append("no rumble-capable controller found");
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (i > 0) s.Append(", ");
                    s.Append(candidates[i].ToString());
                }
                foreach (var pair in bound)
                    s.Append($"\n  {pair.Key.displayName} -> {(pair.Value != null ? pair.Value.EventPath : "not available")}");
                if (lastError != null) s.Append("\n  problem: ").Append(lastError);
                return s.ToString();
            }

            public void Dispose()
            {
                foreach (var dev in bound.Values) dev?.Dispose();
                bound.Clear();
            }
        }
#else
        public static void StopAll() { }
        public static string Describe() => "rumble needs the Input System package";
#endif
    }
}
