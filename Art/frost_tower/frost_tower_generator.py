"""
Frost Tower (3 upgrade levels) generator - low poly, Clash Royale-like, for Blender 5.x

  blender -b --factory-startup -P frost_tower_generator.py -- --mode greybox --out <folder>
  blender -b --factory-startup -P frost_tower_generator.py -- --mode final   --out <folder>

Units: 1 = 1 map tile. Pivot of every tower = bottom center.
Hierarchy per level:  FrostTower_L# (root) -> Tower_L# (static), Head_L# (ROTATING top, pivot on the axis),
                      [Shards_L3 (orbit, counter-rotate)], FirePoint_L#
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
SEED = 11

COLORS_FINAL = {
    "Stone_Light": "#A9B6C6",
    "Stone_Mid":   "#8C9AAD",
    "Stone_Base":  "#6E7A8A",
    "Rim_Dark":    "#33415A",
    "Rim_Dark2":   "#455777",
    "Snow":        "#F4F8FC",
    "Ice":         "#7FD3F7",
    "Ice_Light":   "#C4F0FF",
    "Wood":        "#8A5A33",
    "Wood_Dark":   "#5E3B20",
    "Metal":       "#C5CDD6",
    "Metal_Dark":  "#5F6A78",
    "Window":      "#4FC9FF",
    "Frost_Trim":  "#DCEBF7",
}
FROST_COLOR = "#8FE3FF"
COLORS_GREY = {
    "Stone_Light": "#B8B8B8", "Stone_Mid": "#A8A8A8", "Stone_Base": "#959595",
    "Rim_Dark": "#6E6E6E", "Rim_Dark2": "#7A7A7A", "Snow": "#D2D2D2", "Ice": "#A2A2A2",
    "Ice_Light": "#C2C2C2", "Wood": "#9C9C9C", "Wood_Dark": "#858585", "Metal": "#C2C2C2",
    "Metal_Dark": "#8C8C8C", "Window": "#7F7F7F", "Frost_Trim": "#CACACA",
}

LEVELS = {
    1: dict(base=[(0.85, 0.28)], buttress=0, body=[(0.60, 0.53, 1.10)], band="Wood",
            rim_R=0.70, slab=0.14, merlon_h=0.16, merlons=4,
            emblem=dict(w=0.36, count=1, rim="Metal_Dark"),
            base_ice=dict(n=5, L=(0.25, 0.4), r=0.06), icicles=8,
            head=dict(hub=0.16, spokes=4, spoke_L=0.32, branches=False, main=(0.50, 0.10), small=2, ring=0),
            shards=0, windows=2, bricks=5, ice_caps=False),
    2: dict(base=[(0.95, 0.32)], buttress=0.6, body=[(0.66, 0.57, 1.60)], band="Rim_Dark",
            rim_R=0.78, slab=0.16, merlon_h=0.20, merlons=8,
            emblem=dict(w=0.44, count=1, rim="Metal"),
            base_ice=dict(n=8, L=(0.3, 0.5), r=0.07), icicles=12,
            head=dict(hub=0.20, spokes=6, spoke_L=0.45, branches=False, main=(0.68, 0.13), small=4, ring=0.48),
            shards=0, windows=3, bricks=8, ice_caps=False),
    3: dict(base=[(1.05, 0.24), (0.92, 0.20)], buttress=0.85, body=[(0.72, 0.64, 1.20), (0.60, 0.54, 0.95)],
            band="Frost_Trim",
            rim_R=0.86, slab=0.18, merlon_h=0.24, merlons=8,
            emblem=dict(w=0.50, count=4, rim="Frost_Trim"),
            base_ice=dict(n=12, L=(0.35, 0.6), r=0.08), icicles=16,
            head=dict(hub=0.24, spokes=6, spoke_L=0.62, branches=True, main=(0.90, 0.16), small=6, ring=0.6),
            shards=6, windows=4, bricks=10, ice_caps=True),
}
SPACING = 3.6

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
MAT_ORDER = list(COLORS_FINAL) + ["FrostCrystal"]
MI = {n: i for i, n in enumerate(MAT_ORDER)}
CRYSTAL_IDX = MI["FrostCrystal"]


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
FROST_MAT = make_mat("FrostCrystal", "#DADADA" if GREYBOX else FROST_COLOR, rough=0.15,
                     emission=0.0 if GREYBOX else 0.8)
MATS = [make_mat(n, COLORS[n]) for n in COLORS_FINAL] + [FROST_MAT]


# ---------------------------------------------------------------------------
# Geometry helpers
# ---------------------------------------------------------------------------
def set_mat(verts, name):
    for f in {f for v in verts if v.is_valid for f in v.link_faces}:
        f.material_index = MI[name]


def apothem(r, segs=8):
    return r * math.cos(math.pi / segs)


def prism(bm, r0, r1, z0, z1, mat, segs=8, center=(0, 0)):
    mtx = Matrix.Translation((center[0], center[1], (z0 + z1) / 2)) @ Matrix.Rotation(math.pi / segs, 4, 'Z')
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=r0, radius2=r1, depth=z1 - z0, matrix=mtx)
    set_mat(res['verts'], mat)


def box(bm, center, size, rot_z=0.0, mat="Stone_Light", bevel=0.0):
    mtx = (Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, 'Z')
           @ Matrix.Diagonal((size[0], size[1], size[2], 1)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mtx)
    set_mat(res['verts'], mat)
    if bevel > 0:
        edges = list({e for v in res['verts'] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=list(res['verts']) + edges, offset=bevel, segments=1,
                        affect='EDGES', profile=0.5, material=MI[mat])


def cone(bm, mtx, r0, r1, depth, segs, mat):
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=r0, radius2=r1, depth=depth, matrix=mtx)
    verts = res['verts']
    if r1 == 0:
        bmesh.ops.remove_doubles(bm, verts=verts, dist=1e-5)
    set_mat(verts, mat)


def spike(bm, base, angle, tilt, length, radius, mat, segs=4):
    mtx = (Matrix.Translation(base) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
           @ Matrix.Translation((0, 0, length / 2)) @ Matrix.Rotation(math.pi / 4, 4, 'Z'))
    cone(bm, mtx, radius, 0.0, length, segs, mat)


def ice_shard(bm, base, angle, tilt, length, radius, mat, segs=6, spin=0.0):
    """Hexagonal ice column with a pointed tip, pointing along (angle, tilt from vertical)."""
    rot = (Matrix.Translation(base) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
           @ Matrix.Rotation(spin, 4, 'Z'))
    body = length * 0.72
    cone(bm, rot @ Matrix.Translation((0, 0, body / 2)), radius, radius * 0.92, body, segs, mat)
    cone(bm, rot @ Matrix.Translation((0, 0, body + (length - body) / 2)), radius * 0.92, 0.0,
         length - body, segs, mat)


def direction(angle, tilt):
    return Vector((math.cos(angle) * math.sin(tilt), math.sin(angle) * math.sin(tilt), math.cos(tilt)))


def plate(bm, pts, mtx, sx, sz, y_back, y_front, mat):
    back = [bm.verts.new(mtx @ Vector((x * sx, y_back, z * sz))) for x, z in pts]
    front = [bm.verts.new(mtx @ Vector((x * sx, y_front, z * sz))) for x, z in pts]
    n = len(pts)
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for i in range(n):
        bm.faces.new((front[i], back[i], back[(i + 1) % n], front[(i + 1) % n]))
    set_mat(front + back, mat)


HEX_PTS = [(math.cos(math.radians(90 + 60 * i)), math.sin(math.radians(90 + 60 * i))) for i in range(6)]


def snowflake_emblem(bm, pos, face_angle, cfg):
    mtx = Matrix.Translation(pos) @ Matrix.Rotation(face_angle + math.pi / 2, 4, 'Z')
    r = cfg["w"] / 2
    plate(bm, HEX_PTS, mtx, r, r, 0.0, -0.05, cfg["rim"])
    plate(bm, HEX_PTS, mtx, r * 0.8, r * 0.8, -0.01, -0.07, "Rim_Dark2")
    for k in range(3):   # 6 arms
        arm = mtx @ Matrix.Rotation(math.radians(60 * k), 4, 'Y')
        plate(bm, [(-1, 1), (1, 1), (1, -1), (-1, -1)], arm, r * 0.09, r * 0.62, -0.065, -0.09, "Ice_Light")
    plate(bm, HEX_PTS, mtx, r * 0.24, r * 0.24, -0.07, -0.1, "Snow")


def to_object(name, bm, mats, parent, location=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    o.parent = parent
    o.location = location
    return o


# ---------------------------------------------------------------------------
# Tower builder
# ---------------------------------------------------------------------------
def build_tower(level, x):
    c = LEVELS[level]
    root = bpy.data.objects.new(f"FrostTower_L{level}", None)
    root.empty_display_type = 'ARROWS'
    root.location = (x, 0, 0)
    scene.collection.objects.link(root)
    bm = bmesh.new()

    # --- base with ice crystals growing out of it + snow
    z = 0.0
    for k, (r, h) in enumerate(c["base"]):
        prism(bm, r, r * 0.94, z, z + h, "Stone_Base")
        prism(bm, r * 0.94 + 0.01, r * 0.9, z + h, z + h + 0.035, "Snow")
        if k == 0:
            bi = c["base_ice"]
            butt = [math.radians(45 + 90 * i) for i in range(4)] if c["buttress"] else []
            for i in range(bi["n"]):
                a = 2 * math.pi * i / bi["n"] + math.pi / bi["n"] + rng.uniform(-0.12, 0.12)
                if any(abs(math.atan2(math.sin(a - b), math.cos(a - b))) < math.radians(12) for b in butt):
                    continue
                if abs(math.atan2(math.sin(a + math.pi / 2), math.cos(a + math.pi / 2))) < math.radians(20):
                    continue   # keep the door path clear
                ap = apothem(r) * 0.9
                L = rng.uniform(*bi["L"])
                mat = "Ice" if i % 2 else "Ice_Light"
                ice_shard(bm, (ap * math.cos(a), ap * math.sin(a), h * 0.3), a,
                          math.radians(rng.uniform(35, 58)), L, bi["r"], mat, spin=rng.uniform(0, 1))
                # small companion crystal
                a2 = a + rng.choice((-1, 1)) * 0.18
                ice_shard(bm, (ap * math.cos(a2), ap * math.sin(a2), h * 0.2), a2,
                          math.radians(rng.uniform(55, 70)), L * 0.55, bi["r"] * 0.65,
                          "Ice_Light" if i % 2 else "Ice")
        z += h
    z_base = z

    # --- buttresses
    body_r0 = c["body"][0][0]
    if c["buttress"]:
        bh = c["buttress"]
        for i in range(4):
            a = math.radians(45 + 90 * i)
            rc = body_r0 + 0.1
            box(bm, (rc * math.cos(a), rc * math.sin(a), z_base + bh / 2), (0.34, 0.26, bh),
                rot_z=a, mat="Stone_Mid", bevel=0.03)
            box(bm, ((rc - 0.04) * math.cos(a), (rc - 0.04) * math.sin(a), z_base + bh + 0.06),
                (0.28, 0.24, 0.1), rot_z=a, mat="Snow", bevel=0.03)
            if c["ice_caps"]:
                ice_shard(bm, ((rc - 0.02) * math.cos(a), (rc - 0.02) * math.sin(a), z_base + bh + 0.1),
                          a, math.radians(15), 0.38, 0.07, "Ice")
            # icicles under the buttress top
            for s in (-0.07, 0.07):
                p = Vector(((rc + 0.17) * math.cos(a) - s * math.sin(a),
                            (rc + 0.17) * math.sin(a) + s * math.cos(a), z_base + bh))
                spike(bm, p, a, math.pi, rng.uniform(0.1, 0.2), 0.03, "Ice_Light")

    # --- body
    z = z_base
    tiers = c["body"]
    for t, (r0, r1, h) in enumerate(tiers):
        prism(bm, r0, r1, z, z + h, "Stone_Light")
        for _ in range(c["bricks"] // len(tiers)):
            face = rng.randrange(8)
            if face == 6 and t == 0:
                continue
            a = math.radians(45 * face)
            zz = z + rng.uniform(0.2, h - 0.15)
            rr = apothem(r0 + (r1 - r0) * (zz - z) / h)
            lat = rng.uniform(-0.12, 0.12)
            p = Vector((rr * math.cos(a) - lat * math.sin(a), rr * math.sin(a) + lat * math.cos(a), zz))
            box(bm, p, (0.07, 0.24, 0.12), rot_z=a, mat="Stone_Mid")
        if len(tiers) == 1:
            zb = z + h * 0.5
            rb = r0 + (r1 - r0) * 0.5 + 0.035
            prism(bm, rb, rb, zb - 0.045, zb + 0.045, c["band"])
        elif t < len(tiers) - 1:
            prism(bm, r1 + 0.06, r1 + 0.06, z + h - 0.1, z + h, c["band"])
            prism(bm, r1 + 0.07, r1 + 0.02, z + h, z + h + 0.03, "Snow")
        z += h
    z_top = z

    # --- door
    ap = apothem(tiers[0][0])
    box(bm, (0, -ap + 0.01, z_base + 0.29), (0.44, 0.08, 0.58), mat="Rim_Dark", bevel=0.02)
    box(bm, (0, -ap - 0.02, z_base + 0.26), (0.32, 0.08, 0.5), mat="Wood_Dark")
    for dx in (-0.08, 0.08):
        box(bm, (dx, -ap - 0.065, z_base + 0.26), (0.025, 0.02, 0.48), mat="Wood")
    box(bm, (0.1, -ap - 0.08, z_base + 0.25), (0.04, 0.03, 0.04), mat="Metal")
    box(bm, (0, -ap - 0.03, z_base + 0.6), (0.48, 0.12, 0.05), mat="Snow")   # snow on the door frame

    # --- glowing windows
    tz0 = z_top - tiers[-1][2]
    tr0, tr1, th = tiers[-1]
    for deg in (0, 180, -90, 90)[:c["windows"]]:
        a = math.radians(deg)
        zz = tz0 + th * (0.62 if len(tiers) == 1 else 0.5)
        rr = apothem(tr0 + (tr1 - tr0) * (zz - tz0) / th)
        box(bm, (rr * math.cos(a), rr * math.sin(a), zz), (0.08, 0.2, 0.34), rot_z=a, mat="Rim_Dark")
        p2 = ((rr + 0.015) * math.cos(a), (rr + 0.015) * math.sin(a), zz - 0.01)
        box(bm, p2, (0.08, 0.11, 0.24), rot_z=a, mat="Window")

    # --- dark rim with snow and icicles
    R = c["rim_R"]
    prism(bm, tr1 + 0.01, R - 0.02, z_top - 0.14, z_top, "Rim_Dark2")
    prism(bm, R, R, z_top, z_top + c["slab"], "Rim_Dark")
    prism(bm, R + 0.015, R - 0.04, z_top + c["slab"], z_top + c["slab"] + 0.04, "Snow")
    z_plat = z_top + c["slab"] + 0.04
    side = 2 * R * math.sin(math.pi / 8)
    for k in range(8):     # snow drips over the slab edge
        if rng.random() < 0.55:
            a = math.radians(45 * k)
            rr = apothem(R) + 0.012
            box(bm, (rr * math.cos(a), rr * math.sin(a), z_plat - 0.06), (0.04, side * rng.uniform(0.25, 0.55), 0.09),
                rot_z=a, mat="Snow")
    for i in range(c["icicles"]):
        a = 2 * math.pi * i / c["icicles"] + 0.1
        if abs(math.atan2(math.sin(a + math.pi / 2), math.cos(a + math.pi / 2))) < math.radians(22):
            continue   # emblem in front
        rr = apothem(R) - 0.04
        spike(bm, (rr * math.cos(a), rr * math.sin(a), z_top + 0.01), a, math.pi,
              rng.uniform(0.12, 0.3), 0.035, "Ice_Light" if i % 2 else "Ice")
    m = c["merlons"]
    for k in range(m):
        a = math.radians(-90 + 360 / m * k)
        rr = apothem(R) - 0.1
        p = Vector((rr * math.cos(a), rr * math.sin(a), z_plat + c["merlon_h"] / 2))
        box(bm, p, (0.18, side * 0.62, c["merlon_h"]), rot_z=a,
            mat="Rim_Dark" if k % 2 == 0 else "Rim_Dark2", bevel=0.025)
        box(bm, p + Vector((0, 0, c["merlon_h"] / 2 + 0.025)), (0.2, side * 0.66, 0.05), rot_z=a,
            mat="Snow", bevel=0.015)

    # --- snowflake emblems
    em = c["emblem"]
    for deg in (-90, 0, 90, 180)[:em["count"]]:
        a = math.radians(deg)
        rr = apothem(R) + 0.005
        snowflake_emblem(bm, Vector((rr * math.cos(a), rr * math.sin(a), z_top + c["slab"] * 0.3)), a, em)

    # --- pedestal (bearing for the rotating head)
    ped_h = c["merlon_h"] + 0.2          # rotating head must clear the merlons
    prism(bm, 0.3, 0.2, z_plat, z_plat + ped_h, "Rim_Dark2")
    prism(bm, 0.2, 0.2, z_plat + ped_h, z_plat + ped_h + 0.04, "Metal_Dark")
    z_head = z_plat + ped_h + 0.04

    tower = to_object(f"Tower_L{level}", bm, MATS, root)

    # --- ROTATING HEAD (pivot on the vertical axis at z_head)
    hd = c["head"]
    bm = bmesh.new()
    prism(bm, hd["hub"], hd["hub"] * 0.9, 0.0, 0.14, "Metal_Dark")
    prism(bm, hd["hub"] * 0.85, hd["hub"] * 0.6, 0.14, 0.2, "Metal")
    n = hd["spokes"]
    for i in range(n):
        a = 2 * math.pi * i / n
        base = Vector((hd["hub"] * 0.75 * math.cos(a), hd["hub"] * 0.75 * math.sin(a), 0.08))
        tilt = math.radians(76)
        ice_shard(bm, base, a, tilt, hd["spoke_L"], 0.05, "FrostCrystal", segs=4)
        if hd["branches"]:
            p = base + direction(a, tilt) * (hd["spoke_L"] * 0.5)
            for s in (-1, 1):
                ice_shard(bm, p, a + s * math.radians(50), tilt, hd["spoke_L"] * 0.33, 0.03,
                          "FrostCrystal", segs=4)
    if hd["ring"]:
        rr = hd["ring"]
        rside = 2 * rr * math.sin(math.pi / 8) * 1.04
        for k in range(8):
            a = math.radians(45 * k + 22.5)
            box(bm, (rr * math.cos(a), rr * math.sin(a), 0.1), (0.06, rside, 0.06), rot_z=a, mat="Metal")
    mh, mr = hd["main"]
    ice_shard(bm, (0, 0, 0.16), 0, 0, mh, mr, "FrostCrystal")
    for k in range(hd["small"]):
        a = 2 * math.pi * k / hd["small"] + 0.4
        ice_shard(bm, (0.07 * math.cos(a), 0.07 * math.sin(a), 0.16), a, math.radians(rng.uniform(22, 34)),
                  mh * rng.uniform(0.45, 0.65), mr * 0.6, "FrostCrystal", spin=rng.uniform(0, 1))
    to_object(f"Head_L{level}", bm, MATS, root, (0, 0, z_head))

    if c["shards"]:
        bm = bmesh.new()
        for i in range(c["shards"]):
            a = 2 * math.pi * i / c["shards"]
            p = (0.78 * math.cos(a), 0.78 * math.sin(a), 0.35 + 0.08 * math.sin(2 * a))
            ice_shard(bm, p, a, math.radians(12), 0.24, 0.05, "FrostCrystal", segs=5)
        to_object(f"Shards_L{level}", bm, MATS, root, (0, 0, z_head))

    zf = z_head + 0.16 + mh * 0.6
    fp = bpy.data.objects.new(f"FirePoint_L{level}", None)
    fp.empty_display_type = 'SPHERE'
    fp.empty_display_size = 0.15
    scene.collection.objects.link(fp)
    fp.parent = root
    fp.location = (0, 0, zf)

    if not GREYBOX:
        ld = bpy.data.lights.new(f"FrostGlow_L{level}", 'POINT')
        ld.color = hex_lin("#9BE8FF")
        ld.energy = 25 + 20 * level
        ld.shadow_soft_size = 0.2
        lo = bpy.data.objects.new(f"FrostGlow_L{level}", ld)
        lo.location = (x, 0, zf)
        scene.collection.objects.link(lo)

    tris = 0
    for o in root.children:
        if o.type == 'MESH':
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    print(f"[FT] level {level}: height {z_head + 0.16 + mh:.2f}, footprint {2 * c['base'][0][0]:.2f}, tris {tris}")
    return root


roots = [build_tower(lv, (lv - 2) * SPACING) for lv in (1, 2, 3)]

# ---------------------------------------------------------------------------
# Showcase ground (render only)
# ---------------------------------------------------------------------------
GW, GH = 13, 5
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
to_object("Showcase_Ground", bm, g_mats, None)

# ---------------------------------------------------------------------------
# Light, camera, render
# ---------------------------------------------------------------------------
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
cam_d.lens = 40
cam = bpy.data.objects.new("Camera", cam_d)
cam.location = (0, -13.0, 7.6)
cam.rotation_euler = (Vector((0, 0, 1.8)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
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
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, f"FrostTower_{tag}.blend"))

if bpy.app.background:
    scene.render.filepath = os.path.join(OUT_DIR, f"FrostTower_{tag}_levels.png")
    bpy.ops.render.render(write_still=True)
    print(f"[FT] rendered {scene.render.filepath}")

    if not GREYBOX:
        # palette atlas; glowing ice (FrostCrystal) stays a separate material
        pal_names = list(COLORS_FINAL)
        cells, cell_px = 4, 8
        size = cells * cell_px
        img = bpy.data.images.new("FrostTower_Palette", size, size, alpha=False)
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
        img.filepath_raw = os.path.join(OUT_DIR, "FrostTower_Palette.png")
        img.file_format = 'PNG'
        img.save()
        pal = bpy.data.materials.new("FrostTower_Palette")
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
            crystal_faces = []
            for poly in me.polygons:
                is_c = poly.material_index == CRYSTAL_IDX
                crystal_faces.append(is_c)
                for li in poly.loop_indices:
                    uvl.data[li].uv = (0.5, 0.5) if is_c else uv_of[poly.material_index]
            me.materials.clear()
            used_pal = not all(crystal_faces)
            used_c = any(crystal_faces)
            if used_pal:
                me.materials.append(pal)
            if used_c:
                me.materials.append(FROST_MAT)
            for poly, is_c in zip(me.polygons, crystal_faces):
                poly.material_index = (1 if used_pal else 0) if is_c else 0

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
            print(f"[FT] exported {path}")
