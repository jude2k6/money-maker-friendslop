"""Player vehicles, their wheel, and the bolt-on mods. See kit.py for how to run this.

Everything is placed at the car's root (y=0). Wheels aren't in the bodies: the game puts them at
x +/-0.95 and moves them between y 0.05 and 0.5, so each body leaves a well there (see ARCH).

Moving pieces are Parts with joints, pivoted where the real hinge would be and parented to what carries
them. Where one slides or swings, the piece under it carries on behind, so no hole opens.

The materials Headlight and Taillight mean "this lights up": the game finds lamps by them, so on a vehicle
they go on lenses and the CB radio's lamp, and nothing else.
"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import kit
import math
from mathutils import Matrix, Vector

SIDES = (-1, 1)
WHEEL_X = 0.95
JUNK_AXLES = (1.3, -1.3)
WELL_X = 0.62  # everything between the axles stays inside this, so steered wheels have room

# Wheel arch outline (z from the axle, y). Clears an oversized tyre (radius 0.42) at full bump.
ARCH = [(-.45, None), (-.45, .55), (-.36, .78), (-.18, .93), (.18, .93), (.36, .78), (.45, .55), (.45, None)]


# ---- Shape helpers -------------------------------------------------------------------------

def span(part, x, y, z, color, **kw):
    """A box given as (low, high) on each axis."""
    mid, size = zip(*(((a + b) / 2, b - a) for a, b in (x, y, z)))
    return part.box(mid, size, color, **kw)


def slab(part, outline, x0, x1, color):
    """A (z, y) outline extruded from x0 to x1."""
    n = len(outline)
    verts = [(x, y, z) for x in (x0, x1) for z, y in outline]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    return part.mesh(verts, faces, color)


def sheet(part, corners, color, thick=.03):
    """A flat panel through 3 or more corners, thickened both ways: glass, pillars, leaning panels."""
    c = [Vector(p) for p in corners]
    push = (c[1] - c[0]).cross(c[2] - c[0]).normalized() * thick / 2
    n = len(c)
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    return part.mesh([p - push for p in c] + [p + push for p in c], faces, color)


def tube(part, points, radius, color, normal=(1, 0, 0), sides=5, closed=False):
    """A bent bar through `points`. `normal` is any direction the path never runs along."""
    p = [Vector(v) for v in points]
    n, verts = len(p), []
    for i, at in enumerate(p):
        ahead = p[(i + 1) % n] if closed or i < n - 1 else at
        behind = p[i - 1] if closed or i > 0 else at
        u = (ahead - behind).normalized().cross(Vector(normal)).normalized()
        w = (ahead - behind).normalized().cross(u)
        verts += [at + radius * (u * math.cos(2 * math.pi * k / sides) + w * math.sin(2 * math.pi * k / sides)) for k in range(sides)]
    faces = []
    for i in range(n if closed else n - 1):
        a, b = i * sides, (i + 1) % n * sides
        faces += [(a + k, a + (k + 1) % sides, b + (k + 1) % sides, b + k) for k in range(sides)]
    if not closed:
        faces += [tuple(range(sides)), tuple(range((n - 1) * sides, n * sides))]
    return part.mesh(verts, faces, color)


def ring(at, radius, axis="z", steps=8, start=0, sweep=360):
    """Points round a circle, for tube()."""
    out = []
    for i in range(steps if sweep == 360 else steps + 1):
        a = math.radians(start + sweep * i / steps)
        c, s = radius * math.cos(a), radius * math.sin(a)
        out.append(Vector(at) + Vector({"x": (0, s, c), "y": (c, 0, s), "z": (c, s, 0)}[axis]))
    return out


# ---- Car bits ------------------------------------------------------------------------------

def shell_side(part, side, z, y, color, arches=(), x=(WELL_X, .9)):
    """One flank of a body, with wheel arches cut out at the given z positions."""
    outline = [(z[0], y[1]), (z[0], y[0])]
    for axle in sorted(arches):
        outline += [(axle + dz, y[0] if ay is None else ay) for dz, ay in ARCH]
    outline += [(z[1], y[0]), (z[1], y[1])]
    return slab(part, outline, side * x[0], side * x[1], color)


def mudguard(part, side, axle, color, x=(.58, .93), thick=.07):
    """A free-standing strip following the top of the arch."""
    arc = [(axle + dz, ay) for dz, ay in ARCH[1:-1]]
    outer = [(axle + dz * (1 + thick / .4), .5 + (ay - .5) * (1 + thick / .42)) for dz, ay in ARCH[1:-1]]
    return slab(part, arc + outer[::-1], side * x[0], side * x[1], color)


def tow_hook(part, z):
    """A chunky yellow C-hook round (0, 0.55, z), opening upwards, on a plate bolted to the body."""
    d = 1 if z > 0 else -1
    part.box((0, .55, z - d * .10), (.24, .2, .06), "DarkMetal")
    part.rod((0, .55, z - d * .09), (0, .55, z - d * .05), .035, "Yellow")
    pts = [(0, p.y, z - d * .01 + d * (p.z - z)) for p in ring((0, .55, z), .06, "x", 6, 180, 270)]
    tube(part, pts, .024, "Yellow", sides=5)


def steering_wheel(body, at, radius=.17):
    """The rim as its own part, on a column fixed to the body. Positive turns steer right."""
    at, column = Vector(at), Vector((0, -.447, .894))
    body.rod(at, at + column * .34, .025, "DarkMetal", 4)
    part = kit.Part("SteeringWheel", at, body, kit.turn(-column, -120, 120))
    up = Vector((0, .894, .447))
    rim = lambda degrees: at + radius * (Vector((1, 0, 0)) * math.cos(math.radians(degrees)) + up * math.sin(math.radians(degrees)))
    tube(part, [rim(i * 45) for i in range(8)], .02, "Black", column, sides=4, closed=True)
    part.rod(rim(0), rim(180), .018, "Black", 4)
    part.rod(at, rim(270), .018, "Black", 4)
    part.rod(rim(70), rim(112), .028, "Tape", 5)  # shows which way is up
    return part


def wiper(glass, name, at, tip, across, low, high):
    """Sweeps flat against the glass. `across` is a direction up the glass; positive turns go up and over from the right."""
    part = kit.Part(name, at, glass, kit.turn(Vector((1, 0, 0)).cross(Vector(across)), low, high))
    part.rod(at, tip, .013, "Black", 4)
    return part


def seat(part, x, z, y=.42, color="Cloth", width=.42, thick=.26):
    part.box((x, y + thick / 2, z), (width, thick, .48), color, wobble=.015)
    part.box((x, y + .48, z - .25), (width, .55, .13), color, rot=(-10, 0, 3), wobble=.015)


def driver_points(body, x, hips, z, floor, pedals):
    """Empties the game sits the driver on: hip height at the seat, and the floor by the pedals."""
    return [kit.Part("DriverSeat", (x, hips, z), body), kit.Part("Pedals", (x, floor, pedals), body)]


def light_point(body, x, y, z):
    """An empty where the game puts the headlight's beam."""
    return kit.Part("LightPoint_" + ("L" if x < 0 else "R"), (x, y, z), body)


def headlight(body, x, y, z, radius=.13):
    body.cyl((x, y, z), radius, .08, "Metal", "z", 8)
    body.cyl((x, y, z + .03), radius * .75, .06, "Headlight", "z", 8)
    return light_point(body, x, y, z + .11)


def curly_cord(part, at, floor):
    """Coils that give out into a straight length, down into the floor."""
    at = Vector(at)
    coils = [at + Vector((.018 * math.cos(2.1 * i), -.014 * i, .018 * math.sin(2.1 * i))) for i in range(13)]
    tube(part, coils + [Vector((at.x, floor - .11, at.z))], .009, "Black", (.1, 0, 1), 3)


def cb_radio(body, at, floor):
    """A CB set with its middle at `at`, facing the driver. The mic hangs on the left. One end of the cord is
    on the set and the other on the mic, and they meet in a heap on the floor, so the mic is free to move."""
    x, y, z = at
    radio = kit.Part("CBRadio", at, body)
    radio.box(at, (.28, .11, .18), "DarkMetal", rot=(0, 0, 2))
    radio.box((x, y, z - .09), (.25, .085, .02), "Metal", rot=(0, 0, 2))
    radio.box((x - .055, y + .012, z - .10), (.09, .035, .02), "Yellow", rot=(0, 0, 2))
    for i, dx in enumerate((.02, .06, .10)):
        radio.cyl((x + dx, y - .01 + .012 * (i % 2), z - .11), .018 + .004 * (i == 2), .035, "Black", "z", 6)
    lamp = kit.Part("CBLamp", (x + .09, y + .06, z - .03), radio)
    lamp.cyl((x + .09, y + .075, z - .03), .028, .06, "Headlight", sides=6, radius2=.016)

    hook = Vector((x - .185, y + .035, z - .05))
    radio.rod((x - .13, hook.y, hook.z), hook, .012, "Metal", 4)
    curly_cord(radio, (x - .10, y - .05, z - .05), floor)
    tube(radio, ring((x - .14, floor + .015, z - .05), .06, "y", 6), .014, "Black", (0, 1, 0), 3, closed=True)
    mic = kit.Part("CBMic", hook, radio, [kit.slide("y", 0, .15), kit.turn("z", -22, 3), kit.turn("x", -5, 18)])
    mic.box(hook + Vector((0, -.035, -.005)), (.075, .12, .05), "Black", top=(1.15, 1.2))
    mic.box(hook + Vector((0, -.02, -.035)), (.05, .05, .015), "Metal")
    mic.box(hook + Vector((-.042, -.03, -.005)), (.018, .05, .03), "Orange")
    curly_cord(mic, hook + Vector((0, -.09, 0)), floor)
    return [radio, lamp, mic]


def aerial(body, base, height=1.5, back=1.0):
    """The CB whip: three lengths, each bending from the end of the last, coat-hanger tip on top.
    `back` cuts how far it bends backwards, where there's a roof in the way."""
    points = [Vector(base) + Vector((x, y, z)) * height for x, y, z in ((0, 0, 0), (-.005, .34, -.03), (-.015, .68, -.09), (-.035, .97, -.18))]
    parts = []
    for i, (name, bend) in enumerate((("Antenna", 13), ("Antenna2", 17), ("Antenna3", 22))):
        joints = [kit.turn("x", round(-bend * back, 1), round(bend * .7, 1)), kit.turn("z", round(-bend * .6 * back, 1), bend)]
        part = kit.Part(name, points[i], parts[-1] if parts else body, joints)
        part.rod(points[i] - (points[i + 1] - points[i]) * .02, points[i + 1], (.019, .015, .012)[i], "Metal", 4)
        parts.append(part)
    body.cyl(points[0], .045, .07, "Black", sides=6, radius2=.03)
    parts[0].cyl(points[0] + Vector((0, .09, 0)), .03, .11, "DarkMetal", sides=6)
    tip = points[3]
    tube(parts[2], [tip, tip + Vector((-.10, .07, -.02)), tip + Vector((0, .17, -.05)), tip + Vector((.10, .07, -.02))], .013, "Metal", (0, 0, 1), 3, closed=True)
    sheet(parts[2], [tip + Vector((0, .01, 0)), tip + Vector((.01, -.13, .03)), tip + Vector((.05, -.10, -.20)), tip + Vector((.02, .0, -.17))], "ClothRed", .015)
    return parts


def tape_cross(part, at, size, rot=0, facing="z"):
    """An X of tape. The strips differ in thickness so they don't flicker where they cross."""
    for turn, thick in ((40, .02), (-45, .03)):
        if facing == "z":
            part.box(at, (size, .045, thick), "Tape", rot=(0, 0, turn + rot))
        elif facing == "x":
            part.box(at, (thick, .045, size), "Tape", rot=(turn + rot, 0, 0))
        else:
            part.box(at, (size, thick, .045), "Tape", rot=(0, turn + rot, 0))


# ---- Junk car ------------------------------------------------------------------------------

# Cabin corners: sill line at y 1.0, roof line at y 1.62. A 1.62 m player has to fit under it.
SILL_X, ROOF_X, SILL_Y, ROOF_Y = .82, .70, 1.0, 1.62


def cabin_point(side, high, z, out=0.0):
    return (side * ((ROOF_X if high else SILL_X) + out), ROOF_Y if high else SILL_Y, z)


def junk_door(body, name, side, color, window):
    front, back = .765, -.29
    door = kit.Part(name, (side * .9, .7, front), body, kit.turn("y", *sorted((0, side * -70))))
    # Hangs a little open at the bottom and lower at the back: the hinges have had enough.
    span(door, sorted((side * .85, side * .925)), (.43, 1.0), (back, front), color, rot=(1.2, 0, side * 1.5), wobble=.008)
    door.box((side * .935, .86, back + .16), (.05, .045, .17), "DarkMetal", rot=(6, 0, 0))
    # Inside: a bare card with a bit still trimmed, and a pull strap
    door.box((side * .845, .72, .24), (.02, .46, .92), "Primer", rot=(1.2, 0, side * 1.5))
    door.box((side * .835, .62, .30), (.02, .20, .62), "Black", rot=(-3, 0, side * 1.5))
    door.box((side * .825, .86, .05), (.03, .04, .24), "Rope", rot=(8, 0, 0))
    frame = [cabin_point(side, False, front - .16, .02), cabin_point(side, True, .24, .02), cabin_point(side, True, back + .02, .02), cabin_point(side, False, back + .02, .02)]
    for a, b in zip(frame, frame[1:]):
        door.rod(a, b, .032, color, 4)
    if window == "bin bag":  # the glass is long gone
        sheet(door, frame, "Black", .02)
        middle = sum((Vector(p) for p in frame), Vector()) / 4
        for turn in (32, -32):
            door.box(middle + Vector((side * .015, 0, 0)), (.02 + abs(turn + 32) * .0002, .05, .62), "Tape", rot=(turn, 0, side * 14))
    else:  # stuck halfway down
        half = lambda a, b: Vector(a).lerp(Vector(b), .55)
        sheet(door, [frame[0], half(frame[0], frame[1]), half(frame[3], frame[2]), frame[3]], "Glass", .02)
    # Mirror
    hinge = (side * .9, 1.0, .5)
    mirror = kit.Part("Mirror" + name[-2:], hinge, door, [kit.turn("y", *sorted((0, side * 60))), kit.turn("z", -9, 9)])
    mirror.rod(hinge, (side * .98, 1.06, .52), .018, "DarkMetal", 4)
    mirror.box((side * .985, 1.10, .52), (.12, .13, .06), "Black" if side < 0 else "ClothRed", rot=(0, side * 12, side * -14))
    return [door, mirror]


def junk_car():
    body = kit.Part("Body")
    # Underbody and the box the panels hang on. Engine bay and cabin are hollow, for when panels come off.
    span(body, (-WELL_X, WELL_X), (.30, .42), (-1.92, 1.90), "DarkMetal")
    span(body, (-WELL_X, WELL_X), (.40, .985), (-1.35, -1.0), "DarkMetal")
    span(body, (-.84, .84), (.40, .95), (.66, .80), "DarkMetal")
    for s in SIDES:
        shell_side(body, s, (.79, 1.95), (.30, 1.0), "Paint", [1.3])
        shell_side(body, s, (-1.95, -.30), (.30, 1.0), "Paint_LeftRear" if s < 0 else "Paint_RightRear", [-1.3])
        span(body, sorted((s * WELL_X, s * .89)), (.31, .42), (-.35, .85), "Rust")
        # Dark liner so arches read as holes
        for z in ((.82, 1.78), (-1.86, -.82)):
            span(body, sorted((s * .60, s * .635)), (.32, .97), z, "DarkMetal")
        body.box((s * .905, .33, -.60), (.03, .13, .46), "Rust", rot=(4 * s, 0, 0), wobble=.012)
        body.box((s * .905, .80, -.60), (.03, .05, .50), "DarkMetal", rot=(-3, 0, 0))
        # Pillars, rear side glass, thick rear pillar
        body.rod(cabin_point(s, False, .64), cabin_point(s, True, .27), .042, "Paint", 4)
        body.rod(cabin_point(s, False, -.34), cabin_point(s, True, -.31), .045, "Paint", 4)
        sheet(body, [cabin_point(s, False, -.34, -.01), cabin_point(s, True, -.31, -.01), cabin_point(s, True, -.80, -.01), cabin_point(s, False, -.90, -.01)], "Glass")
        sheet(body, [cabin_point(s, False, -.86), cabin_point(s, True, -.76), cabin_point(s, True, -1.03), cabin_point(s, False, -1.25)], "Paint", .07)
    body.box((-.905, .62, .815), (.03, .36, .045), "Rust", wobble=.01)
    body.box((.90, .975, -1.36), (.05, .07, .42), "Rust", rot=(3, 0, 0), wobble=.008)
    tape_cross(body, (-.905, .72, -.58), .30, facing="x")
    # Scuttle and dash
    span(body, (-.86, .86), (.93, 1.012), (.60, .785), "Paint")
    span(body, (-.76, .76), (.80, .98), (.45, .64), "Black")
    # Roof, sagging to one side, with a dent patch
    body.box((0, 1.64, -.38), (1.46, .065, 1.36), "Paint_Roof", rot=(0, 0, 1), top=(.93, .93), wobble=.008)
    body.box((-.30, 1.67, -.62), (.46, .03, .40), "Rust", rot=(0, 14, 1), wobble=.02)
    # Back window
    sheet(body, [(-.76, .99, -1.27), (.76, .99, -1.27), (.66, 1.62, -1.03), (-.66, 1.62, -1.03)], "Glass")
    span(body, (-.84, .84), (.96, 1.012), (-1.34, -.90), "Paint")
    # Boot: a lid not quite shut, held down with rope that parts at the edge
    span(body, (-.64, .64), (.40, .985), (-1.94, -1.84), "Paint")
    body.cyl((-.28, .50, -1.60), .22, .15, "Rubber", sides=8, rot=(6, 0, 5))
    body.cyl((-.28, .58, -1.60), .11, .03, "Metal", sides=8, rot=(6, 0, 5))
    body.box((.28, .53, -1.60), (.40, .20, .22), "ClothRed", rot=(0, 14, 0), wobble=.01)
    body.rod((.14, .66, -1.57), (.42, .66, -1.64), .018, "Metal", 4)
    tube(body, [(.335, .99, -1.97), (.30, .52, -1.99)], .02, "Rope", (1, 0, 0), 4)
    boot = kit.Part("Boot", (0, 1.015, -1.345), body, kit.turn("x", 0, 65))
    boot.box((.01, 1.025, -1.64), (1.30, .05, .60), "Paint_Boot", rot=(3, 1.5, 0), wobble=.006)
    boot.box((.01, .995, -1.60), (1.04, .03, .36), "Primer", rot=(3, 1.5, 0))
    tube(boot, [(.36, 1.05, -1.36), (.35, 1.075, -1.90), (.335, .985, -1.98)], .021, "Rope", (1, 0, 0), 4)
    # Tail: one good light, one fixed with tape, blank plate
    body.box((-.74, .80, -1.955), (.27, .24, .04), "Black")
    body.box((-.74, .83, -1.975), (.21, .11, .06), "Taillight", wobble=.006)
    body.box((-.74, .735, -1.975), (.21, .05, .05), "Orange")
    body.box((.74, .80, -1.95), (.27, .22, .04), "Black", rot=(0, 0, -8))
    body.box((.74, .80, -1.965), (.20, .15, .05), "Taillight", rot=(0, 0, -8))
    tape_cross(body, (.74, .80, -1.987), .28, 8)
    body.box((-.02, .76, -1.955), (.42, .13, .035), "White", rot=(0, 0, -7))
    # Nose: grille, one round lamp and one odd square one
    span(body, (-.63, .63), (.42, .975), (1.80, 1.93), "Paint")
    span(body, (-.44, .44), (.66, .90), (1.90, 1.955), "Black")
    for i, x in enumerate((-.33, -.16, .02, .31)):
        body.box((x, .78, 1.955), (.035, .22, .03), "Metal", rot=(0, 0, (4, -3, 9, -14)[i]))
    lights = [headlight(body, -.68, .78, 1.96, .15), light_point(body, .68, .77, 2.04)]
    body.box((.68, .77, 1.96), (.27, .24, .07), "DarkMetal", rot=(0, 0, 9))
    body.box((.68, .77, 1.975), (.20, .17, .07), "Headlight", rot=(0, 0, 9))
    # Bumpers: the front one is hanging off, the back one is a plank. Both drop at the right-hand end
    front = kit.Part("Bumper_F", (-.72, .44, 2.0), body, kit.turn("z", -16, 2))
    front.box((0, .42, 2.02), (1.86, .15, .12), "Metal", rot=(0, 0, -3), wobble=.012)
    back = kit.Part("Bumper_R", (-.55, .40, -2.0), body, kit.turn("z", -14, 2))
    back.box((0, .40, -2.01), (1.84, .16, .10), "Wood", rot=(0, 0, 2), wobble=.01)
    for s in SIDES:
        back.box((s * .55, .40 + s * .02, -2.02), (.07, .19, .13), "Tape", rot=(0, 0, 2))
        tow_hook(body, s * 2.05)
        for z in SIDES:  # brackets, bare once a bumper drops
            body.box((s * .62, .41, z * 1.955), (.10, .10, .05), "Rust")
    # Exhaust, wired on
    exhaust = kit.Part("Exhaust", (-.42, .26, -1.4), body, [kit.turn("x", -13, 1), kit.turn("y", -5, 5)])
    exhaust.rod((-.42, .26, -1.4), (-.45, .24, -2.08), .055, "Rust", 7)
    exhaust.cyl((-.45, .24, -2.07), .045, .05, "Black", "z", 7)
    whip = aerial(body, (-.80, .99, .92))
    # Inside
    for x in (-.36, .36):
        seat(body, x, 0, color="ClothRed" if x > 0 else "Cloth", thick=.13)  # squashed flat, so tall helmets fit
    span(body, (-.60, .60), (.41, .66), (-1.0, -.50), "Cloth")
    wheel_rim = steering_wheel(body, (-.36, 1.02, .34))
    driver = driver_points(body, -.36, .64, -.04, .43, .50)
    radio = cb_radio(body, (.12, 1.035, .42), .42)
    # Engine
    body.box((0, .62, 1.25), (.55, .42, .62), "Rust", wobble=.02)
    body.box((0, .87, 1.25), (.34, .12, .50), "Metal")
    body.cyl((.02, .66, 1.65), .19, .05, "Black", "z", 8)
    span(body, (.34, .56), (.42, .74), (.90, 1.15), "Black")

    glass = kit.Part("Windshield", parent=body, pivot=(0, 1.01, .64))
    low, high = (1.015, .645), (1.615, .285)
    sheet(glass, [(-.77, *low), (.77, *low), (.67, *high), (-.67, *high)], "Glass", .025)
    on = lambda x, t: Vector((x, low[0] + t * (high[0] - low[0]) + .012, low[1] + t * (high[1] - low[1]) + .010))
    hit = on(.30, .55)
    for x, t in ((.62, .75), (.50, .12), (.12, .10), (-.05, .62), (.34, .95)):
        glass.rod(hit, on(x, t), .008, "White", 3)
    glass.box(on(-.45, .85), (.36, .02, .06), "Tape", rot=(-59, 0, 12))
    one_wiper = wiper(glass, "WiperL", on(-.55, .02), on(-.12, .30), (0, high[0] - low[0], high[1] - low[1]), -14, 70)

    bonnet = kit.Part("Bonnet", (0, 1.02, .79), body, kit.turn("x", -72, 0))
    bonnet.box((0, 1.037, 1.355), (1.34, .05, 1.13), "Paint_Bonnet", rot=(1.2, 0, -1), top=(.96, .97), wobble=.006)
    bonnet.box((0, 1.066, 1.30), (.72, .05, .74), "Primer", rot=(1.2, 0, -1), top=(.85, .85), wobble=.008)
    bonnet.box((.46, 1.055, 1.70), (.30, .03, .34), "Rust", rot=(1.2, 20, -1), wobble=.015)
    bonnet.box((-.50, 1.045, 1.84), (.10, .05, .30), "Tape", rot=(2, 8, 0))
    for s in SIDES:  # bracing underneath
        bonnet.box((s * .22, .998, 1.33), (.07, .04, .92), "Primer", rot=(0, s * 14, 0))
    bonnet.box((0, .996, 1.33), (1.10, .035, .08), "Primer")
    doors = junk_door(body, "Door_L", -1, "Paint_LeftDoor", "half") + junk_door(body, "Door_R", 1, "Paint_RightDoor", "bin bag")
    return [body, glass, *doors, bonnet, boot, wheel_rim, front, back, exhaust, *whip, one_wiper, *radio, *lights, *driver]


# ---- Wheels --------------------------------------------------------------------------------

def wheel_part(name, radius, width, sides, hub, lugs):
    """Both faces get a hub; one missing nut, a tread patch and a paint dab show that it's turning."""
    part = kit.Part(name)
    half = width / 2
    part.cyl((0, 0, 0), radius, width * .76, "Rubber", "x", sides)
    part.cyl((0, 0, 0), radius * .86, width * .94, "Rubber", "x", sides)
    for s in SIDES:
        part.cyl((s * (half * .94), 0, 0), radius * .60, .012, hub, "x", 9)
        part.cyl((s * (half * .97), 0, 0), radius * .20, half * .06, "DarkMetal", "x", 6)
        for i in range(lugs - 1):  # the last one fell off
            a = 2 * math.pi * i / lugs
            part.box((s * half * .97, radius * .40 * math.sin(a), radius * .40 * math.cos(a)), (half * .06, radius * .1, radius * .1), "DarkMetal")
        part.box((s * half * .95, -radius * .66, radius * .22), (.016, radius * .24, radius * .34), "White", rot=(-18, 0, 0))
    a = 360 / sides  # flat on one facet of the tread
    part.box((0, radius * .955 * math.cos(math.radians(a)), radius * .955 * math.sin(math.radians(a))), (width * .5, .035, radius * .42), "Tape", rot=(a, 0, 0))
    return part


def wheel():
    return [wheel_part("Wheel", .35, .25, 12, "Metal", 5)]


def mod_big_tires():
    part = wheel_part("ModBigTires", .39, .34, 12, "Yellow", 6)
    for i in set(range(12)) - {1}:  # tractor lugs, alternating sides; the tape covers a bald spot
        a = math.radians(30 * i)
        part.box(((-1) ** i * .075, .387 * math.cos(a), .387 * math.sin(a)), (.17, .06, .075), "Rubber", rot=(30 * i, 0, 0))
    return [part]


# ---- Loaners -------------------------------------------------------------------------------

def bottle(part, x, y, z, h=.24, r=.05):
    part.cyl((x, y + h / 2, z), r, h, "White", sides=5, radius2=r * .4)


def milk_float():
    body = kit.Part("Body")
    lights = []
    span(body, (-WELL_X, WELL_X), (.30, .96), (-1.93, .62), "DarkMetal")
    span(body, (-WELL_X, WELL_X), (.30, .60), (.62, 1.86), "DarkMetal")  # the cab floor is lower than the deck
    for s in SIDES:
        span(body, sorted((s * (WELL_X - .02), s * .88)), (.90, .97), (.62, 1.86), "DarkMetal")
        span(body, sorted((s * (WELL_X - .04), s * WELL_X)), (.60, .97), (.62, 1.86), "DarkMetal")
    for s in SIDES:
        shell_side(body, s, (-1.95, 1.90), (.32, .97), "Paint", JUNK_AXLES)
        body.box((s * .905, .60, -.1), (.03, .12, 1.35), "Cream", rot=(1, 0, 0))
        # Cab: low open doorway, posts
        span(body, sorted((s * .84, s * .90)), (.96, 1.28), (.62, 1.86), "Cream", rot=(0, 0, s * 1))
        body.rod((s * .86, 1.2, 1.82), (s * .80, 2.0, 1.52), .045, "Cream", 4)
        body.rod((s * .86, .97, .58), (s * .84, 2.0, .58), .045, "Cream", 4)
        # Bent pole at the back corner
        tube(body, [(s * .84, 1.0, -1.88), (s * (.84 if s < 0 else .95), 1.55, -1.86), (s * .84, 2.0, -1.85)], .035, "Metal", (0, 0, 1), 5)
        lights.append(headlight(body, s * .60, .76, 1.92, .15 if s < 0 else .12))
        body.box((s * .76, .70, -1.955), (.20, .32, .04), "Black")
        body.box((s * .76, .77, -1.975), (.14, .13, .05), "Taillight")
        body.box((s * .76, .62, -1.975), (.14, .11, .05), "Orange" if s < 0 else "Tape")
        body.rod((s * .86, 1.30, 1.70), (s * 1.0, 1.42, 1.74), .018, "DarkMetal", 4)
        body.box((s * 1.0, 1.50, 1.74), (.14, .22, .04), "Black", rot=(0, 0, s * -9))
    span(body, (-.92, .92), (.955, 1.02), (-2.0, .64), "Wood")
    body.box((0, 1.43, .59), (1.66, .84, .05), "Cream")
    # Nose: a flat, slightly worried face
    span(body, (-.63, .63), (.32, .955), (1.80, 1.92), "Paint")
    body.box((0, 1.10, 1.87), (1.80, .33, .10), "Cream", wobble=.008)
    body.box((0, .60, 1.93), (.62, .10, .04), "Black", rot=(0, 0, 5))
    body.box((0, .40, 1.98), (1.84, .13, .12), "Metal", rot=(0, 0, 2), wobble=.01)
    body.box((0, .40, -2.02), (1.80, .13, .10), "Metal", rot=(0, 0, -3), wobble=.01)
    body.box((.1, .70, -1.955), (.44, .14, .04), "White", rot=(0, 0, 6))
    span(body, (-.62, .62), (.50, .94), (-1.945, -1.90), "Paint")
    # Saggy full-length roof
    body.box((0, 2.05, -.17), (1.88, .10, 3.60), "Cream", rot=(-1, 0, 1.2), top=(.93, .97), wobble=.012)
    body.box((0, 2.03, -.17), (1.93, .055, 3.66), "Paint_Roof", rot=(-1, 0, 1.2))
    # The giant bottle: what you see from behind. It reaches into the roof so a wobble never shows daylight
    lean = (-7, 0, 9)
    at = Vector((0, 2.08, .62))
    up = Vector((-.155, .98, -.12))
    big = kit.Part("Bottle", at, body, [kit.turn("z", -9, 9), kit.turn("x", -8, 8)])
    big.cyl(at + up * .28, .25, .66, "White", sides=9, rot=lean)
    big.cyl(at + up * .71, .25, .22, "White", sides=9, radius2=.12, rot=lean)
    big.cyl(at + up * .87, .12, .12, "White", sides=9, rot=lean)
    big.cyl(at + up * .96, .15, .08, "Paint", sides=9, rot=lean)
    for s in SIDES:
        body.rod(at + up * .55 + Vector((s * .06, 0, 0)), (s * .72, 2.08, .35), .015, "Rope", 4)
    # Crates of milk: two wedged in, the rest free to slide
    crates = []
    for x, y, z, turn, color, joint in ((-.52, 1.02, -1.52, 4, "Blue", None), (.12, 1.02, -1.50, -6, "ClothRed", None),
                                        (-.50, 1.02, -.80, -3, "ClothRed", kit.slide("z", -.15, .85)), (.30, 1.02, -.78, 5, "Blue", kit.slide("x", -.18, .26)),
                                        (-.46, 1.36, -1.48, 12, "Yellow", kit.slide("x", -.10, .28)), (.28, 1.02, -.08, 2, "Yellow", kit.slide("z", -.12, .34))):
        crate = body
        if joint:
            crate = kit.Part(f"Crate_{len(crates) + 1}", (x, y, z), body, joint)
            crates.append(crate)
        crate.box((x, y + .10, z), (.54, .20, .50), color, rot=(0, turn, 0), wobble=.008)
        for bx, bz in ((-.15, -.13), (.15, -.13), (-.15, .13), (.15, .13)):
            if (x, bx, bz) != (.12, .15, -.13):  # one's been drunk
                bottle(crate, x + bx, y + .12, z + bz)
    body.cyl((.66, 1.27, -1.55), .17, .50, "Metal", sides=8, radius2=.14)
    body.cyl((.66, 1.56, -1.55), .11, .10, "Metal", sides=8)
    seat(body, -.34, .92, .60, thick=.20)
    driver = driver_points(body, -.34, .88, .89, .61, 1.42)
    wheel_rim = steering_wheel(body, (-.34, 1.26, 1.28))
    span(body, (-.80, .80), (1.17, 1.24), (1.56, 1.84), "Black")  # dash shelf
    radio = cb_radio(body, (.12, 1.295, 1.64), .60)
    whip = aerial(body, (-.78, 2.09, 1.30), 1.2)

    glass = kit.Part("Windshield", parent=body, pivot=(0, 1.25, 1.80))
    sheet(glass, [(-.80, 1.26, 1.81), (.80, 1.26, 1.81), (.76, 1.98, 1.54), (-.76, 1.98, 1.54)], "Glass", .03)
    one_wiper = wiper(glass, "Wiper", (0, 1.27, 1.84), (.34, 1.72, 1.67), (0, .72, -.27), -40, 70)
    glass.box((-.48, 1.84, 1.612), (.34, .05, .02), "Tape", rot=(-20, 0, 35))
    return [body, glass, big, *crates, wheel_rim, one_wiper, *radio, *whip, *lights, *driver]


def golf_cart():
    axles = (.9, -.9)
    body = kit.Part("Body")
    lights = []
    span(body, (-WELL_X, WELL_X), (.30, .42), (-1.34, 1.30), "DarkMetal")
    span(body, (-.86, .86), (.31, .43), (-.40, .40), "Black")  # footwell
    # The canopy sways as one piece, posts, windscreen and all; the posts run on down inside the bodywork
    canopy = kit.Part("Canopy", (0, .92, -.15), body, [kit.turn("z", -5, 5), kit.turn("x", -3, 3)])
    # Nose and seat box
    slab(body, [(.42, .40), (.42, 1.02), (.60, 1.05), (1.18, .84), (1.36, .62), (1.34, .36)], -.61, .61, "Paint")
    slab(body, [(-.12, .40), (-.18, .84), (-1.30, .90), (-1.34, .36)], -.61, .61, "Paint")
    for s in SIDES:
        for axle in axles:
            mudguard(body, s, axle, "Paint" if (s, axle) != (1, .9) else "Primer")
        lights.append(headlight(body, s * .40, .72, 1.30, .12 if s < 0 else .15))
        body.box((s * .46, .70, -1.33), (.20, .24, .06), "Black")
        body.box((s * .46, .70, -1.36), (.14, .18, .06), "Taillight")
        # Roof posts, back ones bent
        canopy.rod((s * .59, .88, .543), (s * .66, 2.04, .30), .028, "Metal", 5)
        tube(canopy, [(s * .57, .74, -.82), (s * .60 + .08, 1.4, -.80), (s * .66, 2.04, -.74)], .028, "Metal", (0, 0, 1), 5)
        tube(body, [(s * .60, .95, -.15), (s * .74, 1.12, -.15), (s * .74, 1.12, -.55), (s * .60, 1.1, -.72)], .025, "Metal", (0, 1, 0), 5)
    body.box((0, .92, -.38), (1.18, .16, .52), "Cream", wobble=.012)
    body.box((0, 1.24, -.68), (1.18, .46, .13), "Cream", rot=(-9, 0, 1.5), wobble=.012)
    tape_cross(body, (.28, 1.25, -.60), .30)
    wheel_rim = steering_wheel(body, (-.32, 1.24, .16), .15)
    driver = driver_points(body, -.32, 1.06, -.30, .44, .22)
    radio = cb_radio(body, (.14, .95, .34), .43)  # bolted under the back of the cowl
    whip = aerial(body, (-.80, 1.0, .95), 1.4, .3)
    body.box((0, .46, 1.38), (1.10, .12, .10), "Metal", rot=(0, 0, -4))
    body.box((0, .42, -1.40), (1.10, .12, .10), "Wood", rot=(0, 0, 3))
    # Sunday-best fringed roof, one corner sagging
    tilt = (2, 0, -3)
    canopy.box((0, 2.09, -.22), (1.60, .09, 1.52), "White", rot=tilt, top=(.86, .86), wobble=.01)
    drop = lambda x, z: 2.05 - x * math.tan(math.radians(3)) - (z + .22) * math.tan(math.radians(2))
    for i in range(8):
        x, z = -.70 + i * .2, -.91 + i * .197
        color = ("Paint", "Yellow")[i % 2]
        for px, pz, along in ((x, .52, 1), (x, -.96, 1), (-.78, z, 0), (.78, z, 0)):
            size = (.13, .13, .02) if along else (.02, .13, .13)
            canopy.box((px, drop(px, pz) - .05, pz), size, color, top=(1.3, 1.0) if along else (1.0, 1.3))
    # Golf bags on the tail, clubs, and a stolen flag
    bags = []
    for name, x, color, lean in (("GolfBag_L", -.30, "ClothRed", 6), ("GolfBag_R", .12, "Blue", -9)):
        bag = kit.Part(name, (x, .86, -1.12), body, [kit.turn("z", -6, 6), kit.turn("x", -6, 6)])
        bags.append(bag)
        bag.cyl((x, 1.16, -1.16), .15, .66, color, sides=8, radius2=.18, rot=(-8, 0, lean))
        bag.cyl((x, .98, -1.13), .185, .07, "Black", sides=8, rot=(-8, 0, lean))
        for i, (dx, dz, h) in enumerate(((-.07, .03, 1.82), (.05, -.06, 1.72), (.07, .06, 1.90))):
            tip = Vector((x + dx - lean * .025, h - .05, -1.24 + dz - .05 * i))
            bag.rod((x + dx, 1.35, -1.18 + dz), tip, .013, "Metal", 3)
            bag.box(tip, (.15, .06, .06), "DarkWood" if i % 2 else "Metal", rot=(0, 30 * i, 15))
    foot, top = Vector((.46, .85, -1.22)), Vector((.52, 2.55, -1.36))
    pole = kit.Part("FlagPole", foot, body, [kit.turn("z", -12, 12), kit.turn("x", -14, 8)])
    pole.rod(foot, top, .016, "White", 5)
    flag = kit.Part("Flag", foot.lerp(top, .9), pole, kit.turn(top - foot, -40, 40))
    sheet(flag, [(.52, 2.52, -1.36), (.51, 2.22, -1.335), (.92, 2.30, -1.50)], "ClothRed", .025)
    tube(body, [(-.52, 1.12, -1.0), (-.50, 1.12, -1.36), (.34, 1.12, -1.36), (.52, 1.12, -1.0)], .018, "Rope", (0, 1, 0), 4)

    glass = kit.Part("Windshield", parent=canopy, pivot=(0, 1.02, .52))
    sheet(glass, [(-.57, 1.04, .515), (.57, 1.04, .515), (.61, 1.62, .375), (-.61, 1.62, .375)], "Glass", .025)
    glass.box((.05, 1.62, .375), (1.22, .04, .05), "Tape")
    glass.box((-.25, 1.35, .455), (.42, .05, .02), "Tape", rot=(-14, 0, 38))
    return [body, canopy, glass, *bags, pole, flag, wheel_rim, *radio, *whip, *lights, *driver]


def coffin(body, at, length, turn):
    """Six-sided and hollow, head end sticking out. It slides along its own length: positive is out, and
    the low limit is right inside, the only place the tailgate can shut. The lid over the head pops up."""
    tilt = Matrix.Rotation(math.radians(turn[1]), 3, "Y") @ Matrix.Rotation(math.radians(turn[0]), 3, "X")
    place = lambda x, y, z: Vector(at) + tilt @ Vector((x, y, z * length))
    out = math.radians(turn[1])
    box = kit.Part("Coffin", at, body, kit.slide((-math.sin(out), 0, -math.cos(out)), -1.02, .6))
    lid = kit.Part("CoffinLid", place(0, .38, -.24), box, kit.turn(tilt @ Vector((1, 0, 0)), 0, 65))
    foot, chest, head = [(-.17, .5), (.17, .5)], [(.30, -.24), (-.30, -.24)], [(-.19, -.5), (.19, -.5)]

    def plate(part, outline, y0, y1, grow, color):
        middle = sum(z for _, z in outline) / len(outline)
        if grow > 1:
            points = [(x * grow, z * (1.03 if abs(z) == .5 else 1)) for x, z in outline]
        else:
            points = [(x * grow, middle + (z - middle) * grow) for x, z in outline]
        n = len(points)
        faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        part.mesh([place(x, y, z) for y in (y0, y1) for x, z in points], faces, color)

    outline = foot + [chest[0], head[1], head[0], chest[1]]
    plate(box, outline, 0, .05, 1, "Wood")
    for (xa, za), (xb, zb) in zip(outline, outline[1:] + outline[:1]):
        inner = lambda x, z: (x * .86, z * .97)
        ring = [(xa, za), (xb, zb), inner(xb, zb), inner(xa, za)]
        plate(box, ring, .02, .32, 1, "Wood")
    for part, piece in ((box, foot + chest), (lid, chest[::-1] + head[::-1])):
        plate(part, piece, .32, .38, 1.12, "DarkWood")
        plate(part, piece, .38, .42, .75, "DarkWood")
    # The occupant, mildly surprised
    turned = lambda y=0: (turn[0], turn[1] + y, 0)
    box.box(place(0, .09, -.42), (.30, .09, .24), "White", rot=turned(4), wobble=.01)
    box.box(place(0, .13, -.20), (.40, .16, .46), "Black", rot=turned())
    box.box(place(0, .20, -.23), (.12, .05, .30), "White", rot=turned())
    box.blob(place(0, .20, -.40), (.20, .19, .24), "Cream", rot=turned())
    for s in SIDES:
        box.box(place(s * .045, .285, -.405), (.045, .03, .045), "Black", rot=turned())
    return box, lid


def hearse():
    axles = (1.75, -1.75)
    body = kit.Part("Body")
    lights = []
    span(body, (-WELL_X, WELL_X), (.30, .96), (-2.52, .12), "DarkMetal")
    span(body, (-WELL_X, WELL_X), (.30, .42), (.12, 1.06), "DarkMetal")  # the driver sits down inside
    span(body, (-WELL_X, WELL_X), (.30, .96), (1.06, 2.40), "DarkMetal")
    for s in SIDES:
        shell_side(body, s, (-2.55, 2.45), (.30, 1.0), "Black", axles)
        # Coachline in the player's colour, broken where the panel was swapped
        span(body, sorted((s * .88, s * .915)), (.70, .80), (-1.26, 1.24), "Paint", rot=(.4, 0, 0))
        span(body, sorted((s * .88, s * .912)), (.36, .62), (.30, 1.20) if s < 0 else (-1.1, -.2), "Primer", rot=(1, 0, 0), wobble=.008)
        body.box((s * .925, .88, .42), (.04, .04, .16), "Metal")
        # Posts and glass
        for low, high in ((1.08, .62), (.10, .10), (-1.20, -1.15), (-2.48, -2.36)):
            body.rod((s * .83, .98, low), (s * .74, 1.62, high), .045, "Black", 4)
        sheet(body, [(s * .81, 1.0, 1.0), (s * .74, 1.6, .60), (s * .74, 1.6, .12), (s * .81, 1.0, .12)], "Glass")
        # Swagged curtains in the open rear bays
        for z0, z1 in ((.06, -1.12), (-1.20, -2.36)):
            mid = (z0 + z1) / 2
            for a, b in ((z0, mid), (z1, mid)):
                sheet(body, [(s * .735, 1.62, a), (s * .735, 1.62, b), (s * .765, 1.42, (a * 1.6 + b) / 2.6), (s * .81, 1.02, a + (b - a) * .10), (s * .81, 1.02, a)], "ClothRed", .025)
        body.rod((s * .86, 1.0, .92), (s * .98, 1.10, .94), .018, "Metal", 4)
        body.box((s * .99, 1.14, .94), (.13, .12, .06), "Metal", rot=(0, 0, s * -8))
        lights.append(headlight(body, s * .66, .84, 2.47, .17))
        body.box((s * .76, .78, -2.57), (.14, .32, .06), "Taillight")
    tape_cross(body, (.66, .84, 2.545), .30)
    # Deck, bulkhead
    span(body, (-.84, .84), (.95, 1.015), (-2.54, .12), "DarkWood")
    body.box((0, 1.28, .08), (1.52, .60, .05), "ClothRed", top=(.95, 1))
    # Long roof with vinyl cap in the player's colour
    body.box((0, 1.655, -.90), (1.58, .08, 3.10), "Black", rot=(.5, 0, -.8), top=(.95, .98), wobble=.006)
    body.box((0, 1.705, -1.0), (1.36, .07, 2.70), "Paint_Roof", rot=(.5, 0, -.8), top=(.92, .96), wobble=.006)
    # Bonnet and tall chrome grille
    span(body, (-.84, .84), (.94, 1.015), (1.0, 1.26), "Black")
    body.box((0, 1.02, 1.82), (1.22, .13, 1.24), "Paint_Bonnet", rot=(1.5, 0, 1), top=(.72, .97), wobble=.008)
    span(body, (-.63, .63), (.32, .98), (2.34, 2.43), "Black")
    body.box((0, .80, 2.46), (.52, .58, .12), "Metal", top=(.8, 1), rot=(0, 0, 3))
    for x in (-.15, 0, .15):
        body.box((x, .78, 2.525), (.07, .44, .02), "Black", rot=(0, 0, 3))
    # Mascot: a small, solemn angel with one wing
    body.cyl((0, 1.19, 2.40), .055, .20, "Metal", sides=5, radius2=.02)
    body.blob((0, 1.32, 2.40), (.09, .09, .09), "Metal")
    sheet(body, [(0, 1.24, 2.37), (.20, 1.36, 2.30), (.16, 1.20, 2.32)], "Metal", .02)
    body.box((0, .40, 2.52), (1.86, .15, .12), "Metal", rot=(0, 0, 2.5), wobble=.01)
    body.box((0, .40, -2.60), (1.86, .15, .12), "Metal", rot=(0, 0, -2), wobble=.01)
    span(body, (-.64, .64), (.46, .94), (-2.555, -2.50), "Black")
    body.box((0, .74, -2.57), (.40, .13, .035), "White", rot=(0, 0, 6))
    # The passenger is too tall: coffin out of the back, tailgate propped up on it
    box, lid = coffin(body, (.10, 1.09, -2.35), 2.05, (3, 7, 0))
    for s in SIDES:
        box.box((.02 + s * .275, 1.29, -2.94), (.06, .05, .20), "Yellow", rot=(0, 7 - s * 24, 0))
        box.box((-.02 + s * .10, 1.31, -3.375), (.05, .05, .05), "Yellow", rot=(0, 7, 0))
    box.rod((-.12, 1.31, -3.40), (.08, 1.31, -3.425), .02, "Yellow", 4)
    gate = kit.Part("Tailgate", (0, 1.66, -2.42), body, kit.turn("x", -120, 22))
    sheet(gate, [(-.72, 1.66, -2.42), (.72, 1.66, -2.42), (.70, 2.12, -2.90), (-.70, 2.06, -2.90)], "Black", .06)
    sheet(gate, [(-.56, 1.74, -2.50), (.56, 1.745, -2.50), (.54, 2.05, -2.83), (-.54, 2.00, -2.83)], "Glass", .075)
    tube(box, [(-.26, 1.11, -2.56), (-.28, 1.49, -2.56), (-.13, 1.535, -2.56), (.28, 1.535, -2.56), (.42, 1.49, -2.56), (.40, 1.11, -2.56)], .02, "Rope", (0, 0, 1), 4)
    # Wreath sliding off the roof
    centre = Vector((-.10, 1.80, -1.05))
    tube(body, ring(centre, .32, "y", 10), .08, "Leaf", (0, 1, 0), 5, closed=True)
    for i, p in enumerate(ring(centre, .33, "y", 7)):
        body.blob(p + Vector((0, .07, 0)), (.17, .13, .17), ("Pink", "White", "Yellow")[i % 3], seed=i, wobble=.01)
    for x in (-.38, .38):
        seat(body, x, .42, .42, thick=.13)
    driver = driver_points(body, -.38, .64, .39, .43, .93)
    wheel_rim = steering_wheel(body, (-.38, 1.02, .75), .14)
    span(body, (-.78, .78), (.96, 1.08), (.84, 1.02), "Black")  # dash
    radio = cb_radio(body, (.14, 1.135, .85), .43)
    whip = aerial(body, (-.76, 1.0, 1.30), back=.7)

    glass = kit.Part("Windshield", parent=body, pivot=(0, 1.01, 1.08))
    sheet(glass, [(-.78, 1.02, 1.09), (.78, 1.02, 1.09), (.70, 1.61, .66), (-.70, 1.61, .66)], "Glass", .025)
    one_wiper = wiper(glass, "Wiper", (-.1, 1.04, 1.10), (.42, 1.30, .905), (0, .59, -.43), -25, 90)
    return [body, glass, box, lid, gate, wheel_rim, one_wiper, *radio, *whip, *lights, *driver]


# ---- Mods for the junk car -----------------------------------------------------------------

def sandbag(part, at, turn, color, seed):
    """A sagging pillow, widest round its middle, with the neck tied in rope at one end."""
    verts = []
    for y, sx, sz in ((-.09, .17, .10), (-.02, .25, .165), (.03, .23, .15), (.085, .13, .075)):
        verts += [(x * sx, y, z * sz) for x, z in ((-1, -.6), (-.7, -1), (.7, -1), (1, -.6), (1, .6), (.7, 1), (-.7, 1), (-1, .6))]
    faces = [tuple(range(8)), tuple(range(24, 32))]
    faces += [(k * 8 + i, k * 8 + (i + 1) % 8, k * 8 + 8 + (i + 1) % 8, k * 8 + 8 + i) for k in range(3) for i in range(8)]
    part.mesh(verts, faces, color, (0, turn, 0), at, wobble=.012, seed=seed)
    a = math.radians(turn)
    along = lambda d: Vector(at) + Vector((-d * math.cos(a), .01, d * math.sin(a)))
    part.rod(along(.22), along(.27), .035, "Rope", 5)
    part.cyl(along(.30), .03, .08, color, "x", 5, radius2=.07, rot=(0, turn + 180, 0))


def mod_rear_ballast():
    """Kept either side of the middle, so the rocket still fits between."""
    part = kit.Part("ModRearBallast")
    for i, (x, y, z, turn, color) in enumerate(((-.46, 1.13, -1.45, 95, "Cream"), (-.44, 1.13, -1.79, 184, "Cardboard"), (-.46, 1.29, -1.62, 70, "Cream"), (.46, 1.13, -1.44, 172, "Cardboard"))):
        if i == 2:
            loose = kit.Part("Sandbag", (x, y - .08, z), part, [kit.turn("y", -9, 9), kit.turn("z", -4, 4)])
        sandbag(loose if i == 2 else part, (x, y, z), turn, color, i)
    # The anvil hops
    x, z = .44, -1.76
    base, part = part, kit.Part("Anvil", (x, 1.04, z), part, [kit.slide("y", 0, .06), kit.turn("y", -9, 9)])
    part.box((x, 1.09, z), (.36, .10, .32), "DarkMetal", top=(.7, .7))
    part.box((x, 1.20, z), (.17, .15, .18), "DarkMetal")
    part.box((x, 1.34, z), (.30, .15, .28), "DarkMetal")
    part.cyl((x + .27, 1.36, z), .085, .26, "DarkMetal", "x", 6, radius2=.01)
    part.box((x - .19, 1.38, z), (.12, .07, .2), "DarkMetal")
    return [base, loose, part]


def strap(part, points, color="Orange", width=.07):
    """A flat ratchet strap laid through (x, y) points at a fixed z."""
    z, pts = points
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        sheet(part, [(x0, y0, z - width / 2), (x1, y1, z - width / 2), (x1, y1, z + width / 2), (x0, y0, z + width / 2)], color, .022)


def mod_front_ballast():
    straps = kit.Part("ModFrontBallast")
    # Breeze block, hollow side forwards: three webs between two slabs
    z, y0, h = 1.36, 1.10, .28
    part = kit.Part("Block", (0, y0, z), straps, [kit.slide("z", -.03, .03), kit.turn("y", -4, 4)])
    for y in (y0 + .035, y0 + h - .035):
        part.box((0, y, z), (.66, .07, .34), "Rock", wobble=.006, seed=int(y * 100))
    for x in (-.28, 0, .28):
        part.box((x, y0 + h / 2, z), (.09, h - .12, .33), "Rock")
    part.box((0, y0 + h / 2, z - .13), (.60, h - .13, .03), "RockDark")
    brick = kit.Part("Brick", (.06, y0 + h, z - .02), part, [kit.slide("y", 0, .05), kit.turn("y", -20, 20)])
    brick.box((.06, y0 + h + .05, z - .02), (.30, .10, .17), "ClothRed", rot=(0, 24, 0), wobble=.01)  # and a brick, for luck
    for dz in (-.10, .11):
        strap(straps, (z + dz, [(-.915, .95), (-.915, 1.02), (-.69, 1.09), (-.35, y0 + h + .012), (.35, y0 + h + .012), (.69, 1.07), (.915, 1.02), (.915, .95)]))
    straps.box((-.52, 1.27, z - .10), (.13, .06, .11), "DarkMetal", rot=(0, 0, 41))
    return [straps, part, brick]


def mod_lift_kit():
    """Each spring is two coils run through each other: the lower rides on the axle, the upper stays with the
    car, so sliding one up packs the coils together like a real spring. Slide 0 is a wheel centre at y 0.25."""
    part = kit.Part("ModLiftKit")
    springs = []

    def coil(to, x, z, bottom, wire):
        turns, steps = 2, 6
        helix = [(x + .05 * math.cos(2 * math.pi * i / steps), bottom + .50 * i / (turns * steps), z + .12 * math.sin(2 * math.pi * i / steps)) for i in range(turns * steps + 1)]
        tube(to, helix, wire, "Yellow", (0, 1, 0), 4)

    for end, z in zip("FR", JUNK_AXLES):
        for side, s in zip("LR", SIDES):
            x = s * .675  # tight against the body, clear of a steered wheel
            spring = kit.Part(f"Spring_{end}{side}", (x, .17, z), part, kit.slide("y", -.20, .25))
            springs.append(spring)
            coil(spring, x, z, .20, .033)
            spring.box((x, .17, z), (.09, .06, .26), "DarkMetal")
            coil(part, x, z, .45, .030)
            # Strut tops have punched up through the wings
            part.cyl((s * .79, 1.05, z), .10, .14, "DarkMetal", sides=8, radius2=.08)
            part.cyl((s * .79, 1.14, z), .05, .07, "Yellow", sides=6)
    return [part, *springs]


def mod_lowered_suspension():
    part = kit.Part("ModLoweredSuspension")
    for s in SIDES:
        slab(part, [(-.80, .40), (-.74, .13), (.68, .10), (.80, .40)], s * .87, s * .985, "Yellow")
        slab(part, [(-.72, .235), (-.70, .165), (.66, .145), (.69, .235)], s * .97, s * 1.0, "Black")
        for z in (-.5, .0, .5):
            part.box((s * .99, .33, z), (.03, .05, .05), "Metal")
    # Chin and tail lips, both already chewed by the road
    for z, d in ((1.98, 1), (-1.95, -1)):
        part.box((0, .245, z), (1.76, .16, .10), "Yellow", rot=(d * -14, 0, 0), top=(.95, 1), wobble=.015)
        part.box((-.05, .16, z + d * .06), (1.86, .03, .22), "Black", rot=(0, 0, d * 1.5), wobble=.012)
    return [part]


def mod_roll_cage():
    part = kit.Part("ModRollCage")
    # The back hoop stands on the wing: any lower and it would be in the wheel
    legs = {z: [(1.0, .36, z0), (.98, 1.02, z0), (.86, 1.75, z)] for z, z0 in ((.36, .72), (-.32, -.32))}
    legs[-1.05] = [(.87, 1.0, -1.22), (.94, 1.06, -1.22), (.86, 1.75, -1.05)]
    for z, leg in legs.items():
        hoop = [(-x, y, lz) for x, y, lz in leg] + [(x, y, lz) for x, y, lz in leg[::-1]]
        tube(part, hoop, .036, "Orange", (0, 0, 1), 6)
    for s in SIDES:
        part.rod((s * .86, 1.75, .40), (s * .86, 1.75, -1.09), .034, "Orange")
        part.rod((s * .99, .55, .72), (s * .99, .92, -.32), .03, "Orange")
        part.rod((s * .99, .55, -.32), (s * .93, 1.04, -1.22), .03, "Orange")
        for z0 in (.72, -.32):
            span(part, sorted((s * .88, s * 1.04)), (.30, .37), (z0 - .06, z0 + .06), "DarkMetal")
        span(part, sorted((s * .78, s * .97)), (.99, 1.04), (-1.31, -1.13), "DarkMetal")
        part.rod((s * .87, 1.75, .10), (s * .87, 1.75, -.22), .06, "Blue", 6)  # pool-noodle padding
    part.rod((-.86, 1.75, -.32), (.86, 1.75, -1.05), .03, "Orange")
    return [part]


def mod_cargo_rack():
    part = kit.Part("ModCargoRack")
    y = 1.85
    for s in SIDES:
        for z in (.12, -.88):
            part.rod((s * .60, 1.65, z), (s * .66, y, z), .03, "DarkMetal", 5)
        span(part, sorted((s * .60, s * .68)), (y - .05, y), (-1.15, .40), "DarkWood")
        for z in (.38, -.38, -1.13):
            part.rod((s * .76, y, z), (s * .79, y + .17, z), .022, "Metal", 5)
        part.rod((s * .79, y + .17, .42), (s * .79, y + .17 - (.05 if s > 0 else 0), -1.17), .022, "Metal", 5)
    for z, turn in ((.32, 2), (.07, -1), (-.18, 1), (-.45, -3), (-.98, 6)):  # one slat's missing
        part.box((0, y + .022, z), (1.62, .04, .15), "Wood", rot=(0, turn, 0), wobble=.006)
    part.rod((-.79, y + .17, .42), (.79, y + .17, .42), .022, "Metal", 5)
    rope = kit.Part("Rope", (.79, y + .17, -1.0), part, [kit.turn("x", -30, 30), kit.turn("z", -3, 40)])
    tube(rope, [(.79, y + .17, -1.0), (.86, y - .1, -1.02), (.85, y - .34, -.98)], .018, "Rope", (0, 0, 1), 4)
    return [part, rope]


def girder(part, a, b, color, height=.15, width=.12):
    """An I-beam running along x or z between two points."""
    a, b = Vector(a), Vector(b)
    along_x = abs(b.x - a.x) > abs(b.z - a.z)
    length, mid = (b - a).length, (a + b) / 2
    size = lambda w, h: (length, h, w) if along_x else (w, h, length)
    part.box(mid, size(width * .3, height * .9), color)
    for s in SIDES:
        part.box(mid + Vector((0, s * (height / 2 - .015), 0)), size(width, .035), color)


def mod_reinforced_axles():
    part = kit.Part("ModReinforcedAxles")
    for z in JUNK_AXLES:
        girder(part, (-.65, .20, z), (.65, .20, z), "Orange", .18, .20)
        for s in SIDES:
            part.box((s * .66, .20, z), (.06, .24, .26), "DarkMetal")
            part.rod((s * .62, .14, z), (s * .12, .14, z - math.copysign(.75, z)), .04, "Orange", 5)
            for y in (.13, .27):
                part.box((s * .695, y, z + .09), (.03, .05, .05), "Metal")
        part.box((0, .20, z), (.30, .26, .28), "Rust", top=(.8, .8), wobble=.012)
    girder(part, (0, .20, -1.2), (0, .20, 1.2), "Orange", .16, .18)
    # The tail beam you see from the chase camera
    girder(part, (-.80, .22, -1.88), (.80, .22, -1.88), "Orange", .15, .12)
    for x in (-.55, -.05, .45):
        part.box((x, .22, -1.95), (.12, .13, .02), "Black", rot=(0, 0, 35))
    return [part]


def mod_winch():
    """Sits above the front tow hook and leaves it clear."""
    part = kit.Part("ModWinch")
    y, z = .84, 2.13
    drum = kit.Part("Drum", (0, y, z), part, kit.spin("x"))
    part.box((0, .69, 2.05), (.92, .05, .30), "DarkMetal")
    for s in SIDES:
        part.box((s * .36, .84, z), (.06, .30, .28), "Yellow", top=(1, .7))
        drum.cyl((s * .30, y, z), .15, .04, "Metal", "x", 7)
        drum.box((s * .30, y, z), (.05, .27, .05), "Rust")
    drum.cyl((0, y, z), .115, .58, "Rope", "x", 7)
    drum.rod((-.27, y + .11, z), (.27, y + .02, z + .108), .02, "Tape", 4)  # cable crossing itself
    part.cyl((.47, y, z), .11, .18, "DarkMetal", "x", 8)
    tube(drum, [(-.30, y, z), (-.50, y, z), (-.50, y + .09, z + .035), (-.58, y + .09, z + .035)], .02, "Metal", (0, 1, .3), 5)
    # Cable over the front, down to a hook that's far too big
    x = -.17
    lip = (x, y + .02, z + .135)
    tube(part, [(x, y + .10, z + .02), lip, (x, y - .02, z + .137)], .024, "Rope", (1, 0, 0), 5)
    hook = kit.Part("Hook", lip, part, [kit.turn("x", -40, 2), kit.turn("z", -25, 25)])
    hook.rod(lip, (x, .60, z + .16), .022, "Rope", 5)
    hook.cyl((x, .56, z + .16), .05, .10, "ClothRed", sides=6)
    tube(hook, ring((x, .42, z + .16), .10, "z", 7, 90, -270), .032, "Metal", (0, 0, 1), 5)
    return [part, drum, hook]


def mod_stripped_interior():
    """Nothing can be cut out of the car from here, so these are 'holes': black panels showing bare ribs."""
    part = kit.Part("ModStrippedInterior")
    for s in SIDES:
        x = s * .925
        part.box((x, .69, -.585), (.03, .52, .50), "Black")
        for a, b in (((.45, -.36), (.93, -.81)), ((.93, -.36), (.45, -.81))):
            part.rod((x + s * .012, *a), (x + s * .012, *b), .022, "Primer", 4)
        for y in (.44, .94):
            part.box((x, y, -.585), (.055, .05, .54), "Primer")
        for z in (-.34, -.83):
            part.box((x, .69, z), (.05, .54, .05), "Primer")
    # Peeled roof: ribs over a hole
    part.box((0, 1.685, -.36), (1.10, .035, 1.0), "Black", rot=(0, 0, 1))
    for z in (-.84, -.36, .12):
        part.box((0, 1.70, z), (1.20, .05, .07), "Primer", rot=(0, 0, 1))
    for s in SIDES:
        part.box((s * .57, 1.70 + s * .01, -.36), (.07, .05, 1.02), "Primer")
    # The skin rolled back like a sardine tin
    part.cyl((0, 1.75, -.95), .08, 1.14, "Metal", "x", 7, wobble=.01)
    # Wiring left dangling, foam trailing out
    wires = kit.Part("Wires", (-.52, .97, -1.93), part, [kit.turn("x", -2, 40), kit.turn("z", -10, 10)])
    for i, (color, x) in enumerate((("ClothRed", -.60), ("Yellow", -.52), ("Blue", -.44))):
        tube(wires, [(x, .97, -1.93), (x - .02, .93, -2.02), (x + .03, .70 - .05 * i, -2.04), (x + .02 * i, .56 - .07 * i, -2.0)], .014, color, (1, 0, 0), 4)
    return [part, wires]


def mod_rocket_booster():
    """The cradle stays put; the rocket squirms in it and the nozzle steers."""
    cradle = kit.Part("ModRocketBooster")
    y, r = 1.36, .20
    part = kit.Part("Rocket", (0, 1.20, -1.63), cradle, [kit.turn("y", -5, 5), kit.turn("x", -4, 4), kit.turn("z", -6, 6)])
    nozzle = kit.Part("Nozzle", (0, y, -2.33), part, [kit.turn("y", -16, 16), kit.turn("x", -16, 16)])
    part.cyl((0, y, -1.83), r, 1.00, "White", "z", 10)
    part.cyl((0, y, -1.22), r, .22, "ClothRed", "z", 10, radius2=.09)
    for z in (-1.50, -2.12):
        part.cyl((0, y, z), r + .015, .08, "ClothRed", "z", 10)
    # Nozzle: a dented bucket with the pilot light on
    nozzle.blob((0, y, -2.33), (.24, .24, .20), "DarkMetal")
    nozzle.cyl((0, y, -2.44), .24, .24, "DarkMetal", "z", 10, radius2=.11, wobble=.012)
    nozzle.cyl((0, y, -2.565), .18, .03, "Orange", "z", 10)
    nozzle.cyl((0, y, -2.58), .10, .03, "Yellow", "z", 8)
    # Fins, one from a different rocket
    for turn, color in ((45, "ClothRed"), (135, "ClothRed"), (225, "Wood"), (315, "ClothRed")):
        a = math.radians(turn)
        out = Vector((math.cos(a), math.sin(a), 0))
        base = Vector((0, y, 0))
        sheet(part, [base + out * d + Vector((0, 0, z)) for d, z in ((.17, -1.85), (.17, -2.30), (.40, -2.46), (.38, -2.24))], color, .035)
    # Cradle and tape
    for z in (-1.46, -1.80):
        cradle.box((0, 1.12, z), (.42, .18, .10), "DarkWood", rot=(0, 0, 3), top=(.75, 1), wobble=.01)
    part.cyl((0, y, -1.72), r + .012, .10, "Tape", "z", 10, rot=(0, 7, 0))
    # Gauge and dodgy plumbing
    part.cyl((.03, y + .23, -1.93), .075, .05, "Metal", "z", 8, rot=(0, 0, 0))
    part.cyl((.03, y + .23, -1.955), .055, .03, "White", "z", 8)
    part.box((.045, y + .245, -1.975), (.012, .06, .01), "Black", rot=(0, 0, -40))
    tube(part, [(-.18, y, -1.60), (-.27, y + .06, -1.75), (-.27, y + .04, -2.15), (-.14, y, -2.30)], .022, "Rust", (0, 1, 0), 5)
    return [cradle, part, nozzle]


# ---- The logging truck ---------------------------------------------------------------------
# Two models, each centred between its axles, so the game can lay each along the bends of the trail. The
# trailer's front end rests on the tractor's back axle. The axle positions must match World/TruckRoute.cs.

def truck_axle(body, name, z, twin=False, radius=.5):
    """A pair of wheels that turn together."""
    axle = kit.Part(name, (0, radius, z), body, kit.spin("x"))
    axle.cyl((0, radius, z), .08, 1.9, "DarkMetal", "x", 6)
    for s in SIDES:
        x, w = s * (.86 if twin else .98), .52 if twin else .3
        axle.cyl((x, radius, z), radius, w, "Rubber", "x", 12)
        axle.cyl((s * (abs(x) + w / 2), radius, z), radius * .55, .05, "Orange", "x", 8)
        axle.box((s * (abs(x) + w / 2 + .02), radius + .15, z), (.04, .12, .08), "White")  # shows that it's turning
    return axle


def logging_truck():
    body = kit.Part("LoggingTruck")
    span(body, (-.45, .45), (.55, .85), (-2.7, 2.3), "DarkMetal")                  # chassis
    body.box((0, 1.35, 2.15), (1.7, 1.05, 1.5), "Orange", top=(.92, .94), wobble=.02)  # bonnet
    body.box((0, 1.33, 2.92), (1.3, .85, .06), "DarkMetal")
    for i in range(4):
        body.box((-.45 + i * .3, 1.33, 2.96), (.09, .78, .05), "Metal")            # grille teeth
    body.box((0, .72, 3.02), (2.4, .38, .22), "Metal", wobble=.02)                 # bumper
    body.box((0, 1.02, 3.10), (1.3, .5, .09), "Rust", rot=(-8, 0, 0))              # somebody's old bonnet, as a bull bar
    body.box((0, 1.95, .72), (2.2, 2.2, 1.5), "Orange", top=(.93, .86), wobble=.015)   # cab
    body.box((0, 2.42, 1.40), (1.78, .72, .10), "Glass", rot=(-6, 0, 0))
    for s in SIDES:
        body.box((s * 1.06, 2.42, .74), (.08, .64, .95), "Glass", rot=(0, 0, s * 2))
        body.box((s * .98, .98, 1.9), (.36, .14, 1.35), "Orange", rot=(0, 0, -s * 5))  # mudguards
        body.rod((s * .98, 1.0, -.22), (s * .98, 3.6, -.22), .09, "Metal", 6)      # stacks
        body.box((s * 1.28, 2.45, 1.45), (.24, .5, .07), "DarkMetal")              # mirrors
        body.box((s * .95, .62, .7), (.42, .55, 1.3), "Metal")                     # tanks
    body.box((0, 3.12, .85), (1.5, .24, .22), "Yellow", rot=(0, 0, 2))             # name board
    for i in range(5):
        body.cyl((-.8 + i * .4, 3.18, 1.02), .08, .07, "Headlight", "z", 6)
    body.cyl((0, .92, -1.9), .5, .14, "DarkMetal", sides=10)                       # what the trailer sits on
    points = [headlight(body, s * .92, 1.18, 2.98, .17) for s in SIDES]
    for s in SIDES:
        body.box((s * .7, .75, -2.72), (.3, .14, .05), "Taillight")
    return [body, truck_axle(body, "Axle_F", 1.9), truck_axle(body, "Axle_R", -1.9, twin=True)] + points


def logging_trailer():
    body = kit.Part("LoggingTrailer")
    span(body, (-.35, .35), (1.0, 1.24), (-5.0, 4.4), "DarkMetal")
    for z in (3.2, 0, -3.4):                                                       # bunks with stakes
        body.box((0, 1.32, z), (2.3, .16, .22), "Rust")
        for s in SIDES:
            body.box((s * 1.1, 2.2, z), (.12, 1.8, .16), "Rust", rot=(0, 0, -s * 3))
    rows = [(1.68, (-.72, 0, .72)), (2.28, (-.38, .36)), (2.80, (.02,))]
    for k, (y, xs) in enumerate(rows):
        for i, x in enumerate(xs):
            a, b, r = (x, y, -5.7 + .35 * ((i + k) % 3)), (x, y + .03, 4.1 - .3 * ((i * 2 + k) % 3)), .33 - .02 * k
            body.rod(a, b, r, "Bark", 8)
            for end, way in ((a, -1), (b, 1)):
                body.cyl((end[0], end[1], end[2] + way * .01), r * .86, .04, "Cream", "z", 8)
    for z in (1.6, -1.8):                                                          # chains over the load
        tube(body, [(-1.12, 1.4, z), (-1.02, 2.1, z), (-.35, 3.12, z), (.4, 3.12, z), (1.02, 2.1, z), (1.12, 1.4, z)], .035, "Metal", (0, 0, 1), 4)
    body.box((.02, 2.68, -5.06), (.3, .42, .03), "ClothRed", rot=(0, 0, 8))         # the legally required rag
    span(body, (-.4, .4), (.5, 1.0), (-4.7, -3.0), "DarkMetal")
    for s in SIDES:
        body.box((s * .8, .95, -5.02), (.3, .14, .05), "Taillight")
    return [body, truck_axle(body, "Axle_A", -3.4, twin=True), truck_axle(body, "Axle_B", -4.5, twin=True)]


MODELS = {
    "LoggingTruck": logging_truck, "LoggingTrailer": logging_trailer,
    "JunkCar": junk_car, "Wheel": wheel, "MilkFloat": milk_float, "GolfCart": golf_cart, "Hearse": hearse,
    "ModRearBallast": mod_rear_ballast, "ModFrontBallast": mod_front_ballast, "ModLiftKit": mod_lift_kit,
    "ModLoweredSuspension": mod_lowered_suspension, "ModRollCage": mod_roll_cage, "ModBigTires": mod_big_tires,
    "ModCargoRack": mod_cargo_rack, "ModReinforcedAxles": mod_reinforced_axles, "ModWinch": mod_winch,
    "ModStrippedInterior": mod_stripped_interior, "ModRocketBooster": mod_rocket_booster,
}

if __name__ == "__main__":
    kit.main({name: ("Vehicles", build) for name, build in MODELS.items()})
