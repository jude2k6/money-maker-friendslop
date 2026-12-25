using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Downhill.Animation;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Menus;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Sound;
using Downhill.Towing;
using Downhill.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Downhill > Check In Play Mode: plays by itself for a few minutes and watches the physics. First the tow test,
    /// then getting out for a walk, every kind of car, two-car cargo and a tow rope on a flat floor, then a whole mountain. Reports to the
    /// console and Logs/check-play.txt, and always leaves Play mode, which brings the open scenes back.
    /// <para>
    /// It is driven by the editor, not by a component, as scripts in an Editor folder can't be put on objects. What it
    /// needs to know after Play mode is kept in SessionState, in case the scripts are loaded again on the way.
    /// </para>
    /// </summary>
    public static class CheckPlay
    {
        const string ReportPath = "Logs/check-play.txt";
        const string Key = "Downhill.CheckPlay.";
        const double Longest = 480, LongestStart = 120; // real seconds

        // What is saved on this machine. It has to be the same afterwards.
        static readonly string[] Texts = { "PaintJob", "PlayerLook", "PlayerToken" };

        /// <summary>The parts of the check, in order.</summary>
        static readonly (string area, Func<IEnumerator> run)[] Parts =
        {
            ("Tow test", TowTest), ("On foot", OnFoot), ("Cars on a floor", EveryCar), ("Two-car cargo and rope", Straps), ("Mountain", Mountain),
        };

        static bool Running { get => SessionState.GetBool(Key + "Running", false); set => SessionState.SetBool(Key + "Running", value); }

        // These only matter in play.
        static CheckReport report;
        static readonly Stack<IEnumerator> steps = new Stack<IEnumerator>();
        static readonly List<string> errors = new List<string>();
        static int part, lastFrame, played; // played: frames that this part has had
        static float volume;
        static bool started;

        // ---------- Into Play mode and out again ----------

        [MenuItem("Downhill/Check In Play Mode", priority = 2001)]
        public static void Run()
        {
            string problem = Running ? "It is already running."
                : EditorApplication.isPlayingOrWillChangePlaymode ? "Leave Play mode first."
                : EditorUtility.scriptCompilationFailed ? "The scripts don't compile. Fix the errors in the console first."
                : AssetDatabase.LoadAssetAtPath<SceneAsset>(CheckFiles.TowTest) == null || AssetDatabase.LoadAssetAtPath<GameObject>(CheckFiles.Car) == null ? "There is no TowTest scene or car. " + CheckFiles.BuildScenes + "."
                : null;
            if (problem != null)
            {
                EditorUtility.DisplayDialog("Check In Play Mode", problem, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            SessionState.SetString(Key + "Report", "");
            SessionState.SetString(Key + "Scenes", OpenNow());
            SessionState.SetString(Key + "Saved", Saved());
            SessionState.SetString(Key + "StartScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            SessionState.SetFloat(Key + "Began", (float)EditorApplication.timeSinceStartup);
            started = false;
            Running = true;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(CheckFiles.TowTest);
            Watch();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void AfterReload()
        {
            if (Running) Watch();
        }

        static void Watch()
        {
            Unwatch();
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Update;
        }

        static void Unwatch()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.update -= Update;
        }

        static double SinceStart => EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + "Began", 0f);

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode) Begin();
            else if (change == PlayModeStateChange.ExitingPlayMode) End("Play mode was left early");
            else if (change == PlayModeStateChange.EnteredEditMode) Finish();
        }

        static void RestoreStartScene()
        {
            string path = SessionState.GetString(Key + "StartScene", "");
            EditorSceneManager.playModeStartScene = path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        }

        static void Begin()
        {
            RestoreStartScene();
            report = new CheckReport();
            steps.Clear();
            errors.Clear();
            part = -1;
            lastFrame = Time.frameCount;
            volume = AudioListener.volume;
            AudioListener.volume = 0f; // dozens of engines
            Application.logMessageReceived += OnLog;
            started = true;
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            string where = (stack ?? "").Split('\n').FirstOrDefault(l => l.Contains("Downhill.") && !l.Contains("Checks."));
            errors.Add(where == null ? message : $"{message} ({where.Trim()})");
        }

        static void Update()
        {
            if (!EditorApplication.isPlaying)
            {
                // Never got there, for example because something else stopped it.
                if (!started && !EditorApplication.isPlayingOrWillChangePlaymode && SinceStart > 10) Finish();
                return;
            }
            if (!started)
            {
                if (SinceStart > LongestStart) EditorApplication.ExitPlaymode();
                return;
            }
            if (report == null) return; // on the way out
            if (EditorApplication.isPaused) EditorApplication.isPaused = false; // the console's Error Pause
            if (SinceStart > Longest)
            {
                End($"it took more than {Longest / 60:0} minutes");
                EditorApplication.ExitPlaymode();
                return;
            }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;

            if (steps.Count > 0)
            {
                Step();
                if (steps.Count > 0) { played++; return; }
                NoErrors();
            }
            if (++part >= Parts.Length)
            {
                End(null);
                EditorApplication.ExitPlaymode();
                return;
            }
            report.Area = Parts[part].area;
            played = 0;
            try { steps.Push(Parts[part].run()); }
            catch (Exception e) { report.Broke(e); }
        }

        /// <summary>Runs until the next frame is wanted. A part that breaks is reported, and the next one starts.</summary>
        static void Step()
        {
            try
            {
                while (steps.Count > 0)
                {
                    var top = steps.Peek();
                    if (!top.MoveNext()) { steps.Pop(); continue; }
                    if (!(top.Current is IEnumerator inner)) return;
                    steps.Push(inner);
                }
            }
            catch (Exception e)
            {
                report.Broke(e);
                DropSteps();
            }
        }

        /// <summary>Stops a part half-way. It still clears up after itself.</summary>
        static void DropSteps()
        {
            while (steps.Count > 0) (steps.Pop() as IDisposable)?.Dispose();
        }

        static void NoErrors()
        {
            report.Judge("Nothing logged an error", played, errors.ToList(), "The full messages are in the console");
            errors.Clear();
        }

        /// <summary>Takes down what this set up in play, and keeps the report. Without a reason, everything was done.</summary>
        static void End(string whyEarly)
        {
            if (report == null) return;
            Application.logMessageReceived -= OnLog;
            AudioListener.volume = volume;
            if (whyEarly != null && part < Parts.Length)
            {
                if (part >= 0)
                {
                    report.Skip("The rest of this", whyEarly, "Run it again and leave it alone until it is done");
                    if (errors.Count > 0) NoErrors();
                }
                for (int i = part + 1; i < Parts.Length; i++) { report.Area = Parts[i].area; report.Skip("Everything about this", whyEarly); }
            }
            SessionState.SetString(Key + "Report", report.Pack());
            DropSteps();
            report = null;
        }

        static void Finish()
        {
            Unwatch();
            Running = false;
            started = false;
            RestoreStartScene();

            var final = CheckReport.Unpack(SessionState.GetString(Key + "Report", ""));
            final.Area = "This check";
            if (final.lines.Count == 0) final.Fail("It didn't get to play, so nothing was checked", "", "Look in the console for why Unity wouldn't enter Play mode");

            string before = SessionState.GetString(Key + "Scenes", ""), now = OpenNow();
            if (before == now) final.Pass("The scenes that were open are open again", now.Replace("\n", ", "));
            else final.Fail("The scenes that were open are open again", $"it was {before.Replace("\n", ", ")} and is {now.Replace("\n", ", ")}", "Open them again. Nothing was saved over them");
            if (SessionState.GetString(Key + "Saved", "") == Saved()) final.Pass("Saved paint, clothes, controls and tuning are the same as before");
            else final.Fail("Saved paint, clothes, controls and tuning are the same as before", "something saved changed", "If you didn't change it while this ran, that is a bug in this check");

            CheckEverything.Finish(final, $"Downhill > Check In Play Mode, {DateTime.Now:yyyy-MM-dd HH:mm}, Unity {Application.unityVersion}, {SinceStart:0} s", ReportPath,
                "One player, on this machine, in the editor. This says nothing about online play, lag, how driving feels, or anything seen or heard. NetTest wasn't hosted, as that opens a network port, so nothing here tried saving a season, the ready check, the route strip or watching a teammate.");
        }

        static string OpenNow() => string.Join("\n", CheckEverything.OpenScenes().Select(s => s.path.Length > 0 ? s.path : "an unsaved scene"));

        static string Saved()
        {
            var all = Texts.Select(k => PlayerPrefs.GetString(k, "-")).ToList();
#if ENABLE_INPUT_SYSTEM
            all.Add(ControlBindings.FilePath);
#endif
            all.Add(CarTuning.PersistentPath);
            all.Add(CarTuning.ProjectPath);
            return string.Join("\n", all.Select(a => File.Exists(a) ? File.ReadAllText(a) : a));
        }

        // ---------- Help for the parts ----------

        const string PlayIt = "Play it and look. If it shouldn't happen, note what is written here";

        static IEnumerator Wait(double seconds, Action each = null)
        {
            double until = Time.timeAsDouble + seconds;
            while (Time.timeAsDouble < until)
            {
                yield return null;
                each?.Invoke();
            }
        }

        /// <summary>Watches bodies until the end of a wait. Those that go away are left out from then on.</summary>
        sealed class Watched
        {
            public readonly List<(Rigidbody body, MotionWatch motion)> list;

            public Watched(IEnumerable<Rigidbody> bodies) =>
                list = bodies.Where(b => b != null && !b.isKinematic).Select(b => (b, new MotionWatch(CheckEverything.PathOf(b.transform)))).ToList();

            public void Look()
            {
                foreach (var (body, motion) in list)
                {
                    if (body == null) continue;
                    Vector3 p = body.worldCenterOfMass;
                    motion.See(p.x, p.y, p.z, body.linearVelocity.magnitude, body.angularVelocity.magnitude, GroundUnder(p));
                }
            }

            public MotionWatch Of(Rigidbody body) => list.First(w => w.body == body).motion;
            public List<string> Problems() => MotionWatch.Problems(list.Select(w => w.motion));
        }

        static float floorTop = float.NaN;
        static readonly Vector3 FloorMiddle = new Vector3(3000f, -0.5f, 0f);
        const float FloorSize = 1000f;

        static float GroundUnder(Vector3 p)
        {
            foreach (var terrain in Terrain.activeTerrains)
            {
                Vector3 at = p - terrain.GetPosition(), size = terrain.terrainData.size;
                if (at.x >= 0 && at.z >= 0 && at.x <= size.x && at.z <= size.z) return terrain.SampleHeight(p) + terrain.GetPosition().y;
            }
            bool onFloor = Mathf.Abs(p.x - FloorMiddle.x) < FloorSize / 2 && Mathf.Abs(p.z - FloorMiddle.z) < FloorSize / 2;
            return onFloor ? floorTop : float.NaN;
        }

        static IEnumerable<Rigidbody> Bodies() => UnityEngine.Object.FindObjectsByType<Rigidbody>();

        static CarController SpawnCar(Vector3 at, CarBuild build, string name)
        {
            var go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CheckFiles.Car), at, Quaternion.identity);
            go.name = name;
            go.GetComponent<CarFitter>().Build = build;
            go.GetComponent<RocketMisfire>().enabled = false; // or one may set off by itself
            return go.GetComponent<CarController>();
        }

        static GameObject Floor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Check floor";
            floor.transform.position = FloorMiddle;
            floor.transform.localScale = new Vector3(FloorSize, 1f, FloorSize);
            floorTop = 0f;
            return floor;
        }

        // ---------- The parts ----------

        static IEnumerator TowTest()
        {
            var cars = CarController.All.ToList();
            var wreck = cars.FirstOrDefault(c => c.parked);
            // Nobody touches its pedals, so it has to stay where it was put. Rolling off, it would hit the cargo and break a door.
            var local = UnityEngine.Object.FindAnyObjectByType<LocalCarInput>();
            if (local != null) { local.enabled = false; local.GetComponent<CarController>().SetInput(default); }
            var all = new Watched(Bodies());
            var frames = new FrameTimes();
            yield return Wait(3, all.Look);
            var still = new Watched(wreck == null ? new Rigidbody[0] : new[] { wreck.Body });
            Vector3 put = local == null ? default : local.transform.position;
            yield return Wait(4, () => { all.Look(); still.Look(); frames.Add(Time.unscaledDeltaTime); });
            if (local != null)
            {
                float rolled = Vector3.Distance(put, local.transform.position);
                report.Judge("A car nobody has driven yet stays where it was put", 1, rolled > 0.1f ? new[] { $"it rolled {rolled:F1} m in 4 s" } : new string[0], "Look at CarController.Held");
                local.enabled = true;
            }

            report.Judge("Cars, cargo and rides settle without falling through, flying off or breaking the numbers", all.list.Count, all.Problems(), PlayIt);
            report.Judge("Cars land on their wheels", cars.Count, cars.Where(c => c.GroundedWheelCount < 2 || c.transform.up.y < 0.7f).Select(c => $"{c.name} has {c.GroundedWheelCount} wheels down").ToList(), PlayIt);
            if (wreck == null) report.Fail("The parked wreck stays where it is", "there is none", CheckFiles.BuildScenes);
            else
            {
                double wander = still.Of(wreck.Body).Wander;
                report.Judge("The parked wreck stays where it is", 1, wander > 0.3 ? new[] { $"it moved {wander:0.0} m in 4 s" } : new string[0], PlayIt, CheckResult.Warn);
            }
            var screens = new List<string>();
            void One<T>() where T : MonoBehaviour
            {
                int there = UnityEngine.Object.FindObjectsByType<T>().Length;
                if (there != 1) screens.Add($"{there} of {typeof(T).Name}");
            }
            One<PauseMenu>();
            One<SettingsScreen>();
            One<DriverHud>();
            One<SoundStage>();
            One<DriveEffects>();
            One<Hints>();
#if ENABLE_INPUT_SYSTEM
            One<DeviceWatch>();
            One<ControlsScreen>();
            const int made = 8;
#else
            const int made = 6;
#endif
            report.Judge("The menu, the settings, the controls, the dashboard, the hints, the sound and the dust made themselves, once each", made, screens, "Look at the method marked RuntimeInitializeOnLoadMethod in the one that is wrong");
            report.Judge("Cars on their wheels can't be flipped", cars.Count, cars.Where(c => c.GroundedWheelCount == 4 && c.transform.up.y > 0.7f && c.CanFlip == FlipAnswer.Ok).Select(c => c.name).ToList(), "Look at FlipRules");
            report.Judge("Cargo isn't damaged by being put down", WorldCargo.All.Count, WorldCargo.All.Where(c => c.item.condition < 0.999f).Select(c => $"{c.name} is at {c.item.condition:P0}").ToList(), PlayIt, CheckResult.Warn);
            report.Note("Frame time on the test slope", frames.Describe() + ", in the editor, with VSync if it is on");
        }

        /// <summary>One view and one pair of ears, whoever has the camera.</summary>
        static List<string> ViewProblems(string when)
        {
            var wrong = new List<string>();
            int views = UnityEngine.Object.FindObjectsByType<Camera>().Count(c => c.isActiveAndEnabled && c.targetTexture == null);
            int ears = UnityEngine.Object.FindObjectsByType<AudioListener>().Count(l => l.isActiveAndEnabled);
            if (views != 1) wrong.Add($"{views} cameras {when}");
            if (ears != 1) wrong.Add($"{ears} audio listeners {when}");
            return wrong;
        }

        /// <summary>The tow test's player gets out, stands, jumps, walks and gets in again.</summary>
        static IEnumerator OnFoot()
        {
            var local = UnityEngine.Object.FindAnyObjectByType<LocalCarInput>();
            var own = local != null ? local.GetComponent<CarBoarding>() : null;
            if (own == null || own.walkerPrefab == null) { report.Fail("The player can get out", "there is no car to get out of, or nobody to put beside it", CheckFiles.BuildScenes); yield break; }
            var view = ViewProblems("while driving");
            var parts = CarParts.Of(own);
            var doors = new[] { parts.leftDoor, parts.rightDoor }.Where(d => d != null).ToList();
            var boarding = new List<string>();
            own.GetOut();
            yield return null;
            yield return null;
            var walker = own.Walker;
            if (walker != null && walker.model != null) yield return SeeDoor(doors, "getting out", () => walker.model.IsBoarding, boarding);
            if (walker == null || walker.model == null) { report.Fail("The player can get out", "nobody is standing beside the car", "Look at CarBoarding.GetOut"); yield break; }
            report.Judge("Getting out puts the player's own controls and foot sounds on them", 2,
                new[] { typeof(LocalWalkerInput), typeof(FootSounds) }.Where(t => walker.GetComponent(t) == null).Select(t => "no " + t.Name).ToList(), "LocalCarInput adds the first and PlayerWalker the second");
            view.AddRange(ViewProblems("on foot"));
            if (walker.TryGetComponent(out LocalWalkerInput keys)) keys.enabled = false; // or a hand on the keyboard would join in

            var motion = walker.model.Motion;
            var wrong = new List<string>();
            yield return Wait(1.5);
            int jumps = motion.Jumps, landings = motion.Landings;
            yield return Wait(1.5);
            if (motion.Jumps != jumps || motion.Landings != landings) wrong.Add("standing still counted as a jump or a landing");
            (jumps, landings) = (motion.Jumps, motion.Landings);
            walker.SetInput(new WalkInputState { jumpPressed = true });
            yield return Wait(1.5);
            if (motion.Jumps != jumps + 1 || motion.Landings != landings + 1) wrong.Add($"one jump was seen as {motion.Jumps - jumps}, with {motion.Landings - landings} landings");
            report.Judge("The model sees one jump and one landing, and none while standing", 2, wrong, "Look at WalkerMotion, which the poses and the foot sounds both go by");

            Vector3 from = walker.transform.position, away = Vector3.ProjectOnPlane(from - own.transform.position, Vector3.up).normalized;
            walker.SetInput(new WalkInputState { moveX = away.x, moveZ = away.z });
            yield return Wait(0.8);
            float pace = motion.Pace;
            walker.SetInput(new WalkInputState());
            yield return Wait(0.5);
            var walk = new List<string>();
            if (Vector3.Distance(from, walker.transform.position) < 1f) walk.Add("they hardly moved");
            if (pace < 1f) walk.Add("the model didn't step");
            if (walker.Limp) walk.Add("they fell over");
            report.Judge("They walk away from the car, and the legs go with it", 1, walk, PlayIt);
            yield return Throwing(walker);
            yield return PushingAndClimbing(walker);

            bool inside = own.GetIn(walker);
            yield return null;
            yield return null;
            if (inside) yield return SeeDoor(doors, "getting in", () => own.TryGetComponent(out CarDriver seat) && seat.driver != null && seat.driver.IsBoarding, boarding);
            var back = new List<string>();
            if (!inside || own.Car.Driverless) back.Add("nobody is at the wheel");
            if (own.Walker != null) back.Add("they are still standing outside as well");
            if (CameraRig.FollowCamera.Following(own.Car.Body) == null) back.Add("the camera didn't come back to the car");
            report.Judge("A door opens and shuts behind them, both ways", 2, boarding, "Look at CarEntrance and BoardingMoves", CheckResult.Warn);
            report.Judge("They get in again", 1, back, "Look at CarBoarding.GetIn and LocalWalkerInput.OnDestroy");
            view.AddRange(ViewProblems("back in the car"));
            report.Judge("There is always one camera and one audio listener", 3, view, "Look at Ears and SpectateCamera");
        }

        /// <summary>One of the doors swings open and shut again, and the move into or out of the seat comes to an end.</summary>
        static IEnumerator SeeDoor(List<ModelJoint> doors, string when, Func<bool> stillMoving, List<string> wrong)
        {
            if (doors.Count == 0) { wrong.Add("the car has no doors"); yield break; }
            float Open() => doors.Max(d => d == null || d.axes.Length == 0 ? 0f : Mathf.Abs(d.axes[0].value));
            float widest = 0f;
            for (int i = 0; i < 24; i++) // longer than BoardingMoves.DoorSeconds
            {
                widest = Mathf.Max(widest, Open());
                yield return Wait(0.05);
            }
            if (widest < 5f) wrong.Add("no door opened " + when);
            if (Open() > 0.5f) wrong.Add("a door stayed open after " + when);
            if (stillMoving()) wrong.Add($"they never finished {when}");
        }

        /// <summary>They turn a crate, throw it, and are left with empty arms and the crate lying ahead.</summary>
        static IEnumerator Throwing(PlayerWalker walker)
        {
            const string Rule = "Look at WalkerHands.Ask and WorldCargo.TryLetFly";
            var crate = WorldCargo.All.FirstOrDefault(c => c.IsLoose && c.item.typeId == "crate");
            if (crate == null) { report.Skip("A crate can be turned and thrown", "there is none in the scene", CheckFiles.BuildScenes); yield break; }
            var wrong = new List<string>();
            crate.PutInHands(walker.Hands);
            yield return Wait(0.5);
            walker.Hands.Ask(new HandsAsk { what = HandsDo.Turn });
            yield return Wait(0.5);
            if (crate.Turn != 1) wrong.Add("it didn't turn");
            Vector3 from = crate.transform.position, ahead = walker.transform.forward;
            walker.Hands.Ask(new HandsAsk { what = HandsDo.WindUp });
            yield return Wait(1);
            if (walker.Actions.Current != PlayerMove.WindUp) wrong.Add("they weren't seen to wind up");
            walker.Hands.Ask(new HandsAsk { what = HandsDo.LetGo, held = ThrowMath.PackCharge(ThrowMath.FullCharge) });
            yield return Wait(0.1);
            if (walker.Actions.Current != PlayerMove.Throw) wrong.Add("they weren't seen to throw");
            yield return Wait(1.5);
            if (!crate.IsLoose || walker.Hands.Held != null) wrong.Add("they still hold it" + (walker.Hands.NoRoom ? ", for lack of room" : ""));
            else if (Vector3.Dot(crate.transform.position - from, ahead) < 0.5f) wrong.Add("it hardly went anywhere");
            if (walker.Limp) wrong.Add("it knocked them over");
            report.Judge("A crate can be turned and thrown", 1, wrong, Rule, CheckResult.Warn);
        }

        /// <summary>On a flat floor: they push a parked car, it stops when they do, they climb a block, and they pull a teammate up a higher one. The car's lamps follow its pedals.</summary>
        static IEnumerator PushingAndClimbing(PlayerWalker walker)
        {
            Vector3 back = walker.transform.position;
            float top = floorTop;
            var floor = Floor();
            CarController car = null;
            GameObject block = null;
            PlayerWalker mate = null;
            try
            {
                car = SpawnCar(FloorMiddle + Vector3.up * 1.2f, default, "Car to push");
                var lights = car.GetComponent<CarLights>();
                yield return Wait(2);

                var dark = new List<string>();
                car.SetInput(new CarInputState { handbrake = true });
                yield return Wait(0.2);
                if (lights == null || !lights.Braking) dark.Add("no brake lamps with the handbrake on");
                car.SetInput(new CarInputState { throttle = -0.3f });
                yield return Wait(0.2);
                if (lights == null || !lights.Reversing) dark.Add("no reversing lamps when backing up");
                if (car.GetComponentsInChildren<Renderer>(true).All(r => r.name != "ReverseLamp")) dark.Add("no reversing lamps on the model");
                car.SetInput(new CarInputState { handbrake = true });
                yield return Wait(1);
                car.SetInput(default);
                report.Judge("Brake and reversing lamps follow the pedals", 3, dark, "Look at CarLights and LampRules");

                car.parked = true;
                walker.MoveTo(car.transform.position - car.transform.forward * 3f - Vector3.up * (car.transform.position.y - floorTop - 0.05f));
                yield return Wait(0.5);
                Vector3 from = car.transform.position, way = car.transform.forward;
                walker.SetInput(new WalkInputState { moveX = way.x, moveZ = way.z });
                bool seen = false;
                for (int i = 0; i < 16; i++) { yield return Wait(0.25); seen |= walker.Actions.Current == PlayerMove.Push; }
                float went = Vector3.Dot(car.transform.position - from, way);
                walker.SetInput(new WalkInputState());
                yield return Wait(1);
                Vector3 rests = car.transform.position;
                yield return Wait(1);
                var push = new List<string>();
                if (!seen) push.Add("they weren't seen to push");
                if (went < 0.3f) push.Add($"the car moved {went:0.0} m in 4 s");
                if (went > 8f) push.Add($"the car shot {went:0} m away");
                if (Vector3.Distance(rests, car.transform.position) > 0.1f) push.Add("it rolled on after they stopped");
                if (walker.Actions.Current == PlayerMove.Push) push.Add("they still look as if they push");
                if (walker.Limp) push.Add("it knocked them over");
                report.Judge("A parked car can be pushed by hand, and stays where it is left", 1, push, "Look at PlayerWalker.LeanOnCar and CarPush", CheckResult.Warn);

                Vector3 spot = FloorMiddle + new Vector3(30f, 0.55f, 0f);
                block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = "Block to climb";
                block.transform.position = spot + new Vector3(0f, 0.45f, 1.5f); // its top is 1 m up
                block.transform.localScale = new Vector3(3f, 1f, 2f);
                walker.MoveTo(spot);
                yield return Wait(0.5);
                walker.SetInput(new WalkInputState { moveZ = 1f });
                yield return Wait(0.3);
                walker.SetInput(new WalkInputState { moveZ = 1f, jumpPressed = true });
                yield return Wait(0.2);
                bool climbs = walker.Actions.Current == PlayerMove.Mantle;
                walker.SetInput(new WalkInputState());
                yield return Wait(1);
                var climb = new List<string>();
                if (!climbs) climb.Add("they weren't seen to climb");
                if (walker.transform.position.y < floorTop + 0.8f) climb.Add("they aren't on top");
                if (walker.Climbing || walker.Actions.Current == PlayerMove.Mantle) climb.Add("the climb never ended");
                report.Judge("They climb a block as high as their chest", 1, climb, "Look at PlayerWalker.FindLedge and MantleMath", CheckResult.Warn);

                // Someone below it who can't get up alone, as it is too high to climb.
                block.transform.position = spot + new Vector3(0f, 0.3f, 1.5f);
                block.transform.localScale = new Vector3(3f, 1.8f, 2f);
                float ledge = block.transform.position.y + 0.9f, edge = spot.z + 0.5f;
                walker.MoveTo(new Vector3(spot.x, ledge + 0.05f, edge + 0.4f));
                mate = UnityEngine.Object.Instantiate(walker.Car.walkerPrefab, new Vector3(spot.x, floorTop + 0.05f, edge - 0.6f), Quaternion.identity);
                mate.name = "Teammate to pull up";
                byte down = WalkMath.PackFacing(180f);
                walker.SetInput(new WalkInputState { facing = down });
                yield return Wait(1);
                walker.SetInput(new WalkInputState { facing = down, usePressed = true, useHeld = true });
                bool gives = false, takes = false;
                for (int i = 0; i < 25; i++)
                {
                    yield return Wait(0.1);
                    gives |= walker.Actions.Current == PlayerMove.Help;
                    takes |= mate.Climbing;
                }
                walker.SetInput(new WalkInputState());
                yield return Wait(0.5);
                var help = new List<string>();
                if (!gives) help.Add("no hand was given");
                else if (!takes) help.Add("the teammate wasn't pulled");
                if (mate.transform.position.y < ledge - 0.2f) help.Add("the teammate isn't on top");
                if (mate.Limp || walker.Limp) help.Add("one of them fell over");
                if (mate.Climbing || mate.Hand.Busy || walker.Hand.Busy) help.Add("they never let go");
                report.Judge("Holding Use pulls a teammate up a ledge", 1, help, "Look at HelpingHand.Find and FindWayUp, and HelpMath", CheckResult.Warn);
            }
            finally
            {
                if (mate != null) UnityEngine.Object.Destroy(mate.gameObject);
                if (walker != null)
                {
                    walker.SetInput(new WalkInputState());
                    walker.MoveTo(back);
                }
                if (car != null) UnityEngine.Object.Destroy(car.gameObject);
                if (block != null) UnityEngine.Object.Destroy(block);
                UnityEngine.Object.Destroy(floor);
                floorTop = top;
            }
            yield return Wait(0.5);
        }

        static IEnumerator EveryCar()
        {
            var floor = Floor();
            var cars = new List<(CarController car, string name)>();
            try
            {
                var builds = new List<CarBuild>();
                foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
                {
                    var bare = new CarBuild { Wheelbase = w };
                    builds.Add(bare);
                    builds.AddRange(CarFitter.Config.mods.Select(m => bare.With(m.kind)));
                }
                foreach (LoanerBody body in Enum.GetValues(typeof(LoanerBody))) builds.Add(CarBuild.Of(body));
                for (int i = 0; i < builds.Count; i++)
                    cars.Add((SpawnCar(FloorMiddle + new Vector3(i % 8 * 10f - 35f, 1.2f, i / 8 * -12f), builds[i], CheckCars.Describe(builds[i])), CheckCars.Describe(builds[i])));
                yield return null;

                var all = new Watched(cars.Select(c => c.car.Body));
                yield return Wait(4, all.Look);
                var still = new Watched(cars.Select(c => c.car.Body));
                yield return Wait(2, () => { all.Look(); still.Look(); });

                report.Judge("Every wheelbase with each mod, and every loaner, settles without flying off", cars.Count, all.Problems(), PlayIt);
                report.Judge("They stand upright on all four wheels", cars.Count,
                    cars.Where(c => c.car.GroundedWheelCount < 4 || c.car.transform.up.y < 0.98f).Select(c => $"{c.name} has {c.car.GroundedWheelCount} wheels down and leans {Vector3.Angle(c.car.transform.up, Vector3.up):0}°").ToList(), PlayIt);
                report.Judge("Their springs have room left", cars.Count,
                    cars.Where(c => c.car.wheels.Any(w => w.grounded && w.compression > c.car.restLength - 0.01f)).Select(c => c.name).ToList(), "Look at the mod's weight and springs in GarageConfig");
                report.Judge("They stand still", cars.Count, cars.Where(c => still.Of(c.car.Body).Wander > 0.1).Select(c => $"{c.name} moved {still.Of(c.car.Body).Wander * 100:0} cm in 2 s").ToList(), PlayIt, CheckResult.Warn);
            }
            finally
            {
                foreach (var (car, _) in cars) if (car != null) UnityEngine.Object.Destroy(car.gameObject);
                UnityEngine.Object.Destroy(floor);
                floorTop = float.NaN;
            }
        }

        sealed class Pair
        {
            public string name;
            public CarController front, back;
            public WorldCargo item;
            public double farthest;

            public IEnumerable<Rigidbody> Bodies => item == null ? new[] { front.Body, back.Body } : new[] { front.Body, back.Body, item.Body };
        }

        static IEnumerator Straps()
        {
            var floor = Floor();
            var pairs = new List<Pair>();
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(CheckFiles.Car);
            var own = CarBody.ShapeOf(car.transform, null);
            try
            {
                // Two cars in line, with the item or the rope between them, and room to turn.
                foreach (var (name, prefab) in new[] { ("the sofa", "CargoSofa"), ("the log", "CargoLog"), ("the tow rope", null) })
                {
                    var middle = new Vector3(FloorMiddle.x + (pairs.Count - 1) * 200f, 0f, -300f);
                    var pair = new Pair { name = name };
                    float half = 1.5f;
                    if (prefab != null)
                    {
                        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{prefab}.prefab");
                        if (asset == null) { report.Skip("Two cars with " + name, "there is no such prefab", CheckFiles.BuildScenes); continue; }
                        pair.item = UnityEngine.Object.Instantiate(asset, middle, Quaternion.identity).GetComponent<WorldCargo>();
                        Vector3 size = pair.item.Box.size;
                        // Its long side along the road.
                        pair.item.Release(middle + Vector3.up * 0.05f - Vector3.up * pair.item.Foot.y, size.x > size.z ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity, Vector3.zero);
                        half = Mathf.Max(size.x, size.z) / 2f + 1f;
                    }
                    pair.front = SpawnCar(middle + new Vector3(0f, 0.7f, half - own.rearHitch), default, "Front car with " + name);
                    pair.back = SpawnCar(middle + new Vector3(0f, 0.7f, -half - own.frontHitch), default, "Back car with " + name);
                    pairs.Add(pair);
                }
                yield return null;

                var all = new Watched(pairs.SelectMany(p => p.Bodies));
                void Look()
                {
                    all.Look();
                    foreach (var p in pairs) p.farthest = Math.Max(p.farthest, Vector3.Distance(p.front.transform.position, p.back.transform.position));
                }
                void Drive(float front, float back, float steer, bool handbrake = false)
                {
                    foreach (var p in pairs)
                    {
                        p.front.SetInput(new CarInputState { throttle = front, steer = steer, handbrake = handbrake });
                        p.back.SetInput(new CarInputState { throttle = back, steer = steer, handbrake = handbrake });
                    }
                }

                yield return Wait(2, Look);
                var loose = new List<string>();
                foreach (var p in pairs)
                {
                    if (p.item == null) { p.front.GetComponent<TowRope>().Attach(p.back, p.back.frontHitch); continue; }
                    if (p.item.Straps == null || !p.item.Straps.TryStrap(p.front) || !p.item.Straps.TryStrap(p.back)) loose.Add($"{p.name} couldn't be strapped to both cars");
                }
                yield return Wait(4, Look); // the straps reel in
                var from = pairs.Select(p => p.back.transform.position).ToList();
                Drive(0.5f, 0.1f, 0f);
                yield return Wait(5, Look);
                Drive(0.4f, 0.1f, 0.15f);
                yield return Wait(4, Look);
                Drive(0f, 0f, 0f, handbrake: true);
                yield return Wait(4, Look);

                foreach (var p in pairs)
                    if (p.item == null ? !p.front.GetComponent<TowRope>().IsAttached : p.item.Straps != null && p.item.Straps.Count < CargoStraps.Ends) loose.Add($"{p.name} came off");
                report.Judge("Two cars hauling the sofa, the log or each other: nothing is flung, spun or sunk", all.list.Count, all.Problems(), "Look at the spring and damper in CargoStraps and TowRope. " + PlayIt);
                report.Judge("The straps and the rope hold through pulling away, a bend and a stop", pairs.Count, loose, "Look at CargoStraps.strength and TowRope.breakForce. " + PlayIt);
                // Car, strap, log, strap, car is about 9.5 m, and car, rope, car about 10.5.
                report.Judge("The cars don't stretch away from each other", pairs.Count, pairs.Where(p => p.farthest > 14).Select(p => $"with {p.name} they got {p.farthest:0} m apart").ToList(), PlayIt);
                report.Judge("The car behind is pulled along", pairs.Count,
                    pairs.Where((p, i) => Vector3.Distance(p.back.transform.position, from[i]) < 5f).Select(p => $"with {p.name} it hardly moved").ToList(), PlayIt, CheckResult.Warn);
            }
            finally
            {
                foreach (var p in pairs)
                {
                    if (p.item != null) UnityEngine.Object.Destroy(p.item.gameObject);
                    if (p.front != null) UnityEngine.Object.Destroy(p.front.gameObject);
                    if (p.back != null) UnityEngine.Object.Destroy(p.back.gameObject);
                }
                UnityEngine.Object.Destroy(floor);
                floorTop = float.NaN;
            }
        }

        static IEnumerator Mountain()
        {
            if (!File.Exists(CheckFiles.MountainTest)) { report.Skip("A whole mountain", "MountainTest hasn't been built", "Run Downhill > Build Mountain Scene"); yield break; }
            EditorSceneManager.LoadSceneInPlayMode(CheckFiles.MountainTest, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var mountain = UnityEngine.Object.FindAnyObjectByType<MountainBuilder>();
            if (mountain == null) { report.Fail("A mountain builds itself", "there is no mountain in the scene", "Run Downhill > Build Mountain Scene"); yield break; }

            const double patience = 180;
            double start = Time.realtimeSinceStartupAsDouble, worst = 0;
            var ready = new List<double>();
            while (mountain.StagesReady < MountainGenerator.StageCount && Time.realtimeSinceStartupAsDouble - start < patience)
            {
                yield return null;
                worst = Math.Max(worst, Time.unscaledDeltaTime);
                while (ready.Count < mountain.StagesReady) ready.Add(Time.realtimeSinceStartupAsDouble - start);
            }
            if (mountain.StagesReady < MountainGenerator.StageCount)
            {
                report.Fail("A mountain builds itself", $"only {mountain.StagesReady} of {MountainGenerator.StageCount} stages were ready after {patience:0} s", "Look for errors in the console from MountainBuilder");
                yield break;
            }
            report.Pass("A mountain builds itself", $"{ready.Count} stages");
            report.Note("Time until each stage was ready", string.Join(", ", ready.Select(r => $"{r:0.0} s")) + $", with the longest frame {worst * 1000:0} ms");
            report.Note("What is on it", $"{mountain.GetComponentsInChildren<Renderer>().Length} things to draw, {mountain.GetComponentsInChildren<Collider>().Length} colliders, "
                + $"{mountain.GetComponentsInChildren<Terrain>().Sum(CoverOn)} pieces of ground cover");

            var car = mountain.TryGetComponent(out MountainTestDrive drive) && drive.car != null ? drive.car.GetComponent<CarController>() : null;
            if (car == null || !car.gameObject.activeInHierarchy) { report.Fail("The car is set down at the start camp", "it is still switched off", "Look at MountainTestDrive"); yield break; }
            var all = new Watched(Bodies());
            yield return Wait(3, all.Look);
            yield return CampStop(mountain, car, 0, "at the start camp", all);
            yield return CampStop(mountain, car, mountain.Layout.Camps.Length - 1, "at the base camp", all);
            report.Judge("Nothing loose on the mountain falls through it or is flung", all.list.Count, all.Problems(), PlayIt);
        }

        /// <summary>Puts the car down at a camp and sees that it stays there. Far from the middle of the world, numbers are coarser.</summary>
        static IEnumerator CampStop(MountainBuilder mountain, CarController car, int camp, string where, Watched all)
        {
            var spot = StopZone.Of(mountain.Layout, camp).CarSpot(0);
            Vector3 at = mountain.transform.TransformPoint(new Vector3((float)spot.X, (float)mountain.Layout.HeightAt(spot.X, spot.Z) + 1.2f, (float)spot.Z));
            car.transform.SetPositionAndRotation(at, mountain.transform.rotation);
            car.Body.position = at;
            car.Body.rotation = mountain.transform.rotation;
            car.Body.linearVelocity = car.Body.angularVelocity = Vector3.zero;
            car.parked = true;
            yield return Wait(4, all.Look);
            var still = new Watched(new[] { car.Body });
            var frames = new FrameTimes();
            yield return Wait(4, () => { all.Look(); still.Look(); frames.Add(Time.unscaledDeltaTime); });
            car.parked = false;

            report.Judge($"A car stands on all four wheels {where}", 1, car.GroundedWheelCount < 4 ? new[] { $"{car.GroundedWheelCount} are down" } : new string[0], PlayIt);
            double wander = still.Of(car.Body).Wander;
            report.Judge($"A parked car doesn't shake {where}, {at.magnitude / 1000:0.0} km from the middle of the world", 1,
                wander > 0.02 ? new[] { $"it moved {wander * 100:0.0} cm in 4 s" } : new string[0], "If it shakes far out, the world needs moving back to the middle now and then", CheckResult.Warn);
            report.Note($"Frame time {where}", frames.Describe() + ", in the editor, with VSync if it is on");
        }

        static long CoverOn(Terrain terrain)
        {
            var data = terrain.terrainData;
            long sum = 0;
            for (int i = 0; i < data.detailPrototypes.Length; i++)
                foreach (int n in data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, i)) sum += n;
            return sum;
        }
    }
}
