# Tech notes

Technical decisions and research for the downhill delivery game. The game design is in [DesignSpec.md](DesignSpec.md).

Last updated: 2026-12-25

## Decided

| Area | Decision | Why |
| --- | --- | --- |
| Engine | Unity 6.7 (6000.7.1f1) | Already installed and used to create the project |
| Main platform | Linux, native build (not Windows through Proton) | It's the main OS for development and play |
| Render pipeline | URP 17.7, Forward+, linear colour (since 2026-12-23) | Unity has deprecated the built-in pipeline, and there was little art to convert yet |
| Input | Input System 6.7.0 and the legacy Input Manager ("Both") | All driving input comes from the Input System, and the debug F-keys use legacy `Input`. Driving ends up in one `CarInputState` struct (`DriverControls`) |
| Rumble | Linux kernel evdev force feedback on Linux; Input System `SetMotorSpeeds` elsewhere; Steam Input later | Unity's Input System has no rumble on Linux (its gamepad-haptics docs list only Windows, macOS, consoles and mobile) |
| Scripting backend | Mono | It's the only Linux backend installed. IL2CPP needs the "Linux Build Support (IL2CPP)" module |
| Linux graphics | Vulkan, with OpenGL Core as a fallback | Vulkan is the modern default, and OpenGL covers older drivers |
| Car physics | Raycast suspension on a Rigidbody, not WheelColliders | Easier to tune for floaty arcade handling, and damage just changes parameters |
| Tow rope | `ConfigurableJoint` with a soft linear limit | Goes slack inside its length, stretches past it, and can snap |
| Netcode | Netcode for GameObjects 3.2.1 over Unity Transport, with Steam to come (decided 2026-12-19) | Certain to work on Linux, free, and bundled with this editor, so everything can be installed and compile-checked here |
| CB radio voice | Our own 8 kHz code | Works on Linux and Mono with no SDK, and a CB should sound bad |
| Models | Blender 5.3.1, built by Python scripts in `Tools/blender` | Repeatable, needs no Unity license, and any model can be changed in code |
| Moving parts | Separate solid pieces with joints (`ModelJoint`), not skinned meshes | Suits the blocky look, and scripts or physics can move each piece |
| Network model | Host-authoritative physics | The host simulates both ends of a tow rope, so the rope can't desync. Clients feel their ping as steering lag |

## Linux build

- `Tools/check-compile.sh` compiles every script with the Roslyn compiler that ships inside the Unity editor, as both the Linux player and the editor. It needs no license, so run it after any code change. It's not a full Unity compile: Netcode and URP are replaced by stubs, and there are no asmdefs or Unity analyzers.
- `Tools/build-linux.sh [-dev]` builds headless to `Builds/Linux/money-maker-friendslop.x86_64`. The same build is in the editor under **Downhill > Build Linux Player**. It needs an activated license.
- `BuildScript.ApplyLinuxPlayerSettings()` enforces these on every build:
  - **Run in background: on.** A host that pauses when unfocused freezes everyone else's game.
  - **Resizable window, borderless fullscreen.**
  - **Mono backend, and Vulkan then OpenGL Core.**
- Linux filesystems are case-sensitive, so asset paths in code must match file names exactly.
- Any third-party SDK (networking, voice, Steam) must be checked for Linux and Mono support before we commit to it.

## Gamepads and rumble on Linux

- **Gamepad input** goes through the Input System, which reads gamepads on Linux through SDL. Xbox, PS4, PS5 (USB, Unity 6000.4 and later) and Switch Pro pads are supported. A PS5 pad may need a udev rule for `hidraw` access to get its PS5-specific features; without it, it still works as a standard gamepad. See the Input System's `supported-devices-reference.md`.
- **Rumble** (`Haptics/Linux/Evdev.cs`) uses the kernel's `FF_RUMBLE`: open `/dev/input/eventN`, upload a 250 ms effect with `EVIOCSFF`, play it by writing an `EV_FF` event, and refresh it every 100 ms while rumbling. If the game hangs, rumble stops by itself within 250 ms, and closing the device erases the effect.
- **Finding the right device:** controllers with rumble are found through sysfs (`/sys/class/input/event*/device/capabilities/ff` has bit 0x50 set). Each one is matched to a Unity gamepad by name, falling back to plug-in order. With one controller there's nothing to match.
- **Permissions:** systemd's `uaccess` rule gives the logged-in user access to joystick devices. If rumble reports "no permission", that rule is missing on the machine. Adding the user to the `input` group, or a udev rule with `TAG+="uaccess"`, fixes it.
- **Tests:** `Tools/run-tests.sh` checks the struct layouts (`ff_effect` is 48 bytes, the rumble union is at offset 16, `input_event` is 24 bytes) and the ioctl numbers against `<linux/input.h>`, plus the sysfs parsing. It also calls into the real libc.
- **Steam Input:** Steamworks' `TriggerVibration` also rumbles on Linux, including on the Steam Deck, but only when the game runs under Steam. It's planned as an extra backend once Steam is in.

## Input and rebinding

- **All driving input goes through the Input System**, including the keyboard, so it can be rebound. The legacy Input Manager is only used for the F1-F12 keys. Active Input Handling stays "Both".
- **Actions are built in code** (`Controls/DriverProfile.cs`), not in an `.inputactions` asset: one `InputActionAsset` with a `Drive` map (Throttle, Brake, Steer, Handbrake, Tow, Flip, Lights, Talk, Use, Sprint, Menu, Emote, Horn, View, Jump, LookBack, Throw, Ping) and two control schemes, `Keyboard` and `Gamepad`, which are also the binding groups. The `Actions` table there sets each action's required flag. Throttle, Brake, Steer and Flip are required (without Flip, a car on its roof is stuck). The rest are optional. On foot the pedals and steering walk. Sprint is held on the keyboard, but on a gamepad one click lasts until they stop, unless the settings say otherwise (`SprintLatch`). Looking round, and the left stick on foot, are read directly and can't be rebound.
- **One profile** (`Controls/ControlBindings.cs`): WASD and arrows, plus whichever gamepad was used last. There is one player per machine, with no split-screen (decided 2026-12-22).
- **Binding IDs are fixed** (`BindingRules.StableId`, an MD5 of a name like `Steer/kb-wasd/negative`). `LoadBindingOverridesFromJson` matches overrides to bindings by ID only, and a binding made in code gets a new random ID on every run, so saved rebinds wouldn't load without fixed IDs. Don't rename those slot names, or saved rebinds stop matching.
- **The steering curve** (`sign(x)*|x|^1.6`) is a custom processor, `SteerCurveProcessor`, on the stick binding only. The D-pad and keys stay linear, and the curve stays on that binding when it's rebound.
- **One-shots:** tow, flip and lights use `WasPressedThisFrame()`, read from `Update`. That relies on the default update mode (dynamic update).
- **The run's screens** (`Menus/`) are IMGUI, like the debug panels, with their looks in `MenuStyle`. `MenuGui` adds keyboard and gamepad focus, and its fixed controls (`MenuControls`) can't be rebound. While one is open `DriverControls.MenuOpen` holds the handbrake and stops a walker, but talking still works.
- **Escape** closes the top screen, and opens `PauseMenu` only if nothing took the press. A screen that calls `DriverControls.SetMenuOpen` is counted by itself. One that reads its own Escape must do nothing while `PauseMenu.Showing`.
- **The mouse** is locked by `FirstPerson.HoldMouse`, called every frame by whichever camera is in use, and free while any menu or debug panel is open or there is nobody to look round with. Nothing else should set `Cursor.lockState`.
- **Looking round** passes through `FirstPerson.Adjust` once in each camera, which applies the player's speed and inverting. The emote wheel takes the movement as it is.
- **Set `GUI.depth` first in `OnGUI`**, before leaving early for some events, so that Unity has the same order for all of them.
- **Text size** is in `MenuStyle.Scale` for menus and the dashboard, and `MenuStyle.PromptScale` for prompts. Draw prompts with `MenuStyle.Prompt`. From the top there is room for ping notes (0.3 of the way down), the unstuck prompt (0.665), the dashboard's hint (0.737), the walker's or horn's prompt (0.78), and the one while watching someone (0.88).
- **First-time hints** (`Hints`, `HintRules`) are at the top right, or on a narrow screen just below the ping notes, and on the left there if a full dashboard is in the way (`HintRules.Place`, tested on five screen sizes at both text sizes), where it stays until another hint shows. Tags and ping markers keep clear of `Hints.Taken`. The comment on `enum Hint` says how to add one. They are saved by name.
- **Keys ramp** (`KeyRamp`): a steering or throttle key eases in, and a stick or trigger passes straight through. That happens on the player's machine. One bit tells the host that keys are steering, so the wheel springs back faster.
- **The Controls and paint screens** use `MenuGui` too. Only one is open at a time, over the run's screens. Each menu says for itself whether it is open (`DriverControls.SetMenuOpen`), as one can be opened from another. `MenuGate` keeps a menu deaf until every button is let go, so a press never works two of them. A button whose label changes, or isn't the only one with it, needs a key of its own for the focus to follow.
- **Emotes** (`EmoteState`) are decided on the host, which checks each request and how soon it comes, and synced as the emote and a serial number in one `ushort`. The wheel closes while any menu is open. Passengers may use those that `EmoteRules.CanSit` lists: the emote moves the body, head and the arms it needs, and the rest keeps sitting. A payday is owed to each player paid until their own screens are out of the way, which their machine tells the host once.
- **`ChoiceWheel` is shared by emotes and pings**, and only one is open at a time. Call `FirstPerson.TakeLook` while one is, or the view turns with it.
- **A new action's default can clash with saved controls.** List it in `DriverProfile.AddedLater`, and `YieldToSaved` leaves it unbound where the player already uses that key.
- **Actions may share a control** if one is only for driving and the other only on foot (`ControlLayout`), such as handbrake and jump. Then a button held while getting in or out must not do both: `DriverControls` keeps the horn quiet until it is let go of (`FreshHold`), and reads Throw only while on foot.
- **Changing a default:** raise `ControlLayout.Current` and keep the old default for older files in `Upgrade`. A file's `layout` says which defaults it was saved with.
- **Throw and Ping** come from `DriverControls` as a `ButtonState`: pressed, held, released, or cancelled by a menu. Throw shares its buttons with Lights and the mouse, so it is read only on foot, and an open wheel cancels it. On a gamepad Ping is beside Emote and View on the D-pad.
- **Mouse buttons** can be bound. They only count while the mouse is held for looking round, and once all have been let go of since (`MouseGate`).
- **Rebinding** starts once the button that picked the binding is let go, and the menu hears nothing until what was bound is let go too. It uses `PerformInteractiveRebinding` with the action map disabled, Escape or ten seconds' wait to cancel, and moving the mouse, the pointer, F-keys and Escape excluded. Keyboard bindings accept keys and mouse buttons, and gamepad bindings only accept gamepad controls. If the new control is used by another binding in the same family, and the two may not share it, they swap.
- **Saving:** `~/.config/unity3d/DefaultCompany/money-maker-friendslop/Controls.json` (`Application.persistentDataPath`) holds a versioned envelope, `{"format":"downhill-controls","version":1,"layout":2,"profiles":{"Driver":"<SaveBindingOverridesAsJson>"}}`. It's written to a `.tmp` file and swapped in. The envelope parser (`ControlsFile.cs`) is plain C#. A corrupt, foreign or newer-version file is ignored with a warning, and defaults are used. If the overrides fail to load, defaults are used.
- **Required bindings:** `BindingRules.FindMissing` (plain C#, tested) checks the keyboard and gamepad separately. A path that is empty or `<none>` is unbound. A composite with an empty part (steer left) doesn't count, but another complete binding for the same action does (for example the D-pad when the stick is cleared, or the arrows). Save is refused while anything required is missing, so the file on disk is always drivable. Closing the Controls screen saves valid changes, and if anything is invalid it reverts to the last saved controls. On load, a required action the file leaves unbound gets its defaults back, for that action and device only, with a warning.

## Status

- As of 2026-12-23 the project opens and plays in Unity on the user's machine. Walking and cargo have been tried by hand. TODO.md lists what still needs checking.
- The machine these notes are written on has the editor but no activated license, so there scripts are only compiled and tested outside Unity.
- All scripts pass `Tools/check-compile.sh`, and `Tools/run-tests.sh` passes.
- Not confirmed yet: how URP looks, online play, and a Linux build.

## Networking

**Decided:** Netcode for GameObjects (NGO) 3.2.1 with Steam. Photon was also considered (see below), but its Linux support was less certain.

**NGO 3 notes**, from reading the package source bundled with the editor:
- NGO 3.x needs Unity 6000.7 and brings in Netcode for Entities, plus Entities, Burst and Collections, as dependencies.
- The transport's built-in latency simulator is removed in 3.x (`SetDebugSimulatorParameters` is a compile error). Unity points to the Multiplayer Tools package, whose version 2.2.12 is listed for 6.7. We use the Linux kernel's `netem` instead (`Tools/lag.sh`), which adds real lag to any build.
- `[ServerRpc]` is replaced by `[Rpc(SendTo.Server, InvokePermission = ...)]`.
- `Object.GetInstanceID()` is a compile error in Unity 6.7. Use `GetEntityId` or your own IDs.
- `Tools/check-compile.sh` type-checks networking code against signature stubs copied from the 3.2.1 source (`Tools/compile-stubs`). It doesn't run NGO's code generator, so some RPC and NetworkVariable rule violations only show up in Unity.
- On 2026-12-23 the game was also compiled against the real 3.2.1 source and put through its code generator, with no errors, after each of the three rounds of merges, and again on 2026-12-24 after each of the four rounds of extras. The optional part of Netcode that needs Entities was left out the last two times, and URP was a stub. That isn't part of the tools.
- **Raise `JoinRequest.Version`** whenever an RPC, NetworkVariable or packed state changes. The host then refuses other builds with a reason. It is 8 now. Netcode does not notice by itself: its own check covers the prefab list, not the variables on them. A host from before there were versions can't refuse anyone.
- **Silence counts as letting go.** Held controls are resent every 0.05 s for cars and 0.1 s for walkers, and after 0.5 s without any the host lets go of the pedals, or stops the walker (`InputWatch`, `NetworkWalker`). A handbrake stays on. Presses go in a reliable message of their own, so they are neither lost nor repeated.
- **The pedals and wheel** go out when they change, but at most about 60 times a second (`InputWatch.ShouldSend`). A walker's held buttons share one byte.
- **Who is here** is counted in `PlayerRoster.Here`, because Netcode's own list leaves out anyone let in during the same frame. `NetSession.Admit` first frees the seats of connections that are gone.
- **Leave through `NetSession.Leave`.** A plain `Shutdown` looks like a lost connection.
- A `NetworkObjectReference` made from an object that isn't spawned throws. A leaving player's car is despawned a moment before it is gone, so check `IsSpawned` first.
- Set NetworkVariables in `OnNetworkSpawn`, not before `Spawn()`. The spawn message goes out after it, so clients still get the values, and setting them earlier logs a warning.

**How the model works:**
- The host simulates every car. Clients send `CarInputState`: axes as unreliable RPCs with a sequence number, button presses as reliable RPCs.
- Positions sync through NetworkTransform (server authority), and NetworkRigidbody makes client copies kinematic. Damage and the tow rope sync through NetworkVariables.
- The cost is a little steering lag for clients, which floaty handling hides.

**Steam (next):** Unity 6.7's built-in `com.unity.steam.platform` package only adds Steam build profiles. It has no lobbies, peer-to-peer networking or voice. Those need Steamworks.NET (which supports Linux) and a community Steam transport for NGO. Testing can use Valve's shared test App ID 480. A real App ID costs the Steam Direct fee.

### Photon (considered, not chosen)

| | Linux support | Notes |
| --- | --- | --- |
| Fusion 2 (netcode) | Not on any official platform list found. Photon's BR200 sample builds and runs on Linux and has a Linux dedicated server. | Very likely works, since Unity builds it like any other package, but needs a Linux test build to confirm. Its client prediction could make towing feel better for clients than host-only physics. Free only up to a player limit, and it ties us to Photon's servers. |
| Voice 2 (proximity voice and CB radio) | Listed as supported in the current docs. | The docs say Mono is "not fully supported". Older forum threads report a missing Opus library (`DllNotFoundException: opus_egpv`) on Linux. This may push us to IL2CPP. |

Sources:
- [Photon Fusion BR200 sample (Linux build)](https://doc.photonengine.com/fusion/v2/game-samples/br200/download)
- [Photon Fusion 2 announcement](https://blog.photonengine.com/?p=5407)
- [Photon Voice 2 intro (supported platforms)](https://doc.photonengine.com/voice)
- [Photon Voice version history](https://doc.photonengine.com/voice/v2/reference/version-history)
- [Photon forum: opus DllNotFoundException](https://forum.photonengine.com/discussion/comment/55571)
- [Unity Linux manual](https://docs.unity.com/en-us/engine/6000.3/manual/platform-specific/linux)

## CB radio

- **Our own voice code, not Steam's or Photon's**, for the CB and for voices on foot. It needs no SDK and works on Linux and Mono. A CB should sound bad, so 8 kHz IMA ADPCM is enough. Voices on foot use the same packets without the CB effects.
- `RadioCodec`, `RadioTransmitter` and `RadioReceiver` are plain C# with tests. `MicrophoneInput` and `RadioSpeaker` connect them to Unity and have not been checked with a real microphone.
- Packets are 163 bytes, 25 a second, sent unreliably: speaker to host, then host to each listener. The host checks the size, and only a car's owner can talk through it, in it or on foot. It also passes on at most 60 a second for each speaker, with 60 to spare for a burst (`VoiceLimit`).
- **Who hears whom** is `VoiceRules.Route`: between two cars, the CB. If either is on foot, by distance: full volume to 3 m, silent at 30 m. The host sends one copy at most, and none to anyone 5 m or more out of earshot. Open mic never keys the CB.
- Lenses glow through the `Headlight` and `Taillight` materials, which the model importer sets up so that builds keep the emissive shader.
- **Passengers** share the car's CB. People in one car hear each other without it.
- **Mute and volume** (`VoiceMix`) are each player's own, until they leave the game. Packets from someone muted are dropped before they reach a speaker, so they don't turn other sounds down either.

## Sounds

- **Made in code** (`SoundRecipes`, `Synth`), so there are no audio files and no licences. They are worked out off the main thread when the game starts and handed to Unity two a frame. Until one is ready it is silent.
- **`SoundStage` mixes them itself**: how loud each is from its distance, how many play at once, and staying below distortion. A car only says what it sounds like (`CarSound`).
- **Voices come first.** Everything turns down while someone can be heard. A sound outside the mix, such as the storm, rocks, the pig or the till, must multiply its volume by `SoundStage.Others`.
- **Ask `Ears.At`, not the camera**, for where this player hears from. While they watch a teammate, the listener stays in camp with their body.
- **Foot sounds** are worked out on each machine from how the model moves, and never sent.
- **The horn** is a held button, sent with the steering. The host decides whether it is stuck (`HornJam`).

## Picture quality

- `QualityRules` has the presets and `GraphicsQuality` applies them. They may only change drawing, never physics, grip, the mountain or how far fog lets you see. Trees are drawn to at least 250 m on every preset.
- It changes the URP asset while the game runs and puts it back on quitting. Shadow cascades stay at two or more, or a build has no shader for them.

## On foot

- **A Rigidbody capsule, not a CharacterController.** A CharacterController acts like an immovable post, so a car would crash into a person instead of shoving them.
- **A separate network object per walker**, spawned with `SpawnWithOwnership` when a player gets out. The car stays their player object, so ownership, colour and the radio don't move. `NetSession` registers the prefab with `AddNetworkPrefab` before starting, on every machine.
- **Host-authoritative like the cars**, so clients feel their ping when walking. Looking round is local and never lags. If walking feels bad over real lag, this is the first place to try client prediction.
- **Weight** changes speed, acceleration, turning, jumping, air steering and balance, all through `CarryMath.Handling`. Rides use its jump too. The host does the moving, and only whether someone is stumbling is synced.
- **One detector of jumps and landings:** `PlayerAnimator.Motion` (`WalkerMotion`) works them out on every machine from how the model moves, for the poses and the sounds. It ignores bumps and small corrections from the host. `FootWatch` only counts steps.
- **Poses** are put together by `WalkerPoser`: legs, body, emote, then what the hands hold. A one-off move is a `PlayerMove`. `HandOver` eases an item between the ground, hands and car on the screen only. The item itself is there at once.
- **What someone is doing** is one synced number, `NetworkWalker.action` (`ActionState`): the move and a serial, so the same move twice is seen twice and a late joiner isn't shown an old one. On the host call `walker.Act(move)`, and `walker.End(move)` for one that holds. Its length is in `WalkerPoser.Seconds` and its pose in `PlayerPose.Perform`. Moves are sent as numbers, so add new ones at the end.
- **Pushing** (`CarPush`, `PushMath`) is walking into a car with empty hands. The host adds the forces, at most three people's and none above a stroll. A parked car rolls only while pushed. `Righting` only ever turns a car, at a limited rate, and never shoves it.
- **Climbing** (`PlayerWalker.FindLedge`, `MantleMath`) needs a clear way up and over for the player and what they carry. Terrain is never a ledge, or ravine walls could be climbed a metre at a time, nor is anything called `Walls`. Whatever moves a player elsewhere must go through `MoveTo`, `KnockDown` or `Ride`, which end it. `WalkerMotion` is told, so it isn't taken for a jump.
- **Giving a hand** (`HelpingHand`, `HelpMath`) is Use, held, when `WalkerHands` has nothing else for it. Only the host decides. The pull is `PlayerWalker.PullUp`, which climbs like a ledge does, so what ends a climb ends it too. It only goes up and beside the helper, and never where the ground is bare rock (`Surface.Cliff`), which keeps people in.
- **Getting in and out** (`CarEntrance`, `BoardingMoves`, `PlayerAnimator.Boarding`) is only for looks and never sent. Each machine works it out from who was where a moment ago (`BoardingMoves.News`). Never wait for it. It leaves a door alone that `CarAnimator` is swinging or a mod holds shut.
- **Getting unstuck** (`UnstuckRules`, `NetworkRun.Unstuck`): the request goes through the player's `NetworkCar`, on foot too. The place is the nearest on the trail that isn't further down, nor in a camp still to be reached. Moving a car goes through `MoveCar`, which unties everything first.
- **Ragdolls aren't synced.** Everyone is told when someone goes limp and how fast they were thrown, and each machine tumbles its own copy. The host's decides where they stand up, so on a client they may snap a little as they rise.
- The model is taken out of the walker while limp, because moving a parent drags the tumbling bodies with it.
- **Riding:** the animal's body carries the rider, whose own capsule is off. `NetworkWalker` syncs which animal, and each machine seats them on its own copy.
- **Everyone's own car stands for them**, wherever they are: input, voice, paint and look go through it, and nothing changes owner when a car is borrowed. The host passes a borrower's input on. In `CarBoarding`, `Walker` and `Driving` are about a car's player, and `Driver` is about its seat.
- **A driver's look comes from their own car**, not the one they sit in. `CarPaint.DressDriver` is the one place that decides.
- **Borrowing in a run:** cargo, damage and totalling belong to the car's owner. Someone who arrives in a borrowed car has left their own behind, and gets a loaner. `KeepInCamp` never fetches a car whose driver is still on the way.
- **Sleds and animals** are both `Ridable`. `Sled` does its own friction (`SledMath`), so its physics material has none while ridden.
- **A sled looks for the ground past its own colliders** (`Sled.FindGround`). A plain cast finds a low ride's own top or runners, and then it slides on itself: always on the ground, even in the air, with nothing to slow it down.
- **At an edge a sled takes the slope of the surface behind it**, not the cast's own normal. A ball touching a ramp's lip gives a normal that swings forward, and every ride somersaulted after it.
- **A sled's model is lowered by `Sled.Clearance` while it is ridden**, or rolls empty, because its runners hold the body that far off the ground. Clients can't tell by themselves that one rolls, so `NetworkLoosePart` sends it.
- **Landings count by speed straight into the ground, not by impulse** (`SledMath.Lands`). Unity reports each runner's contact by itself, with half the impulse, and a nose or tail that comes down first gives even less. Cars still count by impulse (`SledMath.Hits`), so the two have separate limits.
- **Trees count by the speed the ride loses** (`Sled.HitTree`, `SledMath.Lost`), over the ground and within 0.1 s of touching. The physics engine takes about three steps to stop a ride, tells of the later ones only through `OnCollisionStay`, and shares each step between all the colliders that touch. A trolley, being heavy and with the most colliders, never got a knock over 5 m/s out of a 12 m/s crash, so the least stable ride was the safest. This goes for anything without a rigidbody, apart from terrain, whose steep banks still count by impulse
- **Where two stages' terrains meet, the physics engine reports a step that isn't there** (`Sled.OnSeam`). At 19 m/s on level ground that was 8 to 10 m/s "into the ground", and threw a tray's rider. Within 5 cm of a terrain's edge the slope of the terrain counts instead, and the ride gets its speed back.
- **`Sled` must not hold a ride up while it comes down** (`Sled.Lands`). It looks for the ground 20 cm ahead of the runners, and lifting the middle for a lean there turned a hard landing into a soft one.
- **Grip under a ride** is the cars' (`CarController.SurfaceUnder`, `SurfaceGrip`), without their mods. Sideways hold gets all of it, heels and turning only half of the loss (`SledMath.Footing`). So on ice a ride still turns, but slides on past where it points. One lookup a tick for each ride that moves.
- **A sled's rider gets a torso collider while riding**, on the host only, as their own capsule is off and a car's bumper passes clean over a tray. It is on the layer that casts leave out, and goes off the moment they get off.
- **Sleds are steered by shifting weight** (`WeightMath`). Run in Unity by script, on the host, clients and a late joiner.
  - **Left, right, forward and back are the ride's**, not the camera's (`Ridable.ByWeight`). Animals and car seats still take a world direction. The input says which it is (`WalkInputState.byWeight`, one bit of the held buttons), and `PlayerWalker` drops one that doesn't fit, as a client learns a moment late that it got on or off.
  - **So the camera turns with the ride** (`LocalWalkerInput.TurnOfRide`), in both views, whatever the setting for swinging back says and while looking round or back, as it does with a car. It waits half a second after they get on, because the ride is only then turned to face their way (`Sled.RightItself`).
  - **Keys only say where the rider wants their weight.** It moves there at a limited rate (`shifts`), and the ride's turning follows where it is now (`answers`). `corner` limits turning at speed. All four rides differ only in `SledSpec`, apart from the trolley's balance.
  - **With the weight in the middle a ride turns itself downhill**, or towards the car when its rope is taut (`RopeGrab.Pull`). `Sled` sets the spin every tick, so neither gravity nor the rope could do it. Rolling backwards with nothing pressed, the rider puts their feet down by themselves.
  - **A tray spins** with more than 0.8 of the weight to one side above 7 m/s: a side key alone does it, but not together with forwards or back. It starts gently and feeds on how far the tray has already slipped.
  - **Weight against a slip catches a tray** (`CatchRate`, `RideWeight.caught`). It comes round fast, slows down as it gets straight, and then ignores that side for a moment, so there is time to let go. Without that pause the other key alone made it weave on and on.
  - **What others see**: the host sends the weight in `NetworkWalker.lean`, the byte that a passenger's lean already used, in sevenths both ways (`WeightMath.Pack`). `Sled.Pose` leans the body and puts the feet down from that alone. The tilt of the ride is in its rotation.
- **The trolley** has its own sums (`TrolleyMath`), on top of `SledMath`. No other ride uses them.
  - **Its lean is worked out, not simulated**: from how hard the wheels hold it sideways, and the width and height of its collider. `Sled` turns the body to match, because it sets the spin every tick anyway. Only once it is lost does the physics engine take over, and the rider is thrown with `KnockDown`. Getting in again stands it up.
  - **Grip decides whether it can tip.** `edge` (0.45) has to be more than half its track, plus what a rider leaning in adds (`WeightOut`), over the height of its weight (0.43 now). A much wider or lower model would slide instead, and so does this one on loose rock and ice, and on grass or among trees nearly always.
  - **Weight does two things**: it turns the trolley, in `WeightMath`, and it holds down the side it is on, in `TrolleyMath.Lean`. Leaning the other way saves it only because it stops the turn. Don't add grip or balance for steering out of it as well: that counted the weight twice, and on the wrong side.
  - **Empty it is either loose or standing.** Loose, `Sled.RollAway` moves it and it has no friction. Standing or lying, it has the usual friction and nothing in `Sled` touches it, so it can sleep and costs no traffic. A rider leaving or a knock from something that moves makes it loose. The ground doesn't count, so those put out on a stage stay where they are. Its wheels jam after 12 seconds, so it always stops.
  - **Loose, it knocks people over** (`Sled.Bowls`, asked by `PlayerWalker.OnCollisionEnter`, so only on the host). What counts is how fast the trolley itself was going towards them before the physics step. After it, both have already changed speed. It spares its last rider for 3 seconds, and whoever it hit for 6, which is longer than anyone lies there.
  - **Nothing extra is sent**: the lean is in the body's rotation, and the saddle and so the rider go with it.
- **Holding a car's rope** (`RopeGrab`) is a soft joint made by `TowRope.Tie`. Those never break by themselves, because Unity would tell the car's `TowRope` that its own rope had snapped.
- **A passenger is still a walker**, riding a `CarSeat` (a `Ridable` on every car, one beside the driver and one on the roof). So walking, voice and looks need nothing new. Ask `NetworkCar.Aboard` for the car someone is in, driving or not, because `Driven` is only for drivers.
- **Grabbing the wheel** adds to the driver's steering for a moment (`CarController.SteerNudge`). The host times it, so pressing faster does nothing.
- `CarController.Driverless` makes a car ignore all driver input. It is the one place that is checked.

## First person

- **Two cameras' worth of code, one camera.** `FollowCamera` looks out while the player drives and `LocalWalkerInput` the rest of the time. `FirstPerson` holds what they share. The choice and field of view are in `GameSettings`.
- **Only this machine knows.** The head is switched to shadows only on this machine's copy of the player. The replay makes its own copies, so it shows heads.
- **Watching a teammate** (`SpectateCamera`) borrows the same camera, and `SpectateCamera.Watching` tells the other two to leave it alone. It counts as a menu, so the player's body stays put. Nothing is sent. Any change in who is where ends it.
- **In a car the eyes are fixed to the seat**, not the animated head. The view turns with the car exactly, and its nodding and bouncing are eased within 4 degrees and 4 cm (`SeatedEyes`, `SteadyHeight`). `BodyShape.eyeLift` raises or lowers them so the road shows. `ViewTests` checks that against the model files.
- **On foot the body faces where they look**, sent to the host as one byte (`WalkInputState.facing`), because reaching for things goes by which way the body faces. In third person it is 0 and nothing changes.
- The view rises to see over tall cargo they carry.

## Cargo in the world

- **Held cargo isn't parented to its holder.** Netcode only lets a network object be the child of another network object, and a Rigidbody under a Rigidbody misbehaves. Instead its own collider and physics go off and every machine places it on its own copy of the holder each frame. That also hides lag between the two.
- **Held cargo doesn't send its position.** `NetworkCargo` switches the axes off and teleports it on release, in the same tick as the news that it was let go. If its holder leaves the game, a client keeps it where they last had it until the host says more (`WorldCargo.Follow`).
- **An item in someone's arms is solid** through a box on the walker (`WalkerHands`, child `HeldShape`), so it bumps into things with them and knocks can damage it. The box starts higher for items that stick out far, or they would catch on the ground going uphill. It is on the Ignore Raycast layer, which still collides, so the walker's own checks can skip it (`WalkerHands.NotHeld`).
- Stowed cargo can't be hit directly: it takes the car's knocks, through `CarDamage.Impact`. Its weight reaches the car through `CarLoad`.
- **The host owns all cargo**, even while a client carries it. Picking up is a button press on the player's `NetworkWalker`, and `NetworkCargo` syncs the holder and place together.
- **Throwing** (`ThrowCharge`, `ThrowMath`, `WalkerHands.Ask`): the player's machine shows the wind-up, and the host checks the charge, the item and the room before `WorldCargo.TryLetFly`. Without room they keep it. A thrown item is nobody's, like one put down, and pays only once someone who has arrived holds it in camp. Half a second without word from a client cancels the throw. Ask for `HeldSize`, not `Box.size`, as an item can be turned.
- `CarCargo` remembers the car's speed from before each physics step, so cargo shaken off flies on at the speed the car had before it hit.
- **Cargo places** are numbered the same on every build (`CargoPlaces`), because the number is synced. A long car and a cargo rack each open two more on the roof.
- **In a run**, `NetworkRun.World` keeps world cargo and `RunState` the same: who holds an item is read from the world, and what follows is decided by the rules. Items in both share one `CargoItem`, so damage needs no copying.
- **On a cargo rack, what is on the roof catches on branches.** Branches have no collider: `CarCargo` looks for `Branches` close by and `CargoSnag` does the sums.
- **Cargo for two cars** (the log and sofa) is never held. `CargoStraps` ties each end to a car's hitch while it stays a loose body, with a third joint between the cars so that hauling doesn't go through the sofa. It can only be handed in while on both cars, and pays them half each. Anything that teleports a car or swaps its body must take the straps off.
- In a camp it waits behind the tents (`StopZone.LongCargoSpot`). A test keeps every spot for cars and cargo clear of the camp's props.
- **Live cargo that breaks out** stays the same `CargoItem`, marked `onTheRun`, and its object is replaced by an animal of `MountainLife`. Catching it makes the object again, so it can't pay twice.

## Loose parts and scavenging

- **The run's record counts, not the object.** A `LoosePart` only shows a lost mod, wheel or door, and is gone the moment someone has it. `NetworkRun.Salvage` links mods to the garage's list by id.
- Each machine copies a part's look from its own copy of the car it came off, or from the prefab if that car has left.
- Spare wheels and doors are only counted, up to two of each per player. They are worth no money.
- `Leftovers` decides what is cleared away. Never anything within 60 m of a player.

## Dust, skid marks and engine smoke

- **`DriveEffects`** makes them for every car on every machine, and nothing is sent. It goes only by what clients have too: how the car moves, `CarLights.Lit` (brake lamps and handbrake) and `CarReadings.Wear`, which also lights the engine light. Don't use the pedals the host knows, or it would see other marks than its clients. The sums are in `WheelTracks` and `EngineSmoke`, all with placeholder numbers.
- **Wheels never lock in the driving itself**, so "locked" is worked out for looks: the handbrake, or braking harder than a share of the brakes' force.
- **It makes itself**, like `SoundStage`, so no prefab or scene has to be built again. All cars share two particle systems and one mesh with a fixed number of pieces. The presets set how many (`puffShare`, `skidPieces`).
- **Ground under a wheel moves in physics steps** on the machine that simulates the car, not in frames. Anything that looks for jumps in it must allow for a step (`TrackLine.Jumped`).
- **In first person** the smoke of the car you are in is a few faint wisps ahead of the windscreen, on your machine only (`EngineSmoke.FromInside`, `FirstPerson.Eyes`).
- **Only on terrain.** Ramps, props and anything that moves take no marks and give no dust. A mark goes when the ground under it does, and nobody sees marks made before they joined.
- **Its material is `Resources/Effects/Puff.mat`**, a copy of `Storm.mat`, so that a build keeps the see-through shader. It is unlit, so `MountainWeather.Daylight` darkens it at night and in the storm.

## Models and paint

- **Export axes:** `kit.py` builds in FBX axes and exports with `use_space_transform=False`. Blender's own axis conversion twisted parts nested two or more deep.
- **Joints** travel as a text property called `joint` on each FBX part, and the importer turns it into a `ModelJoint`. A model's lone root part can't have one, because the placed prop would jump. The build script refuses it.
- **Names the game looks for:** `CBLamp`, `CBMic`, `LightPoint_L` and `LightPoint_R`, plus materials starting `Paint`, `Headlight`, `Taillight` and `Glass` (made see-through on import).
- **Panel paint** is a `PaintJob`: one 64-bit number with a byte per panel, the low 5 bits for the colour (0 means the default) and the top 3 for the finish. Jobs saved before there were finishes read the same. Everything is stored by position, so only add to the end of each list.
- **Finishes** only set numbers and a texture that URP's Lit shader always reads, so there is no shader variant for a build to strip. Rust is a texture made in code (`RustPattern`), on coordinates that `ModelImportSettings` adds to vehicles.
- **A player's look** is a `PlayerLook`, packed the same way. Every hat is on the model and all but one are hidden. The scarf is always the team colour.
- The paint shop and wardrobe, opened from the menu, saves both and syncs them online.
- **Scale:** life-size, set by the player: 1.62 m tall in the helmet. The junk car's roof was raised 15 cm (its cabin collider too) and the loaners got lower cab floors so a driver fits.
- **Animation is in code, not clips,** wherever it reacts to something: feet that match any speed, hands on a turning wheel, doors swinging. It is also testable without Unity. Fixed performances such as emotes should be Unity animation clips. The parts are plain transforms, so clips can drive them, but switch `PlayerAnimator` off while one plays and turn animation import back on in `ModelImportSettings` if it comes from Blender.
- Player poses are plain C# in `Animation/PlayerPose.cs`. Its limb lengths must match `Tools/blender/characters.py`.
- `DriverSeat` and `Pedals` are empty parts on every vehicle that say where the driver goes.
- **Car animation is not synced.** Clients get which panels are loose (one byte in `DamageSync`) and swing them locally, since a door's exact angle never matters. The sums are plain C# in `Animation/Swing.cs`.

## Builds on the car

- **Always worked out from stock.** `CarFitter` never multiplies what is on the car, so builds can't compound. The F10 panel changes the stock numbers and the build goes back on top.
- **A build is one 32-bit number** (`CarBuild`), where 0 is the stock car. Clients get it in the spawn message, so late joiners see it, and fit the same build for looks. Mods are stored by their place in `ModKind`, so only add to the end.
- **Rolling over** depends on how far below the balance point the tyres pull. `rolloverResistance` moves that point. The stock car can't tip from cornering alone on flat ground (it would need about 3.7 g and the tyres give 1.1), but a short car with a lift kit can (about 1.0 g).
- **Flipping:** the host's `FlipRules` decides, and a refused press does nothing, as it may be the start of a hold. The host's own rescues call `ResetUpright` without asking.
- **The handbrake holds** a car slower than 1 m/s by cancelling gravity and pulling it back to where it stopped, never with more force than the tyres or brakes have, so a strong enough rope still drags it. This was only checked with sums along one line.
- **Stopping holds** (`StopHold`, `CarController.Held`): a car braked or handbraked to a stop stays there until the gas or reverse. The brake pedal reverses only when pressed anew. A car just put down, or got into while parked, starts out held. A tow rope or the winch lets go of it. The `Held` bit goes with the lamps, for the dashboard.
- **Engine braking** (`engineBraking`) is drag on the driven wheels while off the gas, not on a rope and not with nobody at the wheel.
- **Loose ground:** `MountainBuilder` sets `CarController.SurfaceUnder` to say which `Surface` a wheel is on. It gives null for anything that isn't part of the mountain, as the online scene has another slope where players wait, which must stay dry when the mountain is icy. In the hand-made test scenes nothing sets it, so everything grips like the trail. On an icy mountain it also sets `CarController.Icy`, which makes every surface slippery, the trail most of all. `SurfaceGrip` only affects sideways grip, because the car has no limit on drive or brake grip.
- **A loaner is a build too**, with its body in the top four bits and nothing else. Every body is on the car's prefab and `CarBody` shows one. Loaners are in one piece: no doors to lose.
- **A body's measurements are data** (`BodyShape`): axles, collider boxes, hitches, seat, panels, reversing lamps and cargo places. Each body has an asset in `Assets/CarBodies` (`CarBodyData`), and `CarBody` on the car prefabs points at them, which also gets them into a build. **Ask the car** (`CarBody.ShapeOf`), never `BodyShape.Of`, which has the numbers for the generated models. Those are for tests, for new assets, and for whatever an asset leaves out or gets wrong (`BodyShape.Checked`). A bad asset can't break a car: it logs a warning, and Check Everything says what is wrong ("milk float: no rear axle position").
- **Colliders, wheels and hitches are put in place when a car wakes** (`CarBody.FitColliders`, `CarFitter`), whatever the prefab has, so changing an asset needs no rebuild, only a new Play. Unity's own figure for turning the car is taken again only if the own body's boxes differ from the prefab's. The numbers ship with the build and aren't sent, so everyone needs the same build, and only `JoinRequest.Version` turns the others away.
- **The builder never writes to an existing asset**, and a rebuilt prefab keeps pointing at the ones it had.
- **Parts of the car's models** come from `CarParts.Of(car)`, never from a name, and again on every `CarBody.Changed`, as each body has its own. On the car prefabs its fields can point at any part or material of a new model. An empty field falls back to today's name (`CarPartNames`), and the generated models need none filled in. Building the test scenes again keeps what is filled in, by the part's path in the prefab. Paint is still found by name (`PaintJob`), as each panel has its own. **Check Everything** goes through `CarParts` too, and says what a body is missing and what that breaks (`ModelRules.Missing`).
- **The instruments** are worked out in one place, `CarReadings`: speed, revs, gear, slope, lean and warning lights. `CarSound`, the dashboard on the screen and any dashboard modelled into a car read them from there. Every machine runs the engine sum for every car. For that the host sends the driver's pedal (`NetworkCar.pedal`), and the driver's own machine uses their pedals directly. The limits are in `DashRules`, and are placeholders.
- **The dashboard's layout** is `DashLayout`, tested on seven screen sizes at both text sizes. `DriverHud.Taken` says where it is, for tags, pings, prompts and hints to keep clear of. `NetSession.Taken` does the same for the connection box, and `MenuStyle.Prompt` goes over it.
- **The body bends to fit the wheelbase** (`BodyStretch`), which needs readable meshes, so `ModelImportSettings` imports vehicles that way. Anything given in the stock car's space goes through `StretchMap`.
- **A new car gets its old damage a moment after it spawns.** `CarDamageState.restores` goes up when that takes a wheel or door off it, and clients then hide the part instead of throwing it.
- **Loose panels** (`LoosePanels`) work from the synced damage, never from how far a door has swung, which each machine works out for itself. Only the host applies them. A door drags at its hinge side and catches on trees by the same sums as cargo on branches, and a bonnet only slows the car.
- **Lost mods** leave the car at once. `CarFitter.TakeLostMods` hands them to the garage, which must happen before builds are put back on the cars.
- **The winch** pulls with a force rather than a joint, and only on the host. Clients get the hook's position. Anything that teleports a car must release it.
- **Copying damage loses nothing** if you copy into the existing `CarDamageSummary`, not a new one: the car doesn't know about being totalled. The garage bills all loose panels as one line, and `loosePanels` remembers which they were.

### Swapping a car's model

1. Put the model in `Assets/Art/Models/Vehicles`, where it gets the import settings the game needs. It faces +Z, with the ground at 0 and its middle about halfway between the axles.
2. Give it to the body's asset in `Assets/CarBodies` (**Model**), and press **Put this model on the cars** there. That is **Downhill > Update Car Bodies**. It changes only the model on the two car prefabs, and keeps what `CarParts` points at where the new model has a part of the same name.
3. On `Assets/Prefabs/JunkCar` and `JunkCarNet`, point `CarParts` at the parts that have other names than today's.
4. Change the measurements in the asset. With a car selected in the scene or the prefab, they are drawn round it: boxes, axles, seats, hitches, back line and lamps. Select a part of a loaner to see that loaner's.
5. Run **Downhill > Check Everything**. It says what is missing, and whether wheels fit the arches and cargo the roof.
6. Raise `JoinRequest.Version`. Netcode's own check covers which prefabs there are, not what is on them, so without this someone with the old model or measurements still gets in, and sees and boards another car than the host has.

Not in the asset: how a body drives and what it carries (`GarageConfig.ApplyLoaner`), where mods sit on the player's own car (modelled in place), which panel a crash springs (`CarPanelHits`), and paint, which goes by the names of materials.

## Game rules

- **Plain C#** in `Assets/Scripts/Rules`, with no UnityEngine, so they can be tested without a license. They run on the host, and illegal player requests are refused without changing anything.
- **The rules know nothing about positions.** The host must check that a player is close enough, and work out for itself whether they are at a camp or on foot, never taking a client's word.
- **Player ids survive a reconnect.** Netcode client ids don't, so each machine makes up a token once, keeps it in PlayerPrefs and sends it when joining, and `PlayerRoster` turns it into a player id. Only the host sees tokens, because knowing one is enough to take that player's place. A second copy of the game on one machine sends the same token and gets the next seat. Players also send an id made up at each start of the game, so someone who rejoins before the host has noticed they dropped is let in at once and the old connection closed. After restarting the game they look like a second copy until the host notices (up to 30 s): on a mountain they are refused until then, and at the garage they come in as a new player.
- **Names and colours** belong to the seat in `PlayerRoster`. The host cleans each name (`PlayerNames`) and sends them all with the run, so late joiners have them. A colour is kept on coming back unless someone here has it. Player ids can't pick colours, as they go past 4.
- **Loaners are tracked twice:** `RunState` (`Ride`) and `PlayerGarage` (`hasLoaner`). `TeamRun` owns both and keeps them in step, so change the run through it. A test plays 200 random runs to check.
- **Online, clients get the whole run**, packed by `RunCodec` (about 1 KB at most), whenever anything in it changes. They unpack it into their own `TeamRun`, so screens can ask it for prices and quotes without a round trip. A new field in the rules must be added to `RunCodec`, or clients won't see it. The stage clock is sent separately, once a second.
- **A saved run** (`RunSave`, `season.save` with a backup beside it) is only written at the garage, on the host. It uses `RunCodec`, so raise `RunSave.Version` when that changes, and older saves are refused with a reason. `season-v1.txt` in the tests guards this. The save holds player tokens: never log or send them.
- **Mods lying at the garage** are in the save (`lostMods`), but the parts themselves aren't, so `NetworkRun.PutBackMods` lays them out again after Continue. The list is what counts, so a mod can't be doubled. Ids of lost mods start again with each run, so a part from another run must not be looked up by its id.
- **`Tools/run-simulation.sh`** plays random runs and checks the books after every action. A failure prints its seed, which plays it again. `balance` reports how a made-up crew does against the quotas.
- **Continuing gives people their saved player ids**, so the id of someone already connected can change. Anything the host keeps by id must be cleared in `NetworkRun.Begin` or looked up again. Unpaid repair pledges are dropped, and the money was never taken.
- **The ready check** (`ReadyCheck`) goes by connection and place, and only informs. Never make setting off wait for it.
- **The route strip** (`RouteProgress`) goes only by how far downhill someone is, the storm's own measure, so it gives away no shortcuts.
- **Everything the screens say about the run** is in `RunText`, with tests that fail when a new enum value has no words.
- **Changing the run on the host** goes through `NetworkRun.Change`, which reads the damage off the cars first and puts builds and damage back on them afterwards. Clients ask with `NetworkRun.Request`, and the host works out who is asking from the connection.
- **The best crash** (`Replay/`) is recorded on the host at 15 samples a second, in a ring set aside at the start, and only the best clip is kept. A car's part of a clip is cut where it jumps, gets another body or leaves. The clip goes out in a `NetworkVariable` once the run is over (at most about 12 kB), so late joiners get it, and it is cleared when a new run starts.
- **Playing it back** never touches the game. It is always a clear day in the replay: `MountainWeather` takes fog, night and storm away while `CrashTheatre.OnScreen` is set, as the clip can be from another mountain, and works them out again afterwards. `CrashTheatre` builds that piece of mountain again from the seed in the clip, far away, so the mountain itself may be gone. `Ghost` copies meshes and joints only, from the car prefab and the catalogue, so the car's player may be gone too. The ground is one mesh with a painted picture, not a terrain. The logging truck is sent only as its station on the trail, and a rockslide's rocks as loose parts, in whatever room real parts leave. Not shown: cargo, ropes, animals, players on foot, smashed glass, and signs knocked down earlier.
- **What happens on the way down** (`NetworkRun.Road`) is watched on the host in every physics tick, so it must not allocate. `HitSensor` says what hit each thing, and `StuntJudge`, `RunState` and `IncidentLog` decide what it is worth. The report goes out when the mountain is over.
- **Escorts** go by the distance between players, which counts as endless for two in the same car.
- **Someone who joins mid-stage** is a `newcomer` until they reach a camp: on foot but not wrecked, not waited for, and not in need of rescue. Code that takes `Ride.OnFoot` to mean a lost car has to check it.
- **There are three modes**, so "not Season" doesn't mean Endless. A `Daily` run is one mountain, seeded by the host's date in UTC, and clients get that date with the run.
- **Kicking** bans the player's token until the host stops hosting. To the run it is a disconnect. A different machine, or cleared settings, gets round it.
- **Mountain numbers differ:** `RunState.mountain` starts at 0 and `MountainGenerator.Build` counts from 1.
- **Par and storm times** are each stage's `DriveSeconds` times a multiplier in `EconomyConfig`. The host passes the drive times to `RunState.TryStartMountain`, so the economy rules don't depend on the generator.
- **Host and clients build the mountain from the seed.** The generator avoids Sin and Pow, so 64-bit PC builds should match exactly. The checksum, terrain samples and prop list came out the same on .NET and on the editor's bundled Mono (two mountains, 2026-12-22). IL2CPP is untested, so each client reports its `MountainLayout.Checksum()`, and the host disconnects one that differs, with an explanation. One test pins a checksum; update it when the generator or its defaults change on purpose.
- **Stage size:** about 2,800-3,900 m of trail on an area 560 m wide and 1.8-3.0 km long.

## Mountain terrain

- **Heightmap 2049, surfaces 1024, one terrain per stage.** Samples are 0.27 m apart across and 0.9-1.5 m down. Measured on 113 car-killer routes, the median steepest half metre of a ledge is 0.86 by design, 0.82 at 2049, 0.58 at 1025 and 0.86 at 4097. The lip is rounder at 2049 than designed (slope change 0.53 against 0.79), but 4097 only gets that to 0.56 for four times the cost.
- **Time to sample a stage** on 7 threads: about 0.7 s on .NET and 1.7 s on Mono, which the player uses. It runs off the main thread. Unity's own part (setting heights, making colliders, placing 3,000-8,000 props) hasn't been measured.
- **Seams:** Unity stores heights as whole steps, 0 to 32766. All stages share one step size (1-2 cm) and start on a multiple of it, so both sides of a seam are exactly equal.
- **Shaders in builds:** the catalogue refers to a terrain material, so the terrain shader ships. Terrain is not drawn instanced, because five layers need a second hidden shader whose instanced version might be stripped. Scenery materials do have instancing on, for the trees.
- **Far from the origin:** the bottom of a mountain is 7-8 km out, where positions are only accurate to about half a millimetre. If cars jitter there, move the world's origin.
- **Online the mountain is at (2000, 0, -4000)**, away from the waiting slope. Layouts, `StopZone` and `MountainLife` work in the mountain's own space, so convert through the builder's transform (`NetworkMountain.ToMap`).
- **Things that move** (`MountainLife`) start from the seed and run on the host, near players only. `NetworkMountainLife` sends them all in unreliable packets of under 1 KB, ten times a second, instead of a network object each.
- **Ground cover** is Unity terrain detail from `GroundCover`, and the ground textures are painted by `GroundPaint` in the editor.
- **Knocked-over signs** (`KnockOver`) aren't synced. Each machine drops them itself, and they never slow a car, so a late joiner sees them standing.

## Rendering

- **Set up by code.** `RenderPipelineSetup` runs when the editor loads. If URP isn't the active pipeline it makes `Assets/Settings/URP.asset` and `URP_Renderer.asset`, assigns them and imports the models again. After that it does nothing, so the settings can be edited in the inspector.
- **Models must be imported while URP is active**, because that is when they get their shader. If models are pink, reimport `Assets/Art/Models`.
- **Materials are changed in `OnPreprocessMaterialDescription`**, after URP's own. Unity only calls `OnPostprocessMaterial` for the older `ImportStandard` mode, so from the move to URP until 2026-12-23 glass came out solid, lamps couldn't glow and scenery wasn't batched.
- **Glass** is a thin box, so it is drawn from both sides. It casts no shadow, and smashed glass only changes its colour, up to 40% solid.
- **Linear colour**, because the Blender palette is exported as linear values. In gamma they come out too dark.
- **Forward+**, because plain Forward limits the lamps on each object, and four cars have eight headlights shining on the same terrain.
- **Lamps fade with the square of the distance** in URP, so their intensities are much higher than they were (headlights 120, campfire 4). These are estimates.
- Colours set from code use `_BaseColor`, not the built-in pipeline's `_Color`.
- **Fog and night** (`MountainWeather`) change the scene's fog, sun, ambient light and camera background, on each machine while its camera is on the mountain. Builds only keep fog shaders if a scene is saved with fog on, so `MountainSceneBuilder` saves MountainTest that way.

- **The storm** (`MountainStorm`) only looks and sounds. Its place follows from the stage's clock and the trail (`StormMath`), so nothing more is sent. `MountainWeather` draws it, as only one thing may set fog and light. Its meshes, pictures and wind are made in code, but its material is an asset in the catalogue (`Storm.mat`), or a build would strip the see-through shader. It clears once the whole team is in camp, and so does its clock on the screen, though the rules' clock runs on.

## Pings, lamps and career totals

- **Pings** (`PingBoard`, `NetworkRun.Pings`) are checked by the host for distance, stage and pace, and synced as a list, so late joiners see them. Phrases are only sent once. Everything kept by player id is cleared in `NetworkRun.Begin`. Muting is decided on each machine.
- **Lamps** are one synced byte (`Lamps`), decided by the machine that simulates the car. The reversing lamps are made in `CarLights.Awake`, which must run before `CarFitter` measures the car.
- **Career totals** are kept by each machine from its copy of the run. Mountains are keyed by seed and number, so none counts twice. Two copies of the game on one machine share the file.

## Checking in the editor

- **Downhill > Check Everything** (`Editor/Checks`) reads scenes in preview scenes and saves nothing but its report, and compares the project's files before and after. Something it couldn't look at is listed as not checked, never as passed.
- **It fails on any empty reference** in our scripts. One that may be empty goes in `ModelRules.MayBeEmpty`. Something new that the game needs on a prefab or in the catalogue should get a line in `CheckFiles` or `CheckMaterials`.
- `CheckSaves` compares each saved number in `GameSettings.Numbers` with what the game makes of it. Add new ones there. `CheckFiles` wants each scene's camera to have the usual field of view, and the check in play looks for the screens and helpers that make themselves, then gets out of the car, jumps, walks, throws a crate, pushes a car, climbs a block and gets back in, with one camera and one listener throughout.
- **It calls `Awake` itself** on `CarFitter`, `CarCargo` and `WorldCargo`, as Unity doesn't outside Play mode, so those must not start needing anything else to be awake.
- **Downhill > Check In Play Mode** is driven by the editor's update, asks before leaving unsaved scenes, and leaves Play mode after eight minutes at most. It doesn't host, so nothing online is checked.

## Not done yet

- What the storm does when it catches someone, and Steam.
