# money-maker-friendslop

A co-op downhill delivery game (working title TBD). The design is in [Docs/DesignSpec.md](Docs/DesignSpec.md), technical decisions and research are in [Docs/TechNotes.md](Docs/TechNotes.md), and the task list is [Docs/TODO.md](Docs/TODO.md).

Unity 6.7 (6000.7.1f1), Universal Render Pipeline (set up automatically the first time the project is opened), Input System plus the legacy Input Manager (Active Input Handling: Both), Netcode for GameObjects 3.2.1. Linux is the main platform.

## Linux

- `Tools/run-tests.sh` runs the plain C# tests (game rules, controls, CB radio sound, paint, car and player animation, the crash replay, emotes, stunts, passengers, made-up sounds, the storm and Linux rumble) on the .NET runtime bundled with the editor. No license needed. Add `Economy`, `Garage` or `Mountain` to run just that part.
- `Tools/run-simulation.sh` plays random runs for ten minutes and checks the money, cargo, garages and saves after every action. Add a seed and a number of runs or a time, such as `1 600s`, or `balance` for how a made-up crew does against the quotas.
- `Tools/check-compile.sh` compiles every script with the compiler that ships inside the Unity editor, as both the Linux player and the editor. It doesn't need a license, so run it after any code change.
- `Tools/build-linux.sh` (add `-dev` for a development build) builds the player headless to `Builds/Linux/money-maker-friendslop.x86_64`. The same build is in the menu under **Downhill > Build Linux Player**. This one needs an activated license.
- The build enforces these Linux player settings: keeps running when unfocused (so a host doesn't freeze everyone when they alt-tab), borderless fullscreen with a resizable window, Vulkan with OpenGL Core as a fallback, and the Mono scripting backend. Mono is the only Linux backend installed. IL2CPP needs the "Linux Build Support (IL2CPP)" module from Unity Hub.
- Linux filesystems are case-sensitive, so asset paths in code must match file names exactly.
- `Tools/run-local-pair.sh [clients]` starts a host and one or more clients of the Linux build, already connected.
- `Tools/lag.sh on [delay] [jitter] [loss]` adds real lag to the game's UDP port on loopback using the kernel's `netem`, and `Tools/lag.sh off` removes it. It needs sudo and `iproute2`.

## Towing prototype

This is the first prototype from the spec. It tests whether two cars tied together are fun, online.

**Set up:** open the project and wait for the packages and scripts to import. Then choose **Downhill > Build Test Scenes** from the menu bar. This generates two scenes, their car prefabs (`JunkCar` and `JunkCarNet`) and `Assets/Generated/`:

- `Assets/Scenes/NetTest.unity`: online. Host or join from the menu at the bottom left, and each player drives their own car. This is the scene the Linux build opens into.
- `Assets/Scenes/TowTest.unity`: one player and the wreck, with no networking, for tuning and trying things alone. The **Solo test** button in the NetTest menu also opens it. Once the mountain scene is built, a **Mountain** button opens that.

Running it again rebuilds everything from code. Make any tweaks you want to keep to the prefab or the scripts, not to the generated scene.

**Check the setup:** run **Downhill > Build Mountain Scene** too, then **Downhill > Check Everything**. It looks over scenes, prefabs, models, materials, cars, mountains and your saved settings without changing them, and lists what is wrong and what to do in the console and `Logs/check-everything.txt`. **Downhill > Check In Play Mode** then plays by itself for a few minutes to watch the physics, and writes `Logs/check-play.txt`. Neither can tell how the game looks, sounds or feels, and neither tries online play.

**Online test on one Linux machine:** run `Tools/build-linux.sh`, then `Tools/run-local-pair.sh`. Add `Tools/lag.sh on 60` first to play with about 120 ms ping, the latency the spec says to test towing under. To play with a friend on your LAN, one of you clicks **Host** and the other enters the host's IP address and clicks **Join**. Type a name there too, or be Player 1, 2 and so on. The name and address are remembered in `player.txt`, beside the saved controls. If the connection is lost a box says why, and **Rejoin** gets you back in with your money, car and damage. Everyone needs the same version of the game. UDP port 7777 must be open on the host. Internet play without port forwarding comes with Steam, which isn't built yet.

The game is host-authoritative. The host simulates every car, including both ends of a tow rope, so the rope can't fall out of sync between players. Clients send their input and see the host's result, so clients feel their ping as steering lag. The host doesn't.

**Gamepad:** Xbox, PlayStation, Switch Pro and most other controllers work.

| Action | Gamepad (Xbox names, same positions on others) |
| --- | --- |
| Accelerate / brake, then reverse | Right trigger / left trigger |
| Steer (pitch and roll in the air) | Left stick |
| Handbrake | A |
| Tie or untie the tow rope, or use the winch | X |
| Flip upright, when tipped over or stuck. Hold for 3 seconds, in the car or on foot, to get back to the trail | Y |
| Menu | Start |
| Lights on or off | RB |
| Talk (hold): the CB in the car, your own voice on foot | LB |
| Get out of the car, or into one when close to it. On foot, also handle cargo and parts, ride things and hold a rope | B |
| Garage, cargo board and crew screens | View (Select) |
| On foot | Left stick walks, click it to sprint, right stick looks round, A jumps |
| Emote on foot. With full arms, turn what you carry | Hold D-pad up, point with the right stick, let go. With full arms, press it |
| Horn | Click the left stick |
| Look back (hold) | Click the right stick |
| Throw or drop what you carry, on foot | RB: hold to throw, tap to drop |
| Ping (hold for more, and quick chat) | D-pad right |
| First or third person | D-pad down |
| Look round while driving | Right stick |
| As a passenger | Lean with the left stick, A to grab the wheel that way, B to get off |

Each player has their own machine: there is no split-screen. Use any gamepad, or either set of keys below.

**Menu:** Escape, or Start on a gamepad, closes whatever is open, and with nothing open it brings up the menu: resume, settings, controls, paint and clothes, leave the game, and quit. It never pauses the game, as others are playing, and your car holds its handbrake while any menu is open. The mouse is held for looking round while you play, and any open menu frees it.

**Changing controls:** press **F11**, or pick **Controls** in the menu, the net menu, the help overlay or the run's screens. It works by mouse, keyboard (arrows or WASD, Enter, Escape) or gamepad (stick or D-pad, A, B). Every action can be rebound: pick a binding, then press the new key, mouse button or gamepad button (Esc cancels, and so does waiting ten seconds). If the new key is already used by another action, the two swap, but driving and on-foot actions may share one. Controls saved by an older version keep working. If a new action's usual button was taken, the screen says that it is unbound. **x** clears a binding, and there's **Reset** per action and for everything. Accelerate, brake, steer (both directions) and flip upright are required (marked \*): while one is unbound for the keyboard or gamepad, its row turns red, the screen says what's missing, and **Save** is greyed out. Closing the screen saves valid changes. If something required is still unbound, closing reverts to the last saved controls instead. Bindings are saved to `~/.config/unity3d/DefaultCompany/money-maker-friendslop/Controls.json`. A corrupt or unreadable file is ignored with a warning, and a required action the file leaves unbound gets its default back. The tables below are the defaults, and the F1 debug overlay shows the current bindings.

**Rumble:** crashes (scaled by how hard), hard landings, a wheel coming off, and the rope tying on or snapping all give a burst. Rough ground, sliding sideways, a loose wheel wobbling and a taut tow rope give a steady rumble. On/off, strength and test buttons are in **Settings > Sound**, which also shows which controller rumble found. On Linux, rumble goes through the kernel's force feedback because Unity's Input System has none there. It needs read/write access to the controller's `/dev/input/event*` device, which desktop Linux grants to the logged-in user automatically.

**Keyboard** (defaults). Both sets work at once:

| | WASD set | Arrows set |
| --- | --- | --- |
| Drive | WASD | Arrow keys |
| Handbrake | Space | Right Ctrl |
| Tie or untie the tow rope, or use the winch | E | Right Shift |
| Flip upright, when tipped over or stuck. Hold to get back to the trail | R | Backspace |
| Menu | Escape | Escape |
| Lights on or off | Q | / |
| Talk (hold) | V | . |
| Get out or in, handle cargo and parts, ride things, hold a rope | F | Enter |
| Garage, cargo board and crew screens | Tab | Tab |
| On foot | WASD, hold Left Shift to sprint, Space jumps, mouse looks round | Arrow keys, hold ] to sprint, Right Ctrl jumps, mouse looks round |
| Emote on foot. With full arms, turn what you carry | Hold G, point with the mouse and let go, or press 1-5. With full arms, press G | , (comma), the same way |
| Horn | H | ; |
| Look back (hold) | X | L |
| Throw or drop what you carry, on foot | Q or left click: hold to throw, tap to drop | M |
| Ping (hold for more, and quick chat) | Z or middle click | P |
| First or third person | C | ' (quote) |
| Look round while driving | Mouse | Mouse |
| As a passenger | A/D to lean, Space to grab the wheel that way, F to get off | Left/right to lean, Right Ctrl to grab the wheel, Enter to get off |

**On foot:** the camera swings back behind you if you don't look round for 3 seconds, which can be changed or switched off in **Settings**. Sprinting has its own button and no limit. Heavy cargo makes everything harder: you walk, sprint, turn and steer in the air more slowly, jump lower and lose your balance sooner. A knock that isn't hard enough to knock you over makes you stumble. You step over ledges of up to 35 cm, and slide about on ice. On a gamepad, one click lasts until you stop. **Settings > View** can make the sprint button hold or toggle on both. Walking uses the driving keys, so rebinding those changes both. Jumping has a binding of its own. Getting out of a slow car puts its handbrake on. Bail out above 5 m/s (18 km/h) and you tumble while the car carries on without you. You can drive any car that nobody is driving. The owner can take theirs back once it is slower than 18 km/h, which puts the borrower out.

**Throwing and turning:** with something in your arms, hold the throw button to wind up and let go to throw it where you look. A tap drops it. Heavy things hardly fly. The emote button turns the item, which also helps it fit. If there is no room, you keep it. A throw can break china, and the Use button is the gentle way to put things down. In camp an item pays once someone holds it there.

**Pushing, righting and climbing:** there is no button for pushing: walk into a car with empty hands and keep going. A parked car rolls only while it is pushed. Two people walking into the roof of a car on its side put it back on its wheels, and one can only rock it. A car on its roof needs its driver's Flip button. Jump at a rock, a crate or a car up to 1.1 m high to climb it.

**Giving a hand:** hold Use, empty-handed and with nothing else in reach, to pull a teammate up a ledge or bank of up to 2 m, or to help one who is lying down up sooner. Walking away or jumping lets go. It doesn't work on the bare rock of ravines, or if they carry 30 kg or more. Getting in and out of cars, and on and off the roof, is shown as a half-second move, but control passes at once.

**Pings and quick chat:** press the ping button to mark what is in the middle of your view for everyone on the mountain. Hold it to choose between good line, avoid, need a tow and quick chat, which has six phrases: point and press again, or use the number keys. Muting a player hides theirs too. **Settings > View** can silence them or switch them off.

**First person:** the view button switches between seeing from behind and through your own eyes, in a car, on a roof, on foot or riding. The game remembers it. It shows you from outside while you emote or tumble. While driving, look round with the mouse or right stick. The view goes back to straight ahead 3 seconds after you stop looking round, as in third person. The field of view is in **Settings**.

**Dashboard:** bottom right, for the car you are in: its speed, what is damaged and what that does, where the load is heavy, how near the rope is to snapping, and which car the rope can reach. On foot, a tag shows where your own car is.

**Flipping and getting unstuck:** Flip only works on a car that has tipped over or has had no more than two wheels on the ground for 2 seconds, at below 3 m/s, and once every 5 seconds. On a generated mountain, hold it for 3 seconds to be put back on the nearest trail that isn't further down, with the car you drive and anyone in it, or on foot. What you were carrying stays where you were. It is free, but works once every 30 seconds and only when nearly standing still.

**Riding along:** press the Use button at a car someone is driving to sit beside them, or on the roof if that is free. Your weight counts, so leaning tips the car. From the passenger's seat you can tug the wheel once every five seconds, and slide over to it if there is no driver. Hard hits throw you off the roof. The milk float has no passenger's seat.

**Horn:** a hard crash can jam it on. Press the horn button over and over to free it.

**Emotes:** wave, point, cheer, dance or facepalm while standing still with empty hands. Passengers can do all but dance. Letting go without pointing repeats the last one. Moving, or being knocked, stops it. When a quota is met, everyone who was paid and is on foot celebrates by themselves once they close the payout.

**Talking:** hold the talk button. Between cars it is the CB, at any distance. If either of you is on foot, you hear each other by distance instead, up to about 30 m. People in the same car always hear each other. The run's screens (Tab) have mute and volume for each player, and there the host can also kick someone. **Settings > Sound** has open mic, so that you needn't hold the button on foot, the microphone to use and the volumes. The CB always needs the button.

**Animals:** goats, cows and pigs live on generated mountains and run from cars. On foot, press the Use button beside one to ride it and again to get off. It goes roughly where you steer.

**Things to ride:** shopping carts, sleds and tea trays lie beside the trail on a mountain, and a car door that has come off works too. Steer by shifting your weight. Left and right lean to that side of the ride, whichever way you look. Forward tucks in, or paddles when slow, and back puts your feet down to brake. A cart that starts to tip can be saved by leaning the other way or braking.

**Holding a rope:** behind a car that someone is driving, with empty hands, press the Use button to hold its tow rope and be dragged along, on foot or on a sled. Press it again to let go.

**Parts:** in a run, wheels, doors and mods that broke off can be picked up on foot, by anyone, until they are cleared away. Wrecks can be stripped the same way. You can keep two spare wheels and two doors. Beside your own car, the Use button puts one where it is missing. Spares and scavenged mods can be handed to a teammate on the garage or camp screen.

**Winch:** with the winch fitted and no car in reach, the tow button throws a hook at a tree, a boulder or the ground ahead and reels you in. Press it again to let go.

**Settings:** in the menu, the net menu and the run's screens. **Sound** has volumes, the microphone and rumble. **Display** has the window, resolution (undone after 15 seconds unless you keep it), vsync, frame cap, text size and picture quality (Low, Medium, High or Steam Deck). **View** has the camera, fields of view, mouse and stick speed and inverting, the sprint button, the route strip, when the view swings back, km/h or mph, and names over teammates, pings and hints.

**Hints** at the top right explain things the first time they matter. **Career totals** in the menu add up your mountains, pay, deliveries and wrecks on this computer. They unlock nothing.

**Saving a run:** a Season or Endless run is saved on the host's computer at the garage, after everything that changes there. To go on with it, host again and pick **Continue** under **Your saved run**. Whoever was in the crew gets their money, car and parts back when they join, and nobody has to wait for them. If the host quits on a mountain, it starts again from the last garage. Starting another Season or Endless replaces the save, after asking. The mountain of the day isn't saved.

**The route strip:** on the left on the way down: the camps, the storm, everyone in the crew, and how far the next camp is.

**Waiting for the others:** at the garage and in camp everyone can say they are ready, which the host sees but never has to wait for. In camp, **Watch** follows a teammate who is still on the way. Number keys switch between them, and moving brings you back.

**Extra money:** in a run, big jumps, near misses and getting a stranded teammate down the mountain pay a little to you alone. Cargo pays 10% more if a teammate's car stayed close for most of the way.

**Cargo:** eight items wait beside the trail just below the start: a crate, a box of china, a fridge, a wedding cake, a piano, a crated pig, a log and a sofa. In a run the pig breaks out if its crate is battered, and can be caught on foot with empty hands. On foot, the same button that gets you in the car (F, Enter or B) picks up the nearest one, and a prompt says what it will do. You carry one item at a time, the heavier the slower. It is solid, so it bumps into things and can be damaged, and drop it if you are knocked over. With your arms full, press it at your own car to stow the item: on the boot lid if you stand behind the car, or on the roof from anywhere else. The boot holds one item and the roof one, plus two more with a long wheelbase and two more with a cargo rack. Away from the car, or if it is full, you put the item down. To unload, stand behind the car with empty arms. Hard knocks lower an item's condition, and a hard crash shakes it off the car, the roof first. You can't get in while carrying something. Only a car's owner can load and unload it. On a cargo rack, what is on the roof catches on branches if you pass close to trees at speed.

**The log and the sofa** go between two cars. Drive the front or back of your car up to one end, get out and press the Use button at the item to strap it on, then a teammate does the same at the other end. Both cars must bring it in to be paid.

Debug keys, which apply to your car in the solo scenes: F2 and F3 bend the axle left or right, F4 jams the steering, F5 fades the brakes, F6 loosens the front-left wheel, F7 knocks off the front-right wheel, F8 steps through test loads (back, bonnet, roof, left side, none), F9 repairs everything, F1 shows the debug overlay, with these keys, F10 opens the tuning panel, and F11 opens the Controls screen. That and the paint shop and wardrobe are also in the menu on Escape and in the run's screens, and work with a gamepad. Shift+F4 smashes the windshield, Shift+F5 tears off a door, Shift+F6 breaks off a mod and Shift+F12 springs every door, lid and bumper loose. The F-keys and Escape can't be rebound.

**Tuning:** press F10 in play mode, or in a Linux build, for sliders covering handling and the tow rope. Changes apply live to every car. **Save** writes `~/.config/unity3d/DefaultCompany/money-maker-friendslop/CarTuning.json`, and in the editor also `Assets/Settings/CarTuning.json`. The scene builder bakes that file into the car prefab, and so does **Downhill > Apply Saved Tuning To Car Prefab**.

**Trying builds:** the top of the F10 panel gives one car at a time a loaner body, or a wheelbase and up to two mods. It isn't saved. Online, only the host can use it, on any player's car. Buttons beside it smash the glass, tear off a door, lose a mod and repair. The sliders always tune the stock car underneath, so saving never bakes mods in.

**Trying a run:** run **Build Test Scenes** and then **Build Mountain Scene** first. In NetTest, Tab (or View on a gamepad) opens the run's screens, which work by mouse, keyboard (arrows or WASD, Enter, Escape) or gamepad. The host starts a Season or Endless run, or the mountain of the day, and **Go up mountain 1** builds one on every machine and takes everyone there. Take cargo from the board, and drive or walk into its camp to deliver it. The host sets off again from each camp. The **Run** button in the menu opens a test panel with debug buttons to skip the driving. One huge hit or a second lost wheel totals a car. When the run is over, the best crash plays by itself: Enter, A or a click skips it, and it can be watched again beside the awards. Everyone sees the money, quota and cars, and can buy, fit, take a loaner, repair, and pledge towards someone's repair. A loaner is a milk float, golf cart or hearse. While a run is on, any change to it puts the garage's builds back on the cars, over anything picked in F10.

**What's on the mountain:** a brown trail that weaves down the slope. It's gentle at the top, steepest in the middle and flat at the bottom. Off-road is bumpy grass with groves of trees and boulders. There are two jumps on the trail, a ravine to the right of the trail through the middle section, and a pre-wrecked car on the trail about 150 m down, so there's something to tow.

**How it works**

- `CarController`: arcade raycast suspension. Damage in `CarDamageState` is read every physics tick: a bent axle adds toe so the car pulls and crabs, jammed steering weakens one direction, faded brakes are worst nose-down, and loose wheels wobble. A loose wheel can be knocked off and becomes a physics object. Input arrives as a `CarInputState` struct from the keyboard or the network. On network clients `Simulate` is off, and the car only shows what the host sends.
- `FlipRules` decides when a car may be flipped, and `HandbrakeMath` how the handbrake stops a car and holds it on a slope.
- `CarDamage`: turns collision impulses into damage based on which corner was hit. `damageMultiplier` and `axleResistance` are hooks for mods such as the stripped interior and reinforced axles.
- `CarLoad`: adds up the weight and position of everything on the car (mods and strapped cargo) and moves its mass, balance point and inertia to match, so heavy loads make it sag, nosedive or tip. The sums are in `Rules/Core/LoadBalance.cs`. Mod weights are set in `GarageConfig`, stowed cargo comes from `CarCargo`, and F8 adds test loads. The overlay shows the front/rear and left/right split.
- `CarFitter`: fits a `CarBuild` (wheelbase and mods) to the car. It keeps the stock numbers and works every build out from them, in the order prefab, then F10 tuning, then build. It also shows the mod models. While the game runs, change handling through `CarTuning.ApplyTo`, because the next fitting overwrites numbers written straight to the car.
- `RocketMisfire`: makes the rocket booster cut out at random, then relight with a kick. `RocketEffects` shows and sounds it.
- `BodyStretch`: bends the body to fit the wheelbase. `Windshield` whitens the smashed glass and puts cracks over the driver's view. `Winch` is the winch mod.
- `CarBody`: the bodies a car can have, its own and the three loaners, and which one shows. `BodyShape` has their measurements.
- `LoosePart`: a wheel, door or mod lying on the mountain, or something to ride. `Leftovers` decides which to clear away, and `NetworkLoosePart` tells clients what each one is.
- `CarDamageCopy`: copies damage between the car and the garage's `CarDamageSummary`. `NetworkRun` calls it.
- `CarAnimator`: turns the steering wheel, whips the aerial about and swings any doors, bonnet, boot or bumpers a crash has knocked loose. `CarPanelHits` decides which ones a hit springs. That part is only for looks: each machine works out the swinging from how the car moves, and only which panels are loose is synced. Repairing shuts them.
- `LoosePanels`: what those do to the driving. An open door pulls the car to its side at speed and catches on trees, which can tear it off, and an open bonnet lowers the top speed. The numbers are in `PanelEffects`.
- `CarDriver`: sits whoever is driving in the car, looking as they chose to, with hands on the wheel and feet on the pedals. They get thrown about, reach for the hand mic to talk on the CB, and scream if the car is in the air for long.
- `OnFoot/`: `CarBoarding` gets drivers out of cars and into them, their own or someone else's. `PlayerWalker` is the player outside: a 75 kg capsule, so cars shove it, it can ride on a roof, and a hard knock or a long drop makes it a ragdoll until it gets up. `LocalWalkerInput` reads the controls and turns the camera. The sums are in `WalkMath`, with tests. How the player looks while moving is worked out by `WalkerMotion` and `WalkerPoser` in `Animation/`. `Ridable` is anything to sit on, `Sled` is one that isn't an animal, and `RopeGrab` is being dragged behind a car. `CarSeat` is the passenger's seat and the roof, with its rules in `PassengerRules`.
- `Cargo/`: `WorldCargo` is an item in the world, loose, carried or stowed. `CarCargo` is the boot and roof of a car, with its places in `CargoPlaces`. `CargoStraps` ties an item between two cars, and `CargoSnag` is how branches catch it. `OnFoot/WalkerHands` decides what the Use button does, for both the prompt and the action. How much a knock hurts is in `Rules/Economy/CargoImpact.cs`, and what a load does to walking, jumping and balance is in `OnFoot/CarryMath.cs`, both with tests.
- `OnFoot/HelpingHand`: pulling a teammate up or helping them to their feet, with its rules in `HelpMath`. `OnFoot/CarEntrance` shows people getting in and out and opens the doors, with its timing in `Animation/BoardingMoves`.
- `OnFoot/Emotes.cs`: which emotes there are, how long they last and the wheel that picks them. The poses are in `Animation/PlayerPose.Emotes.cs`.
- `NetworkCargo`: tells clients who holds an item and what condition it is in. The host spawns the cargo and simulates it.
- `NetworkWalker`: does for a player on foot what `NetworkCar` does for a car. The host spawns it when they get out and removes it when they get in.
- `NetworkRun`: the run online. The host owns the one real `TeamRun`, clients get a copy to read and send requests such as buying a mod. It also moves damage and builds between the cars and the garage, and in `NetworkRun.World.cs` cargo, arrivals and wrecks between the world and the run, in `NetworkRun.Salvage.cs` parts on the mountain, in `NetworkRun.Unstuck.cs` putting stuck players back on the trail (`UnstuckRules`), and in `NetworkRun.Road.cs` stunts, escorts, runaways and what did the damage. `NetworkMountain` builds the host's mountain on every machine, and `NetworkMountainLife` syncs what moves on it. `RunPanel` is its test window.
- `Menus/`: the run's screens. `RunScreens` decides which one shows, `MenuGui` makes them work without a mouse, and the words come from `Rules/Run/RunText.cs`. The Controls and paint screens use `MenuGui` too. `PauseMenu` is the menu on Escape, `SettingsScreen` the settings and `DriverHud` the dashboard, with its words in `DamageWords`. They make themselves when the game starts.
- `Replay/`: the best crash of a run, shown at the end beside the awards. `CrashRecorder` on the host keeps the last few seconds of every car and scores crashes, `NetworkCrashReplay` sends everyone the winner, and `CrashTheatre` plays it on a copy of the ground, with copies of the cars. Points and lengths are in `ReplayConfig`.
- `Sound/`: every car, crash and cargo sound, made in code. `SoundRecipes` makes them and `SoundStage` mixes them. `CarSound` says what a car sounds like, and `CarHorn` is its horn.
- `Settings/`: everything a player can choose, saved on this machine. `GameSettings` is the one place to read a choice from, and `SettingsRules` says what each may be.
- `DriveEffects`: wheel dust, skid marks and the smoke of a battered engine, worked out on every machine for every car. The rules are in `WheelTracks`, and `SkidMarks` draws the marks.
- `CarLights`: headlights and tail lights on one switch, and brake and reversing lamps that follow the pedals (`LampRules`). The host decides and everyone sees it.
- `Radio/`: the CB, and voices on foot (`VoiceRules`, `ProximityVoice.cs`). In a car, hold the button to talk to every other car. You can't hear anyone while you hold it, as on a real one. Voice is squeezed to 8 kHz, about 33 kbit/s per talker, and goes through the host. In the solo scenes the button only clicks. To test your microphone alone, turn on **Hear myself** in **Settings > Sound**. The microphone opens when you first hold the button and closes 10 seconds after you let go, and nothing is sent unless the button is down. With open mic on, the microphone stays open and anything loud enough goes to the host, which passes it only to those close enough to hear.
- `TowRope`: a `ConfigurableJoint` from your rear hitch to the nearest hitch within 4 m. It goes slack inside its length, stretches past it, and snaps under a big yank.
- `NetworkCar`: sends the owner's input to the host (axes unreliably with a sequence number, button presses reliably). It also syncs damage, the build, lights, CB voice and the tow rope back to clients and tints each player's car a different colour.
- `Controls/`: driving input. `DriverProfile` builds the Input System actions in code (Throttle, Brake, Steer, Handbrake, Tow, Flip, Lights, Talk, Use, Sprint, Menu, Emote, Horn, View, Jump, LookBack, Throw and Ping, with a required flag next to each). `ControlBindings` holds the player's profile and does saving, loading and interactive rebinding, and `ControlsScreen` is the F11 screen. The required-binding rules and the save-file format are plain C# with tests in `Tools/tests`.
- `NetSession`: Host, Join, Rejoin and Leave, names and addresses, why a connection ended, a 4-player cap, spawn points, the host-spawned wreck, and the `-host`, `-join <ip>`, `-port <n>` and `-player <n>` command-line flags. The last makes a second copy on one machine a player of its own. New players can join at any time.
- Most of the handling feel is tuned on the `JunkCar` prefab. Start with `lateralGrip`, `springStiffness` and `springDamping`, `motorForce`, and the rope's `ropeLength` and `ropeSpring`.

## Generated mountain

**Downhill > Build Mountain Scene** makes `Assets/Scenes/MountainTest.unity`: press Play and it builds a full three-stage mountain, then sets a junk car down at the start camp. Change **Seed** and **Mountain Number** on the `Mountain` object. It doesn't rebuild the junk car prefab if there already is one.

Each mountain rolls one or more modifiers from its seed. Fog cuts how far you can see, ice makes every surface slippery and pale, and night dims the light and switches the test car's headlights on. Rockslides come down behind warning signs as someone drives up, and the logging truck drives up the trail towards you, sounding its horn. To try some, tick them in **Extra Modifiers** on the `Mountain` object before pressing Play.

- `World/StageGround` and `World/StageProps` turn a `MountainLayout` into height and surface samples and a list of props. They are plain C# with tests (`Tools/run-tests.sh Mountain`).
- `World/MountainLife` runs the animals (`AnimalMind`), rockslides and logging truck. `GroundPaint` paints the ground textures, and `GroundCover` (same file) decides what lies on them.
- `World/MountainStorm` is the storm coming down behind the team. It is only seen and heard for now. `NetworkStorm` has it follow the run's clock, and the **Storm** box on the `Mountain` object shows it in MountainTest.
- `World/MountainWeather` shows fog and night, and draws the storm. `MountainBuilder` does ice, through `SurfaceGrip`.
- `World/MountainBuilder` makes the terrains, colliders and props from those while the game runs. Models come from `Assets/Generated/MountainCatalogue.asset`, which the menu item fills in.

## Game rules

`Assets/Scripts/Rules/` holds the rules of the full game as plain C# with no Unity code, so they are tested by `Tools/run-tests.sh`. The cargo in the test scenes uses `CargoItem` and `CargoImpact`. The cars use the garage's builds, and MountainTest uses the mountain. `NetworkRun` plays the economy and garage online.

- `Core/`: `Wallet`, and `SeededRandom`, which gives the same numbers on every machine.
- `Economy/`: `RunState` is one run, from the first garage to winning or being fired. The host calls `Tick` and passes player requests to its `Try...` methods. `MountainLedger` does the quota and payout sums. Numbers are in `EconomyConfig`.
- `Garage/`: `GarageRules` handles mods, the parts shed, repairs and loaners, and `Stats` works out how a build drives. Numbers are in `GarageConfig`.
- `Run/`: `TeamRun` is `RunState` and every player's garage together, and takes players' requests. `RunCodec` packs it for the network, `PlayerRoster` gives players ids and car colours that survive a reconnect, `PlayerNames` cleans names, `JoinRequest` is what a player sends when joining, `RunAwards` gives the prizes at the end, `StuntJudge` spots stunts, `IncidentLog` writes up what went wrong, `DailyMountain` picks the mountain of the day, and `RunText` puts it all into words.
- `Mountain/`: `MountainGenerator.Build(seed, mountainNumber)` returns a `MountainLayout` with the trail, features, heights and surfaces. Numbers are in `MountainConfig`.

Most numbers in the config classes are placeholders that nobody has playtested.

## Models

The low-poly models in `Assets/Art/Models` are generated by the Python scripts in `Tools/blender`, so change the script, not the FBX.

- `Tools/build-models.sh` rebuilds them all (Blender must be on the PATH; made with 5.3.1). `Tools/build-models.sh vehicles --only JunkCar --preview /tmp/previews` rebuilds one and renders pictures of it.
- `kit.py` holds the shared colour palette, shape helpers and export settings. Coordinates in the scripts are Unity's: x right, y up, z forward, in metres.
- Everything is life-size next to the player, who is 1.62 m tall in a helmet. `Tools/build-models.sh lineup /tmp/lineup.png` draws every model beside them to check.
- **Downhill > Update Car Bodies** puts the models named in `Assets/CarBodies` on the cars. See "Swapping a car's model" in the tech notes.
- **Downhill > Build Model Gallery** lays every model out in one scene. Press Play there to swing every joint through its range. The last row shows players, animals, the campfire, and shaken cargo and loaner cars moving as they do in the game.
- Moving parts are separate solid pieces with joints, not skinned meshes. A script sets them with `joints=[turn("y", -70, 0)]`, and in Unity each becomes a `ModelJoint` with named limits: `SetAmount(1)` goes to the high limit and `SetAmount(-1)` to the low one. The Goat, Cow and Pig share one skeleton. Their front shins fold with +1 and rear shins with -1.
- `PlayerAnimator` moves the player: standing, walking, running, carrying, falling, talking and sitting. On foot it picks the walk or run from how fast the object moves. `PlayerRagdoll` makes them go limp and get up again, and `AnimalAnimator` does the goat, cow and pig.
- `RattleAnimator` shakes the loose parts of any model with joints as it is thrown about, such as cake tiers, the golf cart's canopy or the hearse's coffin. `CampfireAnimator` flickers the campfire. In the game cargo, fitted mods and loaners rattle.
- Order matters for a few: slide the Hearse's Coffin fully in before shutting its Tailgate, set all six Shack roller door slats to the same amount, and keep the doors shut when the roll cage is fitted (`CarFitter` does, and the bonnet and boot under anything strapped to them).
- The test scenes use the junk car, wheel, tree, boulder and ramp models. Colliders are still plain shapes, and a missing model falls back to one.
- The game recolours the materials called `Paint` (the body) and `Paint_Bonnet`, `Paint_Roof`, `Paint_LeftDoor` and so on. Each panel has a default colour, which for most is the player's own. The paint shop can give any panel its own colour and finish, such as chrome or rust. The choice is a `PaintJob`: one number, saved per player and synced online.
- The player model has every hat on it (`Hat_Crash` and so on), and the game shows one. The materials `Outfit`, `Skin`, `Nose`, `Hat`, `Trim`, `Gloves`, `Boots` and `TeamScarf` are recoloured from the player's `PlayerLook`, picked on the second tab of F12.
