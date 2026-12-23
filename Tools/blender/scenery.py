"""Mountain scenery and camp props. See kit.py for how to run this, for the coordinate system and for joints.

A model whose outermost piece moves (a sign falling over) gets an empty root Part above it. Unity turns a lone
root into the prefab itself, and a joint there would drag the whole prop back to the world's origin."""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import kit
import math, random
import bmesh
from mathutils import Matrix, Vector
from kit import Part, slide, spin, turn

BURY = -0.4  # things that stand on a slope carry on this far underground


# ---------------------------------------------------------------- shape helpers

def painted(p, verts, faces, colors, **kw):
    """Part.mesh with a colour per face."""
    p.mesh(verts, faces, colors[0], **kw)
    p.colors[-len(faces):] = colors


def circle(radius, sides):
    return [(radius * math.cos(2 * math.pi * k / sides), radius * math.sin(2 * math.pi * k / sides)) for k in range(sides)]


def spine(p, points, color, sides=6, axis="y", caps=None, star=1.0, turn=0.0, wobble=0.0):
    """A tube through (x, y, z, radius) points with its rings square to `axis`: trunks, logs, cones.
    Radius 0 at the end makes a tip. `star` below 1 pulls in every other corner."""
    verts, faces = [], []
    tip = points[-1][3] == 0
    rings = len(points) - tip
    for x, y, z, r in points[:rings]:
        for i in range(sides):
            a, rr = 2 * math.pi * i / sides + turn, r * (star if i % 2 else 1)
            u, v = rr * math.cos(a), rr * math.sin(a)
            verts.append({"y": (x + u, y, z + v), "x": (x, y + u, z + v), "z": (x + u, y + v, z)}[axis])
    for k in range(rings - 1):
        faces += [(k * sides + i, k * sides + (i + 1) % sides, (k + 1) * sides + (i + 1) % sides, (k + 1) * sides + i) for i in range(sides)]
    last = (rings - 1) * sides
    if tip:
        verts.append(points[-1][:3])
        faces += [(last + i, last + (i + 1) % sides, last + sides) for i in range(sides)]
    ends = [tuple(range(sides))] + ([] if tip else [tuple(range(last, last + sides))])
    painted(p, verts, faces + ends, [color] * len(faces) + [caps or color] * len(ends), wobble=wobble)


def prism(p, outline, depth, color, axis="z"):
    """A flat outline extruded along `axis` between the two `depth` values. For axis z the outline is (x, y), for x it's (z, y)."""
    n = len(outline)
    verts = [(a, b, d) if axis == "z" else (d, b, a) for d in depth for a, b in outline]
    p.mesh(verts, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], color)


def icon(p, outline, at, color, front=0.07, turn=0.0, back=-0.01):
    """A cut-out stuck on a sign. The outline is (right, up) as the READER sees it, who looks toward -z, so x is flipped."""
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    prism(p, [(-(at[0] + u * c - v * s), at[1] + u * s + v * c) for u, v in outline], (back, front), color)


def slab(p, corners, thickness, color):
    """A sheet with real thickness, given its corners in order (three or four)."""
    c = [Vector(v) for v in corners]
    n, normal = len(c), (c[1] - c[0]).cross(c[-1] - c[0]).normalized() * thickness / 2
    p.mesh([v - normal for v in c] + [v + normal for v in c],
           [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], color)


def ring(p, at, radius, thickness, width, color, sides=12, rot=(0, 0, 0)):
    """A tyre lying flat (axle along y): outer radius, how thick the rubber is, and how wide it is."""
    inner, w = radius - thickness, width / 2
    profile = [(inner, -w * .7), (radius - .04, -w), (radius, -w * .6), (radius, w * .6), (radius - .04, w), (inner, w * .7)]
    n = len(profile)
    verts = [(r * c, y, r * s) for c, s in circle(1, sides) for r, y in profile]
    p.mesh(verts, [(i * n + j, i * n + (j + 1) % n, (i + 1) % sides * n + (j + 1) % n, (i + 1) % sides * n + j)
                   for i in range(sides) for j in range(n)], color, rot, at)


def rock(p, points):
    """The convex hull of some points, with the faces on one lower side in a darker colour."""
    bm = bmesh.new()
    for v in points:
        bm.verts.new(v)
    bmesh.ops.convex_hull(bm, input=bm.verts)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.verts.index_update()
    bm.normal_update()
    shade = Vector((-.5, -.6, .4))
    painted(p, [v.co.copy() for v in bm.verts], [[v.index for v in f.verts] for f in bm.faces],
            ["RockDark" if f.normal.dot(shade) > .25 else "Rock" for f in bm.faces])
    bm.free()


def ball_points(count, size, seed, jitter):
    """Points spread over a lumpy ball filling `size`."""
    rng, out = random.Random(seed), []
    for i in range(count):
        y = 1 - 2 * (i + .5) / count
        r, a, k = math.sqrt(1 - y * y), i * 2.39996, 1 - rng.uniform(0, jitter)
        out.append((r * math.cos(a) * k * size[0] / 2, y * k * size[1] / 2, r * math.sin(a) * k * size[2] / 2))
    return out


def move(p, start, rot=(0, 0, 0), by=(0, 0, 0)):
    """Turns (about the origin) then shifts everything added since `start = len(p.verts)`. For leaning a finished prop."""
    turn = Matrix.Rotation(math.radians(rot[2]), 3, "Z") @ Matrix.Rotation(math.radians(rot[1]), 3, "Y") @ Matrix.Rotation(math.radians(rot[0]), 3, "X")
    p.verts[start:] = [turn @ v + Vector(by) for v in p.verts[start:]]


def lean(parts, rot, by=(0, 0, 0)):
    """move() for whole Parts, hinges included. The joints' own axes turn too."""
    m = Matrix.Rotation(math.radians(rot[2]), 3, "Z") @ Matrix.Rotation(math.radians(rot[1]), 3, "Y") @ Matrix.Rotation(math.radians(rot[0]), 3, "X")
    for p in parts:
        move(p, 0, rot, by)
        p.pivot = m @ p.pivot + Vector(by)
        for j in p.joints:
            j.axis = m @ j.axis


# ---------------------------------------------------------------- repeated bits

def post(p, x, z, top, size=0.12, color="DarkWood", bottom=BURY):
    p.box((x, (top + bottom) / 2, z), (size, top - bottom, size), color, wobble=.012)


def plank_panel(p, center, width, height, count, colors, thick=0.05, seed=1):
    """Horizontal planks nailed one above another, each a bit crooked. Faces +z."""
    rng, h = random.Random(seed), height / count
    for i in range(count):
        y = center[1] - height / 2 + h * (i + .5)
        p.box((center[0] + rng.uniform(-.04, .04), y, center[2] + (i % 2) * .008), (width + rng.uniform(-.08, .08), h - .03, thick),
              colors[i % len(colors)], rot=(0, 0, rng.uniform(-1.3, 1.3)))


def stand(name, sideways=80):
    """An empty root and the post on it, which wobbles or is knocked flat from ground level. Returns both."""
    root = Part(name)
    return root, Part("Post", (0, 0, 0), root, [turn("x", -85, 85), turn("z", -sideways, sideways)])


def sign(name, color, width=1.7, height=1.1, up=1.75):
    """Two posts and a plank board centred on (0, up). The board swings on one bolt near its top corner.
    Add icons to the board, then tilt the post with move() and the board with lean()."""
    root, legs = stand(name, 30)
    for x in (-width * .3, width * .3):
        post(legs, x, -.1, up + height * .6)
    bolt = (width * .3, up + height * .36)
    board = Part("Board", (*bolt, 0), legs, turn("z", -12, 12))
    plank_panel(board, (0, up, 0), width, height, 3, [color])
    icon(board, circle(.045, 6), (-bolt[0], bolt[1]), "DarkMetal", front=.05)
    return root, legs, board


def drum(p, at, color, height=.9, radius=.3, bury=False):
    """A cheap oil drum standing on `at`."""
    x, y, z = at
    low = y + (BURY if bury else 0)
    p.cyl((x, (low + y + height) / 2, z), radius, y + height - low, color, sides=10)
    for h in (.02, .35, .68, .98):
        p.cyl((x, y + h * height, z), radius * 1.07, height * .05, "Rust" if h == .35 else color, sides=10)
    p.cyl((x + radius * .4, y + height * 1.02, z), radius * .13, height * .07, "DarkMetal", sides=6)


# ---------------------------------------------------------------- trees

def pine(name, height, tiers, lean, radius, missing=None):
    """Star-shaped skirts stacked up a leaning trunk. `missing` is a tier that has fallen off."""
    p = Part(name)

    def along(y):
        t = max(0, y / height) ** 1.5
        return lean[0] * t, lean[1] * t

    low, rise, top = height * .2, height * .8 / tiers, height * .75
    spine(p, [(0, BURY, 0, .27), (along(top)[0], top, along(top)[1], .1)], "Bark", sides=5)
    for i in range(tiers):
        if i == missing:
            continue
        y0 = low + rise * i
        y1 = min(height, y0 + rise * 1.75)
        (x0, z0), (x1, z1) = along(y0), along(y1)
        spine(p, [(x0, y0, z0, radius * (1 - .72 * i / (tiers - 1))), (x1, y1, z1, 0)],
              "Leaf" if i % 2 else "LeafDark", sides=8, star=.72, turn=i * 1.1, wobble=.12)
    return p


def tree_pine_a():
    return [pine("TreePineA", 7.6, 4, (.35, .1), 1.75)]


def tree_pine_b():
    p = pine("TreePineB", 9.6, 5, (-1.1, .3), 1.55, missing=1)
    p.rod((-.2, 3.6, 0), (.75, 3.95, .15), .06, "Bark", sides=3)
    p.rod((-.25, 4.0, 0), (-1.0, 4.2, -.4), .05, "Bark", sides=3)
    return [p]


def tree_dead():
    p = Part("TreeDead")
    spine(p, [(0, BURY, 0, .28), (.1, 2.2, 0, .2), (-.2, 4.4, .1, .13), (.35, 6.6, .1, 0)], "Bark", sides=5)
    for a, b, tip, r in [((.08, 2.3, 0), (1.3, 3.3, .3), (1.5, 4.4, .3), .1), ((-.05, 3.3, 0), (-1.2, 3.9, -.3), (-1.9, 4.9, -.2), .09),
                         ((-.15, 4.2, .1), (.7, 5.0, -.4), (.8, 5.8, -.6), .07)]:
        p.rod(a, b, r, "Bark", sides=4)
        p.rod(b, tip, r * .6, "Bark", sides=3)
    return [p]


def tree_round():
    p = Part("TreeRound")
    spine(p, [(0, BURY, 0, .27), (.25, 3.6, 0, .15)], "Bark", sides=5)
    p.blob((.25, 4.3, 0), (3.6, 2.9, 3.4), "Leaf", wobble=.18)
    p.blob((-.75, 5.2, .5), (2.1, 1.8, 2.1), "Grass", wobble=.12)
    p.blob((.8, 5.7, -.3), (2.0, 1.7, 2.0), "Leaf", wobble=.12)
    p.rod((.1, 1.7, 0), (-.8, 2.5, .3), .06, "Bark", sides=3)
    return [p]


def stump():
    p = Part("Stump")
    spine(p, [(0, BURY, 0, .5), (0, .1, 0, .42), (.03, .55, 0, .34)], "Bark", sides=8, wobble=.02)
    spine(p, [(.03, .5, 0, .3), (.03, .58, 0, .29)], "Cream", sides=8)
    spine(p, [(.03, .5, 0, .13), (.03, .6, 0, .12)], "Wood", sides=6)
    for a in (20, 140, 260):  # roots
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        p.box((c * .52, -.1, s * .52), (.62, .5, .24), "Bark", rot=(0, -a, 0), top=(.3, .6), top_shift=(-.2, 0))
    p.box((.12, .66, .02), (.3, .16, .05), "Metal", rot=(0, 0, -50), top=(.8, 1))  # a forgotten axe
    p.rod((.02, .74, .02), (-.55, 1.12, .02), .025, "Wood", sides=5)
    return [p]


def bush():
    p = Part("Bush")
    p.blob((0, .3, 0), (1.5, 1.3, 1.3), "Leaf", wobble=.09)
    p.blob((.6, .2, .2), (1.0, .95, .95), "LeafDark", wobble=.07)
    p.blob((-.55, .22, -.15), (.95, 1.0, .9), "Grass", wobble=.07)
    return [p]


# ---------------------------------------------------------------- ground cover
# Drawn in their thousands by Unity's terrain, which needs a single mesh with a single material: one Part, one colour.

def grass_tuft():
    p, rng = Part("GrassTuft"), random.Random(3)
    for i in range(7):
        a, r, h = i * 2.4, .05 + .11 * (i % 3) / 2, rng.uniform(.24, .42)
        x, z, out = r * math.cos(a), r * math.sin(a), rng.uniform(.5, 1.1)
        side = (-.035 * math.sin(a), .035 * math.cos(a))
        tip = (x * (1 + out), h, z * (1 + out))
        # A thin three-sided blade, so it shows from every side.
        p.mesh([(x + side[0], -.08, z + side[1]), (x - side[0], -.08, z - side[1]), (x * 1.35, -.08, z * 1.35), tip],
               [(0, 1, 2), (0, 1, 3), (1, 2, 3), (2, 0, 3)], "Grass")
    return [p]


def scree_stones():
    p = Part("ScreeStones")
    for i, (x, z, size) in enumerate(((0, 0, .34), (.36, .12, .22), (-.28, .26, .2), (.1, -.34, .25), (-.34, -.2, .14), (.42, -.25, .12))):
        p.blob((x, size * .22, z), (size * 1.25, size * .8, size), "Rock", detail=1, rot=(0, i * 50, 0), wobble=size * .09, seed=i)
    return [p]


def fern():
    p, rng = Part("Fern"), random.Random(8)
    for i in range(6):
        a, reach, h = i * math.tau / 6 + rng.uniform(-.2, .2), rng.uniform(.38, .55), rng.uniform(.22, .34)
        c, s, w = math.cos(a), math.sin(a), .085
        at = lambda along, y, side=0: (c * along - s * side, y, s * along + c * side)
        p.mesh([at(.02, -.05), at(reach * .55, h, w), at(reach * .55, h, -w), at(reach * .5, h - .03), at(reach, h * .55)],
               [(0, 1, 2), (1, 4, 2), (0, 3, 1), (0, 2, 3), (1, 3, 4), (2, 4, 3)], "LeafDark")
    return [p]


# ---------------------------------------------------------------- rocks and logs

def boulder(name, *lumps):
    """Hulls of points, scaled together to touch a sphere of radius 1."""
    p = Part(name)
    for points in lumps:
        rock(p, points)
    biggest = max(v.length for v in p.verts)
    p.verts = [v / biggest * .995 for v in p.verts]
    return [p]


def shifted(points, by):
    return [tuple(a + b for a, b in zip(v, by)) for v in points]


def boulder_a():
    return boulder("BoulderA", ball_points(18, (2, 1.85, 1.95), 4, .16))


def boulder_b():
    """A blocky one split down the middle, with one half slipped. Fills the sphere, as the game's collider does."""
    def half(side):
        ring_ = [(.1, .72, .5), (.1, .72, -.5), (.12, 0, .92), (.12, 0, -.92), (.1, -.72, .5), (.1, -.72, -.5)]  # the crack
        outer = [(.62, .58, .45), (.6, .58, -.48), (.88, .05, .42), (.9, -.05, -.38), (.6, -.55, .5), (.6, -.55, -.5)]
        return [(side * x, y, z) for x, y, z in ring_ + outer]
    return boulder("BoulderB", half(-1), shifted(half(1), (-.02, -.17, .1)))


def boulder_c():
    """A blunt shark's tooth with a smaller one beside it."""
    return boulder("BoulderC", [(-.72, -.62, -.3), (-.1, -.62, -.78), (.62, -.62, -.5), (.75, -.62, .2), (.2, -.6, .76), (-.55, -.6, .6), (0, -.95, 0),
                                (-.8, .05, -.1), (.3, .1, -.8), (.78, .1, -.05), (-.2, .15, .72), (-.1, .98, -.12), (.3, .8, -.25)],
                   shifted([(-.35, -.4, -.3), (.35, -.4, -.3), (.3, -.4, .3), (-.3, -.4, .3), (.3, .1, .1), (0, .62, 0), (-.2, .4, -.1)], (.38, -.08, .4)))


def log_obstacle():
    p = Part("LogObstacle")
    spine(p, [(-2.3, .36, 0, .4), (-.8, .33, .08, .35), (1.0, .32, -.04, .32), (2.5, .3, .03, .27)], "Bark", sides=8, axis="x", caps="Cream", wobble=.02)
    p.colors[-2] = "Bark"  # only the sawn end is pale
    spine(p, [(-2.5, .4, 0, .62), (-2.36, .4, 0, .7), (-2.1, .37, 0, .42)], "Dirt", sides=9, axis="x", wobble=.05)  # the root plate it tore up
    for a, reach in ((15, 1.0), (75, .95), (120, 1.05), (170, .9), (330, .85)):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        p.rod((-2.3, .38 + s * .3, c * .3), (-2.42, .38 + s * reach, c * reach), .09, "DarkWood", sides=4)
    for a, b, r in [((.3, .5, 0), (.55, 1.15, .25), .08), ((1.3, .4, -.1), (1.65, .8, -.6), .07), ((-.9, .4, .1), (-.75, .62, .75), .08)]:
        p.rod(a, b, r, "Bark", sides=5)
    p.blob((.62, 1.2, .28), (.6, .4, .6), "Leaf", wobble=.04)
    p.blob((-.1, .62, .03), (1.2, .2, .45), "Grass", wobble=.02)  # moss
    return [p]


# ---------------------------------------------------------------- trail furniture

def ramp():
    """The deck is one closed mesh with a flat top: the planks and the arrow are only colours, so nothing catches a wheel."""
    p = Part("Ramp")
    length, rise, half, rows = 7.0, 1.7, 2.34, 14  # 5 m wide with the plank ends, as MountainConfig.rampHalfWidth plans for
    height = lambda z: (z + 3.5) / length * rise
    arrow = {4: (.35, 1.3), 8: (.35, 1.3), 11: (.06, .12)}  # plank edge -> half-widths of the shaft and the head
    verts, faces, colors = [], [], []
    for i in range(rows + 1):
        z = -3.5 + length * i / rows
        near = (4, 8) if i <= 8 else (8, 11)
        t = max(0, min(1, (i - near[0]) / (near[1] - near[0])))
        w1, w2 = (a + (b - a) * t for a, b in zip(arrow[near[0]], arrow[near[1]]))
        under = height(z) - (.14 if i else .3)
        verts += [(x, height(z), z) for x in (-half, -w2, -w1, w1, w2, half)] + [(-half, under, z), (half, under, z)]
    for i in range(rows):
        a, b = i * 8, i * 8 + 8
        plank = "Orange" if i == rows - 1 else "Primer" if i == 5 else ("Wood", "DarkWood", "Cardboard")[(i * 2 + i // 3) % 3]
        for j in range(5):
            faces.append((a + j, a + j + 1, b + j + 1, b + j))
            colors.append("White" if (4 <= i < 8 and j == 2) or (8 <= i < 11 and j in (1, 2, 3)) else plank)
        faces += [(a + 6, a + 7, b + 7, b + 6), (a, b, b + 6, a + 6), (a + 5, b + 5, b + 7, a + 7)]
        colors += ["DarkWood", plank, plank]
    end = (0, 1, 2, 3, 4, 5, 7, 6)
    faces += [end, tuple(rows * 8 + k for k in end)]
    colors += ["DarkWood", "Orange"]
    painted(p, verts, faces, colors)

    slope, rng = math.degrees(math.atan2(rise, length)), random.Random(2)
    for i in range(1, rows):  # uneven plank ends, set just below the driving surface
        z = -3.5 + length * (i + .5) / rows
        for side in (-1, 1):
            out = rng.uniform(.03, .15)
            p.box((side * (half + out / 2 - .02), height(z) - .08, z), (out + .04, .07, .4), "Wood" if i % 2 else "DarkWood", rot=(-slope, 0, 0))
    for z in (-1.2, .9, 3.2):  # legs and the beams they hold up
        top = height(z) - .12
        for x in (-2.05, 0, 2.05):
            post(p, x + rng.uniform(-.06, .06), z, top, .2)
        p.box((0, top - .12, z + .13), (4.4, .16, .08), "Wood", rot=(0, 0, rng.uniform(-.8, .8)))
    for x in (-2.17, 2.17):  # braces down the sides
        p.rod((x, .1, 3.1), (x, height(1.0) - .25, 1.0), .05, "Wood", sides=4)
        p.rod((x, .05, .8), (x, height(3.1) - .3, 3.1), .05, "Rust", sides=4)
    p.rod((-1.95, 0, 3.34), (0, 1.35, 3.34), .06, "Wood", sides=4)
    p.rod((0, 0, 3.34), (1.95, 1.35, 3.34), .06, "Wood", sides=4)
    p.box((-2.05, .8, 3.2), (.25, .16, .25), "Tape")
    drum(p, (1.25, .02, 2.5), "Blue")
    return [p]


def arrow_sign(name, tilt, rot):
    root, legs, board = sign(name, "Yellow")
    icon(board, [(.68, 0), (.12, .47), (.12, .19), (-.66, .16), (-.66, -.17), (.12, -.19), (.12, -.47)], (0, 1.75), "Black", turn=tilt)
    board.box((.7, 2.2, .04), (.3, .1, .03), "Tape", rot=(0, 0, 40))
    move(legs, 0, rot)  # its hinges stay square to the ground
    lean([board], rot)
    return [root, legs, board]


def sign_arrow_left():
    return arrow_sign("SignArrowLeft", 183, (0, 0, 5))


def sign_arrow_right():
    return arrow_sign("SignArrowRight", -4, (-3, 0, -4))


def sign_danger():
    root, stick = stand("SignDanger")
    post(stick, 0, -.1, 2.5, .14)
    p = Part("Board", (0, 2.4, 0), stick, turn("z", -20, 20))  # hangs from one nail
    p.cyl((0, 2.4, .03), .05, .08, "Metal", axis="z", sides=6)
    diamond = lambda r: [(0, r), (r, 0), (0, -r), (-r, 0)]
    icon(p, diamond(1.05), (0, 1.75), "Orange", front=.03, back=-.04)
    icon(p, diamond(.88), (0, 1.75), "Black", front=.05, back=.01)
    skull = [(-.2, -.12), (-.38, 0), (-.42, .22), (-.28, .43), (0, .5), (.28, .43), (.42, .22), (.38, 0), (.2, -.12)]
    icon(p, skull, (0, 1.75), "White", front=.12)
    for x in (-.15, 0, .15):  # teeth
        icon(p, [(-.06, -.2), (.06, -.2), (.06, .2), (-.06, .2)], (x, 1.52), "White", front=.11)
    for x, r in ((-.18, .13), (.18, .1)):
        icon(p, circle(r, 6), (x, 1.91), "Black", front=.14, back=.05)
    icon(p, [(-.06, -.05), (.06, -.05), (0, .08)], (0, 1.72), "Black", front=.14, back=.05)
    move(stick, 0, (0, 0, 6))
    lean([p], (0, 0, 6))
    return [root, stick, p]


def sign_jump():
    """A car leaving a ramp."""
    root, legs, p = sign("SignJump", "Blue", 1.9, 1.3, 1.8)
    icon(p, [(-.85, -.52), (.12, -.52), (.12, -.05)], (0, 1.8), "White")
    icon(p, [(-.4, -.12), (.42, -.12), (.42, .08), (.2, .1), (.1, .3), (-.24, .3), (-.3, .1), (-.4, .08)], (.36, 2.06), "Yellow", turn=24)
    c, s = math.cos(math.radians(24)), math.sin(math.radians(24))
    for x in (-.24, .25):
        icon(p, circle(.12, 8), (.36 + x * c + .13 * s, 2.06 + x * s - .13 * c), "Black", front=.1)
    move(legs, 0, (0, 0, -4))
    lean([p], (0, 0, -4))
    return [root, legs, p]


def trail_marker():
    root, p = stand("TrailMarker")
    post(p, 0, 0, 1.3, .16, "White")
    p.box((0, 1.45, 0), (.2, .42, .2), "Orange", top=(.7, .7), wobble=.012)
    p.box((0, .95, 0), (.19, .14, .19), "Black")
    move(p, 0, rot=(4, 12, -5))
    return [root, p]


def cliff_flag():
    """Stands along the uphill edge of a ravine, tall enough to see over a rise."""
    root, p = stand("CliffFlag")
    post(p, 0, 0, 1.9, .09, "White")
    for y in (.55, 1.1):
        p.box((0, y, 0), (.11, .2, .11), "Black")
    slab(p, [(.03, 1.86, 0), (.78, 1.70, .08), (.72, 1.42, -.04), (.03, 1.30, 0)], .03, "Orange")
    move(p, 0, rot=(-3, 0, 4))
    return [root, p]


def guardrail():
    """Runs along z with the rail's face on +x. The ends line up, so pieces can be chained."""
    p = Part("Guardrail")
    face = [(.0, .82), (.07, .75), (.07, .67), (.0, .61), (.07, .55), (.07, .47), (.0, .40)]
    profile = face + [(x - .035, y) for x, y in reversed(face)]
    stations = [(-2, 0, 0), (-1.0, .0, 0), (-.35, -.2, -.05), (.15, -.42, -.16), (.6, -.2, -.05), (1.3, .02, 0), (2, 0, 0)]  # z, dent, droop
    n, verts, faces, colors = len(profile), [], [], []
    for z, dent, droop in stations:
        verts += [(x + dent, y + droop, z) for x, y in profile]
    for k in range(len(stations) - 1):
        faces += [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for i in range(n)]
        colors += ["Rust" if k in (2, 3) and i in (3, 4, 5) else "Metal" for i in range(n)]
    faces += [tuple(range(n)), tuple(range(len(verts) - n, len(verts)))]
    painted(p, verts, faces, colors + ["Metal"] * 2)
    for z, lean in ((-1.6, 3), (1.6, -4)):
        p.box((-.12, .23, z), (.14, 1.26, .16), "DarkWood", rot=(0, 0, lean))
        p.box((.085, .61, z), (.03, .16, .12), "Orange")
    p.box((-.45, .1, .2), (.13, 1.05, .15), "DarkWood", rot=(4, 0, 24))
    return [p]


def checkpoint_arch():
    """The banner and its rope are five strips that swing about the line between the poles, like a skipping rope.
    They are linked outward from the middle one, so neighbours can never be more than 7 degrees apart, and
    alternate strips tuck inside the next so that no slit opens between them."""
    p = Part("CheckpointArch")
    parts = [p]
    top = lambda x: 7.05 - .35 * (1 - (x / 7) ** 2)
    for side, tilt in ((-1, -.18), (1, .1)):
        x = side * 7 + tilt
        spine(p, [(side * 7, BURY, 0, .27), (side * 7 + tilt / 2, 3.4, .06, .23), (x, 8, 0, .18)], "Bark", sides=6, caps="Cream")
        drum(p, (side * 7.55, 0, .1), "Orange", bury=True)
        ring(p, (side * 7, .12, 0), .5, .24, .24, "Rubber")
        p.rod((x, 6.9, 0), (side * 9.0, -.1, 0), .03, "Rope", sides=4)
        flag = Part("FlagLeft" if side < 0 else "FlagRight", (x, 7.6, 0), p, [turn("y", -75, 75), turn("z", -15, 15)])
        slab(flag, [(x, 7.95, 0), (x, 7.2, 0), (x + side * 1.4, 7.5, .1)], .04, "Orange")
        parts.append(flag)
    strips, cols, size = 5, 3, .8
    width = 13.5 / (strips * cols)
    ends = [-6.75 + width * cols * i for i in range(strips + 1)]
    linked = {}
    for k, outer in ((2, None), (1, 2), (0, 1), (3, 2), (4, 3)):
        x0, x1 = ends[k], ends[k + 1]
        a, b = Vector((x0, top(x0) + .03, .1)), Vector((x1, top(x1) + .03, .1))
        limit = 22 if outer is None else 7
        strip = linked[k] = Part(f"Banner{k + 1}", ((x0 + x1) / 2, top(7) + .03, .1), linked.get(outer, p), turn("x", -limit, limit))
        tucked = k % 2
        thick, xs = (.03, .05)[not tucked], [x0 + width * i for i in range(cols + 1)]
        if tucked:
            xs[0], xs[-1] = x0 - .2, x1 + .2
        verts = [(x, top(x) - row * size, z) for z in (.1 - thick, .1 + thick) for row in range(3) for x in xs]
        w = cols + 1
        layer, faces, colors = 3 * w, [], []
        for start in (0, layer):
            for row in range(2):
                for i in range(cols):
                    q = start + row * w + i
                    faces.append((q, q + 1, q + w + 1, q + w))
                    colors.append("White" if (k * cols + i + row) % 2 else "Black")
        edge = list(range(w)) + [2 * w - 1, 3 * w - 1] + [2 * w + i for i in range(cols - 1, -1, -1)] + [w]
        for q, q2 in zip(edge, edge[1:] + edge[:1]):
            faces.append((q, q2, q2 + layer, q + layer))
            colors.append("White")
        painted(strip, verts, faces, colors)
        if k == 3:
            strip.box((2.9, 6.25, .1), (.9, .18, .13), "Tape", rot=(0, 0, 50))
        parts.append(strip)
        strip.rod(a, b, .05, "Rope", sides=5)
    for side, tilt in ((-1, -.18), (1, .1)):
        p.rod((side * 6.75, top(6.75) + .03, .1), (side * 7 + tilt, top(7) + .03, .05), .05, "Rope", sides=5)
    return parts


# ---------------------------------------------------------------- camp

def tent():
    p = Part("Tent")
    parts = [p]
    ridge = [(0, 1.72, 1.5), (.05, 1.58, 0), (0, 1.68, -1.5)]
    for side in (-1, 1):
        for a, b in zip(ridge, ridge[1:]):
            slab(p, [a, b, (side * 1.3, -.05, b[2]), (side * 1.3, -.05, a[2])], .06, "Orange" if side < 0 else "ClothRed")
        # Door flap: drawn shut, then folded back about its sloping outer edge. The high limit shuts it again.
        a, b, c = Vector((side * .03, 1.68, 1.54)), Vector((side * 1.27, .0, 1.54)), Vector((side * .02, .0, 1.54))
        axis = (b - a).normalized() * side
        flap = Part("FlapLeft" if side < 0 else "FlapRight", a, p, turn(axis, -20, 125))
        slab(flap, [a, b, a + Matrix.Rotation(math.radians(-125), 3, axis) @ (c - a)], .03, "Cream")
        parts.append(flap)
        for z in (-1.4, 0, 1.4):
            p.rod((side * 1.2, .1, z), (side * 1.7, .02, z * 1.1), .015, "Rope", sides=3)
            p.rod((side * 1.75, .14, z * 1.1), (side * 1.66, -.12, z * 1.1), .025, "Wood", sides=4)
    prism(p, [(-1.25, -.04), (1.25, -.04), (0, 1.64)], (-1.46, -1.4), "ClothRed")
    for z in (1.53, -1.55):
        p.rod((.0, -.2, z), (.02, 1.95, z), .035, "Wood", sides=5)
    p.rod((0, 1.8, 1.53), (.1, .0, 2.7), .015, "Rope", sides=3)
    p.box((.68, .86, .55), (.42, .02, .4), "Cloth", rot=(0, 12, -53))  # patch
    p.box((-.1, .06, 0), (1.5, .1, 2.6), "Cloth", rot=(0, 3, 0))
    p.cyl((-.1, .2, 1.05), .13, .8, "Yellow", axis="x", sides=8)  # bedroll
    return parts


def campfire():
    p = Part("Campfire")
    rng = random.Random(3)
    for i in range(9):
        a = 2 * math.pi * i / 9
        p.blob((.62 * math.cos(a), .07, .62 * math.sin(a)), (.32, rng.uniform(.24, .36), .28), "Rock" if i % 3 else "RockDark", rot=(0, i * 50, 0), wobble=.03)
    p.cyl((0, .02, 0), .52, .06, "Black", sides=9)
    for i in range(5):
        a = 2 * math.pi * i / 5 + .3
        p.rod((.42 * math.cos(a), .05, .42 * math.sin(a)), (-.08 * math.cos(a), .52, -.08 * math.sin(a)), .06, "Bark" if i % 2 else "DarkWood", sides=5)
    parts = [p]
    # Flames run on below the ash, so they can stretch upward without lifting off it
    for name, at, tongues in (("FlameBig", (0, 0), [(0, 0, .27, .95, "Orange")]),
                              ("FlameLeft", (-.1, .06), [(-.15, .08, .16, .6, "Orange"), (-.02, .17, .13, .5, "Yellow")]),
                              ("FlameRight", (.09, -.03), [(.15, .1, .17, .66, "Yellow"), (0, -.17, .15, .62, "Yellow")])):
        flame = Part(name, (at[0], .05, at[1]), p, [slide("y", -.16, .14), turn("y", -35, 35), turn("z", -12, 12)])
        for x, z, r, h, color in tongues:
            spine(flame, [(x, -.1, z, r * .5), (x, .3, z, r), (x + .05, h, z, 0)], color, sides=5, wobble=.02)
        parts.append(flame)
    stick = Part("Stick", (1.05, -.05, .2), p, [turn("y", -25, 25), turn("z", -30, 4)])  # someone's dinner
    stick.rod((1.09, -.15, .2), (.3, .82, .1), .02, "Wood", sides=4)
    stick.rod((.4, .7, .11), (.22, .92, .09), .055, "Pink", sides=6)
    return parts + [stick]


def cargo_board():
    p = Part("CargoBoard")
    for x in (-1.08, 1.08):
        post(p, x, 0, 2.3, .14)
    plank_panel(p, (0, 1.35, .09), 2.3, 1.35, 5, ["Wood", "Cardboard", "Wood"], .06, seed=5)
    for side in (-1, 1):  # a little pitched roof
        p.box((0, 2.32, .06 + side * .22), (2.4, .05, .52), "Rust" if side > 0 else "DarkWood", rot=(side * 25, 0, 0), wobble=.012)
    square = lambda r: [(-r, -r), (r, -r), (r, r), (-r, r)]
    # Each paper: x, y, width, height, colour, tilt, and what's drawn on it as (outline, colour, up, tilt)
    papers = [(-.78, 1.62, .42, .5, "White", 6, [(square(.12), "Cardboard", -.06, -6), (square(.03), "Rope", -.06, -6)]),  # crate
              (-.28, 1.66, .38, .46, "Cream", -5, [([(-.13, -.12), (.13, -.12), (0, .13)], "Orange", -.04, 0)]),  # warning
              (.3, 1.6, .5, .56, "White", 3, [(circle(.14, 8), "Black", -.03, 0), ([(.0, .1), (.06, .1), (.13, .2), (.07, .22)], "Orange", -.03, 0)]),  # bomb
              (.84, 1.68, .36, .42, "Yellow", -8, [(square(.08), "Leaf", -.04, 20)]),
              (-.72, 1.02, .46, .4, "Cream", -4, [([(-.13, -.12), (.13, -.12), (.13, 0), (.07, 0), (.07, .11), (-.07, .11), (-.07, 0), (-.13, 0)], "ClothRed", -.02, 0)]),  # cake
              (-.1, 1.0, .4, .5, "Pink", 7, [([(-.09, -.15), (.09, -.15), (.09, .13), (-.09, .13)], "Blue", -.04, -7)]),  # fridge
              (.6, .98, .52, .44, "White", -6, [([(-.17, -.04), (0, -.04), (0, -.12), (.17, .02), (0, .14), (0, .06), (-.17, .06)], "Taillight", -.03, 0)])]  # that way
    parts = [p]
    for i, (x, y, w, h, color, tilt, drawings) in enumerate(papers):
        paper = p
        if i in (2, 3, 5):  # these flap from their pins
            paper = Part(f"Paper{len(parts)}", (x, y + h * .42, .16), p, [turn("x", -55, 0), turn("z", -10, 10)])
            parts.append(paper)
        paper.box((x, y, .15), (w, h, .02), color, rot=(0, 0, tilt))
        paper.box((x, y + h * .42, .17), (.05, .05, .04), "Taillight", rot=(0, 0, 45))
        for k, (outline, ink, up, spun) in enumerate(drawings):
            icon(paper, outline, (-x, y + up), ink, front=.175 + .01 * k, back=.15, turn=spun)
    lean(parts, (0, 0, 1.5))
    return parts


def repair_bench():
    p = Part("RepairBench")
    for x, z in ((-.95, .3), (.95, .3), (-.95, -.3), (.95, -.3)):
        post(p, x, z, .85, .12, bottom=-.1)
    for i, (turn, color) in enumerate(((-1.5, "Wood"), (1, "Cardboard"), (0, "Wood"))):
        p.box((0, .88 + .004 * i, -.28 + .28 * i), (2.2 + .06 * (i % 2), .08, .26), color, rot=(0, turn, 0))
    p.box((0, .3, 0), (1.95, .05, .62), "DarkWood", rot=(0, 0, 1.5))
    for x in (-1.0, 1.0):
        post(p, x, -.42, 1.95, .08, bottom=-.1)
    plank_panel(p, (0, 1.5, -.37), 2.1, .8, 4, ["Primer"], .04, seed=7)
    # Tools on the wall: a spanner, a hammer and a saw
    wall = dict(front=-.31, back=-.36)
    icon(p, [(-.04, -.25), (.04, -.25), (.05, .14), (.12, .2), (.12, .3), (.04, .22), (-.04, .22), (-.12, .3), (-.12, .2), (-.05, .14)], (-.7, 1.5), "Yellow", turn=12, **wall)
    icon(p, [(-.03, -.25), (.03, -.25), (.03, .2), (-.03, .2)], (-.3, 1.5), "Wood", **wall)
    icon(p, [(-.16, -.05), (.12, -.07), (.12, .07), (-.16, .05)], (-.3, 1.72), "DarkMetal", front=-.29, back=-.36)
    icon(p, [(-.35, .0), (.2, -.12), (.2, .1), (-.35, .06)], (.4, 1.56), "Tape", turn=-8, **wall)
    icon(p, [(0, -.1), (.17, -.1), (.17, .12), (0, .12)], (.6, 1.52), "Taillight", turn=-8, front=-.295, back=-.36)
    # On top: a vice, a toolbox and a roll of tape
    p.box((-.75, .98, .22), (.2, .12, .26), "Blue")
    for z in (.17, .33):
        p.box((-.75, 1.1, z), (.26, .16, .07), "Blue")
    p.rod((-.75, 1.03, .34), (-.75, 1.03, .56), .025, "Metal")
    handle = Part("ViceHandle", (-.75, 1.03, .54), p, spin("z"))
    handle.rod((-.92, 1.03, .54), (-.58, 1.03, .54), .02, "Metal", sides=5)
    for x in (-.92, -.58):
        handle.box((x, 1.03, .54), (.05, .05, .05), "Taillight")
    p.box((.45, 1.03, .05), (.55, .22, .27), "Taillight", rot=(0, -12, 0), top=(.95, .7))
    p.rod((.29, 1.16, .01), (.61, 1.16, .09), .03, "DarkMetal", sides=5)
    ring(p, (-.15, .97, .15), .12, .05, .09, "Tape", sides=8)
    # Around and under it
    ring(p, (1.32, .37, .32), .38, .17, .22, "Rubber", rot=(0, 0, 76))
    p.box((-.4, .44, .0), (.5, .22, .4), "Cardboard", rot=(0, 8, 1.5), wobble=.01)
    drum(p, (.45, .33, 0), "Rust", height=.36, radius=.17)
    return [p, handle]


def oil_drum():
    """Nicer than drum() because players see it up close: a dented wall and a painted band."""
    p = Part("OilDrum")
    spine(p, [(0, 0, 0, .3), (0, .3, 0, .3)], "Blue", sides=12)
    spine(p, [(0, .3, 0, .295), (.035, .45, -.02, .27), (0, .6, 0, .295)], "Yellow", sides=12)
    spine(p, [(0, .6, 0, .3), (.01, .87, 0, .3)], "Blue", sides=12, caps="Black")  # black: the oil under the lid
    for y in (.0225, .3, .6):
        p.cyl((0, y, 0), .325, .045, "Rust" if y in (.0225, .6) else "Blue", sides=12)
    lid = Part("Lid", (-.32, .86, 0), p, turn("z", 0, 110))
    lid.cyl((0, .88, 0), .325, .045, "Blue", sides=12)
    lid.cyl((.15, .92, .05), .05, .06, "DarkMetal", sides=6)
    lid.cyl((-.12, .91, -.1), .03, .05, "DarkMetal", sides=6)
    return [p, lid]


def tyre_stack():
    p = Part("TyreStack")
    for y, x, z, r, tilt, color in ((.13, 0, 0, .42, 0, "Rubber"), (.39, .05, -.03, .4, 1.5, "DarkMetal"), (.64, -.05, .02, .41, -2, "Rubber"), (.9, .05, .05, .37, 4, "White")):
        ring(p, (x, y, z), r, .17, .25, color, rot=(tilt, 0, tilt))
    slip = math.radians(-15)  # the loose one falls flat, away from the stack, about the edge it stands on
    loose = Part("LooseTyre", (.62, 0, .2), p, turn((math.sin(slip), 0, math.cos(slip)), -72, 0))
    ring(loose, (.63, .37, .2), .39, .17, .23, "Rubber", rot=(0, -15, 72))
    return [p, loose]


def camp_lantern():
    p = Part("CampLantern")
    post(p, 0, 0, 2.3, .13)
    p.box((.27, 2.15, 0), (.75, .09, .09), "Wood", rot=(0, 0, 6))
    p.rod((.03, 1.75, 0), (.4, 2.1, 0), .03, "Wood", sides=4)
    x = .55
    lamp = Part("Lantern", (x, 2.14, 0), p, [turn("x", -30, 30), turn("z", -12, 40)])
    lamp.rod((x, 2.16, 0), (x, 1.98, 0), .012, "DarkMetal", sides=4)
    lamp.cyl((x, 1.92, 0), .16, .12, "Taillight", sides=8, radius2=.05)
    lamp.cyl((x, 1.73, 0), .11, .28, "Headlight", sides=8)
    lamp.cyl((x, 1.56, 0), .15, .09, "Taillight", sides=8, radius2=.13)
    for c, s in circle(.135, 4):
        lamp.rod((x + c, 1.56, s), (x + c, 1.88, s), .012, "DarkMetal", sides=3)
    p.box((0, 1.2, 0), (.17, .16, .17), "Tape", rot=(0, 0, 6))
    lean([p, lamp], (2, 0, -4))
    return [p, lamp]


def generator():
    p = Part("Generator")
    for z in (-.33, .33):  # tube frame
        corners = [(-.5, .1, z), (.5, .1, z), (.5, .78, z), (-.5, .78, z)]
        for a, b in zip(corners, corners[1:] + corners[:1]):
            p.rod(a, b, .03, "DarkMetal", sides=5)
    for x in (-.5, .5):
        for y in (.1, .78):
            p.rod((x, y, -.33), (x, y, .33), .03, "DarkMetal", sides=5)
    e = Part("Engine", (0, .1, 0), p, [slide("y", -.02, .02), turn("z", -3, 3)])  # shakes in its frame
    e.box((-.2, .34, 0), (.46, .4, .5), "Taillight", wobble=.015)
    e.box((.24, .33, 0), (.38, .38, .44), "Metal", wobble=.01)
    for i in range(4):  # cooling fins
        e.box((.24, .22 + .08 * i, 0), (.43, .025, .5), "DarkMetal")
    e.box((-.03, .67, 0), (.8, .2, .52), "Yellow", top=(.85, .8), wobble=.01)
    e.cyl((-.2, .8, 0), .06, .07, "Black", sides=8)
    e.cyl((-.2, .34, .27), .14, .07, "Black", axis="z", sides=10)
    e.rod((.4, .45, -.1), (.66, .5, -.1), .05, "Rust")  # exhaust
    e.rod((.66, .47, -.1), (.68, .98, -.1), .06, "Rust")
    e.box((.67, .72, -.1), (.15, .09, .15), "Tape")
    e.box((.24, .4, .28), (.22, .16, .05), "White")  # socket
    for x in (.18, .3):
        e.box((x, .4, .31), (.05, .07, .02), "Black")
    # Pull cord: a long rope, most of it hidden in the engine until it's pulled
    pull = Vector((0, -.12, 1)).normalized()
    grip = Vector((-.2, .32, .38))
    cord = Part("PullHandle", grip, e, slide(pull, 0, .4))
    cord.rod(grip - pull * .5, grip, .015, "Rope", sides=4)
    cord.rod(grip - Vector((.09, 0, 0)), grip + Vector((.09, 0, 0)), .03, "Orange", sides=6)
    parts = [p, e, cord]
    for side in (-1, 1):
        z = side * .42
        wheel = Part("WheelFront" if side > 0 else "WheelBack", (-.42, .17, z), p, spin("z"))
        ring(wheel, (-.42, .17, z), .17, .09, .1, "Rubber", sides=10, rot=(90, 0, 0))
        wheel.cyl((-.42, .17, z), .09, .06, "Yellow", axis="z", sides=8)
        wheel.box((-.42, .17, z + side * .03), (.14, .035, .02), "DarkMetal")  # a spoke, so the turning shows
        parts.append(wheel)
    p.box((.42, .05, 0), (.09, .1, .6), "Wood")
    return parts


def shack():
    """6 x 4 m. The front (+z) is open from x = -2.8 to 1.35, up to about 2.4 m, and has a roller door of six slats.
    Set every slat to the same fraction of its limit and the door closes evenly, with no gaps on the way."""
    p = Part("Shack")
    parts = [p]
    roof = lambda z: 2.62 + (z + 2) * .12  # underside, higher at the front
    # Solid walls, then planks over them on the outside
    p.box((0, (BURY + roof(-2)) / 2, -1.94), (6, roof(-2) - BURY, .12), "DarkWood")
    wall = lambda x, z0, z1, low, high=None: prism(p, [(z0, low), (z1, low), (z1, high or roof(z1)), (z0, high or roof(z0))], (x - .06, x + .06), "DarkWood", axis="x")
    wall(-2.94, -1.9, 1.94, BURY)
    for z0, z1, low, high in ((-1.9, -.96, BURY, None), (.01, 1.94, BURY, None), (-.96, .01, 2, None), (-.96, .01, BURY, 0)):  # around the side door
        wall(2.94, z0, z1, low, high)
    p.box((2.17, (BURY + 2.9) / 2, 1.94), (1.5, 2.9 - BURY, .12), "DarkWood")
    p.box((-.7, 2.75, 1.94), (4.4, .46, .14), "DarkWood")  # header over the opening
    rng = random.Random(9)
    tints = ["Wood", "Cardboard", "Wood", "Primer", "Wood", "Bark"]
    for i in range(12):
        h = roof(-2) - BURY - rng.uniform(.06, .25)
        p.box((-2.75 + .5 * i, BURY + h / 2, -2.03), (.47, h, .06), tints[i % 6], rot=(0, 0, rng.uniform(-.7, .7)))
    for i in range(8):
        z = -1.7 + .49 * i
        for side in (-1, 1):
            h = roof(z) - BURY - rng.uniform(.08, .25)
            tint, crooked = tints[(i + side) % 6], (rng.uniform(-.7, .7), 0, 0)
            if side > 0 and i in (2, 3):  # over the side door
                p.box((3.03, 1.99 + (BURY + h - 1.99) / 2, z), (.06, BURY + h - 1.99, .47), tint)
            else:
                p.box((side * 3.03, BURY + h / 2, z), (.06, h, .46), tint, rot=crooked)
    door = Part("SideDoor", (3.06, 1, .0), p, turn("y", -115, 0))  # opens outward
    for z, tint in ((-.72, "Wood"), (-.235, "Cardboard")):
        door.box((3.03, .99, z), (.06, 1.94, .465), tint)
    for y in (.45, 1.55):
        door.box((3.075, y, -.48), (.05, .14, .9), "DarkWood")
    door.box((3.09, 1.0, -.86), (.08, .2, .06), "Metal")
    parts.append(door)
    for i in range(3):
        h = 2.75 - rng.uniform(0, .15) - BURY
        p.box((1.67 + .49 * i, BURY + h / 2, 2.03), (.46, h, .06), tints[i + 1], rot=(0, 0, rng.uniform(-.8, .8)))
    # Window with a board nailed across it
    p.box((2.2, 1.55, 2.05), (.8, .7, .08), "White", rot=(0, 0, 3))
    p.box((2.2, 1.55, 2.07), (.64, .54, .08), "Glass", rot=(0, 0, 3))
    p.box((2.2, 1.6, 2.13), (1.0, .14, .04), "Wood", rot=(0, 0, -24))
    post(p, -2.9, 2.0, 2.85, .2, "Bark")
    post(p, 1.45, 2.04, 2.85, .18, "Bark")
    # Roller door. Rolled up, the slats sit one behind another inside the housing.
    p.cyl((-.72, 2.66, 2.12), .235, 4.2, "Metal", axis="x", sides=8)
    for k in range(1, 7):
        z = 2.03 + .025 * k
        slat = Part(f"RollerDoor{k}", (-.72, 2.66, z), p, slide("y", round(-.4 * k, 2), 0))
        slat.box((-.72, 2.66, z), (4.24, .42, .02), "Tape" if k % 2 else "Metal")
        if k == 6:
            slat.box((-.72, 2.42, 2.12), (4.18, .09, .1), "Taillight")
        parts.append(slat)
    # Roof of mismatched corrugated sheets, lapped at the edges
    pitch = -math.degrees(math.atan(.12))
    for i, shade in enumerate(("Metal", "Rust", "Metal", "Primer", "Metal", "Tape", "Rust")):
        x, z = -2.79 + .93 * i, rng.uniform(-.08, .1)
        y = roof(z) + .05 + .035 * (i % 2)
        p.box((x, y, z), (.98, .05, 4.7), shade, rot=(pitch, 0, 0))
        for k in (-.3, 0, .3):
            p.box((x + k, y + .035, z), (.09, .05, 4.68), shade, rot=(pitch, 0, 0))
    on_roof = lambda z, up: roof(z) + .14 + up
    p.cyl((2.2, 3.3, -1.0), .13, 1.4, "DarkMetal", sides=8, rot=(0, 0, 6))  # stove pipe
    cap = Part("ChimneyCap", (1.98, 3.98, -1.0), p, turn("z", 0, 60))  # rattles, or is blown open
    cap.cyl((2.12, 4.08, -1.0), .26, .2, "Rust", sides=8, radius2=.04, rot=(0, 0, 6))
    parts.append(cap)
    ring(p, (-1.6, on_roof(.4, .12), .4), .42, .18, .24, "Rubber", rot=(pitch, 0, 0))
    p.box((-.1, on_roof(-.9, .03), -.9), (1.3, .06, 1.1), "Blue", rot=(pitch, 14, 0))  # tarp over a hole
    for x, z in ((-.65, -.55), (.45, -1.3)):
        p.box((x, on_roof(z, .11), z), (.2, .13, .3), "Rock", rot=(pitch, 30, 0))
    # A giant spanner over the door, so it reads as the garage
    icon(p, [(u * 1.5, v * 1.5) for u, v in [(-.5, -.06), (.36, -.06), (.44, -.17), (.62, -.17), (.52, -.05), (.52, .05), (.62, .17), (.44, .17), (.36, .06), (-.5, .06)]],
         (.7, 3.45), "Yellow", front=2.5, back=2.4, turn=7)
    for x in (-1.2, -.2):
        p.box((x, 3.15, 2.36), (.08, .7, .06), "DarkWood")
    # Inside: a shelf, some junk and a lamp
    p.box((.6, 1.3, -1.72), (3.0, .06, .34), "Wood", rot=(0, 0, 1))
    for x, color, h in ((-.5, "Taillight", .22), (0, "Cardboard", .3), (.6, "Yellow", .2), (1.3, "Cloth", .26)):
        p.box((x, 1.32 + h / 2 + (x - .6) * .0175, -1.72), (.3, h, .24), color)
    ring(p, (2.55, .4, -1.3), .4, .17, .22, "Rubber", rot=(0, 0, 76))
    lamp = Part("Lamp", (-.6, roof(.2), .2), p, [turn("x", -30, 30), turn("z", -30, 30)])
    lamp.rod((-.6, roof(.2) + .03, .2), (-.6, 2.35, .2), .012, "Black", sides=3)
    lamp.blob((-.6, 2.3, .2), (.16, .2, .16), "Headlight")
    return parts + [lamp]


def scrap_pile():
    p = Part("ScrapPile")
    spine(p, [(0, -.3, 0, 1.45), (0, .08, 0, 1.35), (.1, .5, -.1, .85), (0, .85, -.1, .35)], "Rust", sides=9, wobble=.09)
    rng = random.Random(6)
    p.colors = [rng.choice(("Rust", "Rust", "DarkMetal", "Primer", "Metal")) for _ in p.colors]  # crushed panels, not a heap of soil
    for a, r, y, color in ((72, 1.0, .45, "Yellow"), (165, 1.05, .42, "Blue"), (215, 1.1, .3, "Rust"), (285, 1.0, .45, "Tape"), (330, 1.15, .3, "Cream")):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        p.box((c * r, y, s * r), (.75, .05, .6), color, rot=(rng.uniform(-15, 15), -a, -rng.uniform(25, 60)), wobble=.05)
    door = Part("CarDoor", (0, 0, 0), p, turn("x", -4, 112))  # leans on the front; can flop onto its face
    prism(door, [(-.55, 0), (.5, 0), (.55, .5), (.35, .95), (-.3, .95), (-.55, .52)], (-.05, .05), "Paint")
    prism(door, [(-.42, .53), (.42, .53), (.28, .87), (-.24, .87)], (-.07, .07), "Glass")
    door.box((-.32, .4, .07), (.16, .05, .05), "Metal")
    lean([door], (-38, 8, 9), (-.35, .08, 1.12))
    s = len(p.verts)  # a dead fridge
    p.box((0, .6, 0), (.62, 1.2, .55), "White", wobble=.015)
    p.box((0, .37, .27), (.5, .6, .02), "Black")  # inside, behind the lower door
    fridge = Part("FridgeDoor", (.3, .37, .335), p, turn("y", 0, 42))
    fridge.box((0, .37, .3), (.6, .7, .07), "Cream")
    p.box((.02, .97, .3), (.6, .42, .07), "Cream", rot=(0, 4, 0))
    fridge.box((-.22, .5, .36), (.05, .3, .06), "Metal")
    move(p, s, rot=(-20, 25, -24), by=(.45, .4, .1))
    lean([fridge], (-20, 25, -24), (.45, .4, .1))
    ring(p, (.95, .36, .85), .42, .18, .24, "Rubber", rot=(28, 0, -14))
    ring(p, (-.6, .72, -.1), .36, .16, .22, "Rubber", rot=(10, 0, 32))
    s = len(p.verts)
    drum(p, (0, 0, 0), "Blue")
    move(p, s, rot=(0, 0, 72), by=(-.45, .42, -.75))
    # Bits sticking out
    p.rod((-.2, .5, -.2), (-.9, 1.75, .1), .045, "Metal")
    p.rod((-.9, 1.75, .1), (-.6, 1.92, .15), .045, "Metal")
    p.rod((.3, .4, -.6), (1.15, 1.2, -.9), .06, "Rust")
    p.box((1.05, .3, -.2), (.75, .06, .9), "Primer", rot=(6, 20, -38), wobble=.03)
    p.box((.2, .32, -1.1), (1.5, .16, .12), "Metal", rot=(14, 6, 10))  # bumper
    p.box((-1.35, .03, .45), (.42, .05, .42), "Black", rot=(0, 20, 6))  # traffic cone
    p.cyl((-1.38, .33, .45), .15, .6, "Orange", sides=8, radius2=.04, rot=(0, 0, 6))
    p.cyl((-1.38, .33, .45), .125, .13, "White", sides=8, radius2=.105, rot=(0, 0, 6))
    return [p, door, fridge]


SCENERY = [tree_pine_a, tree_pine_b, tree_dead, tree_round, stump, bush, boulder_a, boulder_b, boulder_c, log_obstacle, ramp,
           sign_arrow_left, sign_arrow_right, sign_danger, sign_jump, trail_marker, cliff_flag, guardrail, checkpoint_arch,
           grass_tuft, scree_stones, fern]
CAMP = [tent, campfire, cargo_board, repair_bench, oil_drum, tyre_stack, camp_lantern, generator, shack, scrap_pile]

if __name__ == "__main__":
    model_name = lambda f: f.__name__.title().replace("_", "")
    kit.main({model_name(f): (category, f) for category, group in (("Scenery", SCENERY), ("Camp", CAMP)) for f in group})
