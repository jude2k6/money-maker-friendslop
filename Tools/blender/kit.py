"""Shared kit for the game's crappy low-poly models. Runs inside Blender:

    blender -b --factory-startup --python Tools/blender/<script>.py -- [--only Name,Name] [--preview DIR] [--no-export]

A script defines one function per model and ends with kit.main({"Name": ("Category", function), ...}).
Models are written to Assets/Art/Models/<Category>/<Name>.fbx.

ALL COORDINATES ARE UNITY'S, in metres: x right, y up, z forward (the way a car drives). The kit
converts to Blender's axes. Parts are flat-shaded, one palette colour each, no textures.
"""
import argparse, math, os, random, sys
import bpy, bmesh
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))

# One shared palette, so everything looks like one game. Prefer adding uses to adding colours.
PALETTE = {
    "Paint": (0.72, 0.16, 0.12),       # car body; the game recolours this material per player
    "Primer": (0.52, 0.50, 0.46),      # mismatched replacement panels
    "Rust": (0.42, 0.22, 0.11),
    "Metal": (0.55, 0.57, 0.60),
    "DarkMetal": (0.20, 0.21, 0.23),
    "Rubber": (0.06, 0.06, 0.07),
    "Glass": (0.50, 0.68, 0.74),
    "Headlight": (0.95, 0.90, 0.65),
    "Taillight": (0.70, 0.06, 0.05),
    "Wood": (0.62, 0.43, 0.23),
    "DarkWood": (0.34, 0.22, 0.13),
    "Rope": (0.85, 0.70, 0.25),
    "Tape": (0.70, 0.72, 0.74),
    "Cardboard": (0.72, 0.55, 0.35),
    "Cloth": (0.36, 0.42, 0.55),
    "ClothRed": (0.62, 0.20, 0.22),
    "White": (0.90, 0.89, 0.84),
    "Cream": (0.93, 0.83, 0.62),
    "Pink": (0.92, 0.55, 0.62),
    "Black": (0.03, 0.03, 0.04),
    "Orange": (0.92, 0.42, 0.08),
    "Yellow": (0.93, 0.74, 0.12),
    "Blue": (0.16, 0.36, 0.68),
    "Leaf": (0.20, 0.42, 0.18),
    "LeafDark": (0.13, 0.30, 0.15),
    "Grass": (0.42, 0.56, 0.22),
    "Bark": (0.35, 0.24, 0.15),
    "Rock": (0.50, 0.50, 0.52),
    "RockDark": (0.36, 0.36, 0.39),
    "Dirt": (0.45, 0.33, 0.21),
    "Snow": (0.93, 0.95, 0.98),
}

TO_BLENDER = Matrix(((-1, 0, 0), (0, 0, -1), (0, 1, 0)))  # Unity (x, y, z) -> Blender (-x, -z, y)


def _b(v):
    return TO_BLENDER @ Vector(v)


def _material(name):
    if name not in PALETTE:
        raise KeyError(f"'{name}' isn't in the palette")
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        linear = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in PALETTE[name]]
        mat.diffuse_color = (*linear, 1)
        mat.use_nodes = True
        bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*linear, 1)
        bsdf.inputs["Roughness"].default_value = 0.85
    return mat


class Part:
    """One object in the exported file. Everything added to it becomes a single mesh.

    `pivot` is its origin, in the same space as all other coordinates (never relative to a parent).
    Make a separate Part only for something the game must move, hide or break off."""

    def __init__(self, name, pivot=(0, 0, 0), parent=None):
        self.name, self.pivot, self.parent = name, Vector(pivot), parent
        self.verts, self.faces, self.colors = [], [], []

    def mesh(self, verts, faces, color, rot=(0, 0, 0), at=(0, 0, 0), wobble=0.0, seed=0):
        """Any mesh. `rot` is degrees about x, y, z (applied x, then y, then z), then it's moved to `at`.
        `wobble` pushes every vertex by up to that many metres, for a badly made look.
        Winding doesn't matter: closed shapes are turned to face outwards on export."""
        turn = Matrix.Rotation(math.radians(rot[2]), 3, "Z") @ Matrix.Rotation(math.radians(rot[1]), 3, "Y") @ Matrix.Rotation(math.radians(rot[0]), 3, "X")
        rng = random.Random(f"{self.name}/{len(self.verts)}/{seed}")  # str seeds are stable between runs
        base = len(self.verts)
        for v in verts:
            v = turn @ Vector(v) + Vector(at)
            self.verts.append(v + Vector([rng.uniform(-wobble, wobble) for _ in range(3)]) if wobble else v)
        self.faces += [[base + i for i in f] for f in faces]
        self.colors += [color] * len(faces)
        _material(color)
        return self

    def box(self, at, size, color, rot=(0, 0, 0), wobble=0.0, top=(1, 1), top_shift=(0, 0), seed=0):
        """Centred on `at`. `top` scales the top face in x and z and `top_shift` slides it: cabins, bonnets, tapers."""
        x, y, z = (s / 2 for s in size)
        sx, sz = top_shift
        v = [(-x, -y, -z), (x, -y, -z), (x, -y, z), (-x, -y, z)]
        v += [(a * top[0] + sx, y, c * top[1] + sz) for a, _, c in v]
        f = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        return self.mesh(v, f, color, rot, at, wobble, seed)

    def cyl(self, at, radius, length, color, axis="y", sides=8, radius2=None, rot=(0, 0, 0), wobble=0.0, seed=0):
        """Centred on `at`, along `axis`. `radius2` is the far (+axis) end: 0 makes a cone."""
        r2 = radius if radius2 is None else radius2
        ring = lambda r, y: [(r * math.cos(2 * math.pi * (i + .5) / sides), y, r * math.sin(2 * math.pi * (i + .5) / sides)) for i in range(sides)]
        v = ring(radius, -length / 2)
        f = [tuple(range(sides))]
        if r2 > 0:
            v += ring(r2, length / 2)
            f += [tuple(range(sides, 2 * sides))]
            f += [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
        else:
            v.append((0, length / 2, 0))
            f += [(i, (i + 1) % sides, sides) for i in range(sides)]
        swap = {"y": lambda p: p, "x": lambda p: (p[1], p[0], p[2]), "z": lambda p: (p[0], p[2], p[1])}[axis]
        return self.mesh([swap(p) for p in v], f, color, rot, at, wobble, seed)

    def blob(self, at, size, color, detail=1, rot=(0, 0, 0), wobble=0.0, seed=0):
        """A lumpy ball filling `size` (x, y, z): rocks, bushes, heads. detail 1 is 20 faces, 2 is 80."""
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1)
        v = [(p.co.x * size[0] / 2, p.co.z * size[1] / 2, p.co.y * size[2] / 2) for p in bm.verts]
        f = [[p.index for p in face.verts] for face in bm.faces]
        bm.free()
        return self.mesh(v, f, color, rot, at, wobble, seed)

    def rod(self, a, b, radius, color, sides=6):
        """A round bar from a to b: pipes, handles, straps, legs."""
        a, b = Vector(a), Vector(b)
        turn = Vector((0, 1, 0)).rotation_difference(b - a).to_matrix()
        ring = [turn @ Vector((radius * math.cos(2 * math.pi * i / sides), 0, radius * math.sin(2 * math.pi * i / sides))) for i in range(sides)]
        f = [tuple(range(sides)), tuple(range(sides, 2 * sides))] + [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
        return self.mesh([a + r for r in ring] + [b + r for r in ring], f, color)

    def _build(self, objects):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([_b(v - self.pivot) for v in self.verts], [], self.faces)
        names = list(dict.fromkeys(self.colors))
        for n in names:
            me.materials.append(_material(n))
        for poly, c in zip(me.polygons, self.colors):
            poly.material_index = names.index(c)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(self.name, me if self.verts else None)  # no mesh: a marker
        bpy.context.scene.collection.objects.link(ob)
        parent = objects[self.parent.name] if self.parent else None
        ob.location = _b(self.pivot - (self.parent.pivot if self.parent else Vector()))
        ob.parent = parent
        objects[self.name] = ob
        return ob


def _clear():
    for data in (bpy.data.objects, bpy.data.meshes, bpy.data.lights, bpy.data.cameras):
        for item in list(data):
            data.remove(item)


def _preview(parts, path):
    """Three-quarter front, three-quarter back, and a side view, stitched into one PNG."""
    scene = bpy.context.scene
    pts = [v for p in parts for v in p.verts]
    lo, hi = Vector([min(v[i] for v in pts) for i in range(3)]), Vector([max(v[i] for v in pts) for i in range(3)])
    mid, reach = (lo + hi) / 2, max((hi - lo).length, 0.1)
    bpy.ops.mesh.primitive_plane_add(size=reach * 200, location=_b((mid.x, lo.y, mid.z)))
    ground = bpy.context.object
    ground.data.materials.append(_material("Grass"))
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.angle = 2.5, 0.1
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(30))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    for o in (sun, cam):
        scene.collection.objects.link(o)
    scene.camera = cam
    cam.data.lens = 60
    cam.data.clip_end = 10000
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    for n in scene.world.node_tree.nodes:
        if n.type == "BACKGROUND":
            n.inputs[0].default_value, n.inputs[1].default_value = (.62, .74, .85, 1), 0.7
    r = scene.render
    r.engine, scene.cycles.device, scene.cycles.samples = "CYCLES", "CPU", 16
    r.resolution_x, r.resolution_y, r.threads_mode, r.threads = 480, 400, "FIXED", 2
    scene.view_settings.view_transform = "Standard"
    shots, w, h = [], 480, 400
    for i, view in enumerate([(0.8, 0.5, 1.0), (-0.8, 0.6, -1.0), (1.0, 0.12, 0.0)]):
        eye = mid + Vector(view).normalized() * reach * 2.0
        cam.location = _b(eye)
        cam.rotation_euler = (_b(mid) - _b(eye)).to_track_quat("-Z", "Y").to_euler()
        r.filepath = f"{path}.{i}.png"
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(r.filepath)
        shots.append(list(img.pixels))
        bpy.data.images.remove(img)
        os.remove(r.filepath)
    sheet = bpy.data.images.new("sheet", w * 3, h)
    sheet.pixels = [c for y in range(h) for s in shots for c in s[y * w * 4:(y + 1) * w * 4]]
    sheet.filepath_raw, sheet.file_format = path, "PNG"
    sheet.save()
    bpy.data.images.remove(sheet)


def main(models):
    """Builds, exports and prints size and triangle count. A model function returns its list of Parts, parents first."""
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    ap.add_argument("--preview", default="")
    ap.add_argument("--no-export", action="store_true")
    args = ap.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    only = set(filter(None, args.only.split(",")))
    if only - set(models):
        sys.exit(f"No such model: {', '.join(only - set(models))}")
    for name, (category, build) in models.items():
        if only and name not in only:
            continue
        _clear()
        parts = build()
        if len({p.name for p in parts}) != len(parts):
            sys.exit(f"{name}: two parts share a name")
        objects = {}
        for p in parts:
            p._build(objects)
        tris = sum(len(o.data.polygons) for o in objects.values() if o.data)
        pts = [v for p in parts for v in p.verts]
        span = lambda i: f"{min(v[i] for v in pts):.2f}..{max(v[i] for v in pts):.2f}"
        print(f"MODEL {name}: {tris} tris, x {span(0)}, y {span(1)}, z {span(2)}, parts: {', '.join(objects)}")
        if not args.no_export:
            path = os.path.join(ROOT, "Assets", "Art", "Models", category, name + ".fbx")
            os.makedirs(os.path.dirname(path), exist_ok=True)
            # These settings give Unity a model at scale 1 with no rotation on any object.
            bpy.ops.export_scene.fbx(filepath=path, object_types={"MESH", "EMPTY"}, axis_forward="-Z", axis_up="Y",
                                     apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                                     mesh_smooth_type="FACE", bake_anim=False, add_leaf_bones=False)
        if args.preview:
            os.makedirs(args.preview, exist_ok=True)
            _preview(parts, os.path.join(os.path.abspath(args.preview), name + ".png"))
