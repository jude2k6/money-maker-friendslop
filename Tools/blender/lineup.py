"""Renders every model to scale with the player standing beside it, to check that sizes agree.

    Tools/build-models.sh lineup /tmp/lineup.png
"""
import math, os, runpy, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import kit
from mathutils import Vector

path = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
models = {}
kit.main = models.update  # the scripts hand over their models instead of exporting them
for script in ("characters", "vehicles", "cargo", "scenery"):
    runpy.run_path(os.path.join(sys.path[0], script + ".py"), run_name="__main__")

# Other mods only make sense on the car, and an 18 m arch would shrink everything else.
of = lambda *categories: [n for n, (c, _) in models.items() if c in categories]
big = ("Shack", "ScrapPile")
tall = [n for n in of("Scenery") if n.startswith("Tree")]
rows = [tall + list(big),  # the back row first
        ["JunkCar", "MilkFloat", "GolfCart", "Hearse"] + [n for n in of("Scenery") if n.startswith("Sign")],
        of("Camp") + ["Wheel", "ModBigTires"],
        [n for n in of("Scenery") if n not in big and n not in tall and n[:4] not in ("Sign", "Chec", "Ramp")] + of("Rides"),
        of("Cargo")]


def place(name, at):
    parts = [p for p in models[name][1]() if not p.name.startswith("Hat_") or p.name == "Hat_Crash"]  # one hat at a time
    verts = [v for p in parts for v in p.verts]
    left, right = min(v.x for v in verts), max(v.x for v in verts)
    for p in parts:
        objects = {}
        parent, p.parent = p.parent, None
        ob = p._build(objects)
        p.parent = parent
        ob.location = kit._b(p.pivot + Vector((at[0] - left, at[1], at[2])))
    return right - left


kit._clear()
z, width = 0, 0
for row in rows:
    x = 0
    for name in row:
        x += place("Player", (x, 0, z)) + .15
        x += place(name, (x, .34 if name == "Wheel" else .42 if name == "ModBigTires" else 0, z)) + .7
    width = max(width, x)
    z += 7.5 if row is rows[0] else 5.5
depth = z
bpy.ops.mesh.primitive_plane_add(size=400)
bpy.context.object.data.materials.append(kit._material("Grass"))
scene = bpy.context.scene
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy, sun.rotation_euler = 2.5, (math.radians(40), math.radians(10), math.radians(20))
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
cam.data.type, cam.data.ortho_scale, cam.data.clip_end = "ORTHO", width + 1, 1000
for o in (sun, cam):
    scene.collection.objects.link(o)
mid, back = Vector((width / 2, 2.5, depth / 2 - 4)), Vector((0, .5, 1)).normalized()
eye = mid + back * 90
cam.location = kit._b(eye)
cam.rotation_euler = (kit._b(mid) - kit._b(eye)).to_track_quat("-Z", "Y").to_euler()
scene.camera = cam
scene.world = scene.world or bpy.data.worlds.new("World")
scene.world.use_nodes = True
for n in scene.world.node_tree.nodes:
    if n.type == "BACKGROUND":
        n.inputs[0].default_value, n.inputs[1].default_value = (.62, .74, .85, 1), .7
r = scene.render
r.engine, scene.cycles.device, scene.cycles.samples = "CYCLES", "CPU", 12
r.resolution_x, r.resolution_y = 2400, 1100
scene.view_settings.view_transform = "Standard"
r.filepath = path
bpy.ops.render.render(write_still=True)
