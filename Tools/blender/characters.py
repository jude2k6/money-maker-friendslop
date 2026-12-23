"""The player character. Run with Tools/build-models.sh characters. See kit.py.

1.62 m tall in the helmet, with short legs and a big head. Everything else is sized against this.
The game's poses are in Assets/Scripts/Animation/PlayerPose.cs and rely on these part names and joint orders.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit
from kit import Part, slide, turn

HIP, KNEE, ANKLE = (.095, .56, 0), (.105, .315, .01), (.11, .085, 0)
SHOULDER, ELBOW, WRIST = (.19, .90, 0), (.205, .71, 0), (.21, .53, 0)


def side(point, s):
    return (point[0] * s, point[1], point[2])


def player():
    root = Part("Player")
    hips = Part("Hips", (0, .56, 0), root, [slide("y", -.5, .3), turn("x", -100, 100), turn("z", -40, 40)])
    chest = Part("Chest", (0, .64, 0), hips, [turn("y", -50, 50), turn("x", -35, 60), turn("z", -25, 25)])
    head = Part("Head", (0, .97, 0), chest, [turn("y", -80, 80), turn("x", -50, 45), turn("z", -30, 30)])
    jaw = Part("Jaw", (0, 1.06, .02), head, turn("x", 0, 28))

    # Baggy overalls
    hips.box((0, .57, 0), (.33, .17, .24), "Outfit", top=(.94, .98))
    hips.box((0, .645, 0), (.335, .04, .245), "DarkWood")
    hips.box((.02, .645, .125), (.07, .055, .02), "Metal", rot=(0, 0, 6))
    hips.box((-.10, .59, -.125), (.10, .10, .02), "Tape", rot=(0, 0, 9))          # patched backside
    chest.blob((0, .66, 0), (.31, .16, .22), "Outfit")                             # keeps the waist closed when it bends
    chest.box((0, .79, 0), (.34, .29, .25), "Outfit", top=(.92, .80))
    chest.box((0, .79, 0), (.35, .035, .258), "Trim", top=(.99, .97))            # hi-vis band
    for s in (-1, 1):
        chest.box((s * .10, .86, .008), (.035, .15, .235), "Trim", rot=(0, 0, s * 3), top=(1, .9))
    chest.box((-.07, .725, .128), (.09, .06, .012), "White", rot=(0, 0, -4))       # name badge
    chest.cyl((0, .945, 0), .10, .07, "TeamScarf", sides=7, radius2=.085, wobble=.006)  # neckerchief
    chest.box((.05, .90, .125), (.07, .11, .02), "TeamScarf", rot=(-14, 0, 14))

    # Head, with too little face in it
    head.blob((0, 1.13, .005), (.27, .29, .27), "Skin", 2)
    head.cyl((0, .975, 0), .06, .08, "Skin", sides=6)
    for s in (-1, 1):
        size = .092 if s < 0 else .078                                              # not quite a pair
        eye = (s * .055, 1.155, .125)
        head.blob(eye, (size, size, .06), "White", 2)
        head.blob((eye[0] + s * -.008, eye[1] - .006 * s, eye[2] + .024), (.036, .036, .022), "Black")
    head.blob((0, 1.105, .15), (.062, .058, .075), "Nose")
    jaw.box((0, 1.035, .075), (.17, .055, .14), "Skin", top=(1.08, 1.05))
    jaw.box((0, 1.064, .085), (.125, .008, .10), "ClothRed")
    jaw.box((.02, 1.069, .135), (.032, .022, .014), "White")                        # the tooth

    parts = [root, hips, chest, head, jaw] + hats(head)
    for name, s in (("L", -1), ("R", 1)):
        out = lambda low, high: turn("z", low, high) if s > 0 else turn("z", -high, -low)
        # Negative swings an arm or leg forwards, as on the animals.
        arm = Part("Arm_" + name, side(SHOULDER, s), chest, [turn("x", -190, 70), out(-45, 160)])
        fore = Part("Forearm_" + name, side(ELBOW, s), arm, turn("x", -145, 0))
        hand = Part("Hand_" + name, side(WRIST, s), fore, [turn("x", -70, 70), turn("y", -90, 90)])
        arm.blob(side(SHOULDER, s), (.13, .13, .13), "Outfit")
        arm.rod(side(SHOULDER, s), side(ELBOW, s), .052, "Outfit", 7)
        fore.blob(side(ELBOW, s), (.105, .105, .105), "Outfit")
        fore.rod(side(ELBOW, s), (s * .21, .565, 0), .049, "Outfit", 7)
        fore.cyl((s * .21, .565, 0), .055, .03, "Trim", sides=7)
        hand.blob((s * .21, .475, .005), (.075, .13, .105), "Gloves")               # work gloves
        hand.box((s * .19, .50, .058), (.035, .065, .04), "Gloves", rot=(25, 0, 0))
        hand.cyl((s * .21, .54, 0), .045, .04, "Cream", sides=7)

        leg = Part("Leg_" + name, side(HIP, s), hips, [turn("x", -125, 65), out(-15, 60)])
        shin = Part("Shin_" + name, side(KNEE, s), leg, turn("x", 0, 140))
        foot = Part("Foot_" + name, side(ANKLE, s), shin, turn("x", -50, 50))
        leg.blob(side(HIP, s), (.165, .165, .19), "Outfit")
        leg.rod(side(HIP, s), side(KNEE, s), .073, "Outfit", 7)
        shin.blob(side(KNEE, s), (.14, .14, .145), "Outfit")
        shin.rod(side(KNEE, s), (s * .11, .13, 0), .066, "Outfit", 7)
        shin.cyl((s * .11, .145, 0), .072, .05, "Outfit", sides=7)                  # turn-ups
        if s > 0:
            shin.box((s * .105, .315, .075), (.09, .085, .02), "Tape", rot=(4, 0, 8))
        foot.cyl((s * .11, .10, 0), .056, .09, "Boots", sides=7)
        foot.box((s * .11, .055, .035), (.115, .08, .23), "Boots", top=(.85, .72), top_shift=(0, -.025))
        foot.box((s * .11, .012, .035), (.125, .024, .245), "Black")
        parts += [arm, fore, hand, leg, shin, foot]
    return kit.scale(parts, 1.21)  # 1.62 m to the top of the helmet


def hats(head):
    """One part for each kind of headgear (see PlayerLook.cs). They are all on at once; the game shows one."""
    made = {name: Part("Hat_" + name, (0, .97, 0), head) for name in ("Crash", "Hard", "Bobble", "Cap", "Hair")}

    crash = made["Crash"]                                                           # dented
    crash.mesh(*helmet(), "Hat")
    for y, z, tilt in ((1.322, -.01, 0), (1.300, .078, 32), (1.300, -.098, -32)):     # racing stripe, over the dome
        crash.box((0, y, z), (.07, .022, .105), "Outfit", rot=(tilt, 0, 0))
    crash.box((.105, 1.29, .03), (.12, .012, .03), "Tape", rot=(0, 20, -42))
    crash.box((.105, 1.292, .03), (.03, .012, .11), "Tape", rot=(0, 20, -42))
    for s in (-1, 1):
        crash.box((s * .158, 1.12, 0), (.016, .11, .035), "DarkMetal")              # chin strap

    hard = made["Hard"]
    hard.mesh(*dome((0, 1.215, 0), .145, .80), "Hat_Hard")
    hard.cyl((0, 1.218, .008), .17, .016, "Hat_Hard", sides=10)                      # brim
    hard.box((0, 1.325, -.005), (.05, .025, .17), "Hat_Hard", top=(.8, .7))          # ridge

    bobble = made["Bobble"]
    bobble.mesh(*dome((0, 1.22, -.005), .143, .80), "Hat_Bobble")
    bobble.cyl((0, 1.228, -.005), .148, .048, "Hat_Bobble", sides=10, radius2=.143)  # turned-up band
    bobble.blob((0, 1.327, -.005), (.065, .055, .065), "White", wobble=.006)

    cap = made["Cap"]
    cap.mesh(*dome((0, 1.215, -.005), .142, .75), "Hat_Cap")
    cap.box((0, 1.222, .165), (.17, .016, .11), "Hat_Cap", rot=(8, 0, 0), top=(.95, .95))  # peak
    cap.blob((0, 1.322, -.005), (.035, .018, .035), "White")

    hair = made["Hair"]
    hair.blob((0, 1.235, -.025), (.25, .11, .23), "Hair", 2, wobble=.008)
    hair.blob((0, 1.17, -.075), (.24, .17, .13), "Hair", 2, wobble=.008)
    hair.rod((.01, 1.27, .02), (.055, 1.33, .05), .009, "Hair", 5)                  # the one that won't lie down
    return list(made.values())


def dome(middle, radius, squash, sides=10, rings=3):
    """The top half of a squashed ball, flat underneath."""
    import math
    from mathutils import Vector
    middle, verts, faces = Vector(middle), [], []
    for r in range(rings):
        up = math.radians(90 * r / rings)
        for i in range(sides):
            around = 2 * math.pi * i / sides
            verts.append(middle + radius * Vector((math.cos(up) * math.sin(around), math.sin(up) * squash, math.cos(up) * math.cos(around))))
    verts.append(middle + Vector((0, radius * squash, 0)))
    faces.append(list(range(sides)))
    for r in range(rings):
        for i in range(sides):
            a, b = r * sides + i, r * sides + (i + 1) % sides
            faces.append((a, b, b + sides, a + sides) if r < rings - 1 else (a, b, len(verts) - 1))
    return verts, faces


def helmet():
    """A shell round the top, back and sides of the head, cut away over the face."""
    import math
    from mathutils import Vector
    middle, verts, faces = Vector((0, 1.145, -.01)), [], []
    rings, sides = 5, 12
    for radius in (.172, .150):
        for r in range(rings + 1):
            for i in range(sides):
                around = 2 * math.pi * i / sides                                    # 0 is the front
                front = max(0, math.cos(around)) ** .5
                down = math.radians(4 + (118 - 58 * front - 4) * r / rings)
                verts.append(middle + radius * Vector((math.sin(down) * math.sin(around), math.cos(down) * 1.06, math.sin(down) * math.cos(around))))
    layer = (rings + 1) * sides
    for shell in (0, layer):
        faces.append([shell + i for i in range(sides)])
        for r in range(rings):
            for i in range(sides):
                a, b = shell + r * sides + i, shell + r * sides + (i + 1) % sides
                faces.append((a, b, b + sides, a + sides))
    for i in range(sides):                                                          # the rim joins the two
        a, b = rings * sides + i, rings * sides + (i + 1) % sides
        faces.append((a, b, b + layer, a + layer))
    return verts, faces


kit.main({"Player": ("Characters", player)})
