# Генератор королевской башни (в конце дороги, как в Clash Royale) для Blender.
# Запуск:
#   blender -b --factory-startup -P king_tower_generator.py -- --out папка
# Размеры в клетках карты. Ворота смотрят вперёд (-Y), навстречу мобам.
# Части: Tower (сама башня), Crown (корона сверху, крутится), Flag_L / Flag_R (флаги, качаются),
# Gate (точка у ворот, куда заходят мобы).

import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

sys.path.append(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import common
from common import box, prism, cylinder

mode, out_dir = common.read_args()
scene = common.reset_scene()

COLORS = {
    "Stone_Light": "#D2CBBB",
    "Stone_Mid": "#B3AB98",
    "Stone_Dark": "#8E877A",
    "Roof_Blue": "#3C6FD9",
    "Roof_Dark": "#2A4FA8",
    "Gold": "#F2C14E",
    "Gold_Dark": "#C9952E",
    "Wood": "#8A5A33",
    "Door": "#3A2A22",
    "White": "#F4F1E8",
    "Metal_Dark": "#4A4654",
    "Gem_Red": "#E0443A",
}
NAMES = list(COLORS)
materials = common.create_materials(NAMES, COLORS)

root = common.empty_object(scene, "KingTower", None, (0, 0, 0), display='PLAIN_AXES', size=0.3)

# ---------- башня ----------
bm = bmesh.new()
# широкое основание со ступенькой
box(bm, (0, 0, 0.12), (2.5, 2.5, 0.24), mat="Stone_Dark", bevel=0.06)
box(bm, (0, 0, 0.32), (2.3, 2.3, 0.18), mat="Stone_Mid", bevel=0.05)

# стены
box(bm, (0, 0, 1.0), (2.0, 2.0, 1.2), mat="Stone_Light", bevel=0.05)
# камни на стенах: ряды прямоугольников чуть выступают
for row in range(4):
    z = 0.55 + row * 0.28
    shift = 0.18 * (row % 2)
    for i in range(4):
        x = -0.68 + i * 0.45 + shift
        if abs(x) > 0.85:
            continue
        for side in (-1, 1):
            if side == -1 and abs(x) < 0.4 and row < 3:
                continue  # место для ворот
            box(bm, (x, side * 1.005, z), (0.34, 0.03, 0.18), mat="Stone_Mid", bevel=0.01)
            box(bm, (side * 1.005, x, z), (0.03, 0.34, 0.18), mat="Stone_Mid", bevel=0.01)

# угловые столбы
for sx in (-1, 1):
    for sy in (-1, 1):
        box(bm, (sx * 0.98, sy * 0.98, 1.0), (0.34, 0.34, 1.3), mat="Stone_Mid", bevel=0.05)
        box(bm, (sx * 0.98, sy * 0.98, 1.72), (0.44, 0.44, 0.16), mat="Stone_Dark", bevel=0.04)

# ворота спереди: тёмный проём с аркой и деревянная решётка
box(bm, (0, -1.0, 0.72), (0.62, 0.06, 0.62), mat="Door")
cylinder(bm, Matrix.Translation((0, -1.0, 1.03)) @ Matrix.Rotation(math.pi / 2, 4, 'X'), 0.31, 0.31, 0.06, 10, "Door")
for i in range(-2, 3):
    box(bm, (i * 0.11, -1.04, 0.80), (0.035, 0.03, 0.72), mat="Wood")
box(bm, (0, -1.04, 0.82), (0.6, 0.03, 0.035), mat="Wood")
box(bm, (0, -1.04, 0.62), (0.6, 0.03, 0.035), mat="Wood")
# арка из камней
for i in range(7):
    a = math.pi * i / 6
    box(bm, (0.38 * math.cos(a), -1.03, 1.03 + 0.38 * math.sin(a)), (0.14, 0.05, 0.12), rot_z=0.0,
        mat="Stone_Dark", bevel=0.01, extra_rotation=Matrix.Rotation(-a + math.pi / 2, 4, 'Y'))

# верхний карниз и зубцы
box(bm, (0, 0, 1.66), (2.2, 2.2, 0.14), mat="Stone_Dark", bevel=0.04)
for i in range(5):
    t = -0.8 + i * 0.4
    for side in (-1, 1):
        box(bm, (t, side * 1.02, 1.86), (0.22, 0.18, 0.26), mat="Stone_Light", bevel=0.03)
        box(bm, (side * 1.02, t, 1.86), (0.18, 0.22, 0.26), mat="Stone_Light", bevel=0.03)

# синие знамёна по бокам ворот с золотой полосой
for sx in (-1, 1):
    banner = [(-0.17, 0.0), (0.17, 0.0), (0.17, -0.62), (0.0, -0.76), (-0.17, -0.62)]
    common.plate(bm, banner, Matrix.Translation((sx * 0.62, 0, 1.56)), -1.02, -1.05, "Roof_Blue")
    common.plate(bm, [(-0.17, 0.0), (0.17, 0.0), (0.17, -0.06), (-0.17, -0.06)],
                 Matrix.Translation((sx * 0.62, 0, 1.56)), -1.05, -1.06, "Gold")
    # маленькая корона на знамени
    common.plate(bm, [(-0.09, 0.0), (0.09, 0.0), (0.09, 0.1), (0.045, 0.05), (0.0, 0.11), (-0.045, 0.05), (-0.09, 0.1)],
                 Matrix.Translation((sx * 0.62, 0, 1.18)), -1.05, -1.065, "Gold")

# центральная круглая башенка с синей крышей
prism(bm, 0.62, 0.58, 1.73, 2.35, "Stone_Light", segments=10)
prism(bm, 0.68, 0.68, 2.35, 2.45, "Stone_Dark", segments=10)
for i in range(10):
    a = 2 * math.pi * (i + 0.5) / 10
    box(bm, (0.62 * math.cos(a), 0.62 * math.sin(a), 2.55), (0.16, 0.16, 0.2), rot_z=a, mat="Stone_Light", bevel=0.02)
cylinder(bm, Matrix.Translation((0, 0, 2.95)), 0.72, 0.0, 0.95, 10, "Roof_Blue")
cylinder(bm, Matrix.Translation((0, 0, 2.52)), 0.74, 0.70, 0.1, 10, "Roof_Dark")
# окна-бойницы
for i in range(4):
    a = math.pi / 2 * i - math.pi / 2
    box(bm, (0.6 * math.cos(a), 0.6 * math.sin(a), 2.06), (0.1, 0.1, 0.24), rot_z=a, mat="Door")

# флагштоки сзади по углам (сами флаги - отдельные части)
for sx in (-1, 1):
    cylinder(bm, Matrix.Translation((sx * 0.98, 0.98, 2.2)), 0.03, 0.03, 0.85, 6, "Wood")
    common.gem(bm, 0.08, 0.05, sides=6, matrix=Matrix.Translation((sx * 0.98, 0.98, 2.65)), mat="Gold")

common.to_object(scene, "Tower", bm, materials, root)

# ---------- корона над крышей ----------
bm = bmesh.new()
cylinder(bm, Matrix.Identity(4), 0.3, 0.3, 0.16, 10, "Gold")
for i in range(5):
    a = 2 * math.pi * i / 5
    common.spike(bm, (0.27 * math.cos(a), 0.27 * math.sin(a), 0.06), a, math.radians(10), 0.22, 0.08, "Gold", segments=4)
    common.gem(bm, 0.08, 0.05, sides=4, matrix=Matrix.Translation((0.31 * math.cos(a), 0.31 * math.sin(a), 0.0)), mat="Gem_Red")
cylinder(bm, Matrix.Translation((0, 0, -0.09)), 0.32, 0.32, 0.04, 10, "Gold_Dark")
common.to_object(scene, "Crown", bm, materials, root, (0, 0, 3.6))

# ---------- флаги ----------
for sx, name in ((1, "Flag_L"), (-1, "Flag_R")):
    bm = bmesh.new()
    # полотнище от флагштока в сторону, треугольный хвост
    flag = [(0.0, 0.0), (0.42, 0.02), (0.34, -0.12), (0.42, -0.26), (0.0, -0.24)]
    common.plate(bm, flag, Matrix.Rotation(math.pi / 2, 4, 'Z') @ Matrix.Diagonal((1, 1, 1, 1)), 0.012, -0.012, "Roof_Blue",
                 scale_x=1.0, scale_z=1.0)
    common.plate(bm, [(0.0, 0.0), (0.42, 0.02), (0.41, -0.03), (0.0, -0.05)], Matrix.Rotation(math.pi / 2, 4, 'Z'), 0.016, -0.016, "Gold")
    common.to_object(scene, name, bm, materials, root, (sx * 0.98, 0.98, 2.6))

# точка у ворот, куда заходят мобы
common.empty_object(scene, "Gate", root, (0, -1.1, 0.0), size=0.2)

print("треугольников", common.triangle_count(root))

common.showcase_ground(scene, 6, 6, False)
common.setup_world_and_sun(scene)
scene.camera = common.add_camera(scene, (3.2, -6.4, 4.2), (0, 0, 1.4), 38)
common.setup_render(scene, False, 1600, 1200)
common.save_and_render(scene, out_dir, "KingTower_Final")

palette, uv_by_index = common.make_palette("KingTower_Palette", NAMES, COLORS, out_dir)
for obj in root.children:
    if obj.type == 'MESH':
        common.apply_palette(obj, palette, uv_by_index)
common.export_fbx(scene, root, out_dir)
