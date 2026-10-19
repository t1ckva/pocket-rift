"""
Tower Defense map generator (Clash Royale-like, low poly) for Blender 5.x

Run from command line:
  blender -b --factory-startup -P td_map_generator.py -- --mode greybox --out <folder>
  blender -b --factory-startup -P td_map_generator.py -- --mode final   --out <folder>

Or open in Blender > Scripting > Run Script (MODE below is used then).

Units: 1 Blender unit = 1 tile. X = width, Y = length (enemies go from +Y to -Y), Z = up.
"""

import bpy
import bmesh
import math
import random
import sys
import os
import json
from mathutils import Vector, Matrix

# ---------------------------------------------------------------------------
# PARAMETERS (change freely)
# ---------------------------------------------------------------------------
MODE = "final"            # "greybox" or "final" (when run from the Scripting tab)
OUT_DIR = None            # None -> next to the .blend / current dir

MAP_W, MAP_H = 18, 32     # tiles (like Clash Royale arena: 18 x 32)
GROUND_DEPTH = 0.6

# River: angular polyline across the middle (x, y). Ends must be horizontal.
RIVER_PTS = [(-9.0, 0.5), (-5.0, 0.5), (-3.2, -0.5), (2.2, -0.5), (4.0, 0.4), (9.0, 0.4)]
RIVER_W = 2.2
RIVER_BED_Z = -0.4
WATER_Z = -0.12

# Path: control points of a smooth curve, from spawn (top) to base (bottom).
# The straight part at x = 0 crosses the river on the bridge.
PATH_PTS = [
    (-5.5, 17.0), (-5.5, 12.5), (-3.5, 10.0), (3.0, 9.6), (5.9, 8.3),
    (5.6, 6.3), (1.6, 5.0), (0.0, 3.4), (0.0, 1.4), (0.0, -0.5), (0.0, -2.4), (0.0, -4.0),
    (-1.6, -5.6), (-5.6, -6.6), (-5.0, -9.8), (0.0, -10.6), (4.8, -11.8),
    (5.5, -14.0), (5.5, -17.0),
]   # first/last points go through the gates in the border wall
PATH_W = 1.7
PATH_EDGE = 0.14          # darker sand border width
PATH_Z = 0.025            # path top height above grass
PATH_STEP = 0.45          # curve resolution (bigger = more low-poly)

BRIDGE_X = 0.0
BRIDGE_Y = (-2.3, 1.3)    # bridge span along Y
BRIDGE_W = 1.9
PATH_CLIP_Y = (-1.9, 0.9) # path is hidden under the bridge in this range

BORDER_W = 1.0            # stone wall around the map (outside the 18 x 32 field)
BORDER_H = (0.42, 0.6)    # random wall block height range
GATE_W = PATH_W + 0.7     # opening in the wall for the path

SEED = 7

# MR: the whole map hangs under one root "TD_Map" whose pivot is the BOTTOM CENTER of the board,
# so placing the root on a detected table/floor point puts the board right on the surface.
BASE_LIFT = GROUND_DEPTH

# Colors (sRGB hex)
COLORS_FINAL = {
    "Grass_Light": "#97D14F",
    "Grass_Dark":  "#80BF42",
    "Dirt":        "#8A5A33",
    "RiverBed":    "#2F7FA6",
    "Water":       "#4CBDEB",
    "Sand":        "#EDCD88",
    "Sand_Edge":   "#D3AD66",
    "Wood_Light":  "#B5793F",
    "Wood_Dark":   "#7E5129",
    "Stone_Light": "#BDB8AC",
    "Stone_Dark":  "#918C81",
    "Wall_Light":  "#BDB6A6",
    "Wall_Dark":   "#9E9788",
    "Wall_Cap":    "#C9C1AE",
    "Wall_Base":   "#7D776C",
}
COLORS_GREY = {
    "Wall_Light":  "#B8B8B8",
    "Wall_Dark":   "#A8A8A8",
    "Wall_Cap":    "#C8C8C8",
    "Wall_Base":   "#8A8A8A",
    "Grass_Light": "#B4B4B4",
    "Grass_Dark":  "#A6A6A6",
    "Dirt":        "#8C8C8C",
    "RiverBed":    "#7A7A7A",
    "Water":       "#8F8F8F",
    "Sand":        "#CDCDCD",
    "Sand_Edge":   "#BEBEBE",
    "Wood_Light":  "#999999",
    "Wood_Dark":   "#858585",
    "Stone_Light": "#C0C0C0",
    "Stone_Dark":  "#A0A0A0",
}

# ---------------------------------------------------------------------------
# CLI args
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


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------
def hex_lin(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def make_mat(name, rough=0.9):
    colors = COLORS_GREY if GREYBOX else COLORS_FINAL
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    col = hex_lin(colors[name])
    nt = m.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is None:
        bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
        out = next((n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'), None) \
            or nt.nodes.new('ShaderNodeOutputMaterial')
        nt.links.new(bsdf.outputs[0], out.inputs[0])
    bsdf.inputs["Base Color"].default_value = (*col, 1)
    bsdf.inputs["Roughness"].default_value = rough
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.25
    m.diffuse_color = (*col, 1)
    m.roughness = rough
    return m


def get_collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def bm_to_object(name, bm, mats, collection):
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    obj = bpy.data.objects.new(name, me)
    collection.objects.link(obj)
    return obj


def add_box(bm, center, size, rot_z=0.0, mat_index=0, bevel=0.0):
    mtx = (Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, 'Z')
           @ Matrix.Diagonal((size[0], size[1], size[2], 1)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mtx)
    for f in {f for v in res['verts'] for f in v.link_faces}:
        f.material_index = mat_index
    if bevel > 0:
        edges = list({e for v in res['verts'] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=list(res['verts']) + edges, offset=bevel, segments=1,
                        affect='EDGES', profile=0.5, material=mat_index)


def dist_point_seg(p, a, b):
    ab = b - a
    t = 0.0 if ab.length_squared == 0 else max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (a + ab * t - p).length


def dist_polyline(p, pts):
    return min(dist_point_seg(p, pts[i], pts[i + 1]) for i in range(len(pts) - 1))


def miter_offsets(pts, half_w):
    """Left/right offset lines of a polyline with mitered corners."""
    left, right = [], []
    n = len(pts)
    for i in range(n):
        if i == 0:
            d = (pts[1] - pts[0]).normalized()
            nrm = Vector((-d.y, d.x))
            ln = half_w
        elif i == n - 1:
            d = (pts[-1] - pts[-2]).normalized()
            nrm = Vector((-d.y, d.x))
            ln = half_w
        else:
            d1 = (pts[i] - pts[i - 1]).normalized()
            d2 = (pts[i + 1] - pts[i]).normalized()
            n1 = Vector((-d1.y, d1.x))
            n2 = Vector((-d2.y, d2.x))
            nrm = (n1 + n2).normalized()
            ln = half_w / max(0.2, nrm.dot(n1))
        left.append(pts[i] + nrm * ln)
        right.append(pts[i] - nrm * ln)
    return left, right


def catmull_rom(pts, step):
    p = [pts[0] * 2 - pts[1]] + list(pts) + [pts[-1] * 2 - pts[-2]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        steps = max(2, math.ceil((p2 - p1).length / step))
        for s in range(steps):
            t = s / steps
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t
                              + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(p[-2].copy())
    return out


# ---------------------------------------------------------------------------
# Scene reset
# ---------------------------------------------------------------------------
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

M = {n: make_mat(n) for n in COLORS_FINAL}
M["Water"].roughness = 0.3
M["Water"].node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.25 \
    if "Principled BSDF" in M["Water"].node_tree.nodes else 0.25

col_ground = get_collection("Ground")
col_river = get_collection("River")
col_path = get_collection("Path")
col_bridge = get_collection("Bridge")
col_markers = get_collection("Markers")

HW, HH = MAP_W / 2, MAP_H / 2
river_pts = [Vector(p) for p in RIVER_PTS]
path_ctrl = [Vector(p) for p in PATH_PTS]

# ---------------------------------------------------------------------------
# 1. Ground (checker tiles + dirt sides)
# ---------------------------------------------------------------------------
bm = bmesh.new()
vs = [[bm.verts.new((-HW + i, -HH + j, 0.0)) for j in range(MAP_H + 1)] for i in range(MAP_W + 1)]
for i in range(MAP_W):
    for j in range(MAP_H):
        f = bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]))
        f.material_index = (i + j) % 2
boundary = [e for e in bm.edges if e.is_boundary]
ext = bmesh.ops.extrude_edge_only(bm, edges=boundary)
for g in ext['geom']:
    if isinstance(g, bmesh.types.BMVert):
        g.co.z = -GROUND_DEPTH
    elif isinstance(g, bmesh.types.BMFace):
        g.material_index = 2
res = bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
for f in res['faces']:
    f.material_index = 2
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
ground_mats = [M["Grass_Light"], M["Grass_Dark"], M["Dirt"], M["RiverBed"]]
ground = bm_to_object("Ground", bm, ground_mats, col_ground)

# ---------------------------------------------------------------------------
# 2. River (boolean cut + water surface)
# ---------------------------------------------------------------------------
def river_strip(pts, half_w, x_ext):
    pts = [p.copy() for p in pts]
    pts[0].x, pts[-1].x = -x_ext, x_ext
    return miter_offsets(pts, half_w)


L, R = river_strip(river_pts, RIVER_W / 2, HW + 1.0)
bm = bmesh.new()
tL = [bm.verts.new((p.x, p.y, 0.5)) for p in L]
tR = [bm.verts.new((p.x, p.y, 0.5)) for p in R]
bL = [bm.verts.new((p.x, p.y, RIVER_BED_Z)) for p in L]
bR = [bm.verts.new((p.x, p.y, RIVER_BED_Z)) for p in R]
for i in range(len(L) - 1):
    bm.faces.new((tL[i], tR[i], tR[i + 1], tL[i + 1])).material_index = 2
    bm.faces.new((bL[i], bL[i + 1], bR[i + 1], bR[i])).material_index = 3
    bm.faces.new((bL[i], tL[i], tL[i + 1], bL[i + 1])).material_index = 2
    bm.faces.new((bR[i], bR[i + 1], tR[i + 1], tR[i])).material_index = 2
bm.faces.new((bL[0], bR[0], tR[0], tL[0])).material_index = 2
bm.faces.new((bL[-1], tL[-1], tR[-1], bR[-1])).material_index = 2
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
cutter = bm_to_object("RiverCutter", bm, ground_mats, col_river)

mod = ground.modifiers.new("RiverCut", 'BOOLEAN')
mod.operation = 'DIFFERENCE'
mod.object = cutter
mod.solver = 'EXACT'
try:
    mod.material_mode = 'INDEX'
except Exception:
    pass
dg = bpy.context.evaluated_depsgraph_get()
new_me = bpy.data.meshes.new_from_object(ground.evaluated_get(dg))
old_me = ground.data
ground.modifiers.clear()
ground.data = new_me
new_me.name = "Ground"
bpy.data.meshes.remove(old_me)
if len(new_me.materials) == 0:
    for m in ground_mats:
        new_me.materials.append(m)
bpy.data.objects.remove(cutter)

# water surface
L, R = river_strip(river_pts, RIVER_W / 2, HW)
bm = bmesh.new()
wl = [bm.verts.new((p.x, p.y, WATER_Z)) for p in L]
wr = [bm.verts.new((p.x, p.y, WATER_Z)) for p in R]
for i in range(len(L) - 1):
    bm.faces.new((wl[i], wr[i], wr[i + 1], wl[i + 1]))
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
water = bm_to_object("Water", bm, [M["Water"]], col_river)
for f in water.data.polygons:
    if f.normal.z < 0:
        water.data.flip_normals()
        break

# ---------------------------------------------------------------------------
# 3. Path (sand ribbon with darker border)
# ---------------------------------------------------------------------------
samples = catmull_rom(path_ctrl, PATH_STEP)


def under_bridge(p):
    return abs(p.x - BRIDGE_X) < 0.6 and PATH_CLIP_Y[0] < p.y < PATH_CLIP_Y[1]


# split into visible runs
runs, cur = [], []
for idx, p in enumerate(samples):
    if under_bridge(p):
        if cur:
            runs.append(cur)
        cur = []
    else:
        cur.append(idx)
if cur:
    runs.append(cur)

hwp = PATH_W / 2
offsets = [-hwp, -hwp + PATH_EDGE, hwp - PATH_EDGE, hwp]
strip_mats = [1, 0, 1]   # edge, center, edge
bm = bmesh.new()
for run in runs:
    top_rows, bot_rows = [], []
    for idx in run:
        a = samples[max(0, idx - 1)]
        b = samples[min(len(samples) - 1, idx + 1)]
        d = (b - a).normalized()
        nrm = Vector((-d.y, d.x))
        p = samples[idx]
        top_rows.append([bm.verts.new((p.x + nrm.x * o, p.y + nrm.y * o, PATH_Z)) for o in offsets])
        bot_rows.append([bm.verts.new((p.x + nrm.x * o, p.y + nrm.y * o, -0.02)) for o in (offsets[0], offsets[-1])])
    for k in range(len(run) - 1):
        t0, t1 = top_rows[k], top_rows[k + 1]
        for c in range(3):
            bm.faces.new((t0[c], t1[c], t1[c + 1], t0[c + 1])).material_index = strip_mats[c]
        b0, b1 = bot_rows[k], bot_rows[k + 1]
        bm.faces.new((b0[0], t0[0], t1[0], b1[0])).material_index = 1
        bm.faces.new((b0[1], b1[1], t1[3], t0[3])).material_index = 1
    for k in (0, len(run) - 1):
        t, b = top_rows[k], bot_rows[k]
        bm.faces.new((b[0], b[1], t[3], t[2], t[1], t[0])).material_index = 1
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
for f in bm.faces:   # make sure top faces look up
    pass
path_obj = bm_to_object("Path", bm, [M["Sand"], M["Sand_Edge"]], col_path)
# top faces must face up
me = path_obj.data
if sum(p.normal.z for p in me.polygons) < 0:
    me.flip_normals()

# ---------------------------------------------------------------------------
# 4. Bridge (low-poly wooden planks)
# ---------------------------------------------------------------------------
bm = bmesh.new()
y0, y1 = BRIDGE_Y
length = y1 - y0
n_planks = round(length / 0.36)
pd = length / n_planks
for k in range(n_planks):
    yc = y0 + pd * (k + 0.5)
    add_box(bm, (BRIDGE_X + rng.uniform(-0.04, 0.04), yc, 0.115 + rng.uniform(-0.01, 0.01)),
            (BRIDGE_W + 0.2, pd - 0.05, 0.09), rot_z=math.radians(rng.uniform(-2.5, 2.5)),
            mat_index=0)
for sx in (-1, 1):
    # stringers under planks
    add_box(bm, (BRIDGE_X + sx * 0.7, (y0 + y1) / 2, 0.0), (0.2, length + 0.4, 0.15), mat_index=1)
    # posts + rail
    rail_x = BRIDGE_X + sx * (BRIDGE_W / 2 + 0.05)
    for py in (y0 + 0.2, (y0 + y1) / 2, y1 - 0.2):
        add_box(bm, (rail_x, py, 0.36), (0.16, 0.16, 0.5), mat_index=1)
    add_box(bm, (rail_x, (y0 + y1) / 2, 0.55), (0.1, length - 0.3, 0.1), mat_index=0)
bridge = bm_to_object("Bridge", bm, [M["Wood_Light"], M["Wood_Dark"]], col_bridge)

# ---------------------------------------------------------------------------
# 4b. Border: stone wall around the field with corner towers and two gates
# ---------------------------------------------------------------------------
col_border = get_collection("Border")
OHW, OHH = HW + BORDER_W, HH + BORDER_W
BW = BORDER_W
gate_top_x, gate_bot_x = PATH_PTS[0][0], PATH_PTS[-1][0]
PILLAR = 0.8
bm = bmesh.new()

# base ledge under the wall (also the floor inside the gates)
LEDGE = 0.12
for cx, cy, sx, sy in (
        (0, HH + BW / 2 + LEDGE / 2, 2 * OHW + 2 * LEDGE, BW + LEDGE),
        (0, -HH - BW / 2 - LEDGE / 2, 2 * OHW + 2 * LEDGE, BW + LEDGE),
        (HW + BW / 2 + LEDGE / 2, 0, BW + LEDGE, 2 * HH),
        (-HW - BW / 2 - LEDGE / 2, 0, BW + LEDGE, 2 * HH)):
    add_box(bm, (cx, cy, -GROUND_DEPTH / 2 - 0.0001), (sx, sy, GROUND_DEPTH), mat_index=3)


def wall_run(a, b, fixed, along_x):
    """Fill [a, b] along one side with irregular low-poly stone blocks."""
    length = b - a
    if length < 0.3:
        return
    n = max(1, round(length / 1.25))
    seg = length / n
    for k in range(n):
        c = a + seg * (k + 0.5)
        h = rng.uniform(*BORDER_H)
        depth = BW * rng.uniform(0.84, 0.94)
        size = (seg - 0.07, depth, h) if along_x else (depth, seg - 0.07, h)
        center = (c, fixed, h / 2 - 0.05) if along_x else (fixed, c, h / 2 - 0.05)
        add_box(bm, center, size, rot_z=math.radians(rng.uniform(-1.5, 1.5)),
                mat_index=rng.choice((0, 0, 1)), bevel=0.05)


def gate_gaps(gx):
    g0, g1 = gx - GATE_W / 2 - PILLAR, gx + GATE_W / 2 + PILLAR
    return [(-HW, g0), (g1, HW)]


# top & bottom walls (with gates), left & right walls
for a, b in gate_gaps(gate_top_x):
    wall_run(a, b, HH + BW / 2, True)
for a, b in gate_gaps(gate_bot_x):
    wall_run(a, b, -HH - BW / 2, True)
for sx in (-1, 1):
    wall_run(-HH, HH, sx * (HW + BW / 2), False)

# corner towers
for sx in (-1, 1):
    for sy in (-1, 1):
        cx, cy = sx * (HW + BW / 2), sy * (HH + BW / 2)
        add_box(bm, (cx, cy, 0.42), (BW + 0.25, BW + 0.25, 0.95), mat_index=1, bevel=0.06)
        add_box(bm, (cx, cy, 0.95), (BW + 0.45, BW + 0.45, 0.16), mat_index=2, bevel=0.04)

# gate pillars
for gx, sy in ((gate_top_x, 1), (gate_bot_x, -1)):
    for side in (-1, 1):
        px = gx + side * (GATE_W / 2 + PILLAR / 2)
        py = sy * (HH + BW / 2)
        add_box(bm, (px, py, 0.45), (PILLAR, BW + 0.15, 1.0), mat_index=1, bevel=0.06)
        add_box(bm, (px, py, 1.0), (PILLAR + 0.2, BW + 0.35, 0.14), mat_index=2, bevel=0.04)

border = bm_to_object("Border", bm, [M["Wall_Light"], M["Wall_Dark"], M["Wall_Cap"], M["Wall_Base"]],
                      col_border)

# ---------------------------------------------------------------------------
# 5. Markers: spawn / base empties + path waypoint curve
# ---------------------------------------------------------------------------
for name, p in (("Spawn", samples[0]), ("Base", samples[-1])):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'CONE' if name == "Spawn" else 'CUBE'
    e.empty_display_size = 0.6
    e.location = (p.x, p.y, 0.5)
    col_markers.objects.link(e)

cu = bpy.data.curves.new("Path_Waypoints", 'CURVE')
cu.dimensions = '3D'
spl = cu.splines.new('POLY')
spl.points.add(len(samples) - 1)
waypoints = []
for i, p in enumerate(samples):
    z = 0.16 if under_bridge(p) else PATH_Z
    spl.points[i].co = (p.x, p.y, z + 0.05, 1)
    waypoints.append([round(p.x, 3), round(p.y, 3), round(z, 3)])
col_markers.objects.link(bpy.data.objects.new("Path_Waypoints", cu))

# Waypoint empties (exported to FBX -> GameObjects in Unity, axis conversion handled by Unity)
wp_root = bpy.data.objects.new("Waypoints", None)
wp_root.empty_display_size = 0.3
col_markers.objects.link(wp_root)
wp_idx = list(range(0, len(samples), 2))
if wp_idx[-1] != len(samples) - 1:
    wp_idx.append(len(samples) - 1)
for n, i in enumerate(wp_idx):
    p = samples[i]
    e = bpy.data.objects.new(f"WP_{n:03d}", None)
    e.empty_display_type = 'SPHERE'
    e.empty_display_size = 0.12
    e.location = (p.x, p.y, (0.16 if under_bridge(p) else PATH_Z))
    e.parent = wp_root
    col_markers.objects.link(e)

# ---------------------------------------------------------------------------
# 6. Details: flattened pebbles (final only)
# ---------------------------------------------------------------------------
path_poly = samples


def pebble_ok(p, r, on_path, placed):
    if abs(p.x) > HW - 0.35 or abs(p.y) > HH - 0.35:
        return False
    if dist_polyline(p, river_pts) < RIVER_W / 2 + 0.3 + r:
        return False
    if abs(p.x - BRIDGE_X) < BRIDGE_W / 2 + 0.5 and BRIDGE_Y[0] - 0.4 < p.y < BRIDGE_Y[1] + 0.4:
        return False
    d = dist_polyline(p, path_poly)
    if on_path:
        if d > hwp - PATH_EDGE - r - 0.05:
            return False
    elif d < hwp + r + 0.08:
        return False
    for q, qr in placed:
        if (q - p).length < qr + r + 0.06:
            return False
    return True


def add_pebble(bm, p, z, r, flat, mat_index):
    mtx = (Matrix.Translation((p.x, p.y, z)) @ Matrix.Rotation(rng.uniform(0, math.tau), 4, 'Z')
           @ Matrix.Diagonal((r * rng.uniform(0.9, 1.3), r * rng.uniform(0.65, 1.0), r * flat, 1)))
    res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0, matrix=Matrix.Identity(4))
    for v in res['verts']:
        v.co += Vector((rng.uniform(-0.18, 0.18), rng.uniform(-0.18, 0.18), rng.uniform(-0.1, 0.1)))
        if v.co.z < 0:
            v.co.z *= 0.25
        v.co = mtx @ v.co
    for f in {f for v in res['verts'] for f in v.link_faces}:
        f.material_index = mat_index


n_pebbles = 0
if not GREYBOX:
    col_details = get_collection("Details")
    bm = bmesh.new()
    placed = []

    def try_place(p, r, on_path, flat=None):
        global n_pebbles
        if not pebble_ok(p, r, on_path, placed):
            return False
        placed.append((p, r))
        add_pebble(bm, p, PATH_Z if on_path else 0.0, r,
                   flat if flat else rng.uniform(0.3, 0.5), rng.randint(0, 1))
        n_pebbles += 1
        return True

    # a) clusters along the path edges
    for _ in range(70):
        idx = rng.randrange(1, len(samples) - 1)
        a, b = samples[idx - 1], samples[idx + 1]
        d = (b - a).normalized()
        nrm = Vector((-d.y, d.x)) * rng.choice((-1, 1))
        base = samples[idx] + nrm * (hwp + rng.uniform(0.2, 0.55))
        for _k in range(rng.randint(1, 3)):
            off = Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3)))
            try_place(base + off, rng.uniform(0.08, 0.2), False)
    # b) along river banks
    for _ in range(40):
        i = rng.randrange(len(river_pts) - 1)
        t = rng.random()
        c = river_pts[i].lerp(river_pts[i + 1], t)
        side = rng.choice((-1, 1))
        try_place(c + Vector((0, side * (RIVER_W / 2 + rng.uniform(0.45, 0.9)))), rng.uniform(0.09, 0.22), False)
    # c) scattered on grass
    for _ in range(120):
        p = Vector((rng.uniform(-HW, HW), rng.uniform(-HH, HH)))
        try_place(p, rng.uniform(0.07, 0.16), False)
    # d) tiny flat stones on the sand
    for _ in range(80):
        idx = rng.randrange(len(samples))
        a = samples[max(0, idx - 1)]
        b = samples[min(len(samples) - 1, idx + 1)]
        d = (b - a).normalized()
        p = samples[idx] + Vector((-d.y, d.x)) * rng.uniform(-0.5, 0.5)
        try_place(p, rng.uniform(0.05, 0.1), True, flat=rng.uniform(0.25, 0.35))
    bm_to_object("Pebbles", bm, [M["Stone_Light"], M["Stone_Dark"]], col_details)

# ---------------------------------------------------------------------------
# 6b. Root object for MR placement (pivot = bottom center of the board)
# ---------------------------------------------------------------------------
root = bpy.data.objects.new("TD_Map", None)
root.empty_display_type = 'ARROWS'
scene.collection.objects.link(root)
for o in list(scene.objects):
    if o is not root and o.parent is None and o.type in {'MESH', 'EMPTY', 'CURVE'}:
        o.parent = root
        o.location.z += BASE_LIFT   # board bottom sits at the root pivot (z = 0)

# ---------------------------------------------------------------------------
# 7. Validation printout
# ---------------------------------------------------------------------------
min_d = min(dist_polyline(p, river_pts) for p in samples
            if not (abs(p.x - BRIDGE_X) < 1.0 and -3.5 < p.y < 2.5))
print(f"[TD] path samples: {len(samples)}, min path-river distance (off bridge): {min_d:.2f} "
      f"(must be > {RIVER_W / 2 + hwp:.2f})")
print(f"[TD] ground faces: {len(ground.data.polygons)}, materials: {[m.name for m in ground.data.materials]}")
print(f"[TD] pebbles: {n_pebbles}")
tri_total = 0
for o in scene.objects:
    if o.type == 'MESH':
        o.data.calc_loop_triangles()
        tri_total += len(o.data.loop_triangles)
        print(f"[TD]   {o.name:<10} tris: {len(o.data.loop_triangles)}")
print(f"[TD] triangles total: {tri_total}")

# ---------------------------------------------------------------------------
# 8. Light, world, cameras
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

sun_data = bpy.data.lights.new("Sun", 'SUN')
sun_data.energy = 3.2
sun_data.angle = math.radians(8)
sun = bpy.data.objects.new("Sun", sun_data)
sun.rotation_euler = (math.radians(42), math.radians(-18), math.radians(25))
scene.collection.objects.link(sun)


def make_camera(name, loc, target, lens=None, ortho=None):
    cd = bpy.data.cameras.new(name)
    if ortho:
        cd.type = 'ORTHO'
        cd.ortho_scale = ortho
    else:
        cd.lens = lens
    cd.clip_end = 500
    cam = bpy.data.objects.new(name, cd)
    cam.location = loc
    cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(cam)
    return cam


cam_game = make_camera("Camera_Game", (0, -20.5, 39.1), (0, -0.8, BASE_LIFT), lens=36)
cam_top = make_camera("Camera_Top", (0, 0, 40), (0, 0.0001, 0), ortho=37.5)
scene.camera = cam_game

scene.render.resolution_x = 1080
scene.render.resolution_y = 1920
scene.render.resolution_percentage = 100
scene.view_settings.view_transform = 'Standard'

if GREYBOX:
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    sh.show_shadows = True
    sh.show_object_outline = False
    scene.display.render_aa = '16'
else:
    scene.render.engine = 'BLENDER_EEVEE'
    try:
        scene.eevee.taa_render_samples = 48
    except Exception:
        pass

# ---------------------------------------------------------------------------
# 9. Save, render, export
# ---------------------------------------------------------------------------
tag = "Greybox" if GREYBOX else "Final"
blend_path = os.path.join(OUT_DIR, f"TD_Map_{tag}.blend")
bpy.context.preferences.filepaths.save_version = 0   # no .blend1 backups
bpy.ops.wm.save_as_mainfile(filepath=blend_path)
print(f"[TD] saved {blend_path}")

if bpy.app.background:
    for cam, suffix in ((cam_game, "game_view"), (cam_top, "top_view")):
        scene.camera = cam
        scene.render.filepath = os.path.join(OUT_DIR, f"TD_Map_{tag}_{suffix}.png")
        bpy.ops.render.render(write_still=True)
        print(f"[TD] rendered {scene.render.filepath}")
    scene.camera = cam_game

    if not GREYBOX:
        # --- Palette atlas: all board colors in one 32x32 texture -> one material (Quest-friendly).
        # Water keeps its own material so a water shader can be applied in Unity.
        pal_names = [n for n in COLORS_FINAL if n != "Water"]
        cells = 4
        cell_px = 8
        size = cells * cell_px
        img = bpy.data.images.new("TD_Palette", size, size, alpha=False)
        px = [0.0] * (size * size * 4)
        uv_of = {}
        for k, name in enumerate(pal_names):
            cx, cy = k % cells, k // cells
            h = COLORS_FINAL[name].lstrip("#")
            rgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]   # sRGB, as stored in PNG
            for yy in range(cy * cell_px, (cy + 1) * cell_px):
                for xx in range(cx * cell_px, (cx + 1) * cell_px):
                    o4 = (yy * size + xx) * 4
                    px[o4:o4 + 4] = [*rgb, 1.0]
            uv_of[name] = ((cx + 0.5) / cells, (cy + 0.5) / cells)
        img.pixels = px
        img.filepath_raw = os.path.join(OUT_DIR, "TD_Palette.png")
        img.file_format = 'PNG'
        img.save()

        pal_mat = bpy.data.materials.new("TD_Palette")
        try:
            pal_mat.use_nodes = True
        except Exception:
            pass
        nt = pal_mat.node_tree
        bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs["Roughness"].default_value = 0.9
        tex = nt.nodes.new('ShaderNodeTexImage')
        tex.image = img
        tex.interpolation = 'Closest'
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])

        for o in scene.objects:
            if o.type != 'MESH' or o.name == "Water":
                continue
            me = o.data
            names = [m.name for m in me.materials]
            uvl = me.uv_layers.new(name="UVMap")
            for poly in me.polygons:
                uv = uv_of[names[poly.material_index]]
                for li in poly.loop_indices:
                    uvl.data[li].uv = uv
            me.materials.clear()
            me.materials.append(pal_mat)

        for o in scene.objects:
            o.select_set(o.type == 'MESH')
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT_DIR, "TD_Map_Final.glb"),
                                  export_format='GLB', use_selection=True)
        # Unity: Y-up, 1 unit = 1 m, transforms baked (no -90 X rotation, scale 1)
        for o in scene.objects:
            o.select_set(o.type in {'MESH', 'EMPTY'})
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT_DIR, "TD_Map_Final.fbx"),
                                 use_selection=True, object_types={'MESH', 'EMPTY'},
                                 apply_scale_options='FBX_SCALE_UNITS', apply_unit_scale=True,
                                 axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                                 mesh_smooth_type='FACE', add_leaf_bones=False,
                                 path_mode='COPY', embed_textures=True)
        with open(os.path.join(OUT_DIR, "path_waypoints.json"), "w") as fh:
            json.dump({"units": "1 = 1 tile, Blender coords (Z up), relative to TD_Map root (board bottom)",
                       "waypoints": [[x, y, round(z + BASE_LIFT, 3)] for x, y, z in waypoints]},
                      fh, indent=1)
        print("[TD] exported glb/fbx/waypoints")
