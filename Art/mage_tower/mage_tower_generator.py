"""
Mage Tower (3 upgrade levels) generator - low poly, Clash Royale-like, for Blender 5.x

  blender -b --factory-startup -P mage_tower_generator.py -- --mode greybox --out <folder>
  blender -b --factory-startup -P mage_tower_generator.py -- --mode final   --out <folder>

Units: 1 = 1 map tile (same as TD map). Pivot of every tower = bottom center (for MR / map placement).
Hierarchy per level:  MageTower_L# (root) -> Tower_L# (static mesh), Crystal_L# (spin/bob),
                      [Shards_L3 (orbit)], FirePoint_L# (projectile spawn)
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
SEED = 3

COLORS_FINAL = {
    "Stone_Light": "#C9C2B2",
    "Stone_Mid":   "#ADA593",
    "Stone_Base":  "#8E877A",
    "Rim_Dark":    "#34313B",
    "Rim_Dark2":   "#4A4654",
    "Wood":        "#9A6234",
    "Wood_Dark":   "#6B4223",
    "Metal":       "#B8C0C8",
    "Metal_Dark":  "#6E7680",
    "Gold":        "#F2C14E",
    "Shield_Blue": "#3C6FD9",
    "Window":      "#8A45E0",
}
CRYSTAL_COLOR = "#C45CFF"
COLORS_GREY = {
    "Stone_Light": "#B8B8B8", "Stone_Mid": "#A8A8A8", "Stone_Base": "#959595",
    "Rim_Dark": "#6E6E6E", "Rim_Dark2": "#7A7A7A", "Wood": "#9C9C9C", "Wood_Dark": "#858585",
    "Metal": "#C2C2C2", "Metal_Dark": "#8C8C8C", "Gold": "#CFCFCF", "Shield_Blue": "#A0A0A0",
    "Window": "#7F7F7F",
}

LEVELS = {
    1: dict(base=[(0.85, 0.28)], buttress=0, body=[(0.60, 0.52, 1.15)], band="Wood",
            rim_R=0.68, slab=0.14, merlon_h=0.18, merlons=4,
            crystal=(0.50, 0.16), prongs=None,
            shield=dict(face="Wood", rim="Metal_Dark", emblem=None, w=0.36, h=0.44, count=1),
            spikes=dict(n=6, mat="Wood", r=0.05, L=0.32),
            shards=0, gold_caps=False, windows=2, bricks=5),
    2: dict(base=[(0.95, 0.32)], buttress=0.6, body=[(0.66, 0.56, 1.65)], band="Rim_Dark",
            rim_R=0.76, slab=0.16, merlon_h=0.22, merlons=8,
            crystal=(0.70, 0.21), prongs=("Metal", 0.28),
            shield=dict(face="Shield_Blue", rim="Metal", emblem="Metal", w=0.44, h=0.54, count=1),
            spikes=dict(n=8, mat="Metal", r=0.055, L=0.38),
            shards=0, gold_caps=False, windows=3, bricks=8),
    3: dict(base=[(1.05, 0.24), (0.92, 0.20)], buttress=0.85, body=[(0.72, 0.64, 1.20), (0.60, 0.54, 0.95)],
            band="Gold",
            rim_R=0.84, slab=0.18, merlon_h=0.26, merlons=8,
            crystal=(0.95, 0.27), prongs=("Gold", 0.45),
            shield=dict(face="Shield_Blue", rim="Gold", emblem="Gold", w=0.50, h=0.62, count=4),
            spikes=dict(n=12, mat="Metal", r=0.06, L=0.42),
            shards=3, gold_caps=True, windows=4, bricks=10),
}
SPACING = 3.4   # distance between towers in the showcase scene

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
MATS = [make_mat(n, COLORS[n]) for n in MAT_ORDER]
CRYSTAL_MAT = make_mat("Crystal", "#D8D8D8" if GREYBOX else CRYSTAL_COLOR, rough=0.15,
                       emission=0.0 if GREYBOX else 1.2)


# ---------------------------------------------------------------------------
# Geometry helpers
# ---------------------------------------------------------------------------
def set_mat(verts, name):
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = MI[name]


def apothem(r, segs=8):
    return r * math.cos(math.pi / segs)


def prism(bm, r0, r1, z0, z1, mat, segs=8, center=(0, 0)):
    """Octagonal frustum, flat face towards -Y (front)."""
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


def spike(bm, base, angle, tilt, length, radius, mat, segs=4):
    """Cone from `base`, pointing outward along `angle`, tilted `tilt` rad from vertical."""
    mtx = (Matrix.Translation(base) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
           @ Matrix.Translation((0, 0, length / 2)) @ Matrix.Rotation(math.pi / 4, 4, 'Z'))
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                                radius1=radius, radius2=0.0, depth=length, matrix=mtx)
    verts = [v for v in res['verts'] if v.is_valid]
    bmesh.ops.remove_doubles(bm, verts=verts, dist=1e-5)
    set_mat([v for v in verts if v.is_valid], mat)


def plate(bm, pts, mtx, sx, sz, y_back, y_front, mat):
    """Flat polygon (x, z) extruded along local Y (front = -Y)."""
    back = [bm.verts.new(mtx @ Vector((x * sx, y_back, z * sz))) for x, z in pts]
    front = [bm.verts.new(mtx @ Vector((x * sx, y_front, z * sz))) for x, z in pts]
    n = len(pts)
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for i in range(n):
        bm.faces.new((front[i], back[i], back[(i + 1) % n], front[(i + 1) % n]))
    set_mat(front + back, mat)


SHIELD_PTS = [(-1, 1), (1, 1), (1, 0.15), (0.6, -0.55), (0, -1), (-0.6, -0.55), (-1, 0.15)]
DIAMOND_PTS = [(0, 1), (0.5, 0), (0, -1), (-0.5, 0)]


def shield(bm, pos, face_angle, cfg):
    """Shield whose front looks along face_angle (rad, world XY)."""
    mtx = Matrix.Translation(pos) @ Matrix.Rotation(face_angle + math.pi / 2, 4, 'Z')
    w, h = cfg["w"] / 2, cfg["h"] / 2
    plate(bm, SHIELD_PTS, mtx, w, h, 0.0, -0.05, cfg["rim"])
    plate(bm, SHIELD_PTS, mtx, w * 0.8, h * 0.82, -0.01, -0.075, cfg["face"])
    if cfg["emblem"]:
        plate(bm, DIAMOND_PTS, mtx @ Matrix.Translation((0, 0, h * 0.12)),
              w * 0.32, h * 0.42, -0.06, -0.1, cfg["emblem"])
        box(bm, mtx @ Vector((0, -0.08, h * 0.12)), (w * 1.1, 0.03, 0.035), mat=cfg["emblem"])


def gem(bm, h, r, sides=6, mtx=Matrix.Identity(4)):
    """Low-poly crystal: apex - ring A - ring B - apex."""
    top = bm.verts.new(mtx @ Vector((0, 0, h * 0.5)))
    bot = bm.verts.new(mtx @ Vector((0, 0, -h * 0.5)))
    ra = [bm.verts.new(mtx @ Vector((r * 0.78 * math.cos(2 * math.pi * i / sides),
                                     r * 0.78 * math.sin(2 * math.pi * i / sides), h * 0.2)))
          for i in range(sides)]
    rb = [bm.verts.new(mtx @ Vector((r * math.cos(2 * math.pi * i / sides),
                                     r * math.sin(2 * math.pi * i / sides), -h * 0.05)))
          for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ra[i], ra[j], top))
        bm.faces.new((ra[i], rb[i], rb[j], ra[j]))
        bm.faces.new((rb[j], rb[i], bot))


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
    root = bpy.data.objects.new(f"MageTower_L{level}", None)
    root.empty_display_type = 'ARROWS'
    root.location = (x, 0, 0)
    scene.collection.objects.link(root)
    bm = bmesh.new()

    # --- support / base with spikes
    z = 0.0
    for k, (r, h) in enumerate(c["base"]):
        prism(bm, r, r * 0.94, z, z + h, "Stone_Base")
        if k == 0:
            sp = c["spikes"]
            butt_angles = [math.radians(45 + 90 * i) for i in range(4)] if c["buttress"] else []
            for i in range(sp["n"]):
                a = 2 * math.pi * i / sp["n"] + math.pi / sp["n"]
                if any(abs(math.atan2(math.sin(a - b), math.cos(a - b))) < math.radians(12) for b in butt_angles):
                    continue
                ap = apothem(r) * 0.93
                spike(bm, (ap * math.cos(a), ap * math.sin(a), h * 0.55), a, math.radians(68),
                      sp["L"], sp["r"], sp["mat"])
        z += h
    z_base = z

    # --- buttresses (L2, L3) with spikes
    body_r0 = c["body"][0][0]
    if c["buttress"]:
        bh = c["buttress"]
        for i in range(4):
            a = math.radians(45 + 90 * i)
            rc = body_r0 + 0.1
            pos = Vector((rc * math.cos(a), rc * math.sin(a), z_base + bh / 2))
            box(bm, pos, (0.34, 0.26, bh), rot_z=a, mat="Stone_Mid", bevel=0.03)
            pos2 = Vector(((rc - 0.04) * math.cos(a), (rc - 0.04) * math.sin(a), z_base + bh + 0.08))
            box(bm, pos2, (0.26, 0.22, 0.16), rot_z=a, mat="Gold" if c["gold_caps"] else "Stone_Mid",
                bevel=0.02)
            tip = Vector(((rc + 0.15) * math.cos(a), (rc + 0.15) * math.sin(a), z_base + bh * 0.62))
            spike(bm, tip, a, math.radians(80), 0.34, 0.055, "Metal_Dark")

    # --- body tiers
    z = z_base
    tiers = c["body"]
    for t, (r0, r1, h) in enumerate(tiers):
        prism(bm, r0, r1, z, z + h, "Stone_Light")
        # protruding stone bricks
        for _ in range(c["bricks"] // len(tiers)):
            face = rng.randrange(8)
            a = math.radians(45 * face)
            if face == 6 and t == 0:     # keep the door area clean
                continue
            zz = z + rng.uniform(0.2, h - 0.15)
            rr = apothem(r0 + (r1 - r0) * (zz - z) / h)
            lat = rng.uniform(-0.12, 0.12)
            p = Vector((rr * math.cos(a) - lat * math.sin(a), rr * math.sin(a) + lat * math.cos(a), zz))
            box(bm, p, (0.07, 0.24, 0.12), rot_z=a, mat="Stone_Mid")
        # band at the middle of a tier (single tier) or between tiers
        if len(tiers) == 1:
            zb = z + h * 0.5
            rb = r0 + (r1 - r0) * 0.5 + 0.035
            prism(bm, rb, rb, zb - 0.045, zb + 0.045, c["band"])
        elif t < len(tiers) - 1:
            prism(bm, r1 + 0.06, r1 + 0.06, z + h - 0.1, z + h, c["band"])
        z += h
    z_top = z

    # --- door (front, -Y)
    r0 = tiers[0][0]
    ap = apothem(r0)
    box(bm, (0, -ap + 0.01, z_base + 0.29), (0.44, 0.08, 0.58), mat="Rim_Dark", bevel=0.02)
    box(bm, (0, -ap - 0.02, z_base + 0.26), (0.32, 0.08, 0.5), mat="Wood_Dark")
    for dx in (-0.08, 0.08):
        box(bm, (dx, -ap - 0.065, z_base + 0.26), (0.025, 0.02, 0.48), mat="Wood")
    box(bm, (0.1, -ap - 0.08, z_base + 0.25), (0.04, 0.03, 0.04), mat="Metal")

    # --- windows (glowing slits) on the top tier
    tz0 = z_top - tiers[-1][2]
    tr0, tr1, th = tiers[-1]
    for k, deg in enumerate((0, 180, -90, 90)[:c["windows"]]):
        a = math.radians(deg)
        zz = tz0 + th * (0.62 if len(tiers) == 1 else 0.5)
        rr = apothem(tr0 + (tr1 - tr0) * (zz - tz0) / th)
        p = Vector((rr * math.cos(a), rr * math.sin(a), zz))
        box(bm, p, (0.08, 0.2, 0.34), rot_z=a, mat="Rim_Dark")
        p2 = Vector(((rr + 0.015) * math.cos(a), (rr + 0.015) * math.sin(a), zz - 0.01))
        box(bm, p2, (0.08, 0.11, 0.24), rot_z=a, mat="Window")

    # --- dark stone rim on top (corbel + slab + merlons)
    R = c["rim_R"]
    rtop = tiers[-1][1]
    prism(bm, rtop + 0.01, R - 0.02, z_top - 0.14, z_top, "Rim_Dark2")
    prism(bm, R, R, z_top, z_top + c["slab"], "Rim_Dark")
    z_plat = z_top + c["slab"]
    side = 2 * R * math.sin(math.pi / 8)
    m = c["merlons"]
    for k in range(m):
        a = math.radians(-90 + 360 / m * k)
        rr = apothem(R) - 0.1
        p = Vector((rr * math.cos(a), rr * math.sin(a), z_plat + c["merlon_h"] / 2))
        box(bm, p, (0.18, side * 0.62, c["merlon_h"]), rot_z=a,
            mat="Rim_Dark" if k % 2 == 0 else "Rim_Dark2", bevel=0.025)
        if c["gold_caps"]:
            p2 = p + Vector((0, 0, c["merlon_h"] / 2 + 0.025))
            box(bm, p2, (0.22, side * 0.68, 0.05), rot_z=a, mat="Gold")

    # --- shields on the rim
    sc = c["shield"]
    for k, deg in enumerate((-90, 0, 90, 180)[:sc["count"]]):
        a = math.radians(deg)
        rr = apothem(R) + 0.005
        shield(bm, Vector((rr * math.cos(a), rr * math.sin(a), z_top + c["slab"] * 0.35)), a, sc)

    # --- crystal pedestal (+ prongs)
    ped_h = c["merlon_h"] + 0.06          # crystal must rise above the merlons
    prism(bm, 0.3, 0.2, z_plat, z_plat + ped_h, "Rim_Dark2")
    z_ped = z_plat + ped_h
    if c["prongs"]:
        pm, pl = c["prongs"]
        for i in range(4):
            a = math.radians(45 + 90 * i)
            p = Vector((0.17 * math.cos(a), 0.17 * math.sin(a), z_ped - 0.02))
            spike(bm, p, a, math.radians(-14), pl, 0.045, pm)

    tower = to_object(f"Tower_L{level}", bm, MATS, root)

    # --- crystal (separate object, pivot at its center)
    ch, cr = c["crystal"]
    zc = z_ped + 0.18 + ch / 2
    bm = bmesh.new()
    gem(bm, ch, cr)
    crystal = to_object(f"Crystal_L{level}", bm, [CRYSTAL_MAT], root, (0, 0, zc))
    crystal.rotation_euler.z = math.radians(15)

    if c["shards"]:
        bm = bmesh.new()
        for i in range(c["shards"]):
            a = 2 * math.pi * i / c["shards"]
            mtx = (Matrix.Translation((0.55 * math.cos(a), 0.55 * math.sin(a), 0.08 * math.sin(3 * a)))
                   @ Matrix.Rotation(a, 4, 'Z') @ Matrix.Rotation(math.radians(20), 4, 'X'))
            gem(bm, 0.28, 0.075, sides=5, mtx=mtx)
        to_object(f"Shards_L{level}", bm, [CRYSTAL_MAT], root, (0, 0, zc))

    fp = bpy.data.objects.new(f"FirePoint_L{level}", None)
    fp.empty_display_type = 'SPHERE'
    fp.empty_display_size = 0.15
    scene.collection.objects.link(fp)
    fp.parent = root
    fp.location = (0, 0, zc)

    if not GREYBOX:
        ld = bpy.data.lights.new(f"CrystalGlow_L{level}", 'POINT')
        ld.color = hex_lin("#D58BFF")
        ld.energy = 25 + 20 * level
        ld.shadow_soft_size = 0.2
        lo = bpy.data.objects.new(f"CrystalGlow_L{level}", ld)
        lo.location = (x, 0, zc)
        scene.collection.objects.link(lo)

    tower.data.calc_loop_triangles()
    tris = len(tower.data.loop_triangles)
    for o in root.children:
        if o.type == 'MESH' and o is not tower:
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    print(f"[MT] level {level}: height {zc + ch / 2:.2f}, footprint {2 * c['base'][0][0]:.2f}, tris {tris}")
    return root


roots = [build_tower(lv, (lv - 2) * SPACING) for lv in (1, 2, 3)]

# ---------------------------------------------------------------------------
# Showcase ground (render only, not exported)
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
showcase = to_object("Showcase_Ground", bm, g_mats, None)

# ---------------------------------------------------------------------------
# Light, camera, render settings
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
cam_d.lens = 42
cam = bpy.data.objects.new("Camera", cam_d)
cam.location = (0, -12.5, 7.4)
cam.rotation_euler = (Vector((0, 0, 1.75)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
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

# ---------------------------------------------------------------------------
# Save, render, export
# ---------------------------------------------------------------------------
tag = "Greybox" if GREYBOX else "Final"
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, f"MageTower_{tag}.blend"))

if bpy.app.background:
    scene.render.filepath = os.path.join(OUT_DIR, f"MageTower_{tag}_levels.png")
    bpy.ops.render.render(write_still=True)
    print(f"[MT] rendered {scene.render.filepath}")

    if not GREYBOX:
        # palette atlas (same approach as the map): one material for the tower, Crystal stays separate
        cells, cell_px = 4, 8
        size = cells * cell_px
        img = bpy.data.images.new("Tower_Palette", size, size, alpha=False)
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
        img.filepath_raw = os.path.join(OUT_DIR, "Tower_Palette.png")
        img.file_format = 'PNG'
        img.save()
        pal = bpy.data.materials.new("Tower_Palette")
        try:
            pal.use_nodes = True
        except Exception:
            pass
        bsdf = next(n for n in pal.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Roughness"].default_value = 0.85
        tex = pal.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image = img
        tex.interpolation = 'Closest'
        pal.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

        for o in scene.objects:
            if o.type == 'MESH' and o.name.startswith("Tower_L"):
                me = o.data
                uvl = me.uv_layers.new(name="UVMap")
                for poly in me.polygons:
                    for li in poly.loop_indices:
                        uvl.data[li].uv = uv_of[poly.material_index]
                me.materials.clear()
                me.materials.append(pal)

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
            print(f"[MT] exported {path}")
