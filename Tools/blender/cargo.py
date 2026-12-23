"""Cargo, and the daft things people ride down the mountain on. See kit.py for how to run this and for the axes.

Every model stands on y=0 with its bottom centre at the origin and its front facing +z.
The animals share one skeleton (see skeleton), so one set of animation code drives them all.
"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import kit
import contextlib, math, random
from mathutils import Matrix, Vector
from types import SimpleNamespace
from kit import Part, slide, spin, turn


# ---- helpers ----

def frame(at=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    """A function that scales and turns a point about the origin, then moves it to `at`."""
    turned = Matrix.Identity(3)
    for angle, axis in zip(rot, "XYZ"):
        turned = Matrix.Rotation(math.radians(angle), 3, axis) @ turned
    return lambda v: turned @ Vector(v) * scale + Vector(at)


@contextlib.contextmanager
def placed(*parts, **where):
    """Everything added to `parts` inside the block goes through frame(**where). Pivots don't: use frame for those."""
    first = [len(p.verts) for p in parts]
    yield
    move = frame(**where)
    for p, n in zip(parts, first):
        p.verts[n:] = [move(v) for v in p.verts[n:]]


def tub(part, at, size, wall, color, inside=None, flare=0.0):
    """An open-topped box with real wall thickness; `at` is its bottom centre. `flare` widens the rim."""
    w, h, d = size
    def ring(inset, y, grow):
        x, z = w / 2 - inset + grow, d / 2 - inset + grow
        return [(-x, y, -z), (x, y, -z), (x, y, z), (-x, y, z)]
    verts = ring(0, 0, 0) + ring(0, h, flare) + ring(wall, h, flare) + ring(wall, wall, 0)
    faces = [(0, 1, 2, 3)] + [(r + i, r + (i + 1) % 4, r + 4 + (i + 1) % 4, r + 4 + i) for r in (0, 4, 8) for i in range(4)] + [(12, 13, 14, 15)]
    part.mesh(verts, faces, color, at=at)
    if inside:
        part.colors[-5:] = [inside] * 5


def loft(part, stations, color, sides=8, wobble=0.0, patches={}):
    """A closed tube along z through (z, centre y, half width, half height) stations, back to front.
    `patches` recolours single faces: {(station, side): color}. With 8 sides, side 1 is the top,
    3 the left (-x), 5 the bottom and 7 the right."""
    angles = [2 * math.pi * (i + .5) / sides for i in range(sides)]
    verts = [(w * math.cos(a), y + h * math.sin(a), z) for z, y, w, h in stations for a in angles]
    last = len(stations) - 1
    faces, colors = [], []
    for s in range(last):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((s * sides + i, s * sides + j, (s + 1) * sides + j, (s + 1) * sides + i))
            colors.append(patches.get((s, i), color))
    faces += [tuple(range(sides)), tuple(range(last * sides, (last + 1) * sides))]
    part.mesh(verts, faces, color, wobble=wobble)
    part.colors[-len(faces):] = colors + [patches.get("back", color), patches.get("front", color)]


def prism(part, at, outline, depth, color, axis="z", rot=(0, 0, 0), wobble=0.0):
    """A flat outline given real thickness, centred on `at`. Outline points are (x, y), or (x, z) when axis is "y"."""
    n = len(outline)
    point = (lambda a, b, d: (a, b, d)) if axis == "z" else (lambda a, b, d: (a, d, b))
    verts = [point(a, b, d) for d in (-depth / 2, depth / 2) for a, b in outline]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    part.mesh(verts, faces, color, rot, at, wobble)


def path(part, points, radius, color, sides=5):
    """A bent bar through all the points; each section overlaps the next a little so corners have no gaps."""
    points = [Vector(p) for p in points]
    for a, b in zip(points, points[1:]):
        part.rod(a, b + (b - a).normalized() * radius * 0.5, radius, color, sides)


def fragile_mark(part, at, size, color="ClothRed"):
    """The wine-glass sign, on a surface facing +z."""
    x, y, z = at
    s = size
    part.box((x, y + s * .25, z), (s * .28, s * .45, .012), color, top=(1.9, 1))
    part.box((x, y - s * .15, z), (s * .09, s * .4, .012), color)
    part.box((x, y - s * .4, z), (s * .45, s * .1, .012), color)


def tape(part, at, size, rot=(0, 0, 0)):
    part.box(at, size, "Tape", rot, wobble=.004)


def eyes(part, x, y, z, size, look=((0, 0), (0, 0)), lid=None):
    """Two bulging eyes facing forward and out. `look` moves each pupil, so they need not agree."""
    for side, (dx, dy) in zip((-1, 1), look):
        part.blob((side * x, y, z), (size, size, size), "White")
        r = size / 2
        way = Vector((side * .45 + dx, dy, 1)).normalized()
        part.blob(Vector((side * x, y, z)) + way * r * .78, (size * .5, size * .5, size * .5), "Black")
        if lid:
            part.box((side * x, y + r * .75, z), (size * 1.1, size * .45, size * 1.1), lid, rot=(0, 0, side * -14))


def skeleton(neck, head, jaw, ear, tail, graze=90, ears=((0, 0, -1), (0, 0, 1)), ear_range=((-40, 30), (-40, 30)),
             wag="z", lift=(-40, 25)):
    """The Parts every animal has, empty, with the same names and joint order. Points are pivots; `ear` is the right
    one's. `graze` is how far the neck goes down. On every ear, positive lifts it. Legs come from legs()."""
    a = SimpleNamespace(body=Part("Body"))
    a.neck = Part("Neck", neck, a.body, [turn("y", -30, 30), turn("x", -25, graze)])
    a.head = Part("Head", head, a.neck, [turn("y", -50, 50), turn("x", -45, 35), turn("z", -25, 25)])
    a.jaw = Part("Jaw", jaw, a.head, turn("x", 0, 28))
    a.ear_l = Part("Ear_L", (-ear[0], ear[1], ear[2]), a.head, turn(ears[0], *ear_range[0]))
    a.ear_r = Part("Ear_R", ear, a.head, turn(ears[1], *ear_range[1]))
    a.tail = Part("Tail", tail, a.body, [turn(wag, -40, 40), turn("x", *lift)])
    a.parts = [a.body, a.neck, a.head, a.jaw, a.ear_l, a.ear_r, a.tail]
    return a


def fill_jaw(part, muzzle, color):
    """A lower jaw tucked up into a muzzle made by loft from the same stations. The inside of the mouth is red."""
    verts = []
    for z, y, w, h in muzzle:
        verts += [(-.7 * w, y - .5 * h, z), (.7 * w, y - .5 * h, z), (.5 * w, y - h - .02, z), (-.5 * w, y - h - .02, z)]
    last = len(muzzle) - 1
    faces = [(s * 4 + i, s * 4 + (i + 1) % 4, s * 4 + 4 + (i + 1) % 4, s * 4 + 4 + i) for i in range(4) for s in range(last)]
    part.mesh(verts, faces + [(0, 1, 2, 3), tuple(range(last * 4, last * 4 + 4))], color)
    n = len(faces) + 2
    part.colors[-n:-n + last] = ["ClothRed"] * last


def legs(body, x, front, back, hip, top, foot, color, hoof, lean=0.0):
    """Four legs, each Leg_ at the hip and Shin_ at the knee: FL, FR, RL, RR. A negative hip turn swings the leg
    forwards. Front knees fold the foot back and rear hocks fold it forward, never the other way."""
    parts = []
    for name, side, z in (("FL", -1, front), ("FR", 1, front), ("RL", -1, back), ("RR", 1, back)):
        hip_at = Vector((side * x, hip, z))
        knee = Vector((side * (x + lean * .3), hip * .48, z + (.02 if z > 0 else -.03)))
        leg = Part("Leg_" + name, hip_at, body, turn("x", -50, 50))
        shin = Part("Shin_" + name, knee, leg, turn("x", 0, 80) if z > 0 else turn("x", -80, 0))
        out = side * (x + lean)
        hoof_h = foot * 1.1
        # A ball at the hip and a drum across the knee keep them closed at any angle.
        leg.blob(hip_at, (top * 2.1, top * 2.1, top * 2.1), color)
        loft_leg(leg, hip_at, knee, top, foot * .8, color)
        shin.cyl(knee, foot, foot * 1.8, color, axis="x", sides=6)
        loft_leg(shin, knee, (out, hoof_h * .8, z), foot * .85, foot * .7, color)
        shin.box((out, hoof_h / 2, z + foot * .2), (foot * 2, hoof_h, foot * 2.3), hoof, top=(.75, .75))
        parts += [leg, shin]
    return parts


def loft_leg(part, a, b, ra, rb, color, sides=6):
    """A tapered bar from a (radius ra) down to b (radius rb), with level ends."""
    ring = lambda c, r: [(c[0] + r * math.cos(math.tau * i / sides), c[1], c[2] + r * math.sin(math.tau * i / sides)) for i in range(sides)]
    faces = [tuple(range(sides)), tuple(range(sides, 2 * sides))]
    faces += [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
    part.mesh(ring(a, ra) + ring(b, rb), faces, color)


# ---- cargo ----

def crate():
    p = Part("Crate")
    tub(p, (0, .04, 0), (.70, .72, .70), .03, "DarkWood")
    p.box((0, .54, 0), (.62, .12, .62), "Rope", wobble=.035)                # straw
    tilts = [(3, -2, 2, -3), (-2, 3, -1, 2), (2, 1, -4, 1), (-1, -3, 2, 3)]
    for side in range(4):
        with placed(p, rot=(0, 90 * side, 0)):
            for i, tilt in enumerate(tilts[side]):
                p.box((0, .13 + i * .18, .365), (.72, .155, .04), "Wood", rot=(0, 0, tilt), wobble=.006)
            p.box((-.365, .41, .365), (.10, .80, .10), "Cardboard", rot=(0, 0, tilts[side][0] * .4), wobble=.008)
    lid = Part("Lid", (0, .755, -.36), p, turn("x", -80, 0))
    for i, skew in enumerate((2, -3, 1, 4)):
        lid.box((-.27 + i * .18, .775, 0), (.16, .04, .76), "Wood", rot=(0, skew, 0), wobble=.006)
    p.box((.02, .40, .395), (.10, .86, .03), "Cardboard", rot=(0, 0, 48))
    with placed(p, rot=(0, 180, 0)):
        p.box((0, .42, .395), (.42, .42, .02), "Cream", rot=(0, 0, 5))
        fragile_mark(p, (0, .42, .408), .34)
    lid.box((.14, .81, .1), (.42, .03, .12), "Primer", rot=(0, 28, 0))  # somebody's repair
    return [p, lid]


def pig_crate():
    """Open slats with nothing in it. The game stands a pig in there sideways, at 85% (LiveCargo), so its nose is at +x."""
    w, h, d = 1.44, .96, .70
    p = Part("PigCrate")
    p.box((0, .05, 0), (w, .06, d), "DarkWood", wobble=.006)
    p.box((0, .10, 0), (w - .14, .05, d - .12), "Rope", wobble=.03)  # straw
    for x in (-1, 1):
        for z in (-1, 1):
            p.box((x * (w / 2 - .04), h / 2, z * (d / 2 - .03)), (.08, h, .06), "DarkWood", wobble=.005)
    for z, tilts in ((1, (1, -2, 2)), (-1, (-1, 2, -1))):
        for y, tilt in zip((.20, .50, .82), tilts):
            p.box((0, y, z * (d / 2 + .005)), (w, .09, .03), "Wood", rot=(0, 0, tilt), wobble=.005)
    for x in (-1, 1):
        for y, tilt in zip((.20, .50, .82), (2, -3, 1)):
            p.box((x * (w / 2 + .005), y, 0), (.03, .09, d), "Wood", rot=(tilt, 0, 0), wobble=.005)
    p.box((-.40, .50, d / 2 + .03), (.34, .24, .02), "Cream", rot=(0, 0, -6))
    fragile_mark(p, (-.40, .50, d / 2 + .045), .20)
    lid = Part("Lid", (0, h, -d / 2), p, turn("x", -50, 0))
    for i, skew in enumerate((3, -2, 4, -3)):
        lid.box((-.54 + i * .36, h + .015, 0), (.13, .035, d + .04), "Wood", rot=(0, skew, 0), wobble=.005)
    for z in (-.22, .22):
        lid.box((0, h + .045, z), (w * .95, .03, .07), "Wood", wobble=.005)
    return [p, lid]


def fridge():
    p = Part("Fridge")
    with placed(p, at=(0, .06, -.34), rot=(90, 0, 0)):  # the cabinet, opening forwards; tub "depth" is height
        tub(p, (0, 0, -.52), (.70, .58, 1.04), .05, "White", inside="Glass")
    with placed(p, at=(0, 1.10, -.34), rot=(90, 0, 0)):  # freezer, the same way up
        tub(p, (0, 0, -.245), (.70, .58, .49), .05, "White", inside="Glass")
    p.blob((-.14, 1.20, -.05), (.34, .16, .36), "Snow", wobble=.02)         # needs defrosting
    p.box((.13, 1.20, .03), (.22, .11, .16), "Orange", rot=(0, 20, 0))
    p.box((0, 1.11, .20), (.68, .02, .10), "DarkMetal")
    for y in (.42, .76):
        p.box((0, y, -.06), (.60, .025, .44), "Metal")
    p.cyl((-.15, .545, .02), .06, .22, "White", sides=6)  # milk
    p.cyl((-.15, .68, .02), .035, .05, "Blue", sides=6)
    p.blob((.13, .84, 0), (.24, .15, .2), "Leaf", wobble=.01)  # something that was food once
    freezer = Part("FreezerDoor", (-.35, 1.36, .245), p, turn("y", -105, 0))  # hangs crooked on taped-up hinges
    with placed(freezer, at=(0, 1.36, .30), rot=(3, -4, 3)):
        freezer.box((0, 0, 0), (.70, .45, .09), "White", wobble=.006, top=(.97, .9))
        freezer.box((.25, -.06, .075), (.05, .22, .06), "Metal", rot=(0, 0, 4))
        tape(freezer, (-.18, .04, .05), (.42, .07, .014), (0, 0, 24))
        tape(freezer, (-.17, .02, .057), (.40, .07, .014), (0, 0, -31))
    # Coil and motor on the back.
    zigzag = [(-.24 if i % 2 else .24, .45 + i * .16, -.375) for i in range(6)]
    path(p, zigzag, .014, "DarkMetal", 4)
    p.box((0, .22, -.36), (.44, .2, .08), "DarkMetal")
    for x in (-.27, .27):
        for z in (-.24, .16):
            p.cyl((x, .035, z), .04, .07, "DarkMetal", sides=6)

    door = Part("Door", (-.35, .07, .245), p, turn("y", -110, 0))
    door.box((0, .585, .295), (.69, 1.02, .09), "White", wobble=.006)
    door.box((.25, .82, .37), (.05, .34, .06), "Metal", rot=(0, 0, -5))
    door.box((-.12, .72, .345), (.20, .25, .012), "Yellow", rot=(0, 0, 9))   # takeaway menu
    door.box((-.12, .83, .355), (.05, .05, .02), "ClothRed", rot=(0, 0, 30))  # magnet
    door.box((.02, .42, .345), (.13, .13, .012), "Pink", rot=(0, 0, -12))
    door.box((.02, .47, .355), (.04, .04, .02), "Blue", rot=(0, 0, 10))
    door.box((-.18, .16, .342), (.30, .13, .008), "Rust", rot=(0, 0, 4), top=(.5, 1))
    return [p, freezer, door]


def china():
    p = Part("China")
    tub(p, (0, 0, 0), (.48, .34, .48), .025, "Cardboard", inside="DarkWood", flare=.01)
    p.box((0, .24, 0), (.43, .06, .43), "Cream", wobble=.018)  # packing paper
    p.box((.09, .325, .252), (.20, .05, .014), "Cardboard", rot=(30, 0, 9), wobble=.008)  # the front flap got torn off
    flaps = []
    for name, side, droop, lift in (("R", 1, 58, 45), ("B", 2, 20, 85), ("L", 3, 40, 85)):  # the spout stops the right one
        around = dict(rot=(0, 90 * side, 0))
        flap = Part("Flap_" + name, frame(**around)((0, .335, .24)), p, turn([round(n) for n in frame(**around)((1, 0, 0))], -lift - droop, 80 - droop))
        with placed(flap, **around):
            with placed(flap, at=(0, .335, .24), rot=(droop, 0, 0)):
                flap.box((0, 0, .085), (.44, .016, .19), "Cardboard", wobble=.005)
        flaps.append(flap)
    plates = Part("Plates", (-.09, .26, -.05), p, turn("z", -6, 8))
    for x, tilt, r, color in ((-.17, 6, .17, "White"), (-.12, 11, .18, "Blue"), (-.07, 9, .17, "White"), (-.015, 17, .15, "Pink")):
        plates.cyl((x, .36, -.05), r, .024, color, axis="x", sides=10, rot=(0, 12, -tilt), radius2=r * .8)
    pot = Part("Teapot", (.115, .30, .06), p, [turn("x", -12, 12), turn("z", -14, 14)])
    with placed(pot, at=(.115, .40, .06), rot=(8, -30, -14)):
        pot.blob((0, 0, 0), (.23, .20, .23), "White", detail=1)
        pot.cyl((0, .095, 0), .06, .03, "Blue", sides=7)
        pot.blob((0, .13, 0), (.05, .05, .05), "Blue")
        path(pot, [(.08, -.03, 0), (.15, .02, 0), (.19, .11, 0)], .021, "White")
        path(pot, [(-.08, .06, 0), (-.16, .07, 0), (-.17, -.01, 0), (-.09, -.05, 0)], .014, "Blue")
    p.box((.12, .29, -.15), (.11, .09, .11), "Pink", top=(1.3, 1.3), rot=(10, 20, 14))  # cup
    fragile_mark(p, (.02, .16, .248), .26)
    tape(p, (.245, .16, 0), (.012, .06, .50), (4, 0, 0))
    p.box((-.17, .036, .245), (.13, .06, .012), "DarkWood", wobble=.004)  # damp corner
    return [p, *flaps, plates, pot]


def log():
    p = Part("Log")
    rng = random.Random(4)
    rings = [(z, .254 + .045 * math.sin(z * 1.7 + 1), .235 + rng.uniform(-.018, .018), .23 + rng.uniform(-.018, .015))
             for z in (-1.97, -1.4, -.7, 0, .75, 1.45, 1.97)]
    dark = {(s, i): "DarkWood" for s, i in ((0, 2), (1, 2), (1, 6), (2, 0), (3, 3), (4, 6), (5, 7), (4, 1))}
    moss = {(1, 1): "Leaf", (3, 1): "Leaf", (3, 2): "LeafDark", (4, 7): "Leaf"}
    loft(p, rings, "Bark", sides=9, patches={**dark, **moss})
    for end, (_, y, _, _) in ((-1, rings[0]), (1, rings[-1])):
        for r, z, color in ((.205, 1.985, "Cream"), (.135, 1.995, "Wood"), (.085, 2.0, "Cream"), (.03, 2.005, "DarkWood")):
            p.cyl((0, y, end * (z - .03)), r, .06, color, axis="z", sides=9)
    for a, b in (((.1, .38, .9), (.30, .60, 1.08)), ((-.12, .36, -.75), (-.33, .52, -.62)), ((0, .4, -1.3), (.04, .66, -1.42))):
        a, b = Vector(a), Vector(b)
        p.rod(a, b, .055, "Bark", 6)
        p.rod(b - (b - a) * .1, b + (b - a).normalized() * .008, .042, "Cream", 6)
    p.rod((.03, .60, -1.40), (.02, .80, -1.36), .016, "Bark", 4)  # it still thinks it's a tree
    for way, y in ((0, .80), (130, .76), (245, .71)):
        with placed(p, at=(.02, y, -1.36), rot=(0, way, 0)):
            prism(p, (0, .05, .11), [(0, -.12), (.06, 0), (0, .15), (-.06, 0)], .02, "Leaf", axis="y", rot=(-28, 0, 0))
    return [p]


def sofa():
    p = Part("Sofa")
    fabric = "Cloth"
    p.box((0, .25, .02), (1.86, .26, .80), fabric, wobble=.01)
    p.box((0, .57, -.33), (1.86, .66, .24), fabric, rot=(-8, 0, 0), wobble=.02, top=(.97, .8))
    for side in (-1, 1):  # fat arms, one of them sagging
        x = side * .93
        p.box((x, .34, .02), (.22, .44, .86), fabric, rot=(0, 0, side * -2), wobble=.01)
        p.cyl((x, .57, .02), .14, .90, fabric, axis="z", sides=8, rot=(0, 0, 0), wobble=.012)
        p.cyl((x, .57, .478), .075, .02, "ClothRed", axis="z", sides=8)
    for x, tilt in ((-.60, 3), (.59, -2)):
        p.box((x, .45, .08), (.57, .19, .70), fabric, rot=(2, 0, tilt), wobble=.02, top=(.93, .93))
    for x, tilt in ((-.60, -3), (0, 2), (.60, 4)):  # back cushions
        p.box((x, .73, -.16), (.56, .42, .17), fabric, rot=(-9, 0, tilt), wobble=.02, top=(.92, .7))
    # Tat: patches, a burst seam and an escaping spring.
    p.box((-.62, .555, .16), (.26, .02, .22), "ClothRed", rot=(2, 24, 3))
    p.box((.35, .24, .425), (.24, .17, .02), "Yellow", rot=(0, 0, -9))
    tape(p, (-.45, .25, .428), (.34, .06, .016), (0, 0, 11))
    tape(p, (-.45, .25, .434), (.30, .06, .016), (0, 0, -24))
    p.blob((.93, .69, .24), (.20, .14, .24), "White", wobble=.02)
    spring = Part("Spring", (.62, .50, .14), p, [slide("y", -.18, .08), turn("z", -20, 20)])
    path(spring, [(.62 + .055 * math.cos(i * 1.6), .53 + i * .022, .14 + .055 * math.sin(i * 1.6)) for i in range(-5, 13)], .011, "Metal", 4)
    for x, z in ((-.82, .3), (-.82, -.3), (.82, -.3)):
        p.cyl((x, .065, z), .035, .13, "DarkWood", sides=6, radius2=.055)
    p.box((.80, .035, .30), (.22, .07, .11), "Rust", rot=(0, 14, 0))  # the fourth foot is bricks
    p.box((.81, .105, .30), (.22, .07, .11), "Rust", rot=(0, -8, 0))

    cushion = Part("Cushion", (0, .38, .1), p, [slide("y", 0, .2), turn("z", -14, 14)])
    cushion.box((0, .475, .13), (.60, .19, .72), "ClothRed", rot=(-3, 7, 0), wobble=.015, top=(.92, .92))
    cushion.cyl((0, .575, .13), .035, .02, "Yellow", sides=6)
    return [p, spring, cushion]


def piano():
    p = Part("Piano")
    wood = "DarkWood"
    p.box((0, .62, -.13), (1.32, 1.06, .34), wood, wobble=.008)
    for side in (-1, 1):
        p.box((side * .67, .62, -.12), (.07, 1.12, .40), "Bark", rot=(0, 0, side * -1))
        p.box((side * .67, .56, .18), (.07, .26, .34), "Bark")          # cheeks beside the keys
        p.box((side * .62, .25, .28), (.09, .40, .09), "Bark", top=(1.4, 1.4), rot=(0, 0, side * 3))
        p.box((side * .62, .10, .02), (.12, .08, .60), "Bark")          # skids
        for z in (-.22, .27):
            p.cyl((side * .62, .04, z), .04, .05, "Rope", axis="x", sides=8)
    p.box((0, .54, .16), (1.28, .09, .36), "Bark")
    p.box((0, 1.17, -.13), (1.42, .05, .42), "Bark", rot=(0, 0, 2))
    p.box((.18, 1.20, -.17), (.80, .012, .22), "Black", rot=(0, 0, 2))  # the hole under the lid
    lid = Part("Lid", (.18, 1.20, -.35), p, turn("x", -60, 20))
    lid.box((.18, 1.27, -.2), (.95, .03, .34), wood, rot=(-26, 0, 2))   # won't stay shut
    p.box((0, .78, .055), (1.25, .30, .03), "Bark", rot=(-7, 0, 0))
    # Keys: big, uneven, one missing and one sprung.
    pitch = 1.24 / 13
    heights = [0, .02, -.005, .01, 0, .035, 0, None, .015, -.005, .03, 0, .01]
    lean = [0, 3, -2, 0, 4, 0, -5, 0, 2, 0, -4, 3, 0]
    keys = [Part(f"Keys_{n + 1}", (0, .61, .06), p, turn("x", 0, 8)) for n in range(4)]
    group = lambda i: keys[0 if i < 3 else 1 if i < 6 else 2 if i < 10 else 3]
    for i, h in enumerate(heights):
        if h is not None:
            group(i).box((-.62 + pitch * (i + .5), .61 + h, .20 - .01 * lean[i] * .5), (pitch * .86, .06, .29), "White" if i % 5 else "Cream", rot=(lean[i], lean[i] * .7, 0))
    for i in (1, 2, 4, 5, 6, 8, 9, 11, 12):
        group(i).box((-.62 + pitch * i, .665 + (.02 if i == 5 else 0), .13), (pitch * .48, .07, .17), "Black", rot=(0, 0, lean[i]))
    group(7).box((-.62 + pitch * 7.5, .72, .24), (pitch * .8, .05, .27), "White", rot=(-38, 12, 8))
    # Sheet music, pedals, and tape holding the front on.
    p.box((-.10, .90, .125), (.26, .30, .015), "White", rot=(-9, 0, 5))
    p.box((.14, .89, .12), (.24, .30, .015), "Cream", rot=(-9, 0, -7))
    for y, x in ((.96, -.12), (.90, -.09), (.84, -.12)):
        p.box((x, y, .125 + (.90 - y) * .15 + .008), (.17, .018, .015), "Black", rot=(-9, 0, 5))
    for x in (-.09, .05):
        p.box((x, .12, .10), (.06, .025, .20), "Rope", rot=(8, 0, 0))
    p.box((0, .28, .045), (1.10, .34, .03), "Bark", rot=(0, 0, 1))
    tape(p, (.40, .30, .07), (.34, .07, .015), (0, 0, 35))
    tape(p, (.40, .30, .078), (.34, .07, .015), (0, 0, -40))
    return [p, lid, *keys]


def tier(part, y, radius, height, trim, drips, roses, slice_gone=False, sides=8):
    """One cake layer sitting on `y` (built upright; tilt it with placed). A missing slice faces +z."""
    def layer(at, r, thick, color):
        rim = [(r * math.sin(math.tau * (i + .5) / sides), r * math.cos(math.tau * (i + .5) / sides)) for i in range(sides)]
        prism(part, (0, at, 0), rim + ([(0, 0)] if slice_gone else []), thick, color, axis="y")
        if slice_gone and color == "White":
            part.colors[-2:] = ["Rope"] * 2  # sponge
    layer(y + height / 2, radius, height, "White")
    layer(y + height - .005, radius * 1.04, .045, trim)
    layer(y + .015, radius * 1.06, .04, trim)
    if slice_gone:
        layer(y + height / 2, radius * .985, .03, "ClothRed")  # jam
        part.verts[-1].z += .008; part.verts[-1 - sides - 1].z += .008
    for i in range(drips):  # icing running down the flat sides
        side = 1 + i * (sides // drips)
        drop = height * (.45, .8, .55, .7, .35)[i % 5]
        with placed(part, rot=(0, 360 * side / sides, 0)):
            part.box((0, y + height - drop / 2, radius * .955), (radius * .26, drop, .04), trim, rot=(0, 0, 180), top=(1.3, 1))
    for i in range(roses):
        a = math.tau * (i + .5) / roses
        part.cyl((radius * .9 * math.sin(a), y + height + .035, radius * .9 * math.cos(a)), .028, .05, "ClothRed", sides=5, radius2=.045)


def wedding_cake():
    p = Part("WeddingCake")
    p.cyl((0, .02, 0), .40, .04, "Metal", sides=12)
    p.cyl((0, .05, 0), .37, .03, "Cream", sides=12)
    with placed(p, at=(0, .05, 0), rot=(0, 25, 3)):
        tier(p, 0, .33, .25, "Pink", 4, 5, slice_gone=True)  # somebody couldn't wait
    # The tiers sway as a chain. A plug under each one fills the gap when it tips.
    sway = lambda most: [turn("x", -most, most), turn("z", -most, most)]
    middle = Part("Tier2", (-.03, .29, 0), p, sway(6))
    with placed(middle, at=(-.03, .28, 0), rot=(3, 50, 9)):
        tier(middle, 0, .235, .24, "Pink", 4, 4)
        middle.cyl((0, -.02, 0), .18, .06, "White")

    top = Part("Topper", (-.07, .50, .01), middle, sway(9))
    with placed(top, at=(-.07, .495, .01), rot=(-3, 0, -8)):
        tier(top, 0, .155, .20, "Pink", 4, 3)
        top.cyl((0, -.02, 0), .12, .06, "White")
        # The couple: groom black, bride white, both a bit stunned.
        top.box((-.065, .255, .02), (.085, .11, .065), "Black", top=(.8, .9))
        top.box((-.065, .335, .02), (.105, .09, .07), "Black")
        top.box((-.065, .345, .056), (.035, .06, .008), "White", top=(1.6, 1))
        top.cyl((.06, .28, .02), .085, .17, "White", sides=7, radius2=.025)
        top.box((.06, .365, .02), (.07, .06, .055), "White")
        for x, y in ((-.065, .415), (.06, .425)):
            top.blob((x, y, .02), (.085, .09, .085), "Pink", detail=1)
            for dx in (-.018, .018):
                top.box((x + dx, y + .01, .058), (.013, .018, .016), "Black")
        top.cyl((-.065, .457, .015), .058, .012, "Black", sides=8)        # top hat
        top.cyl((-.065, .495, .015), .037, .07, "Black", sides=8, radius2=.042)
        top.box((.06, .39, -.03), (.12, .16, .02), "Cream", top=(.55, 1), rot=(10, 0, 0))  # veil
        top.box((.06, .468, .012), (.08, .025, .07), "Yellow", rot=(0, 0, -5))
        top.rod((-.02, .335, .03), (.04, .335, .03), .014, "Pink", 5)     # holding hands
    return [p, middle, top]


def suitcase():
    p = Part("Suitcase")
    # The front half swings open like a wardrobe trunk's.
    lid = Part("Lid", (-.36, .275, .005), p, turn("y", -115, 0))
    p.box((0, .275, -.055), (.72, .46, .115), "Wood", wobble=.008)
    lid.box((0, .275, .06), (.72, .46, .105), "Wood", rot=(0, 2.5, 0), wobble=.008)
    p.box((0, .275, .006), (.66, .40, .055), "White", wobble=.008)         # clothes trying to get out
    p.box((-.12, .33, .012), (.26, .22, .06), "Cloth", rot=(0, 0, 14))
    p.box((.17, .20, .012), (.24, .18, .06), "Pink", rot=(0, 0, -20))
    lid.box((0, .275, .015), (.62, .37, .04), "Cream", rot=(0, 2.5, 0))    # lining
    p.rod((-.36, .11, .005), (-.36, .44, .005), .016, "DarkWood", 6)        # hinge
    for half, z, deep in ((p, -.061, .123), (lid, .064, .118)):
        for x in (-.20, .20):
            half.box((x, .275, z), (.06, .485, deep), "DarkWood", rot=(0, 0, x * 12))
        for x in (-.335, .335):
            for y in (.07, .48):
                half.box((x, y, z), (.09, .09, deep), "DarkWood")
    for x in (-.20, .20):
        lid.box((x, .40, .128), (.075, .06, .02), "Rope", rot=(0, 0, x * 12))
    handle = Part("Handle", (0, .50, -.02), p, turn("x", -70, 70))
    path(handle, [(-.11, .49, -.02), (-.09, .575, -.02), (.09, .565, -.02), (.11, .49, -.02)], .02, "DarkWood", 6)
    p.box((.375, .20, .005), (.10, .10, .03), "ClothRed", rot=(0, 0, -25))  # sock
    p.box((.43, .13, .005), (.07, .13, .03), "ClothRed", rot=(0, 0, 10))
    p.box((.02, .505, .01), (.18, .06, .03), "Pink", rot=(0, 0, 8), wobble=.01)
    lid.box((.02, .20, .118), (.15, .13, .012), "Blue", rot=(0, 2.5, 14))   # stickers
    lid.cyl((-.06, .35, .119), .06, .012, "Yellow", axis="z", sides=7)
    for x in (-.25, .25):
        p.box((x, .025, -.055), (.08, .05, .10), "DarkMetal")
        lid.box((x, .025, .06), (.08, .05, .09), "DarkMetal")
    return [p, lid, handle]


def propane_tank():
    p = Part("PropaneTank")
    p.cyl((0, .03, 0), .14, .06, "Rust", sides=10)
    # A lathe: loft runs along z, so stand it up.
    with placed(p, rot=(-90, 0, 0)):
        loft(p, [(.04, 0, .11, .11), (.10, 0, .185, .185), (.24, 0, .19, .19), (.36, .012, .182, .182), (.44, 0, .16, .16), (.49, 0, .07, .07)],
             "White", sides=10, wobble=.005, patches={(1, i): "Rust" for i in (3, 4, 8)})
    for a in (30, 150, 270):  # collar posts and rim
        with placed(p, rot=(0, a, 0)):
            p.box((0, .52, .115), (.09, .15, .02), "White")
    ring = [(.125 * math.cos(math.tau * i / 8), .60, .125 * math.sin(math.tau * i / 8)) for i in range(9)]
    path(p, ring, .018, "White", 5)
    p.cyl((0, .52, 0), .03, .12, "Rope", sides=6)
    valve = Part("Valve", (0, .585, 0), p, [slide("y", 0, .07), spin("y")])  # screws up, then off
    valve.cyl((0, .585, 0), .07, .03, "Taillight", sides=6, rot=(0, 0, 6))
    valve.box((0, .602, 0), (.12, .012, .025), "White", rot=(0, 0, 6))
    valve.cyl((0, .54, 0), .018, .09, "Metal", sides=6)
    p.rod((0, .53, 0), (.0, .53, .10), .018, "Rope", 6)
    # A flame, which says it all.
    with placed(p, at=(0, .27, .175)):
        prism(p, (0, 0, .011), [(-.07, -.02), (-.04, -.09), (.04, -.09), (.075, -.01), (.045, .05), (.02, .01), (-.01, .12), (-.04, .03)], .022, "Orange")
        p.cyl((0, -.045, .02), .032, .02, "Yellow", axis="z", sides=6)
    p.cyl((0, .385, 0), .186, .05, "Tape", sides=10, rot=(5, 0, 4))
    return [p, valve]


# ---- rides ----

def shopping_cart():
    p = Part("ShoppingCart")
    rng = random.Random(2)
    def corner(x, z, h):
        """Basket surface: x and z from -1 to 1, h from 0 (floor) to 1 (rim). Narrower at the bottom and the nose."""
        wide = (.21 + .07 * h) * (1 - .10 * z)
        y0, y1 = .46 - .02 * z, .90 - .06 * z
        return Vector((x * wide, y0 + (y1 - y0) * h, z * (.34 + .09 * h) + .05 * h))
    def bar(a, b, r=.009, color="Metal", bend=.008):
        j = lambda: Vector([rng.uniform(-bend, bend) for _ in range(3)])
        p.rod(corner(*a) + j(), corner(*b) + j(), r, color, 4)
    loop = [(-1, -1), (-1, 1), (1, 1), (1, -1)]
    for h, r in ((0, .013), (.5, .010), (1, .018)):
        for (x0, z0), (x1, z1) in zip(loop, loop[1:] + loop[:1]):
            bar((x0, z0, h), (x1, z1, h), r, bend=0)
    for x in (-1, 1):
        for z in (-1, -.35, .35, 1):
            bar((x, z, 0), (x, z, 1))
    for z in (-1, 1):
        for x in (-.4, .4):
            bar((x, z, 0), (x, z, 1))
    p.mesh([corner(x, z, 0) + Vector((0, dy, 0)) for dy in (-.008, .008) for x, z in loop],
           [(0, 1, 2, 3), (4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)], "DarkMetal")
    # Child seat flap, handle, advert board on the nose.
    seat = Part("SeatFlap", (0, .635, -.263), p, turn("x", 0, 95))          # folds down into the basket
    seat.box((0, .74, -.29), (.44, .22, .02), "Orange", rot=(-14, 0, 0))
    for x in (-1, 1):
        p.rod(corner(x, -1, 1), (x * .30, .99, -.50), .016, "Metal", 5)
    p.rod((-.33, .99, -.50), (.33, 1.01, -.50), .028, "Taillight", 6)
    advert = Part("Advert", (.14, .78, .49), p, turn("z", -13, 40))         # hanging by one corner
    advert.box((0, .69, .485), (.34, .17, .02), "Yellow", rot=(8, 0, 13))
    # Chassis and castors, one of which has its own ideas.
    for x in (-.20, .20):
        path(p, [(x, .47, -.33), (x * 1.05, .20, -.32), (x * .9, .17, .36)], .016, "DarkMetal", 5)
        p.rod((x * .9, .17, .36), (x * .85, .45, .30), .016, "DarkMetal", 5)
    p.rod((-.21, .19, -.30), (.21, .19, -.30), .014, "DarkMetal", 4)
    p.rod((-.18, .18, .34), (.18, .18, .34), .014, "DarkMetal", 4)
    castors = []
    for name, x, z, way in (("RL", -.21, -.32, 0), ("RR", .21, -.32, 8), ("FL", -.18, .36, -6), ("FR", .18, .36, 62)):
        there = dict(at=(x, 0, z), rot=(0, way, 0))
        castor = Part("Castor_" + name, (x, .185, z), p, turn("y", -180, 180))
        wheel = Part("Wheel_" + name, (x, .065, z), castor, spin(frame(rot=there["rot"])((1, 0, 0))))
        with placed(castor, wheel, **there):
            castor.box((0, .135, 0), (.075, .10, .05), "Metal")
            wheel.cyl((0, .065, 0), .065, .05, "Rubber", axis="x", sides=8)
            wheel.cyl((0, .065, 0), .025, .085, "Orange", axis="x", sides=6)
        castors += [castor, wheel]
    return [p, seat, advert, *castors]


def sled():
    p = Part("Sled")
    for side in (-1, 1):
        x = side * .24
        path(p, [(x, .025, -.58), (x, .025, .38), (x, .09, .56), (x, .22, .64), (x, .33, .58), (x, .34, .48)], .025, "ClothRed", 6)
        for z in (-.42, 0, .34):
            p.box((x, .11, z), (.05, .17, .06), "DarkWood", rot=(0, 0, side * 5))
    for z in (-.42, 0, .34):
        p.box((0, .185, z), (.56, .04, .07), "DarkWood")
    for i, (x, skew, back, front) in enumerate(((-.23, 1, -.62, .46), (-.077, -2, -.55, .50), (.077, 1.5, -.60, .47), (.23, -1, -.52, .44))):
        p.box((x, .222, (back + front) / 2), (.135, .035, front - back), "Wood", rot=(0, skew, 0), wobble=.006)
    p.rod((-.27, .31, .60), (.27, .32, .60), .022, "DarkWood", 6)
    p.box((.02, .248, -.22), (.50, .022, .11), "Primer", rot=(0, 13, 0))    # a mend, with nails
    for x in (-.17, .2):
        p.cyl((x, .263, -.22 - x * .23), .014, .012, "DarkMetal", sides=5)
    # Pull rope, flopped back over the deck. It swings up and over the front bar.
    rope = Part("Rope", (0, .32, .60), p, turn("x", 0, 150))
    path(rope, [(-.24, .33, .61), (-.20, .27, .36), (-.12, .255, .12), (.02, .255, .04), (.14, .255, .14), (.20, .27, .36), (.24, .34, .61)], .014, "Rope", 5)
    return [p, rope]


def tea_tray():
    p = Part("TeaTray")
    tub(p, (0, 0, 0), (.62, .055, .86), .02, "Metal", inside="ClothRed", flare=.045)
    p.box((0, .022, 0), (.44, .008, .66), "Cream", rot=(0, 2, 0))           # doily
    p.box((0, .025, 0), (.34, .010, .54), "ClothRed", rot=(0, 2, 0))
    for end in (-1, 1):
        path(p, [(-.14, .05, end * .46), (-.12, .11, end * .53), (.12, .11, end * .53), (.14, .05, end * .46)], .02, "Rope", 6)
    p.cyl((-.10, .029, -.16), .075, .012, "DarkWood", sides=9)              # tea ring
    p.cyl((-.10, .031, -.16), .055, .013, "ClothRed", sides=9)
    # These slide the length of the tray, each on its own side so they never meet.
    cup = Part("Cup", (.18, .025, .28), p, [slide("z", -.56, .01), slide("x", -.07, 0)])
    with placed(cup, at=(.18, .02, .28), rot=(0, 25, 0)):                     # cup taped to its saucer, not to the tray
        cup.cyl((0, .018, 0), .09, .02, "White", sides=9, radius2=.105)
        cup.cyl((0, .075, 0), .04, .095, "White", sides=8, radius2=.065)
        cup.cyl((0, .121, 0), .054, .008, "DarkWood", sides=8)
        path(cup, [(.055, .105, 0), (.10, .095, 0), (.09, .055, 0), (.045, .05, 0)], .010, "Blue", 5)
        tape(cup, (0, .035, 0), (.035, .014, .27), (0, 0, 0))
    biscuit = Part("Biscuit", (-.15, .027, .25), p, [slide("z", -.56, .08), slide("x", -.05, .05)])
    biscuit.cyl((-.15, .038, .25), .055, .022, "Cardboard", sides=8, wobble=.004)  # biscuit
    biscuit.box((-.13, .052, .25), (.02, .012, .02), "DarkWood")
    biscuit.box((-.16, .052, .27), (.02, .012, .02), "DarkWood")
    p.box((.332, .036, -.12), (.02, .05, .16), "Rust", rot=(0, 0, -40))
    return [p, cup, biscuit]


def car_door_sled():
    p = Part("CarDoorSled")
    # Lying outside-up with the sill at the back; the window frame is bent up at the front like a toboggan.
    p.mesh([(-.50, .02, -.52), (.42, .02, -.52), (.52, .02, -.36), (.52, .02, .18), (-.52, .02, .18), (-.52, .02, -.52)]
           + [(-.46, .10, -.47), (.38, .10, -.47), (.48, .115, -.33), (.49, .125, .18), (-.49, .125, .18), (-.48, .10, -.45)],
           [tuple(range(6)), tuple(range(6, 12))] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)], "Paint", wobble=.006)
    p.box((0, .01, -.16), (.88, .02, .60), "DarkMetal")                     # inner skin, underneath
    p.box((0, .12, -.06), (.95, .035, .055), "Metal", rot=(0, 2, 0))        # trim strip
    p.box((-.13, .112, -.28), (.44, .022, .28), "Primer", rot=(0, 7, 0), wobble=.008)
    p.box((.27, .108, -.37), (.22, .022, .12), "Rust", rot=(0, -10, 0), wobble=.01)
    p.box((-.31, .125, .07), (.27, .02, .13), "DarkMetal")                 # handle, over its recess
    handle = Part("Handle", (-.31, .14, .10), p, turn("x", 0, 45))
    handle.box((-.31, .15, .075), (.23, .045, .05), "Metal")
    p.cyl((-.12, .13, .07), .025, .03, "Metal", sides=6)
    with placed(p, at=(0, .07, .16), rot=(-46, 0, 0)):
        rear, front = (-.46, 0, -.02), (.46, 0, -.02)
        path(p, [rear, (-.40, 0, .42), (.12, 0, .42), front], .042, "Paint", 6)
        prism(p, (0, 0, 0), [(-.44, 0), (.44, 0), (.12, .42), (-.39, .42)], .024, "Glass", axis="y")
        for a, b in (((-.1, .013, .2), (-.32, .013, .34)), ((-.1, .013, .2), (.10, .013, .33)), ((-.1, .013, .2), (-.02, .013, .03)), ((-.1, .013, .2), (-.30, .013, .1))):
            p.rod(a, b, .007, "White", 4)
    mirror = Part("Mirror", (.42, .11, .10), p, [turn("z", -40, 15), turn("y", -35, 35)])
    mirror.rod((.42, .11, .10), (.50, .22, .10), .022, "DarkMetal", 5)          # wing mirror
    mirror.box((.50, .26, .09), (.20, .14, .09), "Paint", rot=(10, 0, -12), top=(.85, .8))
    mirror.box((.50, .26, .04), (.15, .10, .025), "Glass", rot=(10, 0, -12))
    for z in (-.02, -.30):                                                  # torn hinges
        p.box((.54, .07, z), (.10, .05, .08), "Rust", rot=(0, 12, 14))
    return [p, handle, mirror]


def goat():
    at = dict(at=(0, .76, .34), scale=1.22)  # the head and neck are built around this point
    spot = frame(**at)
    a = skeleton(neck=(0, .72, .32), head=spot((0, .35, .10)), jaw=spot((0, .31, .13)), ear=spot((.105, .36, .09)), tail=(0, .79, -.42), graze=95)
    loft(a.body, [(-.46, .72, .10, .10), (-.38, .69, .21, .20), (-.05, .66, .26, .24), (.25, .68, .22, .21), (.40, .74, .12, .14)],
         "White", wobble=.012, patches={(1, 1): "Cream", (2, 1): "Cream", (1, 7): "Cream", (0, 3): "Cream", (2, 3): "Cream"})
    for x, z in ((-.16, .12), (.17, -.12), (-.18, -.22), (.16, .2)):        # shaggy skirt
        a.body.box((x, .48, z), (.07, .13, .20), "Cream", rot=(180, 0, 0), top=(.3, .3))
    a.tail.box((0, .87, -.47), (.09, .19, .06), "White", rot=(-28, 0, 9), top=(.5, .6))
    a.neck.blob((0, .72, .32), (.29, .29, .29), "White")

    beard = Part("Beard", spot((0, .19, .31)), a.jaw, turn("x", -60, 40))
    tongue = Part("Tongue", spot((.05, .19, .45)), a.jaw, turn("x", -70, 15))
    muzzle = [(.12, .37, .125, .125), (.28, .30, .095, .095), (.44, .22, .08, .075)]
    with placed(a.neck, a.head, a.jaw, a.ear_l, a.ear_r, beard, tongue, **at):
        loft_leg(a.neck, (0, -.08, -.02), (0, .30, .14), .125, .095, "White", 7)
        a.neck.blob((0, .35, .10), (.20, .20, .20), "White")
        loft(a.head, [(.02, .36, .09, .09), *muzzle, (.48, .21, .055, .05)],
             "White", patches={"front": "Pink", **{(3, i): "Pink" for i in range(8)}, (1, 1): "Cream", (1, 5): "ClothRed", (2, 5): "ClothRed"})
        fill_jaw(a.jaw, muzzle, "White")
        for side, ear in ((-1, a.ear_l), (1, a.ear_r)):
            path(a.head, [(side * .055, .46, .10), (side * .08, .60, .06), (side * .12, .69, -.05), (side * .17, .68, -.16)], .032, "DarkWood", 5)
            ear.box((side * .20, .36, .09), (.19, .035, .09), "Cream", rot=(0, side * 12, side * (-24 if side > 0 else 8)), wobble=.006)
            a.head.box((side * .03, .235, .482), (.018, .03, .01), "Black")
        eyes(a.head, .09, .43, .20, .125, ((-.5, .3), (.3, -.4)))
        beard.box((0, .13, .31), (.09, .20, .07), "Cream", rot=(180, 0, 0), top=(.25, .4))
        tongue.box((.05, .14, .455), (.05, .11, .02), "ClothRed", rot=(-16, 0, 14))
    parts = a.parts + [beard, tongue] + legs(a.body, .13, .24, -.30, .56, .075, .042, "White", "DarkMetal", lean=.03)
    return kit.scale(parts, .8)  # 1.3 m to the horn tips: a big goat, not a cow


def cow():
    at = dict(at=(0, 1.16, .68), scale=1.12)
    spot = frame(**at)
    a = skeleton(neck=(0, 1.02, .62), head=spot((0, .25, .17)), jaw=spot((0, .19, .20)), ear=spot((.17, .33, .14)), tail=(0, 1.24, -.84), graze=105, lift=(-5, 100))
    spots = {f: "Black" for f in ((1, 0), (1, 1), (2, 0), (2, 1), (2, 7), (3, 0), (3, 7), (5, 7), (5, 6), (6, 7),  # right
                                  (0, 3), (1, 3), (1, 4), (4, 2), (4, 3), (5, 1), (5, 2), (5, 3), (6, 3), (6, 2))}
    loft(a.body, [(-.88, 1.08, .20, .22), (-.76, 1.03, .34, .36), (-.52, 1.0, .38, .395), (-.25, .98, .41, .41), (.06, .98, .40, .41),
                  (.30, 1.0, .38, .39), (.52, 1.02, .34, .365), (.66, 1.04, .29, .33), (.78, 1.09, .19, .23)],
         "White", wobble=.012, patches=spots)
    udder = Part("Udder", (0, .70, -.42), a.body, [turn("z", -14, 14), turn("x", -14, 14)])
    udder.blob((0, .58, -.42), (.36, .30, .40), "Pink")
    for x in (-.08, .08):
        for z in (-.51, -.34):
            udder.cyl((x, .43, z), .018, .12, "Pink", sides=5, radius2=.032)
    path(a.tail, [(0, 1.22, -.78), (0, 1.24, -.86), (.02, 1.20, -1.0), (.05, .80, -1.04)], .022, "White", 5)
    a.tail.blob((.055, .73, -1.045), (.11, .22, .11), "Black")
    a.neck.blob((0, 1.02, .62), (.42, .42, .42), "White")

    bell = Part("Bell", spot((0, -.20, .20)), a.neck, [turn("x", -100, 30), turn("z", -40, 40)])
    tongue = Part("Tongue", spot((-.09, .03, .66)), a.jaw, turn("x", -70, 15))
    muzzle = [(.18, .27, .20, .20), (.42, .18, .155, .16), (.50, .13, .17, .14), (.66, .10, .175, .125)]
    with placed(a.neck, a.head, a.jaw, a.ear_l, a.ear_r, bell, tongue, **at):
        loft(a.neck, [(-.12, -.06, .19, .23), (.22, .20, .15, .19)], "White", patches={(0, 0): "Black", (0, 7): "Black"})
        a.neck.blob((0, .25, .17), (.27, .27, .27), "White")
        loft(a.head, [(.08, .26, .13, .14), *muzzle, (.70, .10, .13, .09)],
             "White", patches={**{(s, i): "Pink" for s in (3, 4) for i in range(8)}, "front": "Pink",
                               **{(1, i): "Black" for i in (0, 7, 6)}, **{(0, i): "Black" for i in (0, 7)}, **{(s, 5): "ClothRed" for s in (1, 2, 3)}})
        fill_jaw(a.jaw, muzzle, "Pink")
        for side, ear in ((-1, a.ear_l), (1, a.ear_r)):
            path(a.head, [(side * .10, .42, .16), (side * .21, .50, .15), (side * .24, .62, .17)], .035, "Cream", 6)
            ear.box((side * .30, .33, .14), (.26, .05, .13), "Black" if side > 0 else "White", rot=(0, side * 10, side * (-18 if side > 0 else 6)), wobble=.008)
            a.head.box((side * .075, .15, .70), (.05, .055, .02), "Black", rot=(0, 0, side * 15))
        eyes(a.head, .125, .385, .33, .165, ((.5, -.25), (.35, .35)))
        tongue.box((-.10, -.045, .672), (.10, .17, .035), "ClothRed", rot=(-14, 0, -12))
        # Bell on a collar.
        a.neck.cyl((0, .02, .03), .245, .06, "ClothRed", axis="z", sides=8, rot=(-32, 0, 0))
        bell.cyl((0, -.26, .21), .09, .14, "Yellow", sides=7, radius2=.05)
        bell.blob((0, -.34, .21), (.05, .05, .05), "DarkMetal")
    return a.parts + [udder, bell, tongue] + legs(a.body, .23, .48, -.58, .76, .13, .068, "White", "DarkMetal", lean=.02)


def pig():
    at = dict(at=(0, .54, .38), scale=1.12)
    spot = frame(**at)
    # Its ears hinge forwards. The left one stands up and can flop; the right one is flopped and can stand up.
    a = skeleton(neck=(0, .52, .30), head=spot((0, .04, .06)), jaw=spot((0, -.03, .10)), ear=spot((.15, .23, .10)), tail=(0, .58, -.53), graze=60,
                 ears=((-1, 0, 0), (-1, 0, 0)), ear_range=((-60, 20), (-12, 60)), wag="y", lift=(-35, 35))
    loft(a.body, [(-.56, .50, .15, .15), (-.46, .49, .28, .27), (-.12, .47, .36, .33), (.22, .48, .34, .32), (.44, .51, .24, .24)],
         "Pink", wobble=.012, patches={(1, 7): "Dirt", (1, 6): "Dirt", (2, 6): "Dirt", (1, 4): "Dirt", (2, 4): "Dirt", (2, 5): "Dirt", (1, 5): "Dirt"})
    curl = [(.05 * math.sin(i * 1.25), .58 + .05 * math.cos(i * 1.25), -.54 - i * .022) for i in range(8)]
    path(a.tail, [(0, .58, -.50)] + curl, .017, "Pink", 5)
    loft(a.neck, [(.18, .51, .18, .18), (.32, .53, .235, .235), (.50, .585, .225, .22)], "Pink")

    muzzle = [(.08, .05, .24, .235), (.26, .03, .19, .18), (.325, -.005, .12, .105)]
    with placed(a.head, a.jaw, a.ear_l, a.ear_r, **at):
        loft(a.head, [(-.06, .02, .20, .20), *muzzle[:2], (.33, -.01, .115, .10), (.42, -.01, .125, .11)],
             "Pink", patches={**{(3, i): "ClothRed" for i in range(8)}, (1, 5): "ClothRed", (2, 5): "ClothRed"})
        fill_jaw(a.jaw, muzzle, "Pink")
        for side, ear in ((-1, a.ear_l), (1, a.ear_r)):
            a.head.box((side * .045, -.005, .422), (.038, .065, .02), "Black", rot=(0, 0, side * -8))
            with placed(ear, at=(side * .15, .23, .10), rot=(12 if side < 0 else 75, 0, side * -24)):
                ear.box((0, .08, 0), (.15, .20, .035), "Pink", top=(.25, 1))
                ear.box((0, .075, .016), (.09, .13, .015), "ClothRed", top=(.25, 1))
        eyes(a.head, .10, .17, .20, .14, ((-.5, .3), (-.2, -.4)))
    return a.parts + legs(a.body, .19, .22, -.30, .32, .105, .055, "Pink", "DarkMetal", lean=.01)


kit.main({
    "Crate": ("Cargo", crate),
    "PigCrate": ("Cargo", pig_crate),
    "Fridge": ("Cargo", fridge),
    "China": ("Cargo", china),
    "Log": ("Cargo", log),
    "Sofa": ("Cargo", sofa),
    "Piano": ("Cargo", piano),
    "WeddingCake": ("Cargo", wedding_cake),
    "Suitcase": ("Cargo", suitcase),
    "PropaneTank": ("Cargo", propane_tank),
    "ShoppingCart": ("Rides", shopping_cart),
    "Sled": ("Rides", sled),
    "TeaTray": ("Rides", tea_tray),
    "CarDoorSled": ("Rides", car_door_sled),
    "Goat": ("Rides", goat),
    "Cow": ("Rides", cow),
    "Pig": ("Rides", pig),
})
