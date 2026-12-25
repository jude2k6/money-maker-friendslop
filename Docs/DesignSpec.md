# Downhill delivery game design spec

Dec 16, 2026 · @no

## Overview

A co-op friendslop driving game: a cheap delivery crew hauls cargo down deadly mountains in junk cars, and has to deliver enough value to hit a quota or get fired.

- **Genre:** co-op physics party game (friendslop), with light rivalry between teammates
- **Players:** 2–4 online, one per machine (no split-screen), CB radio in cars and proximity voice on foot
- **View:** third person, or first person at the press of a button, in cars and on foot
- **Session:** two modes, Season and Endless (see Modes)
- **Working title:** TBD

The car handling is floaty and arcade-like, and cars are semi-destructible. Damage changes how a car drives (a bent axle pulls to one side) rather than just draining a health bar. Each mountain has a trail, but players can go off-road anywhere; off-road is faster but punishes mistakes hard.

## Design pillars

1. **Shared failure, individual blame.** The whole team loses when one person flips the sofa truck. That moment is the story players retell.
2. **Damage you can feel.** Every hit changes how the car handles, so a run gets harder and funnier as it goes on.
3. **Risk you can read.** Off-road is a visible gamble. When it goes wrong, the player should know it was their own call.
4. **Co-op on paper, petty underneath.** Players need each other to hit the quota, but personal payouts and awards keep a rivalry going.
5. **Fast between runs.** Garage decisions are chunky and quick, never fiddly menus.

## Gameplay loops

The game runs on four nested loops: a 3–5 minute stage, a mountain of three stages that ends in a quota check, a run of mountains that ends with a final haul in Season or a missed quota in Endless, and light unlocks across runs.

*Diagram: Hit every mountain quota or the run ends (gameplay loops · stage, mountain, run, meta)*

Stages repeat inside a mountain. In Season the run ends after the final haul; in Endless mountains repeat until the team misses a quota. Either way, the next run starts with new unlocks.

| Loop | Length | What happens | Key decision |
| --- | --- | --- | --- |
| Stage | 3–5 min | Drive down with cargo, on the trail or off-road | Which line to take, and how to keep the cargo intact |
| Mountain | 3 stages | Stages linked by checkpoint camps, quota checked at the base | Which cargo to take from the board, and whether to patch up at a markup or push on damaged |
| Run | Season: a fixed set of mountains; Endless: until fired | Quota rises each mountain and damage carries over | Repair, upgrade or save, and whether to fund a teammate |
| Meta | Across runs | New cars, cargo, mods and biomes unlock | What to try next run |

## Modes

Two modes share the same mountains, cars and economy; they differ in how a run ends.

| Mode | How a run ends | Pressure |
| --- | --- | --- |
| Season | A fixed set of mountains, ending in a final haul and a win screen | Quota rises each mountain |
| Endless | The crew is fired the first time a quota is missed | Quota keeps rising, and the storm leaves less time at each checkpoint |

There is also a **mountain of the day**: a single mountain with its own quota, the same for every crew that day (UTC). It keeps your best on your own machine, and there are no online leaderboards.

New players can join at any time. On a mountain they start on foot beside the crew with no money, nobody has to wait for them on that stage, and they get a loaner at the next camp.

Season length, the final haul, and whether Endless must be unlocked are still open.

## Mountains and stages

Each mountain is a rally-style descent split into 3 stages of 3–5 minutes, with a checkpoint camp between stages and the base garage at the bottom.

**Route choice**

- **The trail** is safe and predictable but slow.
- **Off-road** is faster but risky, and terrain should be readable at a glance:
  - Smooth grass: fast but slippery
  - Scree and loose gravel: a coin flip
  - Tree lines: a tight slalom that suits short cars
  - Cliffs and ravines: obvious death
- **Hidden shortcuts** pay off only if the player nails a jump or a tricky line.
- **Car-killing routes** are fastest but guarantee damage, trading the car's health for time.

**Pacing**

- An incoming storm is the timer: it moves down the mountain behind the team and stops them crawling down the trail.
- Each stage has a par time for the team time bonus.
- A strip at the side of the screen shows the camps, the storm, the crew and how far the next camp is. It gives away no shortcuts or hazards.
- The team can't leave a checkpoint until every player has arrived, including anyone on foot. The storm limits how long that wait can last, and more tightly in Endless.

**Procedural variety**

- Trail layouts, shortcuts and hazards are shuffled for every mountain.
- Each mountain rolls one or more modifiers: fog, ice, night, rockslides, or a logging truck coming up the trail.
- Mountains get steeper and more hazardous as the run goes on, and new biomes unlock over time.

## Driving and damage

Handling is floaty and arcade-like, and damage is persistent: it changes how the car drives until it is repaired.

| Damage | Effect on driving |
| --- | --- |
| Bent axle | Car pulls to one side and crabs at speed |
| Loose wheel | Wobbles, and can fall off after more hits |
| Jammed steering | Turns well one way, badly the other |
| Smashed windshield | Part of the view is blocked |
| Fading brakes | Longer stopping on steep sections |
| Door hanging off | Snags on trees and branches |
| Lost mod | The mod is gone from the car and left on the mountain |

- Cars can limp to the finish on three wheels. Finishing badly is funnier than respawning.
- A totalled car stops, drops its cargo and leaves scavengeable parts behind. Its driver carries on down on foot (see On foot).
- A car that has tipped over or got stuck can be flipped upright, but only when nearly still, and not over and over. It never undoes damage.
- Damage carries over between stages and mountains unless the player pays to fix it.
- Cargo takes damage too, and its condition sets its payout (see Economy).

## On foot

A totalled driver keeps playing on foot until the next checkpoint, where a loaner car is waiting. On foot there is one rule: anything you grab, you ride or carry.

- **Hand-carry.** Grab one item of cargo and carry it down. It pays like normal cargo and is credited to the carrier. It can be turned, dropped or thrown, and light things fly furthest.
- **Push and lift.** Walk into a car to push it. Two people can put one that lies on its side back on its wheels.
- **Climb.** Jump at a ledge up to about chest height to pull yourself up. Ravine walls can't be climbed.
- **Give a hand.** Pull a teammate up a ledge or bank of up to 2 m, or help one who is lying down up sooner. Walking away or jumping lets go.
- **Weight matters.** The heavier the item, the slower they walk and turn, the lower they jump and the sooner they stumble or fall.
- **Improvised sleds.** Ride whatever is lying around: a shopping cart, a sled, a tea tray, a car door. Steer by shifting your weight: to a side to turn, forward to tuck in or paddle, back to put your feet down. A sled is precise, a tray drifts and can spin, a door is slow to answer, and a cart tips over unless you lean into the turn and know when to stop.
- **Dragged behind a car.** Grab a teammate's tow rope and get pulled down on your feet or on a door.
- **Getting in and out.** Shown as a half-second move, on and off the roof too. Control still passes at once.
- **Passengers.** Ride beside a teammate or on their roof. A passenger's weight counts, so leaning helps or hurts, and they can grab the wheel for a moment. Hard hits throw people off the roof.
- **Footsteps** sound different on each surface, and jumps and landings can be heard.
- **Animal rides.** On farm biomes, ride a goat, a cow or a pig. Each handles differently, and none handle well.

The ride is the chaos and the carried item is the stake: a hard landing can drop it. If every car on the team is totalled, the run is over.

A player who is trapped, on foot or in a car, can hold a button to be put back on the nearest trail that isn't further down. It is free for now, with a wait between uses.

**Loaner car**

- A player who arrives at a checkpoint on foot, or who can't afford repairs, gets a free loaner.
- Loaners are random junk bodies, such as a milk float, a golf cart or a hearse, with no mod slots.
- The player keeps the loaner until they pay for repairs at the base garage.

## Car customization

Each player picks a wheelbase, then fills up to two mod slots. Every option is a tradeoff, so every setup is a bet on the line the player plans to take.

**Step 1: wheelbase**

| Wheelbase | Strengths | Weaknesses | Suits |
| --- | --- | --- | --- |
| Short | Sharp turning, fits through trees | Twitchy at speed, flips easily | Off-road gamblers, scouts |
| Medium | Does everything okay | Nothing great | Default pick |
| Long | Stable at speed, more cargo, tows well | Clumsy in tight spots, bottoms out on crests | Trail runners, haulers |

**Step 2: mods (two slots)**

| Mod | Upside | Downside |
| --- | --- | --- |
| Rear-heavy ballast | Grip on steep drops | Vague steering on gravel |
| Front-heavy ballast | Sharp turn-in | Nosedives off jumps |
| Lift kit | Clears rocks and stumps | Rolls over more easily |
| Lowered suspension | Planted and fast on the trail | Scrapes on everything off-road |
| Roll cage | Survives crashes | Heavy, slower, longer braking |
| Big tires | Grip in mud and snow | Sluggish, heavy steering |
| Cargo rack | Carries more | Cargo catches on branches |
| Reinforced axles | Much harder to bend | Stiff and bouncy over bumps |
| Winch | Better towing, self-recovery from ditches | Extra weight up front |
| Stripped interior | Light and fast | Every hit does extra damage |
| Rocket booster (rare) | Huge speed | Misfires at random |

**Rules**

- Mods cost money at the garage, so they compete with repairs.
- Body panels can each have their own colour. Every car has default colours for now. Players choose colours and finishes such as rust.
- Mods are visible on the car, so teammates can read each other's builds at a glance.
- Mods can break off in crashes and be lost on the mountain.
- Mods can be scavenged from wrecked cars.
- At most one rare "cursed" mod, such as the rocket booster, appears per run.

## Player interaction

The game is team play: the team shares one quota and one fail state. Personal payouts and end-of-run awards add a petty rivalry on top.

**On the mountain**

- **Towing.** Every car has a tow rope. Towing a wreck is slow and wobbly, and both cars can go over an edge together, so a rescue costs the rescuer time. This is the first mechanic to prototype.
- **Shared cargo.** Some items (a log, a sofa, a boat) are too big for one car and must be strapped between two cars that drive in sync.
- **Scavenging.** Broken cars leave wheels, doors, engines and mods behind. Anyone can take them, including from a teammate's abandoned car.
- **Scouting.** Players can drop markers to say look here, for good lines, for routes to avoid and to ask for a tow. A few short phrases are there for anyone without a microphone. Whoever trailblazes off-road takes the risk for everyone.
- **Escorts.** Cargo pays a little extra if a teammate's car stays close to its carrier for most of the way, to give separate cars a reason to stick together. Someone in or on the carrier's own car doesn't count (a default, easy to change).
- **Horn.** Every body has its own. A hard crash can jam it on until it is thumped free.
- **Light contact.** Bumping is allowed but never rewarded. Accidents happen, and they make the stories.
- **CB radio and proximity voice.** Each car has a CB radio, so drivers on different lines can still call out hazards. Outside a car, voice is proximity only, so players hear each other's panic nearby.

**Between stages**

- Players can chip in to repair a teammate's car, which is the main social decision in the economy.
- Players can hand scavenged parts and recovered mods to each other.
- Players can say they are ready to set off, but the host never has to wait for them.
- From camp, players can watch teammates who are still on the way. They go on hearing the camp.

**Rivalry layer**

- Payout share is based on personal cargo delivered.
- Small personal bonuses for style and rescues.
- End-of-run awards such as most valuable driver and worst driver.
- After each mountain, a report of what went wrong and who did it.

**Optional roles**

Car builds lean toward roles without locking anyone in: a short scout with a lift kit, a long hauler with a cargo rack, a tow truck with a winch, or a van that can do one field repair per run.

## Economy

Cargo is the main income, paid as value × condition. The team must hit a quota at the bottom of each mountain, and anything above it is split by personal contribution.

**Earning**

| Source | How it pays | Goes to |
| --- | --- | --- |
| Cargo | Value × condition, paid at the checkpoint it is bound for | Team total, credited to the deliverer |
| Long-haul cargo | Nothing at the camps it passes, then a bigger payout at a checkpoint further down (for example, the wedding cake) | Team total, credited to the deliverer |
| Full crew multiplier | Multiplies the mountain's total when every player reaches the base, in a car or on foot | Team total |
| Stage time bonus | Flat bonus for finishing a stage under par | Team total |
| Escort pay | 10% extra for cargo that was escorted for most of the way (placeholder) | Team total, credited to the deliverer |
| Style bonus | Small amounts for big air, near misses and rescues. Never counts towards the quota, and has limits per stage | Personal wallet |

Example: a $200 crate delivered at 70% condition pays $140.

**Cargo risk**

- Cargo can fall out, break or explode. Fragile cargo pays more.
- Expensive cargo is more fragile, or heavier and more awkward to handle. Long-haul cargo pays more but has to survive extra stages.
- Live cargo, such as a pig, breaks out once its crate is battered. Catch it and it still pays, but less.
- A wrecked car loses its cargo unless a teammate recovers it or its driver carries one item down on foot.

**Quota and split**

1. At the base garage, the team adds up the cargo delivered on that mountain.
2. If every player reached the base, in a car or on foot, the full crew multiplier applies.
3. The total is checked against the quota. Missing it ends the run: the crew is fired.
4. The boss takes the quota amount off the top.
5. The rest is split by each player's share of cargo value delivered, and paid into personal wallets.
6. Players spend their own wallet on repairs and mods, or chip in for a teammate.

The quota rises each mountain. Late in a run, cars are worn down and the quota is at its highest, so difficulty builds without extra design.

## Garage, checkpoints and the parts shed

A Season or Endless run is saved on the host's computer at the garage, so the crew can carry on another day. The save is gone once the run is won or lost.

Checkpoint camps allow only quick, expensive patch-ups; the base garage between mountains is where every real decision happens.

|  | Checkpoint camp (between stages) | Base garage (between mountains) |
| --- | --- | --- |
| Time limit | Set by the incoming storm, and tighter in Endless; the team leaves only once every player has arrived | None |
| Cargo board | Yes, pick cargo for the next stages | Not decided |
| Deliver cargo | Cargo bound for this camp | Yes (final payout) |
| Repairs | Partial only, at a markup | Full, at normal price |
| Loaner car | Issued to players who arrive on foot | Returned once repairs are paid |
| Buy mods | No | Yes |
| Sell mods | No | Yes, 50% back |
| Swap mods | Scavenged parts only | Anything in the parts shed |
| Change wheelbase | No | Yes |

**Cargo board**

- Each checkpoint camp has a board of cargo to choose from, so the key decision at a camp is what to take on.
- Expensive cargo is more fragile, or heavier and more awkward to handle.
- Some cargo is bound for a checkpoint further down. It pays nothing at the camps it passes, and a bigger payout when it arrives.

**Parts shed**

- Removing a mod puts it in the player's personal parts shed. Putting it back on at the garage is free.
- The shed holds 3–4 mods, so players can't hoard everything.
- Selling a mod returns 50% of its price, scaled down by its condition. A wrecked mod sells for little.
- Selling is mainly a desperation move, such as selling a roll cage to push the team over the quota.
- Mods lost on the mountain are gone, unless a teammate recovers them (and they may keep them).

## Progression and replayability

Each run resets on failure; light unlocks carry across runs, and variety comes mostly from procedural mountains and emergent physics.

**Meta unlocks (kept light)**

- New car bodies, such as a hearse, an ice cream van or a forklift
- New cargo types and new mods
- New biomes and mountain modifiers
- Cosmetics

**Why people replay**

- Every mountain is shuffled, with different shortcuts, hazards and modifiers.
- Physics and damage make every run a different disaster.
- Missing the quota resets the run, so each attempt starts with fresh stakes.
- Builds and roles shift with what the team scavenges and can afford.
- Moments are built to be clipped: a post-race replay or "best crash" highlight.
- The mountain of the day gives crews one to compare.

## Open questions and next steps

- [ ] Season: how many mountains, and what the final haul is
- [ ] Does Endless unlock after the first Season win, or is it open from the start? Do unlocks carry between modes?
- [ ] Cargo board: shared or per player, dumping long-haul cargo early, how much each car carries, and cargo at the top of each mountain
- [ ] Loaner car: can it be totalled, and is it free or taken from pay?
- [ ] What the storm does when it catches the team
- [ ] What happens to a player who dies again on foot
- [ ] Whether getting unstuck costs anything
- [ ] Quota scaling: a fixed rise per mountain, player count, or both
- [ ] Starting money, repair and mod prices, checkpoint markup, and the size of the full crew multiplier
- [ ] Garage speed against the "fast between runs" pillar
- [ ] Reinforced axles and roll cage against the "damage you can feel" pillar
- [ ] Hidden shortcuts against the "risk you can read" pillar
- [ ] A reason to pick the medium wheelbase
- [ ] Netcode for towing and shared cargo
- [ ] Platform, camera, controls, art direction and tone
- [ ] MVP scope
- [ ] Player count cap: 4, or more?
- [ ] Working title
- [ ] Prototype towing first, online with real latency, to test whether two attached cars are fun
