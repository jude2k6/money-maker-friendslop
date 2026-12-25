# TODO

In rough order. Design is in [DesignSpec.md](DesignSpec.md), tech decisions in [TechNotes.md](TechNotes.md). What to judge by playing the rides and dashboard is in [Questions.md](Questions.md).

Last updated: 2026-12-25

## Now: first runs in Unity

In this order. Each step is the ground for the next, and the details are in the sections below. Steps 1 to 3 are done and pass (2026-12-24), and parts of 7 to 9 were driven by script. What is left needs a person: how it looks, sounds and feels.

1. [x] Run **Downhill > Build Test Scenes**, then **Downhill > Build Mountain Scene**. Both again after pulling, as old prefabs and an old catalogue lack the newest parts
2. [x] Run **Downhill > Check Everything**, and fix or report what it lists (`Logs/check-everything.txt`)
3. [x] Run **Downhill > Check In Play Mode** and leave it alone for a few minutes (`Logs/check-play.txt`). Unity's window has to be visible: hidden, it runs at 1 frame a second and the results mean nothing
4. [ ] Look, before playing: nothing pink, see-through glass, paint colours, lamps, headlight and campfire brightness (E), and the dashboard, prompts and hints at 100% and 150% text size
5. [ ] Alone in TowTest: drive, brake and reverse, handbrake on the slope, flip, look round, first person, menus and settings, then the horn and the other sounds
6. [ ] Alone in TowTest on foot: walk, jump, carry, turn, throw and drop, push the car, climb onto it, get in and out, with the door and the move into the seat
7. [ ] Host NetTest alone, with **Run**: a mountain from garage to payout, with the route strip, a camp, getting unstuck, and save and Continue at the garage. By script: garage, three stages, a wreck and its loaner, deliveries, quota, payout, saving and Continue all work. Still to do by hand, with the screens
8. [ ] Build for Linux with `Tools/build-linux.sh` and launch it. Close the editor first, or use **Downhill > Build Linux Player**. Then check the mountain, glass, fog and sounds there. It builds, runs and joins a host without errors. The start camp, glass and text look right. Fog and sounds aren't checked
9. [ ] Host and one client with `Tools/run-local-pair.sh`: driving, towing, cargo and damage in sync, then cargo picked up, stowed, thrown and knocked off as seen by the client, pushing, righting, climbing, giving a hand and getting in and out, pings and quick chat, ready check, watching, lamps, and leaving and rejoining. By script, with the host in the editor: the client builds the same mountain, shows both cars and their cargo, and gets its money and loaner back after rejoining. Nobody has driven it yet
10. [ ] The same with `Tools/lag.sh on 60`, then with a friend and real microphones

Found and fixed in the first runs (2026-12-24):

- No text at all in a Linux build on machines without Arial or Liberation Sans. The game now brings Noto Sans (`MenuFont`)
- Space, Tab, Enter, Escape, Backspace and Delete had no name in prompts on Linux (`DriverProfile.NameOf`)
- No lamp or rocket flame could glow, as URP switched emission off again after the import (`ModelImportSettings`)
- Cars that sit nose or tail heavy crept along level ground, pushed by their own springs (`CarController`). **This changes the handling a little, so tune after it**
- The camera looked for obstacles with a direction of the wrong length, and gave errors all the time (`FollowCamera`)
- The test slope shone like a mirror
- Smaller: climbing never counted as over, errors about ramps in a build, and a warning about culling. URP can't cull by distance all round, so trees at the edge of sight may come and go when turning
- In Check In Play Mode the player's car rolled into the cargo and broke a door, which spoiled two of its checks. It is held on the handbrake now
- A car nobody had driven yet rolled off down the garage's slope. It now stays put until the gas or reverse, and parked cars no longer creep
- Nothing kept a stopped car on a slope but getting out. Braking or handbraking to a stop now holds it (`StopHold`), and letting go of the gas brakes gently

Noticed, not changed:

- `com.unity.ai.inference`, which came with the AI Assistant, puts its shaders into every build (65 of them). If the game doesn't use it, removing it makes builds smaller and the first one quicker
- A Linux build keeps its settings in `~/.config/unity3d/unknown/unknown/prefs`. Set the company name, and see whether that moves it

If you see this, from reading the code, none of it seen yet:

- **Black shadows:** no ambient light has been baked. Lighting window > Generate Lighting
- **"Older than TowTestSceneBuilder" in Check Everything after rebuilding:** Unity didn't rewrite a prefab that came out the same. Harmless
- **A warning about kinematic bodies and continuous collision:** a rockslide being reset. Harmless
- **A small window in step 9:** Unity remembered the size the pair script asked for. Settings > Display
- **The mouse isn't held on Wayland:** click the window, or try X11
- **Menu buttons without frames on a second play, or prompts drawn over menus:** both had a likely cause that is fixed now, so report them if they still happen. Restarting the editor should bring the frames back

- [x] Commit what Unity made on first open: `.meta` files, scenes, prefabs, `Assets/Settings` and the package lock file
- [x] Both checks, which change nothing (`Editor/Checks`; compiles, their rules tested, not run yet). They partly cover the items marked (E) for Check Everything and (P) for Check In Play Mode. Each still needs a person for the rest
- [x] Activate the Unity license and open the project (2026-12-23)
- [x] Move from the deprecated built-in pipeline to URP, in linear colour (`RenderPipelineSetup`; compiles, not seen in Unity yet)
- [x] Commit the work so far
- [x] A list of parts on each car (`CarParts`), so new models can call theirs anything, and a check that says what a car model is missing
- [x] Each body's measurements as an asset of its own (`Assets/CarBodies`, `CarBodyData`), with today's numbers to fall back on (run in Unity: every car the same as before to the last digit). How to swap a model is in the tech notes
- [ ] Swap in a real new model, and see whether the steps in the tech notes are enough (E)

## Towing prototype (milestone 1)

- [x] In-game tuning panel (F10) that saves to JSON and bakes into the prefab, so tuning works in Linux builds
- [ ] Tune the handling by feel: grip, suspension, motor, top speed
- [ ] Tune the rope: length, stretch, snap force
- [ ] Try towing the wreck down the trail with two players, and answer the spec's question: are two cars tied together fun?
- [ ] Feel every damage type with the F-key debug keys and check each one changes driving in a way you can tell
- [ ] Check a knocked-off wheel rolling away
- [ ] Knock a wheel off (F7) and repair it (F9): the wheel should come back, on the host and on clients (fixed 2026-12-22, not run yet)

## Networking (milestone 2)

- [x] Choose the netcode: Netcode for GameObjects 3.2.1 with Steam (decided 2026-12-19)
- [x] Networked driving: the host runs physics, clients send `CarInputState` (written, compiles, not run yet)
- [x] Networked damage and tow rope, 4-player cap, spawn points, host-spawned wreck (written, compiles, not run yet)
- [x] Linux test tools: `run-local-pair.sh` and `lag.sh` (netem lag on loopback; untested, needs sudo and iproute2)
- [ ] Build for Linux, run a host and a client, and check driving, damage and towing sync
- [ ] Towing over real lag (`Tools/lag.sh on 60`, about 120 ms ping): does client steering lag ruin it? If so, look at client prediction
- [ ] Steam: Steamworks.NET and a Steam transport for NGO, lobbies and invites, internet play without port forwarding (needs a decision on App ID: test with 480 or buy one)
- [x] CB radio with push to talk (V, or LB), and lights on a switch (Q, or RB) (compiles, sound code tested, not run yet)
- [ ] Try the CB with a real microphone (Settings > Sound > Hear myself), then between two machines
- [x] Proximity voice on foot, by push to talk or open mic (`VoiceRules`; compiles, rules and mixing tested, not run yet)
- [ ] Try voice with real microphones: car to car, car to foot and foot to foot, walking out of earshot, and getting out of the car while talking
- [ ] Decide Mono or IL2CPP based on what Steam and voice need on Linux

## Core game

### Rules (plain C#, tested without Unity, not connected to the game yet)

- [x] Economy: cargo value × condition, long-haul, cargo board, quota, full crew multiplier, payout split, wallets
- [x] Run structure: stages, camps, storm timer, par times, loaners, Season and Endless
- [x] Garage: wheelbases, all 11 mods, buying, selling, parts shed, repairs, chipping in
- [x] Procedural mountain layout: trail, shortcuts, hazards, surfaces, modifiers

### Connecting the rules to the game (best started once the prototype has run in Unity)

- [x] Host object that owns `RunState` and the garages, syncs them to clients and keeps loaner state the same in both (`NetworkRun` and `TeamRun`; rules and packing tested, not run in Unity yet)
- [x] Player ids that survive a reconnect (`PlayerRoster`; tested, not run in Unity yet)
- [x] Run **Downhill > Build Test Scenes**, then **Downhill > Build Mountain Scene**. Old car prefabs lack the new parts and cargo places, and the mountain scene doesn't remake them
- [ ] Host NetTest and play a run from the **Run** panel: buy and fit a mod, total a car, get a loaner, repair, meet the quota or be fired
- [ ] The same with a client: they see it all, can buy and repair, and get their money, car and damage back after leaving and rejoining mid-run. Their lost wheels and doors must not fly off again (fixed, not run yet)
- [x] Reaching a stop for real, by car or on foot, and what totals a car: one hit of 20 m/s or a second lost wheel (`StopZone`, `GarageRules`; compiles, tested, not run yet, placeholder numbers)
- [ ] Drive a run stop by stop: does each camp notice you, is it fair about what totals a car, and does someone who walks in get their loaner?
- [x] Split one repair between several players, who pledge towards it (compiles, tested, not run yet)
- [ ] Try a shared repair with two players, including one leaving after pledging
- [x] Weight distribution: `CarLoad` and `LoadBalance` (compiles, sums tested, not run yet)
- [ ] Playtest the F8 test loads: can you feel where the weight is?
- [x] Pass stowed cargo to `CarLoad`
- [x] Pass mod weights to `CarLoad`
- [x] Apply the other `CarBuildStats` to the car, and copy damage between `CarDamageState` and `CarDamageSummary` (compiles, sums tested, not run yet)
- [ ] Rebuild the test scenes and try every build from F10: models in place, springs following the wheels, a short car with a lift kit flipping, rocket misfires (E, P)
- [ ] Check builds online: a client sees the host change them, and so does someone who joins later
- [x] Call `CarDamageCopy` and set `CarFitter.Build` from the host object that owns the garages (compiles, not run yet)
- [x] Build Unity terrain and props from `MountainLayout`, one terrain per stage (compiles, sampling and placement tested, not run yet)
- [ ] Run **Downhill > Build Mountain Scene** and press Play: check seams, ramps, sign directions, surface colours, load time, and frame rate with all the trees (E, P)
- [ ] Check the mountain in a Linux build (terrain shaders, fog and tree instancing not stripped), opened with **Mountain** in the NetTest menu (E)
- [ ] Drive to the bottom, 7-8 km from the origin, and check for jitter (P)
- [ ] Drive a car-killer route: do the ledges feel sharp enough?
- [x] Build the mountain from the host's seed in the online game, and compare `Checksum()` when a client joins (`NetworkMountain`, `MountainAgreement`; compiles, tested, not run yet)
- [ ] Check it online: everyone lands at the top on the ground, a late joiner too, and the next mountain replaces the last
- [x] Grass, trees and scree grip less than the trail (`SurfaceGrip`; placeholder numbers, not run yet)
- [x] Make signs and trail markers fall over when hit (`KnockOver`; compiles, the fall is tested, not run yet)
- [ ] Drive into signs from different sides: do they fall away from the car, and look right on a slope?
- [x] Fog, ice and night (`MountainWeather`, `SurfaceGrip`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Try them with **Extra Modifiers** on the Mountain object: can you see far enough, is ice drivable, are headlights enough at night?
- [x] Rockslides and the logging truck (`SlidingRocks`, `LoggingTruck`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Try both: is there enough warning, does a car survive the rocks, and is being hit by the truck fair? Meeting it head-on at speed can total a car
- [x] Set par and storm times from each generated stage's `DriveSeconds` (the host passes them to `TryStartMountain`; the multipliers in `EconomyConfig` are placeholders)

### Models (made in Blender, not seen in Unity yet)

- [x] Junk car, wheel, three loaners, all 11 mods, cargo, rides, animals, scenery and camp props
- [ ] Look over **Downhill > Build Model Gallery**: size, direction, colours (E)
- [x] Joints on everything that should move: vehicles, animals, cargo, rides, signs and camp props
- [ ] Check in Unity that the joints import (gallery > Play), the glass is see-through and the lamps glow (E)
- [x] Animate the car: steering wheel, aerial, and doors, lids and bumpers knocked loose by crashes (compiles, swinging tested, not run yet)
- [ ] Tune the car animations by eye (`CarAnimator`; Shift+F12 springs everything)
- [x] Animal walk, gallop, graze and panic (`AnimalAnimator`; compiles, gaits tested, not run yet)
- [x] Animate the rest: cargo wobble, campfire, loaner parts (`RattleAnimator`, `CampfireAnimator`; compiles, sums tested, not run yet)
- [ ] Check them in the gallery (Play, last row) and tune how much parts rattle
- [x] Body panels are separate paint materials with default colours
- [x] Paint shop (**Paint and clothes** in the menu): 8 panels, 16 colours, saved and synced (compiles, not run yet)
- [ ] Try the paint shop alone and online: colours show at once, come back after a restart, and reach a client who joins later
- [x] Rust and other paint finishes: polished, matte, metallic, chrome and rusty (compiles, packing and rust pattern tested, not run yet)
- [ ] Look at each finish on every panel, on a loaner and in a Linux build: does the rust show, and does chrome have anything to reflect?
- [x] Check that paint saved before there were finishes still loads the same (E)
- [x] Player character: model, walk, run, carry, fall, talk, ragdoll, and a driver in every player's junk car (compiles, poses tested and drawn in Blender, not run yet)
- [ ] Check the player in Unity: ragdoll tumbling and getting up (gallery > Play, last row), driver's hands on the wheel, camera view with the higher roof
- [x] Put a driver in the loaners (`CarDriver`, `CarBody`; compiles, not run yet)
- [ ] Look at the driver in each loaner: seat, hands on the wheel, feet, headroom
- [x] Walk about on foot: a controller, a camera, getting in and out of the car, syncing (compiles, sums tested, not run yet)
- [ ] Tune sprinting: speed, and whether it needs a limit
- [ ] Try walking in both scenes: slopes, jumping, riding on a roof, being hit by a car, bailing out at speed, and a client joining while someone is on foot
- [ ] Walking over real lag (`Tools/lag.sh on 60`): is the delay bearable without client prediction?
- [x] Driving other people's cars: any empty one, and an owner can take theirs back below 18 km/h (`CarBoarding`, `BoardingRules`; compiles, rules tested, not run yet)
- [ ] Try it online: drive each other's cars, swap cars, take yours back, talk on the CB, total a borrowed car, and leave the game while someone drives yours. Does the driver look like the right person on every machine?
- [ ] Reach a camp in a borrowed car while its owner walks, and the other way round: is everyone in the right place, with the right car?
- [x] Emotes on foot and a payday celebration, posed in code instead of as Unity animation clips (`Emotes`, `PlayerPose.Emotes`; compiles, rules, wheel and poses tested, not run yet, placeholder lengths)
- [ ] Try every emote (hold G, comma or D-pad up): by mouse, right stick and number keys, on the host and a client. Do the poses look right from all sides, and does moving, a knock or opening a menu stop them?
- [x] Emotes for passengers, all but the dance, and a payday celebration that waits until the payout screen is closed (`EmoteRules.CanSit`, `NetworkRun.Emotes`; compiles, seated rules and poses tested, not run yet)
- [ ] Emote as a passenger in every body and on a roof, as host and client: arms through the roof or door, the other hand and the feet staying put, and grabbing the wheel stopping it
- [ ] Meet a quota on foot, with a client: does each player paid celebrate once, seen on every machine, when they close the payout, or the last page after the replay?
- [ ] Check that controls saved before there were emotes still load, and that Emote is left unbound if its key was already in use
- [x] On-foot animation: jumping, landing, carrying, turning, picking up, putting down and getting up (`WalkerMotion`, `WalkerPoser`, `HandOver`; compiles, tested, not run yet, placeholder numbers)
- [ ] Press Play in the model gallery and look at its last row. Then as host and client with `Tools/lag.sh on`: jump with each load, pick up, put down, stow, unload, be knocked over while carrying, and get up on a slope
- [ ] Look at the same on ice, on a moving car's roof, on the rope, and getting on and off rides. A client on a car roof is the likeliest place for twitching
- [ ] Join while someone is carrying something: they should simply hold it, with no picking up shown. In first person, look down while running and picking up
- [x] Player customisation: skin, headgear and clothes, on the paint shop's second tab (`PlayerLook`; compiles, packing tested, not run yet)
- [ ] Rebuild the test scenes and try it: one hat at a time, on foot and at the wheel, after a restart, and for a client who joins later
- [x] Show the fitted mods on the car (not seen in Unity yet)
- [x] Loaner bodies and stats on the car (`CarBody`, `BodyShape`; compiles, measurements tested, not run yet)
- [ ] Try each loaner from F10 and in a run: colliders, wheels, lights, cargo places, hitches, and nothing jumping when the body changes (E, P)
- [x] Ramp width: the model and its collider are now 5 m wide, as `MountainConfig` plans for

### Features

- [x] Cargo in the world: carrying it, stowing it on the boot or roof, damage, shaking loose, syncing (compiles, sums tested, not run yet)
- [x] Held cargo is solid, sprinting, and a prompt that fits its text (compiles, sums tested, not run yet)
- [ ] Try carrying the fridge and piano uphill, through trees and up to the car: do they catch or shove anything?
- [ ] Try cargo in both scenes: put it down on slopes, stow and unload, drive loaded, crash it loose, get knocked over while carrying; then online with lag, someone joining while it's held, and a player leaving while holding it
- [ ] Check in Unity that hands line up with carried items, and that a sprung boot lid doesn't swing through the item on it
- [x] Connect world cargo to `RunState`: ids, carrier, destination, delivery (`NetworkRun.World`; compiles, rules tested, not run yet)
- [ ] Take cargo off the board and deliver it in a car and by hand. Total the car on the way, and leave the game while carrying some: nothing may vanish or pay twice
- [x] Stowed cargo catching on branches, for the cargo rack (`CargoSnag`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Drive a loaded cargo rack through trees: is it clear why something came off?
- [x] Shared cargo strapped between two cars: the log and the sofa (`CargoStraps`; compiles, rules tested, not run yet)
- [ ] Try it with two cars: are the joints stable, does it hang clear of the ground, does it come off when a car is totalled or its player leaves, and does it pay both once? (P)
- [ ] Check that two cars can get to the log behind the tents in a camp
- [x] On foot: improvised sleds, being dragged behind a car (`Sled`, `RopeGrab`; run by script in Unity, placeholder numbers)
- [x] Trolley, sled and tray physics: they no longer take themselves for the ground, the air and the rider's feet slow them sideways too, cars hit the rider, and a crash throws the rider at the speed they were going (`Sled`, `SledMath`; run by script in Unity: a car at 20 m/s throws the rider off all four)
- [x] Hard landings count in full (`SledMath.Lands`, `landsAt`; run in Unity). Each runner only felt its half, and a trolley's landing was often softened away altogether. Off a mountain ramp at 10 to 12 m/s everyone stays on, at 14 or 16 too, and at 20 nobody does
- [x] The trolley's own physics: its castors shimmy above 8 m/s, it tips over in hard turns, and it rolls away when left empty on a slope (`TrolleyMath`, `Sled`; run by script in Unity, placeholder numbers)
- [x] Try the trolley in Unity, on the host and on a client, by script on a 12° slope: it leans past 6° after 1.4 s on a side key and throws the rider at 2.8 to 3 s, once. Brakes or the other key after 1.2 s save it. It can be ridden again, an empty one stops and sleeps, and those put out stay put
- [ ] A side key held 1.3 s and let go still tips the trolley at 7 m/s on 10° and at 7 and 11 m/s on 14°. On a car's rope it tips in a half-steer bend, which the other three survive. Fair? (P)
- [x] Steer the trolley, sled, tray and door by shifting weight, each with its own feel, with the rider's body leaning for everyone to see (`WeightMath`, `SledSpec`, `Sled.Pose`; run by script in Unity, placeholder numbers). Builds from before can't join
- [x] Try it in Unity, on the host, a client and a third player watching, and for someone who joins late: the body leans the same for everyone, the camera stays behind, left and right are as on the screen, and no ride hops or catches on a ramp's edge any more
- [ ] Judge by eye (P): do the feet look right on the ground when braking, and is first person steady enough?
- [ ] Judge by playing (P): is the trolley fair with the keyboard (in the sums 0.7 seconds on a key at speed is safe, and holding it tips it after nearly 3; with 25 kg in their arms on the steepest trails only braking is sure to save it); is the tray fun or only annoying (with keys it holds the trail up to about 8 m/s; at 10 or more a side key for 0.8 seconds turns it sideways, and the other key alone now catches it); is the door too slow
- [x] Ride a cart, a sled, a tray and a door as a client, and all four on the host. The rope was held from each ride on the host only
- [ ] Hold a car's rope on foot, and from a ride as a client. Ride with real lag (`Tools/lag.sh` needs sudo)
- [x] A tray turned sideways at 10 to 13 m/s is caught with the other key alone in 1.1 to 1.5 seconds. Holding that key for 2 more spins it the other way (`WeightMath`; run in Unity with real keys)
- [x] A runaway trolley knocks people over from 4.5 m/s, once, and never whoever has just left it (`Sled.Bowls`, `TrolleyMath.KnocksOver`; run in Unity)
- [x] Rides slide more on loose rock, off the trail and in icy weather, by the cars' own grip rules. On ice and loose rock a trolley slides out instead of tipping over, and nearly always on grass (`Sled.GripOn`, `SledMath.Footing`; run in Unity)
- [x] Getting off a ride above 5 m/s ends in a tumble, as out of a car (`SledMath.BailSpeed`; run in Unity)
- [x] On a client, an empty trolley that rolls is no longer drawn 4 cm too high (`NetworkLoosePart.loose`). Builds from before can't join
- [x] The final checks on all of this (2026-12-25): Check Everything, Check In Play Mode, a new `Builds/Linux`, and by script on real mountains, dry and icy with Extra Modifiers. A build from before is turned away with "Different versions"
- [x] No false throws at 15 to 20 m/s off the trail, along it or over the joins between stages. A tray was thrown at every join it crossed at 19 m/s, on level ground (`Sled.OnSeam`; fixed and run again in Unity)
- [x] Landing with a crate in the arms: kept at 85% of the ride's limit, dropped at 99%, thrown off at 108%, on all four
- [x] As a client: a hard landing on all four, jumping off at 9 m/s, catching a tray with the keys, and an empty rolling trolley, also for someone who joins while it rolls
- [x] A tree throws by the speed it takes off a ride, not by the share each part feels (`SledMath.Lost`; run in Unity). Head-on at 7 m/s it throws only a trolley's rider, and at 12 everyone. Before, a trolley stopped dead from 12 with its rider still in it
- [ ] Cars still count for less than they look, as each part of a ride only feels its share of the knock (P). Coming down on a car's roof at 8.5 m/s throws nobody, while the ground does from 6.7 to 7. Is that wanted?
- [ ] A trolley left to itself at 15 to 20 m/s on a dry mountain often tips over within a few seconds, on level ground too, from its castors (P)
- [ ] Judge by playing (P): is being bowled over by a trolley funny or only annoying, and is 4.5 m/s right; can the tray be saved too easily now; are the rides still fun on an icy mountain, where feet take over half as long again to stop them; and do landings throw you when you expect it?
- [x] Checkpoint camps and the cargo board: scenes and UI (`CampShapes`, `RunScreens`; compiles, placing tested, not run yet)
- [ ] Walk and drive round every camp: props on the ground, nothing in the way of cars or cargo
- [ ] Use every screen by mouse, keyboard and gamepad, at several window sizes, on the host and a client. Opening one at speed puts the handbrake on: is that right?
- [x] The storm in the world: a wall of cloud, dark sky, fog, snow, wind and a warning (`MountainStorm`, `StormMath`, `NetworkStorm`; compiles, sums and sound tested, not run yet, placeholder numbers). It has no effect on play
- [ ] Look at it with **Storm** ticked on the Mountain object, then in a run on the host and a client, by day, in fog, at night and in a Linux build: is it seen and heard coming, can you still drive inside it, what is the frame rate, and is the sky clear in every camp?
- [ ] What the storm does when it catches someone, once that is decided below (`NetworkStorm.PlayerCaught` is ready for it)
- [x] Quota check and payout screens (`RunScreens.Results`; compiles, texts tested, not run yet)
- [x] Base garage: scene and UI, including handing mods and spares to teammates (`RunScreens.Places`; compiles, rules tested, not run yet)
- [ ] Play a whole mountain with the screens alone, without the **Run** test panel
- [x] Mod effects: rollover, tow strength, rocket misfires, and a grip hook for loose ground (compiles, not run yet)
- [x] Wheelbase visuals: the body bends to fit the axles (`BodyStretch`, `StretchMap`; compiles, sums tested, not run yet)
- [x] Extra cargo places, up to six with a long car and a cargo rack, and winch self-recovery (`CargoPlaces`, `Winch`; compiles, sums tested, not run yet)
- [x] Rocket misfire sound, flame and rumble (`RocketEffects`; compiles, sound tested, not run yet)
- [x] Smashed windshield, doors torn right off, lost mods (compiles, rules tested, not run yet)
- [ ] Look at the short and long cars: arches round the wheels, no gaps or twisted parts, driver in place (E)
- [ ] Fill all six cargo places and drive: do items overlap or sink into the roof? (E)
- [ ] Winch a stuck car off a ledge, on the host and on a client
- [ ] Hear and see the rocket misfire, on both machines
- [ ] Try Shift+F4, F5 and F6: can you still see through the cracks, and does the garage charge for the door and forget the mod?
- [x] Loose doors and bonnets affect driving (`PanelEffects`, `LoosePanels`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Drive with an open door on each side and an open bonnet (Shift+F12), fast and through trees: can you feel each one and tell what it is, and does a hard snag tear the door off?
- [x] Scavenging: pick up lost wheels, doors and mods, strip wrecks, fit or hand over spares (`LoosePart`, `TeamRun.Salvage`; compiles, rules tested, not run yet)
- [ ] Try it with two players: take a part someone else lost, strip a wreck and a wrecked loaner, fit a wheel, and hand over a spare. Nothing may double or vanish, for someone who joined late too
- [x] Animals in the world: where they appear, wandering, fleeing cars, being ridden (`MountainLife`, `AnimalMind`; run by script in Unity)
- [ ] Ride each animal, alone and as a client (goat, cow and pig get on, steer and get off by script, on the host): steering, getting off, being thrown, and riding into a camp with cargo
- [x] Off-road surfaces that read at a glance: grass, scree, tree lines, cliffs (`GroundPaint`, `GroundCover`; compiles, sums tested, not seen yet)
- [ ] Check them at speed, in fog and in a Linux build, and the frame rate with all the ground cover
- [x] Save a Season or Endless run at the garage, and Continue (`RunSave`, `RunSaveFile`, `NetworkRun.Save`; compiles, tested, not run yet)
- [ ] Buy something, quit at the garage, and Continue: the same money, car, damage, mods and spares? Then quit half-way down a mountain, and Continue
- [ ] Continue with a client who was already connected, and with one who joins after: does each get their own car, name, colour and mute? Then the warning before a save is replaced, by mouse and gamepad
- [ ] Win or be fired, and check that Continue is gone. Play a mountain of the day, and check that the save is still there. Does the game hitch when it saves?
- [x] A strip on the left with the camps, the storm, the crew and the distance to the next camp (`RouteStrip`, `RouteProgress`; compiles, tested, not run yet, placeholder sizes)
- [ ] Look at the strip on the way down, also at 150% text size: is it right, readable, and clear of the dashboard and the net menu?
- [x] A ready check at the garage, the start line and the camps. The host can always set off anyway (`ReadyCheck`; compiles, tested, not run yet)
- [ ] Try it with two or more players, with one leaving and one joining late. The host must never have to wait
- [x] Watching teammates from camp, with your ears staying in camp (`SpectateCamera`, `WatchRules`, `Ears`; compiles, tested, not run yet, placeholder distances)
- [ ] Watch a car and a walker, and end it every way: moving, Escape, a menu, being shoved, them arriving or leaving, the next stage. Is the view right afterwards in first and third person, and do you hear camp voices meanwhile?
- [x] Clear away knocked-off wheels, doors and mods, once they are old and nobody is near (`Leftovers`; compiles, tested, not run yet)
- [x] Take fog and night away when the team is back at the waiting slope (`MountainWeather`; compiles, not run yet)
- [ ] Check that fog, night and ice end at the waiting slope and come back on the mountain
- [x] Season and Endless: mode select, win and fired screens (compiles, not run yet)
- [ ] Win a Season and get fired, both ways, and start another run after each
- [x] Style bonuses for big air, near misses and rescues, with limits against farming (`StuntJudge`; compiles, rules tested, not run yet, placeholder numbers). They go to the player's own wallet and don't count towards the quota
- [ ] Drive for each stunt: is it noticed when you would expect, never when you wouldn't, and does the pop-up and till sound reach everyone?
- [x] Escort pay: 10% extra for cargo that had a teammate close by for most of the way (`RunState.TickEscorts`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Deliver cargo with a second car close behind, and again with that player as a passenger instead: only the first should pay extra
- [x] Live cargo: a pig that breaks out of a battered crate and has to be caught (`LiveCargo`, `NetworkRun.Road`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Let the pig out on the host and on a client: can it be caught, does it pay once and less, and does a late joiner see it? Leave one behind too (E for its prefab)
- [x] A report after each mountain of what went wrong and who did it (`IncidentLog`; compiles, rules, words and packing tested, not run yet)
- [ ] Read it after a messy mountain: does it blame the right thing and the right player?
- [x] Passengers: a seat beside the driver and a place on the roof, with leaning, grabbing the wheel and sliding over to it (`CarSeat`, `PassengerRules`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Ride in and on every body, as the host and as a client: seat, hands, camera, getting out, voice without the CB, and being thrown off the roof
- [ ] While someone rides along: total the car, take a loaner, reach a camp, go up a mountain, and have the driver get out, leave or be kicked. Nobody may be stuck, lost or left weighing the car down
- [ ] Grab the wheel as a passenger over real lag: is it funny or only annoying?
- [x] New players can join at any time. Mid-stage they start on foot beside the crew, and get a loaner at the next camp (`RunState`, `NetworkRun.World`; compiles, rules tested, not run yet)
- [ ] Join mid-stage and at a camp with a new player (`-player 2` for a second copy on one machine), and leave and rejoin as them
- [x] Mountain of the day: one mountain, the same for everyone that day in UTC, with your best kept (`DailyMountain`; compiles, tested, not run yet)
- [ ] Play it to the end on two machines: same mountain, right end screen, and the best is still there after a restart
- [x] Names and distances over teammates, with a note when one is in trouble (`TeammateTags`, `TagRules`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Check them in fog, among trees, with someone on foot, riding along, upside down and far behind: helpful or clutter?
- [x] Kicking a player, and mute and volume for each one (`RunScreens.Crew`, `VoiceMix`; compiles, rules tested, not run yet)
- [ ] Kick a client who carries cargo, has pledged money, drives a borrowed car or has passengers. They must be told why and not get back in. Mute one: nothing of theirs is heard, and other sounds stay up
- [x] Carry weight, stumbling, steps, ice, and hold Flip to get unstuck (`CarryMath`, `UnstuckRules`; compiles, tested, not run yet, placeholder numbers)
- [ ] Jump, land and turn with every load: does the weight show, and does sprinting into a wall make you stumble without being annoying? Then low ledges, and standing and walking on an icy slope
- [ ] Get unstuck as host and client: on foot with cargo, with a passenger, in a borrowed car, towing, with strapped cargo, from a ravine and beside a camp. Nothing may be lost, doubled or paid twice
- [x] Flipping only when tipped over or stuck, a handbrake that holds on slopes, and steering keys that ease in (`FlipRules`, `HandbrakeMath`, `KeyRamp`; compiles, tested, not run yet, placeholder numbers)
- [ ] Flip a car on its roof, on its side and hung up on two wheels, and mash the button on a slope
- [ ] Put the handbrake on on a slope: alone, on a rope with a car hanging from it, being towed, and with a menu open. Does it stay put without shaking or turning, and do handbrake turns still work?
- [ ] Drive with the keys and with a gamepad: is steering better than before with keys, and the same with a stick?
- [x] Look round while driving in third person, and a camera that stays out of the scenery (`FollowCamera`, `ViewMath`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Try the camera on steep slopes, among trees, towing, and switching between first and third person. Does it cut when a car is rescued, but never while driving fast, falling or lagging?
- [x] Dashboard for the car you are in, and a tag on your own car (`DriverHud`, `DamageWords`; compiles, words tested, not run yet). The debug overlay is off until F1
- [ ] Check the dashboard as host, client and passenger, and in a borrowed car: right speed, damage, load and rope?
- [x] One source for the car's instruments (`CarReadings`), and on the dashboard a rev counter with gear, slope and lean gauges, and lights for brakes, engine, loose wheel, headlights and handbrake. By script in a Linux build: host, client and passenger agree, and it fits at 1080p and 720p at both text sizes
- [ ] Judge the instruments while driving: do the lights come on at the right time, do 25° and 40° suit the lean's warning, and is the rev counter worth its room? The numbers are in `DashRules`
- [x] At 150% text size a prompt overlapped the connection box at the bottom left. It goes over it now
- [x] Dashboard, prompts and hints at 1280x720, 1280x800, 1440x1080 and 1920x1080, at both text sizes: nothing overlaps or is cut off
- [x] At 150% on 1280x800 and 1440x1080, a hint beside a full damage list was drawn over the player's own car. It goes on the left now, and stays there while it is up (`HintRules.Place`; compiles, tested, not run yet)
- [ ] Look at a long hint beside a full damage list at 150% on 1280x800, 1440x1080 and in a 960x540 window, where its letters are smaller: readable, and clear of the car, the route strip, the prompts and quick chat?
- [x] The gauges in each loaner, a body swap with the lights on, and both doors gone, by script in a Linux build
- [x] Wheel dust, skid marks and engine smoke (`DriveEffects`, `WheelTracks`, `SkidMarks`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Look at the dust and marks on every surface and on ice: rolling, sliding, on the handbrake and braking hard. Do marks lie flat on the ground, fade, and stop at jumps, a flip, getting unstuck, a body swap and a lost wheel, as host and as a client with lag?
- [ ] Slide at top speed and with the rocket, as host, with VSync off: are the marks unbroken?
- [ ] Batter the engine on all four bodies: does the smoke begin with the engine light, come out ahead of the cab, and end after a repair? In first person, as driver and passenger, also while accelerating hard: is it noticed, and can you still drive? Then total a car, and join late
- [ ] Look at them at night, in fog, in the storm and in a Linux build (nothing pink), and check the frame rate with four cars on Low and a Steam Deck
- [ ] Run Check Everything and Check In Play Mode again: they now look for the dust's material and for `DriveEffects`
- [x] Names, colours that stay with the player, Rejoin, and why a connection ended (`PlayerNames`, `PlayerRoster`, `JoinRequest`, `ConnectionEnd`; compiles, tested, not run yet)
- [ ] Leave and rejoin at the garage and mid-stage: same money, car, damage, name and colour? Does a late joiner see everyone's? Then a kick, the host quitting, a wrong address and an old build: is each box right?
- [x] The host lets go of the controls of a player who drops out (`InputWatch`, `NetworkWalker`; compiles, tested, not run yet)
- [ ] Pull a client's network cable at full throttle, and while walking: do they coast and stop? With `Tools/lag.sh on`, a held key must never cut out, and each press of jump, flip or tow must work exactly once
- [x] Throwing, dropping and turning what you carry, and "No room here" when it can't be put down (`ThrowMath`, `WalkerHands`, `WorldCargo.TryLetFly`; compiles, tested, not run yet, placeholder numbers)
- [ ] Throw, drop and turn each item, uphill, at walls, and beside and onto cars, as host and as a client with lag. Does it go where you look, does a client see it jump on release, and does a turned item stow, unload and reach a late joiner the right way round? (P)
- [ ] Throw as the stage ends, as a new run replaces this one, and pull a client's cable while they wind up. Nothing may be lost, doubled or paid twice, with the china and the pig too
- [ ] Hold a throw and open a menu, a wheel or the talk button, get in a car, and be knocked over: never a throw nobody asked for, nor the lights switched by it
- [x] Pushing a car by hand and righting one that lies on its side (`CarPush`, `PushMath`, `Righting`; compiles, tested, not run yet, placeholder numbers)
- [ ] Push parked, driven, towed and loaded cars, alone and together, on slopes and ice: does it help without launching or creeping, and does a parked car stay where it is left? (P)
- [ ] Right a car with two people: empty, loaded, strapped, on a rope, with someone inside, and with someone standing where it comes down. Nobody may be crushed or stuck, and no crash or stunt counted
- [x] Climbing ledges up to 1.1 m by jumping at them (`MantleMath`, `PlayerWalker.FindLedge`; compiles, tested, not run yet, placeholder numbers)
- [ ] Climb rocks, crates, cars and a car's roof, with and without cargo, under a roof, beside a wall and in a ravine. Then be hit, get unstuck, get in a car or leave half-way up. Does everyone see a climb, not a jump? (P)
- [x] Getting in and out of cars, and on and off the roof, shown as a half-second move with the door opening. Control still passes at once (`CarEntrance`, `BoardingMoves`; compiles, timing tested, not run yet, placeholder numbers)
- [ ] Get in and out of each body from both sides, slide over from the passenger's seat, and use the roof, in both views, as host and as a client with lag. Then bail out, be wrecked, be put elsewhere and fit a roll cage half-way: nobody may be left hanging and no door left open. A late joiner should see no old moves (P)
- [x] The door opens on the side a passenger gets out on, on clients too, and none for someone put behind the car or on its roof (`CarEntrance`, `BoardingMoves.DoorSide`; compiles, tested, not run yet)
- [ ] Get out as a passenger on the left (block the right side), on the right, and with both sides blocked, parked and at 3 to 4 m/s in a turn, in the long car too, seen by the host, by that client and by another, also with `Tools/lag.sh on 60`: does the right door open, and soon enough? A late joiner should see none, and nor should anyone with the car on its side
- [x] Giving a teammate a hand by holding Use: up a ledge or bank of up to 2 m, or on to their feet sooner (`HelpingHand`, `HelpMath`; compiles, tested, not run yet, placeholder numbers)
- [ ] Pull someone up a ledge and a bank, empty-handed and carrying, as host and client with lag. Is there room often enough, do both poses, the prompt and the hint fit, and does walking away or jumping let go? It must not work on ravine or edge rock. Let go half-way: they drop up to 2 m (P)
- [ ] Help up someone who lies on the ground: are they on their feet clearly sooner?
- [x] Pings: look here, good line, avoid and need a tow, and six short phrases behind the same button (`PingRules`, `PingWheel`, `QuickChat`, `PingMarkers`; compiles, tested, not run yet, placeholder numbers)
- [ ] Ping on foot, driving and as a passenger, in both views: does it land where you look, follow a car, stay readable in fog and at 150% text, and go at the end of the stage, on leaving and on Continue? Can a late joiner see it?
- [ ] Use both wheels by mouse, stick and number keys. Muting someone must hide their pings and phrases, and the sounds must stay under voices
- [x] Hints the first time something matters, with throwing, pings, righting a car and steering a sled among them (`HintRules`, `Hints`; compiles, tested, not run yet, placeholder times)
- [ ] Play as a new player: does each hint come when it helps, once, with your own keys, and clear of prompts and markers at 150% text and on a 4:3 screen? Settings can show them all again
- [x] Brake and reversing lamps (`LampRules`, `CarLights`; compiles, tested, not run yet)
- [ ] Look at them by day and night on all four bodies and each wheelbase, the hearse above all, on a client and for a late joiner (P)
- [x] Career totals in the menu, kept on each player's machine (`Career`, `CareerFile`, `CareerKeeper`; compiles, tested, not run yet). They unlock nothing
- [ ] Finish a mountain as host and as client, and look at the totals. They must count it once, also after Continue and for the mountain of the day played twice, and be there after a restart
- [x] An audit of the networking: never more than four players, held cargo no longer sends its place, and pedals go out at most about 60 times a second (compiles, partly tested, checked against Netcode's source, not run yet)
- [ ] As a client, watch cargo being picked up, stowed, unloaded, thrown, dropped and knocked off, join while some is held, and have someone leave the game holding an item. It must never flash or slide from where it was picked up. **The riskiest change of this round**
- [ ] With three players in, have two more join at the same moment: one gets in and one is told the crew is full. Then cancel a join while the host is loading: no ghost player or car
- [ ] Steer with a gamepad as a client at a high frame rate: smooth, with nothing lost?
- [x] An audit of money, cargo and saves, with a simulation that plays random runs and checks the books after every action (`SeasonSimTests`, `Tools/run-simulation.sh`; tested, the online part not run yet)
- [ ] Join mid-stage, then have the last driver quit: the newcomer's car becomes a loaner at once
- [ ] Leave a sofa in camp while others still drive in, then escort it to the next: it earns the escort pay
- [x] A mod knocked off at the garage is laid out beside a car again after going on with a save, where it used to be lost (`NetworkRun.PutBackMods`; compiles, saving tested, not run yet)
- [ ] Knock a mod off at the garage, quit, and continue: is it on the ground near the first player's car, once, in reach, looking right for a client too, and theirs who picks it up? Do it twice in a row
- [x] A limit on voice for each speaker, over twice what talking makes (`VoiceLimit`; compiles, tested, not run yet)
- [ ] Talk for a few minutes with lag on: no words may be missing that weren't before
- [ ] Later: save crash clips as video with the voices in them. Everyone recorded has to agree to it first
- [ ] Later: narrower stages with choke points. Decide after a playtest with four cars, then with two cars of two

## Linux and polish

- [x] Gamepad input through the Input System, merged with the keyboard (written, compiles against the real Input System source, not run yet)
- [x] Rumble: crashes, landings, lost wheels, the rope (tying on, taut, snapping), rough ground, sliding, a loose wheel wobbling. Native Linux evdev backend with passing tests
- [x] Rumble no longer gives an error on quitting or outlives a play in the editor, and the test mountain's paint is saved with it (compiles, not run yet)
- [ ] Play twice in the editor with a gamepad and quit: rumble both times, no errors, and menu buttons still have frames. Is the trail still painted after reopening the project? (E)
- [ ] Try rumble on a real controller on Linux (Settings > Sound > Test heavy or light) and tune the strengths in `CarHaptics`
- [ ] Steam Input rumble backend, used when running under Steam (Steam Deck)
- [x] Rebindable controls and a controls screen (F11): Input System actions per player, interactive rebinding with swap on conflict, required actions that block saving, saved to `Controls.json` (written, compiles, logic tests pass, not run in Unity yet)
- [x] Controls: mouse buttons, Jump of its own, look back, hold or toggle for sprint, prompts for the last device used, and Throw and Ping (`ControlLayout`, `InputState`, `DeviceWatch`; compiles, tested, not run yet)
- [ ] Start with a `Controls.json` from an older version: do old rebinds still work, and does the Controls screen say what was left unbound?
- [ ] Bind each mouse button without pressing a menu button under it. A click that closes a screen, skips a replay or returns to the window must do nothing else
- [ ] Look back in every view: behind and inside the car, on foot, on slopes and among trees. Try each way of sprinting with stopping, falling, sitting down and menus. Do prompts follow the device you use?
- [ ] Get in while holding sprint on a gamepad (it is the horn's button): no honk until you press it again
- [ ] Try rebinding in both scenes, and check that saved rebinds come back after a restart (E)
- [ ] Test on Wayland and X11, and on AMD and NVIDIA drivers
- [ ] Steam integration with Linux support (lobbies, invites)
- [x] End-of-run awards (`RunAwards`; compiles, tested, not run yet)
- [x] A best-crash replay beside the awards (`Replay/`, `NetworkCrashReplay`; compiles, recording, scoring and packing tested, not run yet, placeholder numbers)
- [ ] Run **Downhill > Build Test Scenes** first, as an old run prefab has no replay. Then end a run after a few crashes, with a client: does it start by itself on both, show the same crash, and leave the game as it was when skipped?
- [ ] Look at the replay: ground and props in the right place, wheels on the ground, thrown parts, a loaner, a player who has left, the camera's view among trees, a clear day even if the mountain has fog or night, its weather back afterwards, and the frame rate with two cameras drawing
- [x] The logging truck and rockslide rocks in the replay (`GhostTruck`, `CrashTheatre.CopyRock`; compiles, recording and packing tested, not run yet)
- [ ] Crash into the truck, and into a rockslide, as host and client: are they in the replay, where they were, the right way round, with wheels turning, and touching the car at the hit?
- [ ] Did it pick the crash the crew would have? If not, tune the points in `ReplayConfig`
- [x] Gamepad and keyboard navigation of the Controls and paint screens, as the run's screens have (compiles, focus tested, not run yet)
- [ ] Use both with only a gamepad and only a keyboard: open them from the run's screens, rebind A, B, Enter and an arrow key, cancel a rebind, and let one time out. Nothing may be pressed or closed by the button that was bound
- [x] Generated sounds for cars, crashes and cargo, mixed so that voices stay clear (`Sound/`, `CarSound`; compiles, sounds and mixing tested, not run yet, placeholder levels). Nobody has heard any of them
- [ ] Listen to every one of them: each body's engine and horn, surfaces, crashes, loose parts, each kind of cargo, the pig and the till. Do they fit, loop without a click and stay bearable for an hour?
- [ ] Check the mix with four cars and people talking: do engines make way for voices, on the CB and nearby, and come back? Does the game stutter in its first seconds, while the sounds are made?
- [x] A horn, which a hard crash can jam (`CarHorn`, `HornJam`; compiles, tested, not run yet, placeholder numbers)
- [ ] Try the horn on every body and from a client, get it stuck, and thump it free. Check that it is unbound for anyone who already used its key
- [x] Footsteps on each surface, jumps and landings (`FootSounds`, `FootWatch`, `FootNoise`; compiles, tested, not run yet, placeholder levels). Nobody has heard them
- [ ] Listen to steps on every surface, with and without a load, and to landings. Are there none while standing still, under lag or on a car roof, and do voices stay clear?
- [x] Picture quality presets: Low, Medium, High and Steam Deck (`QualityRules`, `GraphicsQuality`; compiles, rules tested, not run yet, placeholder numbers)
- [ ] Look at each preset in a Linux build: shadows still drawn, trees not popping up in clear weather, the same view in fog on all of them, and the frame rate on a Steam Deck
- [ ] Check that playing in the editor with a lower preset leaves the files in `Assets/Settings` as they were
- [x] See-through glass: the import step that clears it was never called with URP (`ModelImportSettings`; compiles, not seen in Unity yet)
- [ ] After models reimport, look through every windscreen and window from inside and outside, whole and smashed, on all four bodies, in the editor and a Linux build (E)
- [ ] The same fix switches on glowing lamps, the rocket's flame and batched scenery: check their brightness and the frame rate
- [x] First person, on C, quote or D-pad down, with a field of view setting (`FirstPerson`, `ViewMath`; compiles, sums and sight lines tested, not run yet, placeholder numbers)
- [ ] Try first person as driver and passenger in every body, on a roof, on foot and on each ride, as host and client: height, clipping, comfort, your own head hidden but its shadow there, and others still seeing it
- [ ] In first person, check carrying, prompts and picking things up, the emote wheel, tumbling, teleports, menus, the replay, and getting in and out. Then check that third person is as it was

- [x] A menu on Escape or Start, with settings, leave and quit (`PauseMenu`, `SettingsScreen`; compiles, rules tested, not run yet)
- [ ] Open and close it by mouse, keyboard and gamepad, before hosting and in a game, over each screen, the emote wheel, F10 and the connection box. Escape must close one thing at a time, and the mouse must be free in every screen and held again after
- [ ] Leave as host and as client, and quit, in the editor and in a build
- [x] Settings for sound, microphone, rumble, screen, text size, both cameras, the mouse and stick, and units (`GameSettings`, `SettingsRules`, `DisplaySettings`; compiles, rules tested, not run yet)
- [ ] Try every setting: does it work at once, in the car and on foot, and after a restart? Do volumes reach the CB and voices, and does the microphone's bar move while talking?
- [ ] Change resolution and window mode on X11 and Wayland. Does it go back after 15 seconds, and at the next start after quitting half-way?
- [ ] Read the menus, dashboard and prompts at 150% text size, at 720p, 1080p and 1440p: does anything overlap or get cut off?

## Ideas for later

From a review of what the game is missing (2026-12-24). The rest of it is built.

- [ ] After playing online: carrying one item between two people, and client prediction

## Decisions needed

- [ ] Steam App ID: test with 480 or buy one
- [ ] MVP scope
- [ ] Working title
- [ ] Art direction, camera and tone
- [ ] Whether rolling just past a camp should count as arriving. It does up to 30 m, but cargo is only handed in inside the camp
- [ ] Whether the run ends if the last player with a car disconnects (it goes on now)
- [ ] What happens to a player who dies again on foot (right now they would hold up the whole team at camp)
- [ ] What the storm does when it catches the team
- [ ] Which shortcuts get signs (for now, the easier ones to spot: visibility 0.5 and up)
- [ ] Whether crewmates can load and unload each other's cars (only the owner can now)
- [ ] Whether a mod knocked off should ever be lost for good. Anyone can pick it up now, until it is cleared away (nobody within 60 m for 10 minutes) or the mountain ends
- [ ] Whether totalling a borrowed car should charge its owner. It does now: they lose the car and pay for the repairs
- [ ] Whether paint and clothes are free, bought at the garage, or unlocked (free for now)
- [ ] What happens to cargo lost off the mountain (it goes back to where it started for now)
- [ ] Whether a straggler quitting should let the others keep the full crew bonus (right now it does)
- [ ] Whether getting unstuck should cost money or time (free for now, once every 30 seconds)
- [ ] Whether there should be health, reviving or downed teammates. It goes with dying again on foot
- [ ] Whether anything unlocks between runs. It goes with whether paint and clothes are free
- [ ] Whether a saved run may be loaded as often as you like. It can now: quitting half-way down a mountain and continuing starts that mountain again from the garage, with what you had there
- [ ] Whether crashes should wear mods down. `GarageRules.WearMod` is there but nothing calls it, so mods never wear and always sell for the full 50%, though the spec lets the price fall with their condition
- [ ] The placeholder prices and quotas in `EconomyConfig` and `GarageConfig`. No numbers have been changed yet. A made-up crew (`Tools/run-simulation.sh balance`, 4,000 games a row) finishes a five-mountain season this often:

  | Players | Careful | Average | Clumsy | Average crew's earnings a mountain |
  |---|---|---|---|---|
  | 1 | 68% | 2% | 0% | about $900 |
  | 2 | 99% | 96% | 58% | about $3,100 |
  | 3 | 100% | 99% | 94% | about $4,000 |
  | 4 | 100% | 100% | 99% | about $4,700 |

  - Quotas are $800 to $2,000 whatever the size of the crew, so alone it is very hard and with three or four hardly a threat. One wreck gets a solo player fired, and they can't take two-car cargo
  - In Endless the quota rises $300 a mountain while cargo never gets dearer. Average crews of 2, 3 and 4 last about 14, 20 and 24 mountains
  - These are guesses, not playtests. An average crew loses 7% of its items and totals 6% of its cars on each stage, with knocks averaging 0.35 of a hard crash. It fills the cars with the dearest cargo, buys no mods, repairs what it can afford and chips in everything. Everyone arrives, there is no escort or style pay, and whether things fit is ignored
- [ ] The other open questions listed at the end of DesignSpec.md
