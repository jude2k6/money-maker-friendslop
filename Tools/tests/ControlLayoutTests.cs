// Tests for the default bindings, for loading controls saved by older versions, and for what the buttons do
// (Controls/ControlLayout.cs, Controls/BindingRules.cs, Controls/InputState.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Downhill.Controls;

static class ControlLayoutTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        failures = 0;
        Defaults();
        OlderFiles();
        NewerFiles();
        Swapping();
        Buttons();
        Sprinting();
        return failures;
    }

    // ---------- Saved files, as each older version wrote them ----------

        const string SplitScreen = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""P1"":""{\""bindings\"":[{\""action\"":\""Drive/Handbrake\"",\""id\"":\""a0b18f1d-23ba-3080-f356-63a55c553198\"",\""path\"":\""<Keyboard>/b\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}"",""P2"":"""",""Online"":""{\""bindings\"":[{\""action\"":\""Drive/Handbrake\"",\""id\"":\""a0b18f1d-23ba-3080-f356-63a55c553198\"",\""path\"":\""<Keyboard>/leftCtrl\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Tow\"",\""id\"":\""fb6e3e14-bbec-7136-0b83-6ccf0ce021c8\"",\""path\"":\""<Gamepad>/rightShoulder\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Flip\"",\""id\"":\""c760a8e9-89f1-adf9-eb46-23d2307a55f9\"",\""path\"":\""<Keyboard>/delete\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string BeforeSprint = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""{\""bindings\"":[{\""action\"":\""Drive/Handbrake\"",\""id\"":\""e1e21d46-5233-5130-6291-ee76274f4491\"",\""path\"":\""<Keyboard>/numpad0\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Talk\"",\""id\"":\""27f6c1b6-5606-412d-aad8-54170d0a807c\"",\""path\"":\""<Keyboard>/rightAlt\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Lights\"",\""id\"":\""3f4b628c-981e-6dea-814e-20e906f96c43\"",\""path\"":\""<Gamepad>/dpad/right\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string WithSprint = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""{\""bindings\"":[{\""action\"":\""Drive/Handbrake\"",\""id\"":\""a0b18f1d-23ba-3080-f356-63a55c553198\"",\""path\"":\""<Keyboard>/f\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Use\"",\""id\"":\""df93157a-d5ec-2b7a-d08f-40de06194ad3\"",\""path\"":\""<Keyboard>/space\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Handbrake\"",\""id\"":\""4616cfdd-eb06-c859-37f9-b5f0818b3dc6\"",\""path\"":\""<Gamepad>/buttonEast\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Use\"",\""id\"":\""a0ab01ac-f040-4dcd-057d-4d84e4e420da\"",\""path\"":\""<Gamepad>/buttonSouth\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string WithMenu = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""{\""bindings\"":[{\""action\"":\""Drive/Menu\"",\""id\"":\""88b15099-c493-883d-7dee-3c8fbacc7491\"",\""path\"":\""<Keyboard>/x\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Sprint\"",\""id\"":\""3c2cdf91-51a3-86aa-339c-a42272ad416f\"",\""path\"":\""<Keyboard>/end\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string WithEmote = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""{\""bindings\"":[{\""action\"":\""Drive/Emote\"",\""id\"":\""a0a65751-89c5-cfd0-93d8-3f07cbf07e2a\"",\""path\"":\""<Keyboard>/t\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Tow\"",\""id\"":\""fb6e3e14-bbec-7136-0b83-6ccf0ce021c8\"",\""path\"":\""<Gamepad>/rightStickPress\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Tow\"",\""id\"":\""f58221ef-3eb9-6d9c-e387-ef0c933b9b3c\"",\""path\"":\""<Keyboard>/q\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Lights\"",\""id\"":\""66cd3ba0-f09d-9d4d-666a-2e7cad8c6854\"",\""path\"":\""<Keyboard>/e\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string WithHorn = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""{\""bindings\"":[{\""action\"":\""Drive/Handbrake\"",\""id\"":\""a0b18f1d-23ba-3080-f356-63a55c553198\"",\""path\"":\""\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Handbrake\"",\""id\"":\""4616cfdd-eb06-c859-37f9-b5f0818b3dc6\"",\""path\"":\""\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Horn\"",\""id\"":\""a7dc6e22-6e82-9fdd-6460-4c0fa59c24a4\"",\""path\"":\""<Keyboard>/b\"",\""interactions\"":\""null\"",\""processors\"":\""null\""},{\""action\"":\""Drive/Brake\"",\""id\"":\""77aed27a-fe38-e2a6-5556-364de3b29460\"",\""path\"":\""<Keyboard>/z\"",\""interactions\"":\""null\"",\""processors\"":\""null\""}]}""}}";
        const string WithView = @"{""format"":""downhill-controls"",""version"":1,""profiles"":{""Driver"":""""}}";

    /// <summary>Every binding as the game would have it after loading this file, by its key.</summary>
    sealed class Loaded
    {
        public readonly List<BindingPath> paths = new List<BindingPath>();
        public readonly List<DefaultBinding> defaults = ControlLayout.Defaults(KeyboardDefaults.Wasd, KeyboardDefaults.Arrows);
        /// <summary>What the file itself set, by key.</summary>
        public readonly Dictionary<string, string> saved = new Dictionary<string, string>();

        public Loaded(string file)
        {
            ControlsFile.Read(file, out var profiles, out _);
            var overrides = new Dictionary<Guid, string>();
            foreach (Match m in Regex.Matches(ControlLayout.SavedProfile(profiles) ?? "", "\"id\":\"([^\"]*)\",\"path\":\"([^\"]*)\""))
                overrides[Guid.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
            foreach (var d in defaults)
            {
                var path = BindingPath.Plain(d.action, d.family, d.path);
                path.slot = d.slot;
                if (overrides.TryGetValue(d.Id, out string chosen))
                {
                    path.path = saved[d.Key] = chosen;
                    path.overridden = true;
                }
                paths.Add(path);
            }
            ControlLayout.Upgrade(paths, ControlLayout.LayoutOf(profiles));
        }

        public string this[string key] => paths[defaults.FindIndex(d => d.Key == key)].path;

        public bool Kept => saved.All(s => this[s.Key] == s.Value);
        public bool Has(params (string key, string path)[] expected) => expected.All(e => this[e.key] == e.path);
    }

    static string K(string key) => "<Keyboard>/" + key;
    static string G(string button) => "<Gamepad>/" + button;

    static void OlderFiles()
    {
        Console.WriteLine("Controls saved by older versions");
        foreach (var (name, file, count) in new[]
        {
            ("split-screen", SplitScreen, 3), ("before sprint", BeforeSprint, 3), ("with sprint", WithSprint, 4), ("with the menu button", WithMenu, 2),
            ("with emotes", WithEmote, 4), ("with the horn", WithHorn, 4), ("with the view button", WithView, 0),
        })
        {
            var l = new Loaded(file);
            Check(l.saved.Count == count && l.Kept, $"{name}: all {count} saved bindings are intact");
        }

        var split = new Loaded(SplitScreen);
        Check(split.Has(("Handbrake/kb-wasd", K("leftCtrl")), ("Jump/kb-wasd", K("leftCtrl")), ("Flip/kb-arrows", K("delete"))),
            "split-screen: the Online set is read, and Jump moves with the handbrake");
        Check(split.Has(("Throw/pad", "")) && split.Has(("Tow/pad", G("rightShoulder"))), "split-screen: throw stays off the button the tow rope was given");

        var early = new Loaded(BeforeSprint);
        Check(early.Has(("Jump/kb-arrows", K("numpad0")), ("Jump/kb-wasd", K("space"))), "Jump follows the handbrake set by set");
        Check(early.Has(("Sprint/kb-arrows", ""), ("Talk/kb-arrows", K("rightAlt"))), "sprint stays off Right Alt where talking had it");
        Check(early.Has(("Ping/pad", ""), ("Lights/pad", G("dpad/right")), ("Steer/pad-dpad", G("dpad/x"))), "ping stays off the D-pad's right");

        var swapped = new Loaded(WithSprint);
        Check(swapped.Has(("Jump/kb-wasd", K("f")), ("Jump/pad", G("buttonEast")), ("Use/kb-wasd", K("space"))), "a swapped handbrake takes Jump with it");
        Check(swapped.Has(("Sprint/kb-arrows", K("rightAlt")), ("Sprint/kb-wasd", K("leftShift"))), "an older profile keeps Right Alt for sprint");
        Check(swapped.Has(("Horn/pad", G("rightStickPress")), ("LookBack/pad", "")), "and the horn on the right stick, so look back has no button there");
        Check(swapped.Has(("Steer/pad-dpad", G("dpad/x")), ("Ping/pad", "")), "and the D-pad steers, so ping has none");
        Check(swapped.Has(("Throw/pad", G("rightShoulder")), ("LookBack/kb-wasd", K("x")), ("Ping/kb-mouse", "<Mouse>/middleButton")), "new actions whose controls are free are bound");

        var menu = new Loaded(WithMenu);
        Check(menu.Has(("Sprint/kb-arrows", K("end"))), "a sprint key moved by hand stays");
        Check(menu.Has(("LookBack/kb-wasd", ""), ("LookBack/kb-arrows", K("l")), ("Menu/kb", K("x"))), "a new action gives way to a key another was moved to, one set at a time");

        var emote = new Loaded(WithEmote);
        Check(emote.Has(("Horn/pad", ""), ("LookBack/pad", ""), ("Tow/pad", G("rightStickPress"))), "neither the horn nor look back takes a button that was given away");
        Check(emote.Has(("Throw/kb-wasd", ""), ("Jump/kb-wasd", K("space"))), "in an older file anything on a key takes it, on foot or driving");

        var horn = new Loaded(WithHorn);
        Check(horn.Has(("Jump/kb-wasd", ""), ("Jump/pad", ""), ("Jump/kb-arrows", K("rightCtrl"))), "a cleared handbrake clears Jump too");
        Check(horn.Has(("Ping/kb-wasd", ""), ("Horn/kb-wasd", K("b"))), "ping stays off the key braking was moved to");

        var view = new Loaded(WithView);
        Check(view.Has(("Sprint/kb-arrows", K("rightAlt")), ("Horn/pad", G("rightStickPress")), ("Steer/pad-dpad", G("dpad/x")), ("Jump/pad", G("buttonSouth"))),
            "a file with nothing rebound keeps the old defaults");

        var ids = new (string key, string id)[]
        {
        ("Throttle/kb-wasd", "d9cd68f7-7a50-167e-d0c8-bbcf7489b7a4"),
        ("Steer/kb-wasd/negative", "fb251436-e57b-314a-3632-eba81c57e39f"),
        ("Steer/pad-dpad", "82f0e4f7-0890-7f1c-22e7-55ba973c3622"),
        ("Handbrake/pad", "4616cfdd-eb06-c859-37f9-b5f0818b3dc6"),
        ("Sprint/kb-arrows", "3c2cdf91-51a3-86aa-339c-a42272ad416f"),
        ("Menu/kb", "88b15099-c493-883d-7dee-3c8fbacc7491"),
        ("Emote/pad", "791d372e-417d-fdae-d3dc-ecbcbe22a590"),
        ("Horn/pad", "cb06b2e4-56b1-c8a4-d04b-c10357f70244"),
        ("View/kb-wasd", "1761f294-cb2d-bdff-4732-952ce0a9b4ad")
        };
        Check(ids.All(i => view.defaults.Any(d => d.Key == i.key && d.Id == Guid.Parse(i.id))), "binding ids are the ones older files have");
    }

    static string FileWith(int layout, params (string key, string path)[] overrides)
    {
        var bindings = string.Join(",", overrides.Select(o => $"{{\"action\":\"Drive/x\",\"id\":\"{BindingRules.StableId(o.key)}\",\"path\":\"{o.path}\"}}"));
        return ControlsFile.Write(new Dictionary<string, string> { { ControlLayout.ProfileKey, $"{{\"bindings\":[{bindings}]}}" }, { ControlLayout.LayoutKey, layout.ToString() } });
    }

    static void Defaults()
    {
        Console.WriteLine("Default bindings");
        var all = ControlLayout.Defaults(KeyboardDefaults.Wasd, KeyboardDefaults.Arrows);
        var clashes = new List<string>();
        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
                if (all[i].family == all[j].family && ControlLayout.Shares(all[i].action, all[j].action) && BindingRules.Overlaps(all[i].path, all[j].path))
                    clashes.Add($"{all[i].Key} and {all[j].Key}");
        Check(clashes.Count == 0, "no default does two things at once " + string.Join(", ", clashes));
        Check(all.Select(d => d.Id).Distinct().Count() == all.Count, "every binding has its own id");
        Check(all.Select(d => d.action).Distinct().All(a => all.Any(d => d.action == a && d.family == DeviceFamily.Keyboard && d.path != "")
                  && all.Any(d => d.action == a && d.family == DeviceFamily.Gamepad && d.path != "")), "every action has a default on keyboard and gamepad");
        Check(all.All(d => d.path != K("rightAlt") && d.path != G("start") && !Regex.IsMatch(d.path, "/f[0-9]+$")), "nothing on Right Alt, Start or an F-key");
        Check(!ControlLayout.Shares("Handbrake", "Jump") && ControlLayout.Shares("Use", "Jump") && ControlLayout.Shares("Steer", "Sprint"), "driving and on foot can share, the rest can't");
    }

    static void NewerFiles()
    {
        Console.WriteLine("Controls saved by this version");
        var reset = new Loaded(FileWith(ControlLayout.Current));
        Check(reset.Has(("Sprint/kb-arrows", K("rightBracket")), ("Horn/pad", G("leftStickPress")), ("Steer/pad-dpad", ""), ("LookBack/pad", G("rightStickPress"))),
            "the new defaults, once the file says it was written against them");
        var moved = new Loaded(FileWith(ControlLayout.Current, ("Handbrake/kb-wasd", K("b")), ("Tow/kb-wasd", K("q"))));
        Check(moved.Has(("Jump/kb-wasd", K("space")), ("Handbrake/kb-wasd", K("b"))), "the handbrake and Jump are separate now");
        Check(moved.Has(("Throw/kb-wasd", K("q"))), "a driving control and one on foot may share a key, and still do after loading");
        var taken = new Loaded(FileWith(ControlLayout.Current, ("Use/kb-wasd", K("x"))));
        Check(taken.Has(("LookBack/kb-wasd", "")), "a default still gives way to a rebind used at the same time");
        Check(ControlLayout.LayoutOf(new Dictionary<string, string>()) == 1, "a file that says nothing is an older one");
    }

    static void Swapping()
    {
        Console.WriteLine("Rebinding");
        Check(BindingRules.Overlaps(G("dpad/x"), G("dpad/right")) && BindingRules.Overlaps(G("dpad"), G("dpad/up")) && !BindingRules.Overlaps(G("dpad/x"), G("dpad/up"))
              && !BindingRules.Overlaps(G("leftStickPress"), G("leftStick")) && !BindingRules.Overlaps("", ""), "which controls are the same one");

        // Moves one of the defaults and gives back what every binding then has.
        Dictionary<string, string> Move(string key, string to, params (string key, string path)[] before)
        {
            var l = new Loaded(FileWith(ControlLayout.Current, before));
            int index = l.defaults.FindIndex(d => d.Key == key);
            string old = l.paths[index].path;
            var result = l.defaults.Select((d, i) => (d.Key, l.paths[i].path)).ToDictionary(p => p.Key, p => p.path);
            foreach (var (i, path) in BindingRules.Swaps(l.paths, index, old, to)) result[l.defaults[i].Key] = path;
            result[key] = to;
            return result;
        }

        var jump = Move("Jump/kb-wasd", K("e"));
        Check(jump["Tow/kb-wasd"] == K("e") && jump["Handbrake/kb-wasd"] == K("space"), "Jump takes the tow key without a swap, and leaves the handbrake");
        var use = Move("Use/kb-wasd", K("space"));
        Check(use["Handbrake/kb-wasd"] == K("f") && use["Jump/kb-wasd"] == K("f"), "both things on one key swap with what takes it");
        var brake = Move("Handbrake/kb-wasd", K("f"));
        Check(brake["Use/kb-wasd"] == K("space") && brake["Jump/kb-wasd"] == K("f"), "Jump moves along when the swap would leave it with Use's key");
        var ping = Move("Ping/pad", G("dpad/right"), ("Steer/pad-dpad", G("dpad/x")), ("Ping/pad", ""));
        Check(ping["Steer/pad-dpad"] == "", "half of a D-pad axis frees the axis and swaps nothing into it");
    }

    static void Buttons()
    {
        Console.WriteLine("Buttons");
        var gate = new MouseGate();
        gate.Tick(false, true);
        gate.Tick(true, true);
        Check(!gate.Open, "a click that brings the mouse back does nothing while it lasts");
        gate.Tick(true, false);
        Check(gate.Open, "once let go, the mouse buttons count");
        gate.Tick(true, true);
        Check(gate.Open, "and stay counting while held");
        gate.Tick(false, true);
        Check(!gate.Open, "not while a screen has the mouse");

        var t = new ButtonTracker();
        var s = t.Tick(true, true, false);
        Check(s.pressed && s.held && !s.released, "pressed");
        s = t.Tick(true, false, false);
        Check(!s.pressed && s.held, "held");
        s = t.Tick(false, false, false);
        Check(s.released && !s.held && !s.cancelled, "released");
        s = t.Tick(false, true, false);
        Check(s.pressed && s.released && !s.held, "a tap within one frame is both");
        t.Tick(true, true, false);
        s = t.Tick(true, false, true);
        Check(s.cancelled && !s.released && !s.held, "a menu cancels, which is not letting go");
        s = t.Tick(true, false, false);
        Check(!s.pressed && !s.held, "still down after the menu is not a press");
        t.Tick(false, false, false);
        Check(t.Tick(true, true, false).pressed, "the next press is");

        // The horn and the sprint are one button on a gamepad.
        var horn = new FreshHold();
        Check(!horn.Tick(true, true), "still sprinting on getting in doesn't sound the horn");
        Check(!horn.Tick(true, false), "however long it is held");
        Check(!horn.Tick(false, false) && horn.Tick(true, false) && horn.Tick(true, false), "but the next press does, for as long as it is held");
        Check(!horn.Tick(false, true) && horn.Tick(true, false), "getting in without it held, the first press does");

        var device = new LastDevice();
        Check(device.Family == DeviceFamily.Keyboard, "prompts start with the keyboard");
        device.Tick(false, true, true);
        device.Tick(false, false, true);
        Check(device.Family == DeviceFamily.Gamepad, "and keep to the gamepad once used");
        device.Tick(true, true, true);
        Check(device.Family == DeviceFamily.Gamepad, "both at once changes nothing");
        device.Tick(true, false, true);
        Check(device.Family == DeviceFamily.Keyboard, "back to the keyboard");
        device.Tick(false, true, true);
        device.Tick(false, false, false);
        Check(device.Family == DeviceFamily.Keyboard, "an unplugged gamepad is forgotten");
    }

    static void Sprinting()
    {
        Console.WriteLine("Sprint");
        const float dt = 0.05f;
        var s = new SprintLatch();
        bool Step(SprintMode mode, bool held = false, bool pressed = false, bool pad = false, bool moving = true, bool ended = false) =>
            s.Tick(mode, held, pressed, pad, moving, ended, dt);

        Check(Step(SprintMode.Usual, held: true, pressed: true) && !Step(SprintMode.Usual), "usual: a key is held");
        Check(Step(SprintMode.Usual, held: true, pressed: true, pad: true) && Step(SprintMode.Usual), "usual: a gamepad's click stays on");
        Check(!Step(SprintMode.Usual, pressed: true, pad: true), "another click switches it off");
        Check(Step(SprintMode.Toggle, held: true, pressed: true) && Step(SprintMode.Toggle), "toggle: a key stays on");
        Check(Step(SprintMode.Toggle, moving: false), "a change of direction doesn't end it");
        for (int i = 0; i < 4; i++) Step(SprintMode.Toggle, moving: false);
        Check(!Step(SprintMode.Toggle), "stopping ends it");
        Step(SprintMode.Toggle, pressed: true);
        Check(!Step(SprintMode.Toggle, ended: true) && !Step(SprintMode.Toggle), "a menu, a fall or a seat ends it for good");
        Step(SprintMode.Toggle, pressed: true, moving: false);
        for (int i = 0; i < 6; i++) Step(SprintMode.Toggle, moving: false);
        Check(Step(SprintMode.Toggle), "switched on while standing, it waits a moment");
        s.End();
        Step(SprintMode.Toggle, pressed: true, moving: false);
        for (int i = 0; i < 25; i++) Step(SprintMode.Toggle, moving: false);
        Check(!Step(SprintMode.Toggle), "but not for long");
        Check(Step(SprintMode.Hold, held: true, pressed: true, pad: true) && !Step(SprintMode.Hold, pad: true), "hold: the gamepad is held too");
    }
}
