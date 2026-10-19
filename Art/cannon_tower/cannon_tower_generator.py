"""
Cannon Tower (3 upgrade levels) generator - low poly, Clash Royale-like, for Blender 5.x

  blender -b --factory-startup -P cannon_tower_generator.py -- --mode greybox --out <folder>
  blender -b --factory-startup -P cannon_tower_generator.py -- --mode final   --out <folder>

Units: 1 = 1 map tile. Pivot of every tower = bottom center.
Hierarchy per level:  CannonTower_L# (root) -> Tower_L# (static platform),
                      Turret_L# (ROTATES to aim, pivot on the vertical axis) -> FirePoint_L# (muzzle)
"""

import bpy
import bmesh
import math
import random
import sys
import os
from mathutils import Vector, Matrix

MODE = "final"
OUT_DIR = None
SEED = 21

COLORS_FINAL = {
    "Stone_Light": "#C9C2B2",
    "Stone_Mid":   "#ADA593",
    "Stone_Base":  "#8E877A",
    "Wood":        "#A26A36",
    "Wood_Dark":   "#6B4223",
    "Iron":        "#3D3F46",
    "Iron_Light":  "#6E7680",
    "Metal":       "#B8C0C8",
    "Gold":        "#F2C14E",
    "Bronze":      "#C4873C",
    "Banner_Red":  "#D9443A",
    "Sandbag":     "#D8C48E",
    "Roof_Dark":   "#34313B",
}
COLORS_GREY = {
    "Stone_Light": "#B8B8B8", "Stone_Mid": "#A8A8A8", "Stone_Base": "#959595",
    "Wood": "#9C9C9C", "Wood_Dark": "#858585", "Iron": "#6A6A6A", "Iron_Light": "#8C8C8C",
    "Metal": "#C2C2C2", "Gold": "#CFCFCF", "Bronze": "#9A9A9A", "Banner_Red": "#7F7F7F",
    "Sandbag": "#C8C8C8", "Roof_Dark": "#6E6E6E",
}

LEVELS = {
    1: dict(base=[(1.6, 0.26)], deck="wood", parapet=None, corner_posts=True, corner_towers=False,
            sandbags=True, banners=0,
            pedestal=(0.42, 0.06, "Wood_Dark"),
            barrel=dict(n=1, L=0.85, r=0.12, mat="Iron", band="Iron_Light", elev=10),
            carriage="Wood", wheels="Wood_Dark", gun_shield=False, balls=4, powder=0),
    2: dict(base=[(1.8, 0.42)], deck="stone", parapet=dict(h=0.24, mat="Stone_Light", caps=None),
            corner_posts=False, corner_towers=False, sandbags=False, banners=0,
            pedestal=(0.48, 0.2, "Stone_Mid"),
            barrel=dict(n=1, L=1.0, r=0.15, mat="Iron", band="Metal", elev=10),
            carriage="Wood_Dark", wheels="Iron_Light", gun_shield=False, balls=6, powder=1),
    3: dict(base=[(2.0, 0.3), (1.84, 0.42)], deck="stone",
            parapet=dict(h=0.32, mat="Stone_Light", caps="Gold"),
            corner_posts=False, corner_towers=True, sandbags=False, banners=2,
            pedestal=(0.55, 0.42, "Iron_Light"),
            barrel=dict(n=2, L=1.1, r=0.11, mat="Bronze", band="Gold", elev=12),
            carriage="Iron", wheels="Iron_Light", gun_shield=True, balls=10, powder=2),
}
SPACING = 3.4

# ---------------------------------------------------------------------------
if "--" in sys.argv:
    args = sys.argv[sys.argv.index("--") + 1:]
    for i, a in enumerate(args):
        if a == "--mode":
            MODE = args[i + 1]
        elif a == "--out":
            OUT_DIR = args[i + 1]
if OUT_DIR is None:
    OUT_DIR = bpy.path.abspath("//") or os.getcwd()
os.makedirs(OUT_DIR, exist_ok=True)
GREYBOX = MODE == "greybox"
rng = random.Random(SEED)
COLORS = COLORS_GREY if GREYBOX else COLORS_FINAL
MAT_ORDER = list(COLORS_FINAL)
MI = {n: i for i, n in enumerate(MAT_ORDER)}


def hex_lin(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def make_mat(name, hexcol, rough=0.85, metallic=0.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    col = hex_lin(hexcol)
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs["Base Color"].default_value = (*col, 1)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metallic
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.3
    m.diffuse_color = (*col, 1)
    return m


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
MATS = [make_mat(n, COLORS[n]) for n in MAT_ORDER]


# ---------------------------------------------------------------------------
# Geometry helpers
# ---------------------------------------------------------------------------
def set_mat(verts, name):
    for f in {f for v in verts if v.is_valid for f in v.link_faces}:
        f.material_index = MI[name]


def box(bm, center, size, rot_z=0.0, mat="Stone_Light", bevel=0.0):
    mtx = (Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, 'Z')
           @ Matrix.Diagonal((size[0], size[1], size[2], 1)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mtx)
    set_mat(res['verts'], mat)
    if bevel > 0:
        edges = list({e for v in res['verts'] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=list(res['verts']) + edges, offset=bevel, segments=1,
                        affect='EDGES', profile=0.5, material=MI[mat])


def cyl(bm, mtx, r0, r1, depth, segs, mat):
    """Cylinder/cone along local Z, centered, transformed by mtx."""
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=r0, radius2=r1, depth=depth, matrix=mtx)
    if r1 == 0:
        bmesh.ops.remove_doubles(bm, verts=res['verts'], dist=1e-5)
    set_mat([v for v in res['verts'] if v.is_valid], mat)


def ball(bm, pos, r, mat):
    res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=r, matrix=Matrix.Translation(pos))
    set_mat(res['verts'], mat)


def plate(bm, pts, mtx, y0, y1, mat):
    back = [bm.verts.new(mtx @ Vector((x, y0, z))) for x, z in pts]
    front = [bm.verts.new(mtx @ Vector((x, y1, z))) for x, z in pts]
    n = len(pts)
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for i in range(n):
        bm.faces.new((front[i], back[i], back[(i + 1) % n], front[(i + 1) % n]))
    set_mat(front + back, mat)


def to_object(name, bm, parent, location=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in MATS:
        me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    o.parent = parent
    o.location = location
    return o


def empty(name, parent, location, size=0.12):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'SPHERE'
    e.empty_display_size = size
    scene.collection.objects.link(e)
    e.parent = parent
    e.location = location
    return e


# ---------------------------------------------------------------------------
# Tower builder
# ---------------------------------------------------------------------------
def build_platform(bm, c):
    z = 0.0
    for k, (s, h) in enumerate(c["base"]):
        box(bm, (0, 0, z + h / 2), (s, s, h), mat="Stone_Base", bevel=0.04)
        # stone block seams on the sides: slightly protruding blocks
        for side in range(4):
            a = side * math.pi / 2
            for i in range(3):
                if rng.random() < 0.6:
                    lat = (i - 1) * s * 0.3 + rng.uniform(-0.08, 0.08)
                    zz = z + h * rng.uniform(0.3, 0.7)
                    p = Vector((s / 2 * math.cos(a) - lat * math.sin(a), s / 2 * math.sin(a) + lat * math.cos(a), zz))
                    box(bm, p, (0.05, rng.uniform(0.2, 0.32), min(0.14, h * 0.45)), rot_z=a, mat="Stone_Mid")
        z += h
    top_s = c["base"][-1][0]

    # deck
    if c["deck"] == "wood":
        n = 6
        w = (top_s - 0.12) / n
        for i in range(n):
            y = -top_s / 2 + 0.06 + w * (i + 0.5)
            box(bm, (rng.uniform(-0.02, 0.02), y, z + 0.03), (top_s - 0.1, w - 0.03, 0.06),
                rot_z=math.radians(rng.uniform(-1, 1)), mat="Wood" if i % 2 else "Wood_Dark")
        z += 0.06
    else:
        n = 4
        w = (top_s - 0.1) / n
        for i in range(n):
            for j in range(n):
                p = (-top_s / 2 + 0.05 + w * (i + 0.5), -top_s / 2 + 0.05 + w * (j + 0.5), z + 0.025)
                box(bm, p, (w - 0.03, w - 0.03, 0.05), mat="Stone_Light" if (i + j) % 2 else "Stone_Mid")
        z += 0.05
    deck_z = z

    # corner posts + rope (L1)
    if c["corner_posts"]:
        r = top_s / 2 - 0.08
        corners = [(sx * r, sy * r) for sx in (-1, 1) for sy in (-1, 1)]
        for x, y in corners:
            box(bm, (x, y, deck_z + 0.2), (0.12, 0.12, 0.4), mat="Wood_Dark", bevel=0.02)
            cyl(bm, Matrix.Translation((x, y, deck_z + 0.42)), 0.08, 0.0, 0.08, 4, "Wood_Dark")
        for (x0, y0), (x1, y1) in ((corners[0], corners[1]), (corners[1], corners[3]),
                                   (corners[3], corners[2])):
            mid = Vector(((x0 + x1) / 2, (y0 + y1) / 2, deck_z + 0.3))
            L = math.hypot(x1 - x0, y1 - y0)
            ang = math.atan2(y1 - y0, x1 - x0)
            box(bm, mid, (L, 0.04, 0.04), rot_z=ang, mat="Sandbag")

    # sandbags in front (L1)
    if c["sandbags"]:
        for i in range(5):
            x = (i - 2) * 0.26
            box(bm, (x, -top_s / 2 + 0.16, deck_z + 0.08), (0.26, 0.17, 0.15),
                rot_z=math.radians(rng.uniform(-6, 6)), mat="Sandbag", bevel=0.05)


    # parapet with merlons (L2, L3)
    pp = c["parapet"]
    if pp:
        t = 0.16
        for side in range(4):
            a = side * math.pi / 2
            inner = top_s / 2 - t / 2
            p = Vector((inner * math.cos(a), inner * math.sin(a), deck_z + pp["h"] / 2))
            box(bm, p, (t, top_s, pp["h"]), rot_z=a, mat=pp["mat"], bevel=0.02)
            for k in (-1, 0, 1):
                lat = k * top_s * 0.3
                q = Vector((inner * math.cos(a) - lat * math.sin(a), inner * math.sin(a) + lat * math.cos(a),
                            deck_z + pp["h"] + 0.09))
                box(bm, q, (t + 0.02, 0.26, 0.18), rot_z=a, mat="Stone_Mid", bevel=0.02)
                if pp["caps"]:
                    box(bm, q + Vector((0, 0, 0.11)), (t + 0.06, 0.3, 0.04), rot_z=a, mat=pp["caps"])

    # corner towers with roofs (L3)
    if c["corner_towers"]:
        r = top_s / 2 - 0.12
        for sx in (-1, 1):
            for sy in (-1, 1):
                x, y = sx * r, sy * r
                box(bm, (x, y, deck_z + 0.27), (0.3, 0.3, 0.54), mat="Stone_Light", bevel=0.03)
                box(bm, (x, y, deck_z + 0.57), (0.38, 0.38, 0.07), mat="Gold", bevel=0.02)
                cyl(bm, Matrix.Translation((x, y, deck_z + 0.74)) @ Matrix.Rotation(math.pi / 4, 4, 'Z'),
                    0.27, 0.0, 0.28, 4, "Roof_Dark")

    # banners (L3): poles at the back corners with red flags
    for i in range(c["banners"]):
        sx = -1 if i == 0 else 1
        r = top_s / 2 - 0.12
        x, y = sx * r, r
        cyl(bm, Matrix.Translation((x, y, deck_z + 1.1)), 0.025, 0.025, 0.7, 6, "Wood_Dark")
        flag = [(0, 0), (0.42, 0.0), (0.34, -0.14), (0.42, -0.28), (0, -0.28)]
        mtx = Matrix.Translation((x + sx * 0.02, y, deck_z + 1.42)) @ Matrix.Rotation(
            0 if sx > 0 else math.pi, 4, 'Z')
        plate(bm, flag, mtx, -0.012, 0.012, "Banner_Red")
        ball(bm, (x, y, deck_z + 1.47), 0.04, "Gold")

    # cannonball pile (back-left) and powder barrels (back-right)
    bx, by = -top_s / 2 + 0.32, top_s / 2 - 0.32
    if c["parapet"]:
        bx += 0.06
        by -= 0.06
    br = 0.08
    placed = 0
    for layer, positions in enumerate(([(-1, -1), (1, -1), (-1, 1), (1, 1), (0, 0), (2, 0)],
                                       [(0, -0.5), (0, 0.5), (1, 0)], [(0.4, 0)])):
        for px, py in positions:
            if placed >= c["balls"]:
                break
            zz = deck_z + br + layer * br * 1.35
            ball(bm, (bx + px * br * 1.05, by + py * br * 1.05, zz), br, "Iron")
            placed += 1
    for i in range(c["powder"]):
        px, py = top_s / 2 - 0.3 - i * 0.26, top_s / 2 - 0.3
        if c["parapet"]:
            px -= 0.06
            py -= 0.06
        cyl(bm, Matrix.Translation((px, py, deck_z + 0.15)), 0.1, 0.1, 0.3, 8, "Wood")
        for dz in (0.05, 0.25):
            cyl(bm, Matrix.Translation((px, py, deck_z + dz)), 0.105, 0.105, 0.03, 8, "Iron_Light")
    return deck_z


def build_turret(bm, c):
    """Turret geometry around its own pivot (0,0,0) = top of the pedestal. Front = -Y."""
    br = c["barrel"]
    # turntable
    cyl(bm, Matrix.Rotation(math.pi / 8, 4, 'Z') @ Matrix.Translation((0, 0, 0.03)), 0.42, 0.4, 0.06, 8,
        c["carriage"] if c["carriage"] != "Wood" else "Wood_Dark")
    # carriage cheeks
    axle_z = 0.28 + br["r"]
    for sx in (-1, 1):
        x = sx * (0.12 + br["r"] * (1.0 if br["n"] == 1 else 2.2))
        cheek = [(-0.3, 0.06), (0.24, 0.06), (0.24, 0.2), (0.05, axle_z + 0.08), (-0.18, axle_z + 0.02),
                 (-0.3, 0.2)]
        mtx = Matrix.Translation((x, 0, 0)) @ Matrix.Rotation(math.pi / 2, 4, 'Z')
        plate(bm, [(p[0], p[1]) for p in cheek], mtx, -0.045, 0.045, c["carriage"])
        # wheels
        wmtx = Matrix.Translation((x + sx * 0.08, -0.12, 0.2)) @ Matrix.Rotation(math.pi / 2, 4, 'Y')
        cyl(bm, wmtx, 0.17, 0.17, 0.06, 8, c["wheels"])
        cyl(bm, wmtx, 0.06, 0.06, 0.09, 6, "Iron")
        if c["carriage"] == "Iron":
            box(bm, (x, 0.05, axle_z + 0.06), (0.1, 0.36, 0.03), mat="Gold")
    # axle
    cyl(bm, Matrix.Translation((0, 0.02, axle_z)) @ Matrix.Rotation(math.pi / 2, 4, 'Y'),
        0.035, 0.035, 0.5 + br["r"] * 2 * br["n"], 6, "Iron_Light")

    # barrels
    e = math.radians(br["elev"])
    muzzles = []
    for k in range(br["n"]):
        bxo = 0.0 if br["n"] == 1 else (k - 0.5) * br["r"] * 2.3
        pivot = Vector((bxo, 0.05, axle_z))
        orient = Matrix.Translation(pivot) @ Matrix.Rotation(math.pi / 2 - e, 4, 'X')   # local Z -> forward/up
        L, r = br["L"], br["r"]
        back = 0.25 * L
        cyl(bm, orient @ Matrix.Translation((0, 0, L / 2 - back)), r * 1.15, r * 0.88, L, 10, br["mat"])
        for t, rr, w in ((-back + 0.04, 1.28, 0.06), (L * 0.3 - back, 1.12, 0.05),
                         (L - back - 0.09, 1.2, 0.07)):
            cyl(bm, orient @ Matrix.Translation((0, 0, t)), r * rr, r * rr, w, 10, br["band"])
        cyl(bm, orient @ Matrix.Translation((0, 0, L - back - 0.01)), r * 1.25, r * 1.32, 0.06, 10, br["mat"])
        ball(bm, orient @ Vector((0, 0, -back - 0.05)), r * 0.65, br["mat"])
        muzzles.append(orient @ Vector((0, 0, L - back + 0.03)))
    # gun shield (L3)
    if c["gun_shield"]:
        pts = [(-0.42, 0.0), (0.42, 0.0), (0.46, 0.32), (0.2, 0.42), (-0.2, 0.42), (-0.46, 0.32)]
        mtx = Matrix.Translation((0, -0.32, 0.12)) @ Matrix.Rotation(math.radians(-12), 4, 'X')
        cut = [(x, z) for x, z in pts]
        plate(bm, cut, mtx, 0.0, -0.04, "Iron")
        plate(bm, [(x * 0.85, z * 0.85 + 0.02) for x, z in pts], mtx, -0.035, -0.055, "Gold")
    return muzzles


def build_tower(level, x):
    c = LEVELS[level]
    root = bpy.data.objects.new(f"CannonTower_L{level}", None)
    root.empty_display_type = 'ARROWS'
    root.location = (x, 0, 0)
    scene.collection.objects.link(root)

    bm = bmesh.new()
    deck_z = build_platform(bm, c)
    pr, ph, pm = c["pedestal"]
    cyl(bm, Matrix.Rotation(math.pi / 8, 4, 'Z') @ Matrix.Translation((0, 0, deck_z + ph / 2)),
        pr, pr * 0.92, ph, 8, pm)
    turret_z = deck_z + ph
    to_object(f"Tower_L{level}", bm, root)

    bm = bmesh.new()
    muzzles = build_turret(bm, c)
    turret = to_object(f"Turret_L{level}", bm, root, (0, 0, turret_z))
    for i, mz in enumerate(muzzles):
        empty(f"FirePoint_L{level}" + ("" if i == 0 else f"_{i + 1}"), turret, mz)

    tris = 0
    for o in root.children:
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    print(f"[CT] level {level}: footprint {c['base'][0][0]:.2f}, turret z {turret_z:.2f}, tris {tris}")
    return root


roots = [build_tower(lv, (lv - 2) * SPACING) for lv in (1, 2, 3)]

# showcase pose: turrets turned diagonally (reset to 0 before the FBX export)
SHOW_YAW = math.radians(-35)
turrets = [o for o in scene.objects if o.name.startswith("Turret_L")]
for t in turrets:
    t.rotation_euler.z = SHOW_YAW

# ---------------------------------------------------------------------------
# Showcase ground, light, camera
# ---------------------------------------------------------------------------
GW, GH = 12, 5
g_cols = ("#B4B4B4", "#A6A6A6", "#8C8C8C") if GREYBOX else ("#97D14F", "#80BF42", "#8A5A33")
g_mats = [make_mat(f"Showcase_{i}", h) for i, h in enumerate(g_cols)]
bm = bmesh.new()
vs = [[bm.verts.new((-GW / 2 + i, -GH / 2 + j, 0)) for j in range(GH + 1)] for i in range(GW + 1)]
for i in range(GW):
    for j in range(GH):
        bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1])).material_index = (i + j) % 2
ext = bmesh.ops.extrude_edge_only(bm, edges=[e for e in bm.edges if e.is_boundary])
for gg in ext['geom']:
    if isinstance(gg, bmesh.types.BMVert):
        gg.co.z = -0.35
    elif isinstance(gg, bmesh.types.BMFace):
        gg.material_index = 2
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
gme = bpy.data.meshes.new("Showcase_Ground")
bm.to_mesh(gme)
bm.free()
for m in g_mats:
    gme.materials.append(m)
scene.collection.objects.link(bpy.data.objects.new("Showcase_Ground", gme))

world = bpy.data.worlds.new("World")
scene.world = world
world.color = hex_lin("#CFE8F5")
try:
    world.use_nodes = True
except Exception:
    pass
bg = next((n for n in world.node_tree.nodes if n.type == 'BACKGROUND'), None)
if bg:
    bg.inputs[0].default_value = (*hex_lin("#CFE8F5"), 1)
    bg.inputs[1].default_value = 0.9

sun_d = bpy.data.lights.new("Sun", 'SUN')
sun_d.energy = 3.2
sun_d.angle = math.radians(8)
sun = bpy.data.objects.new("Sun", sun_d)
sun.rotation_euler = (math.radians(48), math.radians(-12), math.radians(-30))
scene.collection.objects.link(sun)

cam_d = bpy.data.cameras.new("Camera")
cam_d.lens = 42
cam = bpy.data.objects.new("Camera", cam_d)
cam.location = (0, -10.0, 8.2)
cam.rotation_euler = (Vector((0, 0, 0.6)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.collection.objects.link(cam)
scene.camera = cam
scene.render.resolution_x = 1920
scene.render.resolution_y = 1080
scene.view_settings.view_transform = 'Standard'

if GREYBOX:
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    sh.show_shadows = True
    scene.display.render_aa = '16'
else:
    scene.render.engine = 'BLENDER_EEVEE'
    try:
        scene.eevee.taa_render_samples = 48
    except Exception:
        pass

tag = "Greybox" if GREYBOX else "Final"
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, f"CannonTower_{tag}.blend"))

if bpy.app.background:
    scene.render.filepath = os.path.join(OUT_DIR, f"CannonTower_{tag}_levels.png")
    bpy.ops.render.render(write_still=True)
    print(f"[CT] rendered {scene.render.filepath}")

    if not GREYBOX:
        cells, cell_px = 4, 8
        size = cells * cell_px
        img = bpy.data.images.new("CannonTower_Palette", size, size, alpha=False)
        px = [0.0] * (size * size * 4)
        uv_of = {}
        for k, name in enumerate(MAT_ORDER):
            cx, cy = k % cells, k // cells
            h = COLORS_FINAL[name].lstrip("#")
            rgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
            for yy in range(cy * cell_px, (cy + 1) * cell_px):
                for xx in range(cx * cell_px, (cx + 1) * cell_px):
                    o4 = (yy * size + xx) * 4
                    px[o4:o4 + 4] = [*rgb, 1.0]
            uv_of[k] = ((cx + 0.5) / cells, (cy + 0.5) / cells)
        img.pixels = px
        img.filepath_raw = os.path.join(OUT_DIR, "CannonTower_Palette.png")
        img.file_format = 'PNG'
        img.save()
        pal = bpy.data.materials.new("CannonTower_Palette")
        try:
            pal.use_nodes = True
        except Exception:
            pass
        bsdf = next(nn for nn in pal.node_tree.nodes if nn.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Roughness"].default_value = 0.85
        tex = pal.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image = img
        tex.interpolation = 'Closest'
        pal.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

        for o in scene.objects:
            if o.type == 'MESH' and not o.name.startswith("Showcase"):
                me = o.data
                uvl = me.uv_layers.new(name="UVMap")
                for poly in me.polygons:
                    for li in poly.loop_indices:
                        uvl.data[li].uv = uv_of[poly.material_index]
                me.materials.clear()
                me.materials.append(pal)

        for t in turrets:
            t.rotation_euler.z = 0.0     # barrels face forward (-Y) in the exported models
        for root in roots:
            old = root.location.copy()
            root.location = (0, 0, 0)
            bpy.context.view_layer.update()
            for o in scene.objects:
                o.select_set(False)
            root.select_set(True)
            for ch in root.children_recursive:
                ch.select_set(ch.type in {'MESH', 'EMPTY'})
            path = os.path.join(OUT_DIR, f"{root.name}.fbx")
            bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                                     apply_scale_options='FBX_SCALE_UNITS', apply_unit_scale=True,
                                     axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                                     mesh_smooth_type='FACE', add_leaf_bones=False,
                                     path_mode='COPY', embed_textures=True)
            root.location = old
            print(f"[CT] exported {path}")
