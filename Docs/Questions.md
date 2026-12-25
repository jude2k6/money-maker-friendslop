# Questions to answer by playing

What tests can't settle about the rides, the dashboard and the cars. Write an answer under a question, or just tell Claude. Bigger design decisions are under "Decisions needed" in [TODO.md](TODO.md).

Last updated: 2026-12-25. Speeds: 5 m/s is 18 km/h, 10 is 36, 20 is 72.

## Trolley

- [ ] Is it fair that it can tip by itself at 15 to 20 m/s, even hands off on level ground? Its castors shake it over
- [ ] Is the warning lean long enough? On a slope a held side key throws you after about 3 seconds. Braking or the other key saves you, but only letting go is often too late
- [ ] On a car's rope it tips in a half-steer bend, and the other three rides don't. Fair?
- [ ] Should it almost never tip on grass? It slides first
- [ ] Is being knocked over by a runaway trolley funny, and is 4.5 m/s the right speed for it?

## Tea tray, sled and car door

- [ ] Is the tray's spin fun or annoying, and is it now too easy to save?
- [ ] Are rides fun on ice? Braking takes about half as long again, and the tray slid 35 m off the trail in a test
- [ ] Is the car door too slow to answer?

## Crashes and landings

- [ ] Do landings throw you when you expect it? Off a ramp at 10 to 16 m/s everyone stays on, and at 20 nobody does
- [ ] Do trees? At 7 m/s only the trolley's rider is thrown, and at 12 everyone is
- [ ] Should landing on a car's roof throw you more easily? At 8.5 m/s it throws nobody, though the ground does from about 7
- [ ] A car hitting you from behind at 10 m/s throws the sled's rider but not the car door's. Right?

## Seeing and hearing it

- [ ] Can you see other players lean, and do their feet look right when they brake?
- [ ] Is first person comfortable on the rides?
- [ ] Do other players' engines sound right, now that they follow the real pedal?

## Dashboard

- [ ] Do the warning lights come on at the right time, and do the 25° and 40° lean warnings suit?
- [ ] Is it too big, or are the lit colours too pale?
- [ ] "R" shows whenever you roll backwards faster than 1 m/s, even if you didn't choose reverse. Good?
- [ ] "Handbrake on" shows both as words and as a light. Keep both?
- [ ] In a very small window (about 480 pixels wide) it overlaps the connection box. Worth fixing?

## Not tested yet

- [ ] Real lag (`Tools/lag.sh on 60`, which needs sudo)
- [ ] A controller, on the rides and in the menus
- [ ] Sound
- [ ] Holding a rope from a ride, and riding animals, as a player who joined
- [ ] A brand new car model, by the steps in [TechNotes.md](TechNotes.md)
