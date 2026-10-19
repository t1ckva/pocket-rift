"""
Gold Well (economy building, 3 upgrade levels) - low poly, Clash Royale-like, for Blender 5.x

  blender -b --factory-startup -P gold_well_generator.py -- --mode greybox --out <folder>
  blender -b --factory-startup -P gold_well_generator.py -- --mode final   --out <folder>

Units: 1 = 1 map tile. Pivot = bottom center.
Hierarchy per level:  GoldWell_L# (root) -> Tower_L# (static), Spinner_L# (windlass / crystal, rotates),
                      [TankLiquid_L# (fill level, pivot at the bottom)], CoinPoint_L# (coins appear here)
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
SEED = 33

COLORS_FINAL = {
    "Stone_Light": "#C9C2B2",
    "Stone_Mid":   "#ADA593",
    "Stone_Base":  "#7E776B",
    "Wood":        "#A26A36",
    "Wood_Dark":   "#6B4223",
    "Roof_Red":    "#C8553D",
    "Roof_Dark":   "#9C3F2E",
    "Iron":        "#4A4D55",
    "Gold":        "#F2C14E",
    "Rope":        "#D8C48E",
    "Leaf":        "#6DBA3F",
    "Leaf_Dark":   "#4E9230",
    "Soil":        "#7A5230",
    "Well_Inside": "#3A3630",
}
GLOW_COLOR = "#FFC63A"
COLORS_GREY = {
    "Stone_Light": "#B8B8B8", "Stone_Mid": "#A8A8A8", "Stone_Base": "#929292", "Wood": "#9C9C9C",
    "Wood_Dark": "#858585", "Roof_Red": "#8E8E8E", "Roof_Dark": "#7C7C7C", "Iron": "#6A6A6A",
    "Gold": "#CFCFCF", "Rope": "#C8C8C8", "Leaf": "#A0A0A0", "Leaf_Dark": "#8A8A8A",
    "Soil": "#7F7F7F", "Well_Inside": "#5A5A5A",
}

LEVELS = {
    1: dict(base=None, well=dict(r=0.40, h=0.50, n=9, a="Stone_Mid", b="Stone_Base", rim="Stone_Light"),
            frame="windlass", post_h=1.0, roof=False, tank=None, garden=0, golden_tree=False, cobbles=True),
    2: dict(base=dict(shape="square", size=1.7, h=0.12, trim=None),
            well=dict(r=0.45, h=0.55, n=10, a="Stone_Light", b="Stone_Mid", rim="Stone_Light"),
            frame="windlass", post_h=1.15, roof=True,
            tank=dict(pos=(0.58, 0.5), size=0.36, h=0.7, frame="Wood", band="Iron"),
            garden=2, golden_tree=False, cobbles=False),
    3: dict(base=dict(shape="octagon", size=1.95, h=0.16, trim="Gold"),
            well=dict(r=0.50, h=0.55, n=11, a="Stone_Light", b="Stone_Mid", rim="Stone_Light"),
            frame="crystal", post_h=1.25, roof=False,
            tank=dict(pos=(0.66, 0.52), size=0.4, h=0.85, frame="Gold", band="Gold"),
            garden=2, golden_tree=True, cobbles=False),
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
MAT_ORDER = list(COLORS_FINAL) + ["GoldLiquid"]
MI = {n: i for i, n in enumerate(MAT_ORDER)}
GLOW_IDX = MI["GoldLiquid"]


def hex_lin(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def make_mat(name, hexcol, rough=0.85, emission=0.0):
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    col = hex_lin(hexcol)
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs["Base Color"].default_value = (*col, 1)
    bsdf.inputs["Roughness"].default_value = rough
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.3
    if emission > 0:
        bsdf.inputs["Emission Color"].default_value = (*col, 1)
        bsdf.inputs["Emission Strength"].default_value = emission
    m.diffuse_color = (*col, 1)
    return m


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
GLOW_MAT = make_mat("GoldLiquid", "#DADADA" if GREYBOX else GLOW_COLOR, rough=0.2,
                    emission=0.0 if GREYBOX else 1.0)
MATS = [make_mat(n, COLORS[n]) for n in COLORS_FINAL] + [GLOW_MAT]


# ---------------------------------------------------------------------------
# Geometry helpers
# ---------------------------------------------------------------------------
def set_mat(verts, name):
    for f in {f for v in verts if v.is_valid for f in v.link_faces}:
        f.material_index = MI[name]


def box(bm, center, size, rot_z=0.0, mat="Stone_Light", bevel=0.0, mtx_extra=None):
    mtx = Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, 'Z')
    if mtx_extra is not None:
        mtx = mtx @ mtx_extra
    mtx = mtx @ Matrix.Diagonal((size[0], size[1], size[2], 1))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mtx)
    set_mat(res['verts'], mat)
    if bevel > 0:
        edges = list({e for v in res['verts'] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=list(res['verts']) + edges, offset=bevel, segments=1,
                        affect='EDGES', profile=0.5, material=MI[mat])


def cyl(bm, mtx, r0, r1, depth, segs, mat):
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=r0, radius2=r1, depth=depth, matrix=mtx)
    if r1 == 0:
        bmesh.ops.remove_doubles(bm, verts=res['verts'], dist=1e-5)
    set_mat([v for v in res['verts'] if v.is_valid], mat)


def ring(bm, r_out, r_in, z0, z1, segs, mat, r_out_top=None):
    """Hollow tube (well wall): outer side, inner side, top and bottom annulus."""
    r_out_top = r_out if r_out_top is None else r_out_top
    off = math.pi / segs
    def circle(r, z):
        return [bm.verts.new((r * math.cos(2 * math.pi * i / segs + off), r * math.sin(2 * math.pi * i / segs + off), z))
                for i in range(segs)]
    ob, ot, ib, it = circle(r_out, z0), circle(r_out_top, z1), circle(r_in, z0), circle(r_in, z1)
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((ob[i], ob[j], ot[j], ot[i]))
        bm.faces.new((ib[j], ib[i], it[i], it[j]))
        bm.faces.new((ot[i], ot[j], it[j], it[i]))
        bm.faces.new((ob[j], ob[i], ib[i], ib[j]))
    set_mat(ob + ot + ib + it, mat)


def blob(bm, pos, r, mat, squash=1.0):
    mtx = Matrix.Translation(pos) @ Matrix.Diagonal((r, r, r * squash, 1))
    res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0, matrix=mtx)
    for v in res['verts']:
        v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * r * 0.12
    set_mat(res['verts'], mat)


def gem(bm, h, r, mat, sides=6, mtx=Matrix.Identity(4)):
    top = bm.verts.new(mtx @ Vector((0, 0, h * 0.5)))
    bot = bm.verts.new(mtx @ Vector((0, 0, -h * 0.5)))
    ra = [bm.verts.new(mtx @ Vector((r * 0.78 * math.cos(2 * math.pi * i / sides),
                                     r * 0.78 * math.sin(2 * math.pi * i / sides), h * 0.2))) for i in range(sides)]
    rb = [bm.verts.new(mtx @ Vector((r * math.cos(2 * math.pi * i / sides),
                                     r * math.sin(2 * math.pi * i / sides), -h * 0.05))) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ra[i], ra[j], top))
        bm.faces.new((ra[i], rb[i], rb[j], ra[j]))
        bm.faces.new((rb[j], rb[i], bot))
    set_mat([top, bot] + ra + rb, mat)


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


AXIS_X = Matrix.Rotation(math.pi / 2, 4, 'Y')   # local Z -> world X


# ---------------------------------------------------------------------------
# Builder
# ---------------------------------------------------------------------------
def build_well(level, x):
    c = LEVELS[level]
    root = bpy.data.objects.new(f"GoldWell_L{level}", None)
    root.empty_display_type = 'ARROWS'
    root.location = (x, 0, 0)
    scene.collection.objects.link(root)
    bm = bmesh.new()

    # --- base
    z0 = 0.0
    b = c["base"]
    if b:
        if b["shape"] == "square":
            box(bm, (0, 0, b["h"] / 2), (b["size"], b["size"], b["h"]), mat="Stone_Base", bevel=0.03)
        else:
            cyl(bm, Matrix.Rotation(math.pi / 8, 4, 'Z') @ Matrix.Translation((0, 0, b["h"] / 2)),
                b["size"] / 2, b["size"] / 2 * 0.96, b["h"], 8, "Stone_Base")
            if b["trim"]:   # band on the side only (its top stays below the platform top)
                cyl(bm, Matrix.Rotation(math.pi / 8, 4, 'Z') @ Matrix.Translation((0, 0, b["h"] - 0.045)),
                    b["size"] / 2 + 0.012, b["size"] / 2 + 0.012, 0.035, 8, b["trim"])
        z0 = b["h"]
    if c["cobbles"]:
        for i in range(10):
            a = 2 * math.pi * i / 10 + rng.uniform(-0.1, 0.1)
            r = 0.62
            box(bm, (r * math.cos(a), r * math.sin(a), 0.02), (0.22, 0.2, 0.04),
                rot_z=a + rng.uniform(-0.3, 0.3), mat="Stone_Mid", bevel=0.015)

    # --- well ring of chunky stones
    w = c["well"]
    R, H, N = w["r"], w["h"], w["n"]
    # solid wall + staggered protruding bricks + rim
    ring(bm, R + 0.08, R - 0.05, z0, z0 + H - 0.06, 12, w["a"], r_out_top=R + 0.06)
    tang = 2 * math.pi * R / N
    rows = 3
    for row in range(rows):
        zz = z0 + (row + 0.5) * (H - 0.08) / rows
        for i in range(N):
            if rng.random() < 0.25:
                continue
            a = 2 * math.pi * (i + 0.5 * (row % 2)) / N
            rr = R + 0.075 - (R + 0.08 - (R + 0.06)) * (zz - z0) / H
            box(bm, (rr * math.cos(a), rr * math.sin(a), zz), (0.05, tang * 0.8, (H - 0.08) / rows * 0.78),
                rot_z=a, mat=w["b"], bevel=0.012)
    ring(bm, R + 0.11, R - 0.07, z0 + H - 0.07, z0 + H, 12, w["rim"], r_out_top=R + 0.1)
    cyl(bm, Matrix.Translation((0, 0, z0 + (H - 0.1) / 2)), R - 0.06, R - 0.06, H - 0.1, 12, "Well_Inside")
    cyl(bm, Matrix.Translation((0, 0, z0 + H - 0.1)), R - 0.07, R - 0.07, 0.025, 12, "GoldLiquid")
    rim_top = z0 + H

    spinner_bm = bmesh.new()
    spinner_loc = None
    # --- windlass frame (L1, L2)
    if c["frame"] == "windlass":
        ph = c["post_h"]
        px = R + 0.17
        for sx in (-1, 1):
            box(bm, (sx * px, 0, z0 + ph / 2), (0.1, 0.12, ph), mat="Wood_Dark", bevel=0.015)
            if not c["roof"]:
                cyl(bm, Matrix.Translation((sx * px, 0, z0 + ph + 0.05)) @ Matrix.Rotation(math.pi / 4, 4, 'Z'),
                    0.09, 0.0, 0.1, 4, "Wood_Dark")
        axle_z = z0 + ph - 0.17
        # axle through the posts (static)
        cyl(bm, Matrix.Translation((0, 0, axle_z)) @ AXIS_X, 0.02, 0.02, 2 * px + 0.14, 6, "Iron")
        # rope + bucket (static, hangs)
        cyl(bm, Matrix.Translation((0.1, 0, (axle_z + rim_top + 0.05) / 2)), 0.01, 0.01,
            axle_z - rim_top - 0.05, 4, "Rope")
        cyl(bm, Matrix.Translation((0.1, 0, rim_top + 0.0)), 0.075, 0.065, 0.11, 8, "Wood")
        cyl(bm, Matrix.Translation((0.1, 0, rim_top + 0.03)), 0.078, 0.078, 0.02, 8, "Iron")
        # SPINNER: drum + rope wraps + crank, pivot on the axle
        L = 2 * px - 0.14
        cyl(spinner_bm, AXIS_X, 0.075, 0.075, L, 8, "Wood")
        for t in (-0.15, 0.0, 0.15):
            cyl(spinner_bm, Matrix.Translation((t, 0, 0)) @ AXIS_X, 0.082, 0.082, 0.05, 8, "Rope")
        cx = px + 0.09
        box(spinner_bm, (cx, 0, -0.09), (0.035, 0.035, 0.2), mat="Wood_Dark")
        box(spinner_bm, (cx + 0.06, 0, -0.18), (0.13, 0.035, 0.035), mat="Wood_Dark")
        spinner_loc = (0, 0, axle_z)
        # roof (L2)
        if c["roof"]:
            ridge = z0 + ph + 0.2
            slope = math.radians(40)
            span = 0.3          # small canopy over the windlass only - the glowing well stays visible from above
            for sy in (-1, 1):
                rot = Matrix.Rotation(-sy * slope, 4, 'X')      # outer edge goes down
                u = (rot @ Vector((0, 1, 0, 0))).to_3d()           # along the slope (outwards for sy=+1)
                n = (rot @ Vector((0, 0, 1, 0))).to_3d()           # roof normal
                center = Vector((0, sy * span / 2 * math.cos(slope), ridge - span / 2 * math.sin(slope)))
                box(bm, center, (2 * px + 0.4, span, 0.05), mat="Roof_Red", mtx_extra=rot, bevel=0.01)
                for k in range(3):   # tile rows
                    t = ((k + 0.5) / 3 - 0.5) * span
                    box(bm, center + u * t + n * 0.035, (2 * px + 0.42, 0.04, 0.03), mat="Roof_Dark",
                        mtx_extra=rot)
            box(bm, (0, 0, ridge + 0.02), (2 * px + 0.46, 0.08, 0.07), mat="Wood_Dark", bevel=0.01)
            for sx in (-1, 1):   # gable posts up to the ridge
                box(bm, (sx * px, 0, z0 + ph + 0.1), (0.08, 0.08, 0.3), mat="Wood_Dark")

    # --- magic crystal frame (L3)
    if c["frame"] == "crystal":
        ph = c["post_h"]
        pr = R + 0.2
        for i in range(4):
            a = math.radians(45 + 90 * i)
            p = Vector((pr * math.cos(a), pr * math.sin(a), 0))
            box(bm, p + Vector((0, 0, z0 + ph / 2)), (0.14, 0.14, ph), rot_z=a, mat="Stone_Mid", bevel=0.02)
            box(bm, p + Vector((0, 0, z0 + ph + 0.04)), (0.2, 0.2, 0.08), rot_z=a, mat="Gold", bevel=0.015)
            cyl(bm, Matrix.Translation(p + Vector((0, 0, z0 + ph + 0.14))), 0.05, 0.0, 0.14, 4, "Gold")
        rr = pr
        side = 2 * rr * math.sin(math.pi / 8) * 1.05
        for k in range(8):   # golden ring on top of the pillars
            a = math.radians(45 * k + 22.5)
            box(bm, (rr * math.cos(a), rr * math.sin(a), z0 + ph - 0.06), (0.05, side, 0.06), rot_z=a, mat="Gold")
        # SPINNER: floating amber crystal with a golden collar
        gem(spinner_bm, 0.6, 0.17, "GoldLiquid")
        cyl(spinner_bm, Matrix.Translation((0, 0, -0.04)), 0.135, 0.12, 0.05, 6, "Gold")
        spinner_loc = (0, 0, rim_top + 0.5)

    # --- tank with liquid level (L2, L3)
    t = c["tank"]
    tank_liquid = None
    if t:
        tx, ty = t["pos"]
        s, th = t["size"], t["h"]
        box(bm, (tx, ty, z0 + 0.04), (s + 0.06, s + 0.06, 0.08), mat="Wood_Dark", bevel=0.015)
        box(bm, (tx, ty, z0 + th + 0.12), (s + 0.06, s + 0.06, 0.06), mat="Wood_Dark", bevel=0.015)
        for sx in (-1, 1):
            for sy in (-1, 1):
                box(bm, (tx + sx * s / 2, ty + sy * s / 2, z0 + 0.08 + th / 2 + 0.01),
                    (0.05, 0.05, th + 0.02), mat=t["frame"])
        for zz in (0.25, 0.65):
            for sx in (-1, 1):
                box(bm, (tx + sx * s / 2, ty, z0 + 0.08 + th * zz), (0.02, s, 0.03), mat=t["band"])
        cyl(bm, Matrix.Translation((tx, ty, z0 + th + 0.2)), 0.06, 0.0, 0.1, 6, t["frame"])
        # pipe tank -> well
        pmid = Vector(((tx + R * 0.7) / 2, (ty + R * 0.7) / 2, rim_top + 0.06))
        dvec = Vector((tx - R * 0.7, ty - R * 0.7, 0))
        ang = math.atan2(dvec.y, dvec.x)
        cyl(bm, Matrix.Translation(pmid) @ Matrix.Rotation(ang, 4, 'Z') @ AXIS_X, 0.03, 0.03, dvec.length, 6, "Iron")
        # liquid column: separate object, pivot at its bottom
        lb = bmesh.new()
        box(lb, (0, 0, th / 2), (s - 0.06, s - 0.06, th), mat="GoldLiquid")
        tank_liquid = (lb, (tx, ty, z0 + 0.08))

    # --- garden rows (L2, L3)
    for gi in range(c["garden"]):
        gx, gy = -0.48, -0.5 - gi * 0.22
        if b and b["shape"] == "octagon":
            gx, gy = -0.42, -0.42 - gi * 0.2
        box(bm, (gx, gy, z0 + 0.04), (0.5, 0.14, 0.08), mat="Soil", bevel=0.02)
        for k in range(3):
            sx = gx + (k - 1) * 0.15
            cyl(bm, Matrix.Translation((sx, gy, z0 + 0.12)), 0.035, 0.0, 0.1, 4, "Leaf")
            blob(bm, (sx, gy, z0 + 0.14), 0.055, "Leaf_Dark" if (k + gi) % 2 else "Leaf", squash=0.8)

    # --- golden tree (L3)
    if c["golden_tree"]:
        gx, gy = -0.62, 0.55
        cyl(bm, Matrix.Translation((gx, gy, z0 + 0.25)), 0.06, 0.035, 0.5, 6, "Wood_Dark")
        for (dx, dy, dz, r) in ((0, 0, 0.62, 0.2), (0.13, 0.06, 0.52, 0.14), (-0.12, -0.05, 0.54, 0.13),
                                (0.02, -0.1, 0.75, 0.12)):
            blob(bm, (gx + dx, gy + dy, z0 + dz), r, "Gold", squash=0.85)
        for k in range(4):
            a = rng.uniform(0, math.tau)
            blob(bm, (gx + 0.2 * math.cos(a), gy + 0.2 * math.sin(a), z0 + 0.5 + rng.uniform(0, 0.15)),
                 0.035, "GoldLiquid")

    to_object(f"Tower_L{level}", bm, root)
    to_object(f"Spinner_L{level}", spinner_bm, root, spinner_loc)
    if tank_liquid:
        to_object(f"TankLiquid_L{level}", tank_liquid[0], root, tank_liquid[1])
    top = rim_top + (c["post_h"] + 0.5 if c["frame"] else 0.6)
    empty(f"CoinPoint_L{level}", root, (0, 0, rim_top + 0.45))

    tris = 0
    for o in root.children:
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    print(f"[GW] level {level}: tris {tris}")
    return root


roots = [build_well(lv, (lv - 2) * SPACING) for lv in (1, 2, 3)]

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
if not GREYBOX:
    for r in roots:
        ld = bpy.data.lights.new(f"Glow_{r.name}", 'POINT')
        ld.color = hex_lin("#FFD27A")
        ld.energy = 10
        ld.shadow_soft_size = 0.3
        lo = bpy.data.objects.new(f"Glow_{r.name}", ld)
        lo.location = r.location + Vector((0, 0, 0.9))
        scene.collection.objects.link(lo)

cam_d = bpy.data.cameras.new("Camera")
cam_d.lens = 42
cam = bpy.data.objects.new("Camera", cam_d)
cam.location = (0, -10.5, 7.6)
cam.rotation_euler = (Vector((0, 0, 0.75)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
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
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, f"GoldWell_{tag}.blend"))

if bpy.app.background:
    scene.render.filepath = os.path.join(OUT_DIR, f"GoldWell_{tag}_levels.png")
    bpy.ops.render.render(write_still=True)
    print(f"[GW] rendered {scene.render.filepath}")

    if not GREYBOX:
        pal_names = list(COLORS_FINAL)
        cells, cell_px = 4, 8
        size = cells * cell_px
        img = bpy.data.images.new("GoldWell_Palette", size, size, alpha=False)
        px = [0.0] * (size * size * 4)
        uv_of = {}
        for k, name in enumerate(pal_names):
            cx, cy = k % cells, k // cells
            h = COLORS_FINAL[name].lstrip("#")
            rgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
            for yy in range(cy * cell_px, (cy + 1) * cell_px):
                for xx in range(cx * cell_px, (cx + 1) * cell_px):
                    o4 = (yy * size + xx) * 4
                    px[o4:o4 + 4] = [*rgb, 1.0]
            uv_of[k] = ((cx + 0.5) / cells, (cy + 0.5) / cells)
        img.pixels = px
        img.filepath_raw = os.path.join(OUT_DIR, "GoldWell_Palette.png")
        img.file_format = 'PNG'
        img.save()
        pal = bpy.data.materials.new("GoldWell_Palette")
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
            if o.type != 'MESH' or o.name.startswith("Showcase"):
                continue
            me = o.data
            uvl = me.uv_layers.new(name="UVMap")
            glow = []
            for poly in me.polygons:
                g = poly.material_index == GLOW_IDX
                glow.append(g)
                for li in poly.loop_indices:
                    uvl.data[li].uv = (0.5, 0.5) if g else uv_of[poly.material_index]
            me.materials.clear()
            used_pal, used_glow = not all(glow), any(glow)
            if used_pal:
                me.materials.append(pal)
            if used_glow:
                me.materials.append(GLOW_MAT)
            for poly, g in zip(me.polygons, glow):
                poly.material_index = (1 if used_pal else 0) if g else 0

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
            print(f"[GW] exported {path}")
