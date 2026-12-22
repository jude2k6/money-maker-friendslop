"""Cargo, and the daft things people ride down the mountain on. See kit.py for how to run this and for the axes.

Every model stands on y=0 with its bottom centre at the origin and its front facing +z.
"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import kit
import contextlib, math, random
from mathutils import Matrix, Vector
from kit import Part


# ---- helpers ----

@contextlib.contextmanager
def placed(part, at=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    """Everything added to `part` inside the block is scaled and turned about the origin, then moved to `at`."""
    first = len(part.verts)
    yield
    turn = Matrix.Identity(3)
    for angle, axis in zip(rot, "XYZ"):
        turn = Matrix.Rotation(math.radians(angle), 3, axis) @ turn
    for i in range(first, len(part.verts)):
        part.verts[i] = turn @ part.verts[i] * scale + Vector(at)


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


def legs(body, x, front, back, hip, top, foot, color, hoof, lean=0.0):
    """Four legs, each its own Part pivoted at the hip: (Leg_FL, Leg_FR, Leg_RL, Leg_RR)."""
    parts = []
    for name, side, z in (("FL", -1, front), ("FR", 1, front), ("RL", -1, back), ("RR", 1, back)):
        leg = Part("Leg_" + name, pivot=(side * x, hip, z), parent=body)
        out = side * (x + lean)
        hoof_h = foot * 1.1
        knee = Vector((side * (x + lean * .3), hip * .48, z + (.02 if z > 0 else -.03)))
        loft_leg(leg, (side * x, hip + top * .4, z), knee, top, foot * .75, color)
        loft_leg(leg, knee + Vector((0, foot * .35, 0)), (out, hoof_h * .8, z), foot * .95, foot * .7, color)
        leg.box((out, hoof_h / 2, z + foot * .2), (foot * 2, hoof_h, foot * 2.3), hoof, top=(.75, .75))
        parts.append(leg)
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
    p.box((0, .4, 0), (.70, .72, .70), "DarkWood")
    tilts = [(3, -2, 2, -3), (-2, 3, -1, 2), (2, 1, -4, 1), (-1, -3, 2, 3)]
    for side in range(4):
        with placed(p, rot=(0, 90 * side, 0)):
            for i, tilt in enumerate(tilts[side]):
                p.box((0, .13 + i * .18, .365), (.72, .155, .04), "Wood", rot=(0, 0, tilt), wobble=.006)
            p.box((-.365, .41, .365), (.10, .80, .10), "Cardboard", rot=(0, 0, tilts[side][0] * .4), wobble=.008)
    for i, turn in enumerate((2, -3, 1, 4)):
        p.box((-.27 + i * .18, .775, 0), (.16, .04, .76), "Wood", rot=(0, turn, 0), wobble=.006)
    p.box((.02, .40, .395), (.10, .86, .03), "Cardboard", rot=(0, 0, 48))
    with placed(p, rot=(0, 180, 0)):
        p.box((0, .42, .395), (.42, .42, .02), "Cream", rot=(0, 0, 5))
        fragile_mark(p, (0, .42, .408), .34)
    p.box((.14, .81, .1), (.42, .03, .12), "Primer", rot=(0, 28, 0))  # somebody's repair
    return [p]


def fridge():
    p = Part("Fridge")
    with placed(p, at=(0, .06, -.34), rot=(90, 0, 0)):  # the cabinet, opening forwards; tub "depth" is height
        tub(p, (0, 0, -.52), (.70, .58, 1.04), .05, "White", inside="Glass")
    p.box((0, 1.345, -.05), (.70, .49, .58), "White")
    p.box((0, 1.11, .20), (.68, .02, .10), "DarkMetal")
    for y in (.42, .76):
        p.box((0, y, -.06), (.60, .025, .44), "Metal")
    p.cyl((-.15, .545, .02), .06, .22, "White", sides=6)  # milk
    p.cyl((-.15, .68, .02), .035, .05, "Blue", sides=6)
    p.blob((.13, .84, 0), (.24, .15, .2), "Leaf", wobble=.01)  # something that was food once
    # Freezer door, stuck shut with tape.
    with placed(p, at=(0, 1.36, .30), rot=(3, -4, 3)):
        p.box((0, 0, 0), (.70, .45, .09), "White", wobble=.006, top=(.97, .9))
        p.box((.25, -.06, .075), (.05, .22, .06), "Metal", rot=(0, 0, 4))
        tape(p, (-.18, .04, .05), (.42, .07, .014), (0, 0, 24))
        tape(p, (-.17, .02, .057), (.40, .07, .014), (0, 0, -31))
    # Coil and motor on the back.
    zigzag = [(-.24 if i % 2 else .24, .45 + i * .16, -.375) for i in range(6)]
    path(p, zigzag, .014, "DarkMetal", 4)
    p.box((0, .22, -.36), (.44, .2, .08), "DarkMetal")
    for x in (-.27, .27):
        for z in (-.24, .16):
            p.cyl((x, .035, z), .04, .07, "DarkMetal", sides=6)

    door = Part("Door", pivot=(-.35, .07, .245), parent=p)
    door.box((0, .585, .295), (.69, 1.02, .09), "White", wobble=.006)
    door.box((.25, .82, .37), (.05, .34, .06), "Metal", rot=(0, 0, -5))
    door.box((-.12, .72, .345), (.20, .25, .012), "Yellow", rot=(0, 0, 9))   # takeaway menu
    door.box((-.12, .83, .355), (.05, .05, .02), "ClothRed", rot=(0, 0, 30))  # magnet
    door.box((.02, .42, .345), (.13, .13, .012), "Pink", rot=(0, 0, -12))
    door.box((.02, .47, .355), (.04, .04, .02), "Blue", rot=(0, 0, 10))
    door.box((-.18, .16, .342), (.30, .13, .008), "Rust", rot=(0, 0, 4), top=(.5, 1))
    return [p, door]


def china():
    p = Part("China")
    tub(p, (0, 0, 0), (.48, .34, .48), .025, "Cardboard", inside="DarkWood", flare=.01)
    p.box((0, .24, 0), (.43, .06, .43), "Cream", wobble=.018)  # packing paper
    p.box((.09, .325, .252), (.20, .05, .014), "Cardboard", rot=(30, 0, 9), wobble=.008)  # the front flap got torn off
    for side, droop in ((1, 58), (2, 20), (3, 40)):
        with placed(p, rot=(0, 90 * side, 0)):
            with placed(p, at=(0, .335, .24), rot=(droop, 0, 0)):
                p.box((0, 0, .085), (.44, .016, .19), "Cardboard", wobble=.005)
    for x, tilt, r, color in ((-.17, 6, .17, "White"), (-.12, 11, .18, "Blue"), (-.07, 9, .17, "White"), (-.015, 17, .15, "Pink")):
        p.cyl((x, .36, -.05), r, .024, color, axis="x", sides=10, rot=(0, 12, -tilt), radius2=r * .8)
    with placed(p, at=(.115, .40, .06), rot=(8, -30, -14)):  # teapot
        p.blob((0, 0, 0), (.23, .20, .23), "White", detail=1)
        p.cyl((0, .095, 0), .06, .03, "Blue", sides=7)
        p.blob((0, .13, 0), (.05, .05, .05), "Blue")
        path(p, [(.08, -.03, 0), (.15, .02, 0), (.19, .11, 0)], .021, "White")
        path(p, [(-.08, .06, 0), (-.16, .07, 0), (-.17, -.01, 0), (-.09, -.05, 0)], .014, "Blue")
    p.box((.12, .29, -.15), (.11, .09, .11), "Pink", top=(1.3, 1.3), rot=(10, 20, 14))  # cup
    fragile_mark(p, (.02, .16, .248), .26)
    tape(p, (.245, .16, 0), (.012, .06, .50), (4, 0, 0))
    p.box((-.17, .036, .245), (.13, .06, .012), "DarkWood", wobble=.004)  # damp corner
    return [p]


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
    for turn, y in ((0, .80), (130, .76), (245, .71)):
        with placed(p, at=(.02, y, -1.36), rot=(0, turn, 0)):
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
    spring = [(.62 + .055 * math.cos(i * 1.6), .53 + i * .022, .14 + .055 * math.sin(i * 1.6)) for i in range(13)]
    path(p, spring, .011, "Metal", 4)
    for x, z in ((-.82, .3), (-.82, -.3), (.82, -.3)):
        p.cyl((x, .065, z), .035, .13, "DarkWood", sides=6, radius2=.055)
    p.box((.80, .035, .30), (.22, .07, .11), "Rust", rot=(0, 14, 0))  # the fourth foot is bricks
    p.box((.81, .105, .30), (.22, .07, .11), "Rust", rot=(0, -8, 0))

    cushion = Part("Cushion", pivot=(0, .38, .1), parent=p)
    cushion.box((0, .475, .13), (.60, .19, .72), "ClothRed", rot=(-3, 7, 0), wobble=.015, top=(.92, .92))
    cushion.cyl((0, .575, .13), .035, .02, "Yellow", sides=6)
    return [p, cushion]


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
    p.box((.18, 1.27, -.2), (.95, .03, .34), wood, rot=(-26, 0, 2))     # lid that won't shut
    p.box((0, .78, .055), (1.25, .30, .03), "Bark", rot=(-7, 0, 0))
    # Keys: big, uneven, one missing and one sprung.
    pitch = 1.24 / 13
    heights = [0, .02, -.005, .01, 0, .035, 0, None, .015, -.005, .03, 0, .01]
    lean = [0, 3, -2, 0, 4, 0, -5, 0, 2, 0, -4, 3, 0]
    for i, h in enumerate(heights):
        if h is not None:
            p.box((-.62 + pitch * (i + .5), .61 + h, .20 - .01 * lean[i] * .5), (pitch * .86, .06, .29), "White" if i % 5 else "Cream", rot=(lean[i], lean[i] * .7, 0))
    for i in (1, 2, 4, 5, 6, 8, 9, 11, 12):
        p.box((-.62 + pitch * i, .665 + (.02 if i == 5 else 0), .13), (pitch * .48, .07, .17), "Black", rot=(0, 0, lean[i]))
    p.box((-.62 + pitch * 7.5, .72, .24), (pitch * .8, .05, .27), "White", rot=(-38, 12, 8))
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
    return [p]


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
    with placed(p, at=(-.03, .28, 0), rot=(3, 50, 9)):
        tier(p, 0, .235, .24, "Pink", 4, 4)

    top = Part("Topper", pivot=(-.07, .50, .01), parent=p)
    with placed(top, at=(-.07, .495, .01), rot=(-3, 0, -8)):
        tier(top, 0, .155, .20, "Pink", 4, 3)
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
    return [p, top]


def suitcase():
    p = Part("Suitcase")
    p.box((0, .275, -.055), (.72, .46, .115), "Wood", wobble=.008)
    p.box((0, .275, .06), (.72, .46, .105), "Wood", rot=(0, 2.5, 0), wobble=.008)
    p.box((0, .275, .004), (.70, .44, .05), "White", wobble=.006)          # clothes trying to get out
    for x in (-.20, .20):
        p.box((x, .275, 0), (.06, .485, .245), "DarkWood", rot=(0, 0, x * 12))
        p.box((x, .40, .128), (.075, .06, .02), "Rope", rot=(0, 0, x * 12))
    for x in (-.335, .335):
        for y in (.07, .48):
            p.box((x, y, 0), (.09, .09, .245), "DarkWood")
    path(p, [(-.11, .49, 0), (-.09, .575, 0), (.09, .565, 0), (.11, .49, 0)], .02, "DarkWood", 6)
    p.box((.375, .20, .005), (.10, .10, .03), "ClothRed", rot=(0, 0, -25))  # sock
    p.box((.43, .13, .005), (.07, .13, .03), "ClothRed", rot=(0, 0, 10))
    p.box((.02, .528, .01), (.18, .06, .03), "Pink", rot=(0, 0, 8), wobble=.01)
    p.box((.02, .20, .118), (.15, .13, .012), "Blue", rot=(0, 2.5, 14))      # stickers
    p.cyl((-.06, .35, .119), .06, .012, "Yellow", axis="z", sides=7)
    for x in (-.25, .25):
        p.box((x, .025, 0), (.08, .05, .20), "DarkMetal")
    return [p]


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
    p.cyl((0, .585, 0), .06, .03, "Taillight", sides=6, rot=(0, 0, 6))
    p.rod((0, .53, 0), (.0, .53, .10), .018, "Rope", 6)
    # A flame, which says it all.
    with placed(p, at=(0, .27, .175)):
        prism(p, (0, 0, .011), [(-.07, -.02), (-.04, -.09), (.04, -.09), (.075, -.01), (.045, .05), (.02, .01), (-.01, .12), (-.04, .03)], .022, "Orange")
        p.cyl((0, -.045, .02), .032, .02, "Yellow", axis="z", sides=6)
    p.cyl((0, .385, 0), .186, .05, "Tape", sides=10, rot=(5, 0, 4))
    return [p]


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
    p.box((0, .74, -.29), (.44, .22, .02), "Orange", rot=(-14, 0, 0))
    for x in (-1, 1):
        p.rod(corner(x, -1, 1), (x * .30, .99, -.50), .016, "Metal", 5)
    p.rod((-.33, .99, -.50), (.33, 1.01, -.50), .028, "Taillight", 6)
    p.box((0, .69, .485), (.34, .17, .02), "Yellow", rot=(8, 0, 13))  # advert, hanging off
    # Chassis and castors, one of which has its own ideas.
    for x in (-.20, .20):
        path(p, [(x, .47, -.33), (x * 1.05, .20, -.32), (x * .9, .17, .36)], .016, "DarkMetal", 5)
        p.rod((x * .9, .17, .36), (x * .85, .45, .30), .016, "DarkMetal", 5)
    p.rod((-.21, .19, -.30), (.21, .19, -.30), .014, "DarkMetal", 4)
    p.rod((-.18, .18, .34), (.18, .18, .34), .014, "DarkMetal", 4)
    for x, z, turn in ((-.21, -.32, 0), (.21, -.32, 8), (-.18, .36, -6), (.18, .36, 62)):
        with placed(p, at=(x, 0, z), rot=(0, turn, 0)):
            p.box((0, .135, 0), (.075, .10, .05), "Metal")
            p.cyl((0, .065, 0), .065, .05, "Rubber", axis="x", sides=8)
            p.cyl((0, .065, 0), .025, .085, "Orange", axis="x", sides=6)
    return [p]


def sled():
    p = Part("Sled")
    for side in (-1, 1):
        x = side * .24
        path(p, [(x, .025, -.58), (x, .025, .38), (x, .09, .56), (x, .22, .64), (x, .33, .58), (x, .34, .48)], .025, "ClothRed", 6)
        for z in (-.42, 0, .34):
            p.box((x, .11, z), (.05, .17, .06), "DarkWood", rot=(0, 0, side * 5))
    for z in (-.42, 0, .34):
        p.box((0, .185, z), (.56, .04, .07), "DarkWood")
    for i, (x, turn, back, front) in enumerate(((-.23, 1, -.62, .46), (-.077, -2, -.55, .50), (.077, 1.5, -.60, .47), (.23, -1, -.52, .44))):
        p.box((x, .222, (back + front) / 2), (.135, .035, front - back), "Wood", rot=(0, turn, 0), wobble=.006)
    p.rod((-.27, .31, .60), (.27, .32, .60), .022, "DarkWood", 6)
    p.box((.02, .248, -.22), (.50, .022, .11), "Primer", rot=(0, 13, 0))    # a mend, with nails
    for x in (-.17, .2):
        p.cyl((x, .263, -.22 - x * .23), .014, .012, "DarkMetal", sides=5)
    # Pull rope, flopped back over the deck.
    path(p, [(-.24, .33, .61), (-.20, .27, .36), (-.12, .255, .12), (.02, .255, .04), (.14, .255, .14), (.20, .27, .36), (.24, .34, .61)], .014, "Rope", 5)
    return [p]


def tea_tray():
    p = Part("TeaTray")
    tub(p, (0, 0, 0), (.62, .055, .86), .02, "Metal", inside="ClothRed", flare=.045)
    p.box((0, .022, 0), (.44, .008, .66), "Cream", rot=(0, 2, 0))           # doily
    p.box((0, .025, 0), (.34, .010, .54), "ClothRed", rot=(0, 2, 0))
    for end in (-1, 1):
        path(p, [(-.14, .05, end * .46), (-.12, .11, end * .53), (.12, .11, end * .53), (.14, .05, end * .46)], .02, "Rope", 6)
    p.cyl((-.10, .029, -.16), .075, .012, "DarkWood", sides=9)              # tea ring
    p.cyl((-.10, .031, -.16), .055, .013, "ClothRed", sides=9)
    with placed(p, at=(.18, .02, .28), rot=(0, 25, 0)):                     # cup taped on for the trip
        p.cyl((0, .018, 0), .09, .02, "White", sides=9, radius2=.105)
        p.cyl((0, .075, 0), .04, .095, "White", sides=8, radius2=.065)
        p.cyl((0, .121, 0), .054, .008, "DarkWood", sides=8)
        path(p, [(.055, .105, 0), (.10, .095, 0), (.09, .055, 0), (.045, .05, 0)], .010, "Blue", 5)
        tape(p, (0, .035, 0), (.035, .014, .27), (0, 0, 0))
    p.cyl((-.15, .038, .25), .055, .022, "Cardboard", sides=8, wobble=.004)  # biscuit
    p.box((-.13, .052, .25), (.02, .012, .02), "DarkWood")
    p.box((-.16, .052, .27), (.02, .012, .02), "DarkWood")
    p.box((.332, .036, -.12), (.02, .05, .16), "Rust", rot=(0, 0, -40))
    return [p]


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
    p.box((-.31, .15, .075), (.23, .045, .05), "Metal")
    p.cyl((-.12, .13, .07), .025, .03, "Metal", sides=6)
    with placed(p, at=(0, .07, .16), rot=(-46, 0, 0)):
        rear, front = (-.46, 0, -.02), (.46, 0, -.02)
        path(p, [rear, (-.40, 0, .42), (.12, 0, .42), front], .042, "Paint", 6)
        prism(p, (0, 0, 0), [(-.44, 0), (.44, 0), (.12, .42), (-.39, .42)], .024, "Glass", axis="y")
        for a, b in (((-.1, .013, .2), (-.32, .013, .34)), ((-.1, .013, .2), (.10, .013, .33)), ((-.1, .013, .2), (-.02, .013, .03)), ((-.1, .013, .2), (-.30, .013, .1))):
            p.rod(a, b, .007, "White", 4)
    p.rod((.42, .11, .10), (.50, .22, .10), .022, "DarkMetal", 5)          # wing mirror
    p.box((.50, .26, .09), (.20, .14, .09), "Paint", rot=(10, 0, -12), top=(.85, .8))
    p.box((.50, .26, .04), (.15, .10, .025), "Glass", rot=(10, 0, -12))
    for z in (-.02, -.30):                                                  # torn hinges
        p.box((.54, .07, z), (.10, .05, .08), "Rust", rot=(0, 12, 14))
    return [p]


def goat():
    body = Part("Body")
    loft(body, [(-.46, .72, .10, .10), (-.38, .69, .21, .20), (-.05, .66, .26, .24), (.25, .68, .22, .21), (.40, .74, .12, .14)],
         "White", wobble=.012, patches={(1, 1): "Cream", (2, 1): "Cream", (1, 7): "Cream", (0, 3): "Cream", (2, 3): "Cream"})
    for x, z in ((-.16, .12), (.17, -.12), (-.18, -.22), (.16, .2)):        # shaggy skirt
        body.box((x, .48, z), (.07, .13, .20), "Cream", rot=(180, 0, 0), top=(.3, .3))
    body.box((0, .87, -.47), (.09, .19, .06), "White", rot=(-28, 0, 9), top=(.5, .6))

    head = Part("Head", pivot=(0, .76, .34), parent=body)
    with placed(head, at=(0, .76, .34), scale=1.22):
        loft_leg(head, (0, -.08, -.02), (0, .30, .14), .125, .095, "White", 7)
        loft(head, [(.02, .36, .09, .09), (.12, .37, .125, .125), (.28, .30, .095, .095), (.44, .22, .08, .075), (.48, .21, .055, .05)],
             "White", patches={"front": "Pink", **{(3, i): "Pink" for i in range(8)}, (1, 1): "Cream"})
        for side in (-1, 1):
            path(head, [(side * .055, .46, .10), (side * .08, .60, .06), (side * .12, .69, -.05), (side * .17, .68, -.16)], .032, "DarkWood", 5)
            head.box((side * .20, .36, .09), (.19, .035, .09), "Cream", rot=(0, side * 12, side * (-24 if side > 0 else 8)), wobble=.006)
            head.box((side * .03, .235, .482), (.018, .03, .01), "Black")
        eyes(head, .09, .43, .20, .125, ((-.5, .3), (.3, -.4)))
        head.box((0, .13, .31), (.09, .20, .07), "Cream", rot=(180, 0, 0), top=(.25, .4))  # beard
        head.box((.05, .14, .465), (.05, .11, .02), "ClothRed", rot=(-16, 0, 14))         # tongue
    return [body, head] + legs(body, .13, .24, -.30, .56, .075, .042, "White", "DarkMetal", lean=.03)


def cow():
    body = Part("Body")
    spots = {f: "Black" for f in ((1, 0), (1, 1), (2, 0), (2, 1), (2, 7), (3, 0), (3, 7), (5, 7), (5, 6), (6, 7),  # right
                                  (0, 3), (1, 3), (1, 4), (4, 2), (4, 3), (5, 1), (5, 2), (5, 3), (6, 3), (6, 2))}
    loft(body, [(-.88, 1.08, .20, .22), (-.76, 1.03, .34, .36), (-.52, 1.0, .38, .395), (-.25, .98, .41, .41), (.06, .98, .40, .41),
                (.30, 1.0, .38, .39), (.52, 1.02, .34, .365), (.66, 1.04, .29, .33), (.78, 1.09, .19, .23)],
         "White", wobble=.012, patches=spots)
    body.blob((0, .58, -.42), (.36, .30, .40), "Pink")                      # udder
    for x in (-.08, .08):
        for z in (-.51, -.34):
            body.cyl((x, .43, z), .018, .12, "Pink", sides=5, radius2=.032)
    path(body, [(0, 1.24, -.86), (.02, 1.20, -1.0), (.05, .80, -1.04)], .022, "White", 5)
    body.blob((.055, .73, -1.045), (.11, .22, .11), "Black")

    head = Part("Head", pivot=(0, 1.16, .68), parent=body)
    with placed(head, at=(0, 1.16, .68), scale=1.12):
        loft(head, [(-.12, -.06, .19, .23), (.22, .20, .15, .19)], "White", patches={(0, 0): "Black", (0, 7): "Black"})
        loft(head, [(.08, .26, .13, .14), (.18, .27, .20, .20), (.42, .18, .155, .16), (.50, .13, .17, .14), (.66, .10, .175, .125), (.70, .10, .13, .09)],
             "White", patches={**{(s, i): "Pink" for s in (3, 4) for i in range(8)}, "front": "Pink",
                               **{(1, i): "Black" for i in (0, 7, 6)}, **{(0, i): "Black" for i in (0, 7)}})
        for side in (-1, 1):
            path(head, [(side * .10, .42, .16), (side * .21, .50, .15), (side * .24, .62, .17)], .035, "Cream", 6)
            head.box((side * .30, .33, .14), (.26, .05, .13), "Black" if side > 0 else "White", rot=(0, side * 10, side * (-18 if side > 0 else 6)), wobble=.008)
            head.box((side * .075, .15, .70), (.05, .055, .02), "Black", rot=(0, 0, side * 15))
        eyes(head, .125, .385, .33, .165, ((.5, -.25), (.35, .35)))
        head.box((-.10, -.045, .64), (.10, .17, .035), "ClothRed", rot=(-14, 0, -12))  # tongue
        head.box((0, .035, .60), (.24, .02, .22), "ClothRed")
        # Bell on a collar.
        head.cyl((0, .02, .03), .245, .06, "ClothRed", axis="z", sides=8, rot=(-32, 0, 0))
        head.cyl((0, -.26, .21), .09, .14, "Yellow", sides=7, radius2=.05)
        head.blob((0, -.34, .21), (.05, .05, .05), "DarkMetal")
    return [body, head] + legs(body, .23, .48, -.58, .76, .13, .068, "White", "DarkMetal", lean=.02)


def pig():
    body = Part("Body")
    loft(body, [(-.56, .50, .15, .15), (-.46, .49, .28, .27), (-.12, .47, .36, .33), (.22, .48, .34, .32), (.44, .51, .24, .24)],
         "Pink", wobble=.012, patches={(1, 7): "Dirt", (1, 6): "Dirt", (2, 6): "Dirt", (1, 4): "Dirt", (2, 4): "Dirt", (2, 5): "Dirt", (1, 5): "Dirt"})
    curl = [(.05 * math.sin(i * 1.25), .58 + .05 * math.cos(i * 1.25), -.54 - i * .022) for i in range(8)]
    path(body, curl, .017, "Pink", 5)

    head = Part("Head", pivot=(0, .54, .38), parent=body)
    with placed(head, at=(0, .54, .38), scale=1.12):
        loft(head, [(-.06, .02, .20, .20), (.08, .05, .24, .235), (.26, .03, .19, .18), (.33, -.01, .115, .10), (.42, -.01, .125, .11)],
             "Pink", patches={**{(3, i): "ClothRed" for i in range(8)}})
        for side in (-1, 1):
            head.box((side * .045, -.005, .422), (.038, .065, .02), "Black", rot=(0, 0, side * -8))
            # Ears: one up, one flopped.
            with placed(head, at=(side * .15, .23, .10), rot=(12 if side < 0 else 75, 0, side * -24)):
                head.box((0, .08, 0), (.15, .20, .035), "Pink", top=(.25, 1))
                head.box((0, .075, .016), (.09, .13, .015), "ClothRed", top=(.25, 1))
        eyes(head, .10, .17, .20, .14, ((-.5, .3), (-.2, -.4)))
        head.box((.02, -.135, .28), (.17, .02, .05), "ClothRed", rot=(0, 0, 9))  # smirk
    return [body, head] + legs(body, .19, .22, -.30, .32, .105, .055, "Pink", "DarkMetal", lean=.01)


kit.main({
    "Crate": ("Cargo", crate),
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
