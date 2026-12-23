# TODO

In rough order. Design is in [DesignSpec.md](DesignSpec.md), tech decisions in [TechNotes.md](TechNotes.md).

Last updated: 2026-12-23

## Now: first runs in Unity

- [x] Activate the Unity license and open the project (2026-12-23)
- [ ] Commit what Unity made on first open: `.meta` files, scenes, prefabs, `Assets/Settings` and the package lock file
- [x] Move from the deprecated built-in pipeline to URP, in linear colour (`RenderPipelineSetup`; compiles, not seen in Unity yet)
- [ ] Check the URP look: nothing pink, see-through glass, paint colours, lamps, headlight and campfire brightness
- [ ] Run **Downhill > Build Test Scenes** and press Play in both TowTest and NetTest
- [ ] Run `Tools/build-linux.sh` and launch the build on Linux
- [x] Commit the work so far

## Towing prototype (milestone 1)

- [x] In-game tuning panel (F10) that saves to JSON and bakes into the prefab, so tuning works in Linux builds
- [ ] Tune the handling by feel: grip, suspension, motor, top speed
- [ ] Tune the rope: length, stretch, snap force
- [ ] Try towing the wreck down the trail with two players, and answer the spec's question: are two cars tied together fun?
- [ ] Feel every damage type with the F-key debug keys and check each one changes driving in a way you can tell
- [ ] Check flipping, the upright reset and a knocked-off wheel rolling away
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
- [ ] Try the CB with a real microphone (F10 > Hear myself), then between two machines
- [ ] Proximity voice on foot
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
- [ ] Rebuild the test scenes, host NetTest and play a run from the **Run** panel: buy and fit a mod, total a car, get a loaner, repair, meet the quota or be fired
- [ ] The same with a client: they see it all, can buy and repair, and get their money, car and damage back after leaving and rejoining mid-run
- [ ] Reaching a stop for real instead of from the panel, and what totals a car
- [ ] Split one repair between several players (now whoever asks pays for the parts they pick)
- [x] Weight distribution: `CarLoad` and `LoadBalance` (compiles, sums tested, not run yet)
- [ ] Playtest the F8 test loads: can you feel where the weight is?
- [x] Pass stowed cargo to `CarLoad`
- [x] Pass mod weights to `CarLoad`
- [x] Apply the other `CarBuildStats` to the car, and copy damage between `CarDamageState` and `CarDamageSummary` (compiles, sums tested, not run yet)
- [ ] Rebuild the test scenes and try every build from F10: models in place, springs following the wheels, a short car with a lift kit flipping, rocket misfires
- [ ] Check builds online: a client sees the host change them, and so does someone who joins later
- [x] Call `CarDamageCopy` and set `CarFitter.Build` from the host object that owns the garages (compiles, not run yet)
- [x] Build Unity terrain and props from `MountainLayout`, one terrain per stage (compiles, sampling and placement tested, not run yet)
- [ ] Run **Downhill > Build Mountain Scene** and press Play: check seams, ramps, sign directions, surface colours, load time, and frame rate with all the trees
- [ ] Check the mountain in a Linux build (terrain shaders, fog and tree instancing not stripped), opened with **Mountain** in the NetTest menu
- [ ] Drive to the bottom, 7-8 km from the origin, and check for jitter
- [ ] Drive a car-killer route: do the ledges feel sharp enough?
- [ ] Build the mountain from the host's seed in the online game, and compare `Checksum()` when a client joins
- [x] Grass, trees and scree grip less than the trail (`SurfaceGrip`; placeholder numbers, not run yet)
- [x] Make signs and trail markers fall over when hit (`KnockOver`; compiles, the fall is tested, not run yet)
- [ ] Drive into signs from different sides: do they fall away from the car, and look right on a slope?
- [x] Fog, ice and night (`MountainWeather`, `SurfaceGrip`; compiles, sums tested, not run yet, placeholder numbers)
- [ ] Try them with **Extra Modifiers** on the Mountain object: can you see far enough, is ice drivable, are headlights enough at night?
- [ ] Make the other modifiers do something: rockslides, logging truck
- [x] Set par and storm times from each generated stage's `DriveSeconds` (the host passes them to `TryStartMountain`; the multipliers in `EconomyConfig` are placeholders)

### Models (made in Blender, not seen in Unity yet)

- [x] Junk car, wheel, three loaners, all 11 mods, cargo, rides, animals, scenery and camp props
- [ ] Look over **Downhill > Build Model Gallery**: size, direction, colours
- [x] Joints on everything that should move: vehicles, animals, cargo, rides, signs and camp props
- [ ] Check in Unity that the joints import (gallery > Play), the glass is see-through and the lamps glow
- [x] Animate the car: steering wheel, aerial, and doors, lids and bumpers knocked loose by crashes (compiles, swinging tested, not run yet)
- [ ] Tune the car animations by eye (`CarAnimator`; Shift+F12 springs everything)
- [x] Animal walk, gallop, graze and panic (`AnimalAnimator`; compiles, gaits tested, not run yet)
- [x] Animate the rest: cargo wobble, campfire, loaner parts (`RattleAnimator`, `CampfireAnimator`; compiles, sums tested, not run yet)
- [ ] Check them in the gallery (Play, last row) and tune how much parts rattle
- [x] Body panels are separate paint materials with default colours
- [x] Paint shop (F12): 8 panels, 16 colours, saved and synced (compiles, not run yet)
- [ ] Try the paint shop alone and online: colours show at once, come back after a restart, and reach a client who joins later
- [ ] Decide whether paint is free, bought at the garage, or unlocked
- [ ] Rust and other paint finishes
- [x] Player character: model, walk, run, carry, fall, talk, ragdoll, and a driver in every player's junk car (compiles, poses tested and drawn in Blender, not run yet)
- [ ] Check the player in Unity: ragdoll tumbling and getting up (gallery > Play, last row), driver's hands on the wheel, camera view with the higher roof
- [ ] Put a driver in the loaners once they can be driven (seats, pedals and headroom are ready)
- [x] Walk about on foot: a controller, a camera, getting in and out of the car, syncing (compiles, sums tested, not run yet)
- [ ] Tune sprinting: speed, and whether it needs a limit
- [ ] Try walking in both scenes: slopes, jumping, riding on a roof, being hit by a car, bailing out at speed, and a client joining while someone is on foot
- [ ] Walking over real lag (`Tools/lag.sh on 60`): is the delay bearable without client prediction?
- [ ] Getting into other cars (only your own works now), which loaners will need
- [ ] Emotes and set pieces (wave, dance, payday) as Unity animation clips
- [ ] Player customisation: skin, helmets, clothes
- [x] Show the fitted mods on the car (not seen in Unity yet)
- [ ] Loaner bodies and stats on the car
- [x] Ramp width: the model and its collider are now 5 m wide, as `MountainConfig` plans for

### Features

- [x] Cargo in the world: carrying it, stowing it on the boot or roof, damage, shaking loose, syncing (compiles, sums tested, not run yet)
- [x] Held cargo is solid, sprinting, and a prompt that fits its text (compiles, sums tested, not run yet)
- [ ] Try carrying the fridge and piano uphill, through trees and up to the car: do they catch or shove anything?
- [ ] Try cargo in both scenes: put it down on slopes, stow and unload, drive loaded, crash it loose, get knocked over while carrying; then online with lag, someone joining while it's held, and a player leaving while holding it
- [ ] Check in Unity that hands line up with carried items, and that a sprung boot lid doesn't swing through the item on it
- [ ] Connect world cargo to `RunState` (ids, carrier, destination, delivery)
- [ ] Stowed cargo catching on branches, for the cargo rack
- [ ] Shared cargo strapped between two cars
- [ ] On foot: improvised sleds, being dragged behind a car
- [ ] Checkpoint camps, the cargo board and loaner cars: scenes and UI
- [ ] The storm in the world, and what it does when it catches someone
- [ ] Quota check and payout screens
- [ ] Base garage: scene and UI
- [x] Mod effects: rollover, tow strength, rocket misfires, and a grip hook for loose ground (compiles, not run yet)
- [ ] Wheelbase visuals: only the axles move, so wheels sit outside the arches on short and long cars
- [ ] Extra cargo places for builds that carry more than two items, and winch self-recovery
- [ ] Rocket misfire sound, flame and rumble
- [ ] Remaining damage types (the models already have the separate parts): smashed windshield, doors torn right off, lost mods. A loose door or bonnet only affects looks so far
- [ ] Scavenging parts from wrecks
- [ ] Animals in the world: where they appear, wandering, fleeing cars, being ridden
- [ ] Off-road surfaces that read at a glance: grass, scree, tree lines, cliffs
- [ ] Season and Endless: mode select, win and fired screens

## Linux and polish

- [x] Gamepad input through the Input System, merged with the keyboard (written, compiles against the real Input System source, not run yet)
- [x] Rumble: crashes, landings, lost wheels, the rope (tying on, taut, snapping), rough ground, sliding, a loose wheel wobbling. Native Linux evdev backend with passing tests
- [ ] Try rumble on a real controller on Linux (F10 panel > Test heavy/light) and tune the strengths in `CarHaptics`
- [ ] Steam Input rumble backend, used when running under Steam (Steam Deck)
- [x] Rebindable controls and a controls screen (F11): Input System actions per player, interactive rebinding with swap on conflict, required actions that block saving, saved to `Controls.json` (written, compiles, logic tests pass, not run in Unity yet)
- [ ] Try rebinding in both scenes, and check that saved rebinds come back after a restart
- [ ] Test on Wayland and X11, and on AMD and NVIDIA drivers
- [ ] Steam integration with Linux support (lobbies, invites)
- [ ] End-of-run awards and a best-crash replay

## Decisions needed

- [ ] Steam App ID: test with 480 or buy one
- [ ] MVP scope
- [ ] Working title
- [ ] Art direction, camera and tone
- [ ] What happens to a player who dies again on foot (right now they would hold up the whole team at camp)
- [ ] What the storm does when it catches the team
- [ ] Which shortcuts get signs (for now, the easier ones to spot: visibility 0.5 and up)
- [ ] Whether crewmates can load and unload each other's cars (only the owner can now)
- [ ] What happens to cargo lost off the mountain (it goes back to where it started for now)
- [ ] Whether a straggler quitting should let the others keep the full crew bonus (right now it does)
- [ ] The placeholder prices and quotas in `EconomyConfig` and `GarageConfig`
- [ ] The other open questions listed at the end of DesignSpec.md
