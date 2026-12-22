# TODO

In rough order. Design is in [DesignSpec.md](DesignSpec.md), tech decisions in [TechNotes.md](TechNotes.md).

Last updated: 2026-12-19

## Now: blocked on the Unity license

- [ ] Activate the Unity license
- [ ] Open the project and fix anything Unity reports on import (check that `Packages/manifest.json` gets created)
- [ ] Run **Downhill > Build Test Scenes** and press Play in both TowTest and NetTest
- [ ] Run `Tools/build-linux.sh` and launch the build on Linux
- [ ] Commit the work so far

## Towing prototype (milestone 1)

- [x] In-game tuning panel (F10) that saves to JSON and bakes into the prefab, so tuning works in Linux builds
- [ ] Tune the handling by feel: grip, suspension, motor, top speed
- [ ] Tune the rope: length, stretch, snap force
- [ ] Try towing the wreck down the trail with two players, and answer the spec's question: are two cars tied together fun?
- [ ] Feel every damage type with the F-key debug keys and check each one changes driving in a way you can tell
- [ ] Check flipping, the upright reset and a knocked-off wheel rolling away

## Networking (milestone 2)

- [x] Choose the netcode: Netcode for GameObjects 3.2.1 with Steam (decided 2026-12-19)
- [x] Networked driving: the host runs physics, clients send `CarInputState` (written, compiles, not run yet)
- [x] Networked damage and tow rope, 4-player cap, spawn points, host-spawned wreck (written, compiles, not run yet)
- [x] Linux test tools: `run-local-pair.sh` and `lag.sh` (netem lag on loopback; untested, needs sudo and iproute2)
- [ ] Once licensed: build for Linux, run a host and a client, and check driving, damage and towing sync
- [ ] Towing over real lag (`Tools/lag.sh on 60`, about 120 ms ping): does client steering lag ruin it? If so, look at client prediction
- [ ] Steam: Steamworks.NET and a Steam transport for NGO, lobbies and invites, internet play without port forwarding (needs a decision on App ID: test with 480 or buy one)
- [ ] Voice: CB radio in cars and proximity voice on foot, through Steam voice
- [ ] Decide Mono or IL2CPP based on what Steam and voice need on Linux

## Core game

- [ ] Cargo: carrying it, condition and payout (value × condition), falling out and breaking
- [ ] Shared cargo strapped between two cars
- [ ] On foot: hand-carrying, improvised sleds, being dragged behind a car
- [ ] Checkpoint camps, the cargo board and loaner cars
- [ ] The storm timer and par times
- [ ] Quota check at the base, payout split and personal wallets
- [ ] Base garage: repairs, buying and selling mods, the parts shed
- [ ] Wheelbase presets (short, medium, long)
- [ ] Mods, using the existing `damageMultiplier` and `axleResistance` hooks
- [ ] Remaining damage types: smashed windshield, a door hanging off, lost mods
- [ ] Scavenging parts from wrecks
- [ ] Procedural mountains: shuffled trail, shortcuts, hazards, modifiers
- [ ] Off-road surfaces that read at a glance: grass, scree, tree lines, cliffs
- [ ] Season and Endless modes

## Linux and polish

- [x] Gamepad input through the Input System, merged with the keyboard (written, compiles against the real Input System source, not run yet)
- [x] Rumble: crashes, landings, lost wheels, the rope (tying on, taut, snapping), rough ground, sliding, a loose wheel wobbling. Native Linux evdev backend with passing tests
- [ ] Once licensed: try rumble on a real controller on Linux (F10 panel > Test heavy/light) and tune the strengths in `CarHaptics`
- [ ] Steam Input rumble backend, used when running under Steam (Steam Deck)
- [x] Rebindable controls and a controls screen (F11): Input System actions per player, interactive rebinding with swap on conflict, required actions that block saving, saved to `Controls.json` (written, compiles, logic tests pass, not run in Unity yet)
- [ ] Once licensed: try rebinding in both scenes, with two gamepads in split-screen, and check that saved rebinds come back after a restart
- [ ] Test on Wayland and X11, and on AMD and NVIDIA drivers
- [ ] Steam integration with Linux support (lobbies, invites)
- [ ] End-of-run awards and a best-crash replay

## Decisions needed

- [ ] Netcode and voice SDK
- [ ] MVP scope
- [ ] Working title
- [ ] Art direction, camera and tone
- [ ] The open questions listed at the end of DesignSpec.md
