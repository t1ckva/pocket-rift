"""
Renders report screenshots from a greybox .blend (Workbench).

  blender -b <file.blend> -P report_greybox.py -- --kind map   --out <dir> --prefix 01_Map
  blender -b <file.blend> -P report_greybox.py -- --kind tower --out <dir> --prefix 02_MageTower
"""
import bpy
import sys
import os
import math
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
opt = {args[i].lstrip("-"): args[i + 1] for i in range(0, len(args), 2)}
OUT, PREFIX, KIND = opt["out"], opt["prefix"], opt["kind"]
os.makedirs(OUT, exist_ok=True)

scene = bpy.context.scene
scene.render.engine = 'BLENDER_WORKBENCH'
sh = scene.display.shading
sh.light = 'STUDIO'
sh.color_type = 'MATERIAL'
sh.show_cavity = True
sh.cavity_type = 'BOTH'
sh.show_shadows = True
sh.show_object_outline = True
sh.object_outline_color = (0.15, 0.15, 0.15)
scene.display.render_aa = '16'


def camera(name, loc, target, lens=35, ortho=None):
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


def shot(cam, name, res=(1920, 1080)):
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.filepath = os.path.join(OUT, f"{PREFIX}_{name}.png")
    bpy.ops.render.render(write_still=True)
    print("[REP]", scene.render.filepath)


def world_bbox(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs if o.type == 'MESH' for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


if KIND == "map":
    z = 0.6   # grass level (board bottom is at 0)
    shot(scene.objects["Camera_Game"], "a_game_view", (1080, 1920))
    shot(scene.objects["Camera_Top"], "b_top_view", (1080, 1920))
    shot(camera("C_Overview", (24, -31, 26), (0, -1.5, z), lens=30), "c_overview")
    shot(camera("C_Bridge", (4.5, -6.5, 5.2), (0, -0.4, z + 0.1), lens=32), "d_river_bridge")
    shot(camera("C_Gate", (9.5, -23.5, 5.0), (4.5, -16.5, z + 0.3), lens=32), "e_border_gate")
    shot(camera("C_Side", (0, -40, 0.9), (0, 0, 0.9), ortho=22), "f_side_elevation", (1920, 600))

else:
    roots = sorted([o for o in scene.objects if o.type == 'EMPTY' and o.parent is None
                    and "_L" in o.name], key=lambda o: o.name)
    all_lo, all_hi = world_bbox([c for r in roots for c in r.children_recursive])
    mid = (all_lo + all_hi) / 2
    shot(camera("C_Lineup", (mid.x, -13.0, 7.4), (mid.x, 0, (all_hi.z) * 0.42), lens=40), "a_all_levels")
    shot(camera("C_LineupFront", (mid.x, -40, all_hi.z / 2), (mid.x, 0, all_hi.z / 2),
                ortho=(all_hi.x - all_lo.x) + 1.5), "b_all_levels_front", (1920, 1080))

    for r in roots:
        lvl = r.name.split("_L")[-1]
        for o in roots:
            hide = o is not r
            o.hide_render = hide
            for ch in o.children_recursive:
                ch.hide_render = hide
        lo, hi = world_bbox(list(r.children_recursive))
        h = hi.z
        cx = r.location.x
        d = max(h, hi.x - lo.x) * 1.55
        cam = camera(f"C_L{lvl}", (cx + d * 0.62, -d * 1.0, h * 0.78 + 1.0), (cx, 0, h * 0.45), lens=40)
        shot(cam, f"c_level{lvl}_perspective", (1080, 1350))
        cam = camera(f"C_L{lvl}_front", (cx, -30, h / 2), (cx, 0, h / 2), ortho=h * 1.15)
        shot(cam, f"d_level{lvl}_front", (1080, 1350))
        cam = camera(f"C_L{lvl}_top", (cx, 0.0001, h + 20), (cx, 0, 0), ortho=(hi.x - lo.x) * 1.25)
        shot(cam, f"e_level{lvl}_top", (1080, 1080))
    for o in roots:
        o.hide_render = False
        for ch in o.children_recursive:
            ch.hide_render = False
