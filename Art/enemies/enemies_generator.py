# Генератор мобов для Blender: гоблин, орк, скелет-рыцарь, дракончик, огр.
# Запуск:
#   blender -b --factory-startup -P enemies_generator.py -- --out папка
#   Добавьте --rounded-fbx-only для экспорта скруглённых орка и огра.
# Размеры в клетках карты (1 = 1 клетка). Моб смотрит вперёд (-Y), ноги стоят на нуле.
# Каждая часть - отдельный объект с центром в суставе, чтобы её можно было качать кодом:
#   Goblin_Body, Goblin_Head, Goblin_Arm_L ... (у дракончика ещё _Wing_L, _Wing_R, _Tail).

import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

sys.path.append(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import common

mode, out_dir = common.read_args()
scene = common.reset_scene()
rounded_fbx_only = "--rounded-fbx-only" in sys.argv
round_edges = False


# ---------- простые формы ----------

def box(bm, center, size, rot_z=0.0, mat="Stone_Light", bevel=0.0, extra_rotation=None):
    segments = 1
    if round_edges:
        shortest = min(size)
        bevel = min(max(bevel * 1.18, shortest * 0.19), shortest * 0.34)
        segments = 3 if shortest >= 0.065 else 2
    common.box(bm, center, size, rot_z=rot_z, mat=mat, bevel=bevel,
               extra_rotation=extra_rotation, bevel_segments=segments)


def blob(bm, center, radii, mat, segments=8, rings=6):
    # гранёный шар (сплюснутый по радиусам)
    matrix = Matrix.Translation(center) @ Matrix.Diagonal((radii[0], radii[1], radii[2], 1))
    if round_edges:
        segments, rings = max(segments, 10), max(rings, 8 if min(radii) >= 0.075 else 6)
    result = bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=1.0, matrix=matrix)
    common.set_material(result['verts'], mat)


def turn_to(direction):
    # поворот, который ставит ось Z вдоль направления
    return Vector(direction).to_track_quat('Z', 'Y').to_matrix().to_4x4()


def bar(bm, a, b, width, depth, mat):
    # брусок от точки a до точки b (рука, нога, рукоять)
    a = Vector(a)
    b = Vector(b)
    box(bm, (a + b) / 2, (width, depth, (b - a).length), mat=mat, extra_rotation=turn_to(b - a))


def cone(bm, base, tip, radius, mat, segments=4):
    # конус от основания к острию (уши, рога, клыки, нос)
    base = Vector(base)
    tip = Vector(tip)
    matrix = Matrix.Translation((base + tip) / 2) @ turn_to(tip - base)
    common.cylinder(bm, matrix, radius, 0.0, (tip - base).length, max(segments, 8) if round_edges else segments, mat)


def tube(bm, a, b, r_a, r_b, mat, segments=6):
    # цилиндр/усечённый конус от a к b (дубина, хвост)
    a = Vector(a)
    b = Vector(b)
    matrix = Matrix.Translation((a + b) / 2) @ turn_to(b - a)
    common.cylinder(bm, matrix, r_a, r_b, (b - a).length, max(segments, 10) if round_edges else segments, mat)


def flat(bm, points, y, thickness, mat):
    # плоская фигура в плоскости XZ (лицом вперёд, -Y)
    common.plate(bm, points, Matrix.Identity(4), y + thickness / 2, y - thickness / 2, mat)


def wing_shape(bm, side, mat_bone, mat_skin):
    # крыло дракончика: кости-пальцы и перепонка между ними (в плоскости XY, лежит)
    s = side
    tips = [(0.42 * s, 0.10), (0.38 * s, 0.24), (0.24 * s, 0.32)]
    points = [(0.0, -0.06), (0.30 * s, -0.02), tips[0], (0.30 * s, 0.13), tips[1], (0.20 * s, 0.20), tips[2], (0.0, 0.12)]
    if s < 0:
        points.reverse()
    # перепонка - тонкая пластина, лежит горизонтально
    verts_top = []
    verts_bottom = []
    for x, y in points:
        verts_top.append(bm.verts.new((x, y, 0.012)))
        verts_bottom.append(bm.verts.new((x, y, -0.012)))
    bm.faces.new(verts_top)
    bm.faces.new(list(reversed(verts_bottom)))
    count = len(points)
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((verts_top[i], verts_bottom[i], verts_bottom[j], verts_top[j]))
    common.set_material(verts_top + verts_bottom, mat_skin)
    # кость по переднему краю и пальцы
    bar(bm, (0, -0.05, 0), (0.30 * s, -0.02, 0), 0.04, 0.04, mat_bone)
    for tip in tips:
        bar(bm, (0.30 * s, -0.02, 0), (tip[0], tip[1], 0), 0.025, 0.025, mat_bone)


# ---------- щит скелета ----------

def clip(points, axis, value, keep_less):
    # обрезка многоугольника по прямой x=value или z=value
    result = []
    count = len(points)
    for i in range(count):
        a = points[i]
        b = points[(i + 1) % count]
        a_in = (a[axis] <= value) == keep_less
        b_in = (b[axis] <= value) == keep_less
        if a_in:
            result.append(a)
        if a_in != b_in:
            t = (value - a[axis]) / (b[axis] - a[axis])
            result.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return result


def shield(bm, center_y):
    # треугольный щит со скруглёнными боками (низ - дуги), 4 квадрата и объёмный металлический край
    w = 0.17
    top = 0.17
    bottom = -0.22
    outline = [(-w, top), (w, top)]
    # правый бок дугой вниз к острию
    for i in range(1, 7):
        t = i / 7
        outline.append((w * math.cos(t * math.pi / 2) ** 0.8, top - (top - bottom) * math.sin(t * math.pi / 2)))
    outline.append((0.0, bottom))
    for i in range(6, 0, -1):
        t = i / 7
        outline.append((-w * math.cos(t * math.pi / 2) ** 0.8, top - (top - bottom) * math.sin(t * math.pi / 2)))

    # основа щита (металл, чуть больше) и четыре цветных квадрата спереди
    flat(bm, outline, center_y, 0.03, "Metal_Dark")
    middle_z = 0.0
    quarters = [
        (True, False, "Shield_Blue"),    # левый верх
        (False, False, "Shield_White"),  # правый верх
        (True, True, "Shield_White"),    # левый низ
        (False, True, "Shield_Blue"),    # правый низ
    ]
    for left, lower, mat in quarters:
        part = clip(outline, 0, 0.0, left)
        part = clip(part, 1, middle_z, lower)
        # чуть отступаем от краёв, чтобы между квадратами был виден металл
        shrunk = []
        cx = sum(p[0] for p in part) / len(part)
        cz = sum(p[1] for p in part) / len(part)
        for x, z in part:
            shrunk.append((cx + (x - cx) * 0.86, cz + (z - cz) * 0.86))
        flat(bm, shrunk, center_y - 0.02, 0.01, mat)

    # объёмный край: брусок на каждой стороне контура
    count = len(outline)
    for i in range(count):
        a = outline[i]
        b = outline[(i + 1) % count]
        bar(bm, (a[0], center_y - 0.02, a[1]), (b[0], center_y - 0.02, b[1]), 0.035, 0.045, "Metal")
    # крест из металла между квадратами
    bar(bm, (0, center_y - 0.025, top), (0, center_y - 0.025, bottom + 0.02), 0.022, 0.03, "Metal")
    bar(bm, (-w, center_y - 0.025, middle_z), (w, center_y - 0.025, middle_z), 0.022, 0.03, "Metal")
    blob(bm, (0, center_y - 0.04, middle_z), (0.035, 0.02, 0.035), "Metal", 6, 4)


# ---------- сборка моба по частям ----------

def make_part(name, root, pivot, materials, build):
    # имя части с именем моба (Goblin_Leg_L), чтобы у разных мобов не было одинаковых имён
    bm = bmesh.new()
    build(bm)
    return common.to_object(scene, root.name + "_" + name, bm, materials, root, pivot)


def eyes(bm, x, y, z, size, white="Eye_White", pupil="Eye_Dark"):
    for s in (-1, 1):
        box(bm, (s * x, y, z), (size, 0.02, size * 1.1), mat=white)
        box(bm, (s * x, y - 0.012, z - size * 0.1), (size * 0.5, 0.015, size * 0.6), mat=pupil)


def build_goblin(root):
    m = MATS

    def leg(s):
        def build(bm):
            bar(bm, (0, 0, 0), (0, 0, -0.13), 0.07, 0.075, "Skin_Dark")
            box(bm, (0, -0.025, -0.145), (0.09, 0.13, 0.045), mat="Leather_Dark", bevel=0.01)
        return build

    def body(bm):
        blob(bm, (0, 0, 0.10), (0.12, 0.10, 0.11), "Tunic")
        box(bm, (0, 0, 0.03), (0.24, 0.21, 0.045), mat="Leather_Dark")
        box(bm, (0, -0.105, 0.03), (0.05, 0.02, 0.04), mat="Gold")
        # жилетка спереди светлее
        box(bm, (0, -0.085, 0.12), (0.10, 0.03, 0.10), mat="Tunic_Light", bevel=0.01)

    def head(bm):
        blob(bm, (0, 0, 0.11), (0.15, 0.13, 0.12), "Skin")
        # длинные острые уши
        for s in (-1, 1):
            cone(bm, (s * 0.12, 0.01, 0.13), (s * 0.30, 0.04, 0.21), 0.05, "Skin")
            cone(bm, (s * 0.13, -0.005, 0.13), (s * 0.26, 0.025, 0.19), 0.025, "Skin_Dark")
        # большой нос
        cone(bm, (0, -0.11, 0.10), (0, -0.20, 0.07), 0.04, "Skin_Dark")
        eyes(bm, 0.055, -0.122, 0.15, 0.05)
        # хитрая улыбка
        box(bm, (0, -0.118, 0.045), (0.11, 0.02, 0.018), mat="Eye_Dark")
        box(bm, (0.035, -0.122, 0.052), (0.02, 0.015, 0.02), mat="Eye_White")

    def arm(s, dagger):
        def build(bm):
            bar(bm, (0, 0, 0), (0, -0.02, -0.12), 0.06, 0.06, "Skin")
            blob(bm, (0, -0.025, -0.14), (0.04, 0.04, 0.04), "Skin_Dark", 6, 4)
            if dagger:
                box(bm, (0, -0.06, -0.14), (0.03, 0.04, 0.03), mat="Leather_Dark")
                bar(bm, (0, -0.08, -0.14), (0, -0.20, -0.10), 0.018, 0.04, "Metal")
        return build

    make_part("Leg_L", root, (0.06, 0, 0.17), m, leg(1))
    make_part("Leg_R", root, (-0.06, 0, 0.17), m, leg(-1))
    make_part("Body", root, (0, 0, 0.17), m, body)
    make_part("Head", root, (0, 0, 0.30), m, head)
    make_part("Arm_L", root, (0.135, 0, 0.27), m, arm(1, False))
    make_part("Arm_R", root, (-0.135, 0, 0.27), m, arm(-1, True))


def build_orc(root):
    m = MATS

    def leg(s):
        def build(bm):
            bar(bm, (0, 0, 0), (0, 0, -0.17), 0.10, 0.10, "Pants")
            box(bm, (0, -0.03, -0.19), (0.12, 0.17, 0.06), mat="Leather_Dark", bevel=0.012)
        return build

    def body(bm):
        blob(bm, (0, 0, 0.15), (0.18, 0.14, 0.16), "Skin")
        # грудь темнее и ремень через плечо
        box(bm, (0, -0.11, 0.18), (0.20, 0.04, 0.12), mat="Skin_Dark", bevel=0.02)
        bar(bm, (-0.15, -0.135, 0.06), (0.14, -0.135, 0.28), 0.05, 0.02, "Leather")
        box(bm, (0, 0, 0.03), (0.33, 0.27, 0.07), mat="Leather_Dark")
        box(bm, (0, -0.14, 0.03), (0.07, 0.02, 0.06), mat="Metal")

    def head(bm):
        blob(bm, (0, 0, 0.11), (0.14, 0.13, 0.12), "Skin")
        # тяжёлая челюсть и клыки
        box(bm, (0, -0.06, 0.03), (0.20, 0.13, 0.08), mat="Skin", bevel=0.02)
        for s in (-1, 1):
            cone(bm, (s * 0.06, -0.12, 0.05), (s * 0.075, -0.13, 0.13), 0.022, "Tusk")
        # брови и злые глаза
        box(bm, (0, -0.12, 0.16), (0.20, 0.03, 0.03), mat="Hair", extra_rotation=None)
        eyes(bm, 0.05, -0.127, 0.125, 0.045, white="Eye_Yellow")
        box(bm, (0, -0.135, 0.09), (0.05, 0.03, 0.04), mat="Skin_Dark")
        # хвост волос на макушке
        blob(bm, (0, 0.02, 0.23), (0.05, 0.05, 0.04), "Hair", 6, 4)
        cone(bm, (0, 0.04, 0.25), (0, 0.12, 0.34), 0.04, "Hair")
        for s in (-1, 1):
            cone(bm, (s * 0.13, 0, 0.12), (s * 0.20, 0.03, 0.17), 0.03, "Skin_Dark")

    def arm(s, axe):
        def build(bm):
            if s > 0:
                # наплечник
                blob(bm, (0, 0, 0.0), (0.09, 0.09, 0.07), "Metal", 6, 4)
                cone(bm, (0.03, 0, 0.05), (0.06, 0, 0.13), 0.025, "Metal_Dark")
            bar(bm, (0, 0, 0), (0, -0.02, -0.17), 0.085, 0.085, "Skin")
            box(bm, (0, -0.02, -0.12), (0.095, 0.095, 0.05), mat="Leather_Dark")
            blob(bm, (0, -0.03, -0.20), (0.055, 0.055, 0.055), "Skin_Dark", 6, 4)
            if axe:
                bar(bm, (0, -0.03, -0.32), (0, -0.03, 0.06), 0.035, 0.035, "Wood")
                # лезвие топора
                blade = [(0.0, -0.02), (0.0, 0.09), (0.11, 0.13), (0.13, 0.035), (0.11, -0.06)]
                common.plate(bm, blade, Matrix.Translation((0, -0.03, 0.0)) @ Matrix.Rotation(-math.pi / 2, 4, 'Z'),
                             0.012, -0.012, "Metal", scale_x=1.0, scale_z=1.0)
        return build

    make_part("Leg_L", root, (0.09, 0, 0.22), m, leg(1))
    make_part("Leg_R", root, (-0.09, 0, 0.22), m, leg(-1))
    make_part("Body", root, (0, 0, 0.22), m, body)
    make_part("Head", root, (0, 0, 0.47), m, head)
    make_part("Arm_L", root, (0.20, 0, 0.42), m, arm(1, False))
    make_part("Arm_R", root, (-0.20, 0, 0.42), m, arm(-1, True))


def build_skeleton(root):
    m = MATS

    def leg(s):
        def build(bm):
            # железный набедренник, кость голени, коричневая сандалия с ремешками
            box(bm, (0, 0, -0.05), (0.10, 0.10, 0.10), mat="Metal", bevel=0.015)
            bar(bm, (0, 0, -0.09), (0, 0, -0.19), 0.035, 0.035, "Bone")
            blob(bm, (0, 0, -0.10), (0.03, 0.03, 0.025), "Bone", 6, 4)
            box(bm, (0, -0.03, -0.205), (0.08, 0.15, 0.025), mat="Sandal", bevel=0.006)
            box(bm, (0, -0.06, -0.19), (0.085, 0.025, 0.02), mat="Sandal_Dark")
            box(bm, (0, 0.0, -0.17), (0.05, 0.05, 0.02), mat="Sandal_Dark")
        return build

    def body(bm):
        # кираса с синими вставками
        box(bm, (0, 0, 0.15), (0.26, 0.19, 0.24), mat="Metal", bevel=0.04)
        box(bm, (0, -0.097, 0.15), (0.07, 0.02, 0.2), mat="Shield_Blue")
        for s in (-1, 1):
            box(bm, (s * 0.09, -0.093, 0.20), (0.05, 0.02, 0.06), mat="Shield_Blue")
        box(bm, (0, 0, 0.025), (0.28, 0.21, 0.05), mat="Metal_Dark", bevel=0.01)
        # пластины юбки
        for i in range(-2, 3):
            box(bm, (i * 0.055, -0.09, -0.02), (0.05, 0.03, 0.07), mat="Metal_Dark", bevel=0.005)

    def head(bm):
        # череп внутри шлема
        blob(bm, (0, -0.01, 0.10), (0.10, 0.10, 0.10), "Bone")
        box(bm, (0, -0.06, 0.035), (0.11, 0.06, 0.04), mat="Bone", bevel=0.01)
        for s in (-1, 1):
            box(bm, (s * 0.04, -0.105, 0.105), (0.045, 0.02, 0.045), mat="Eye_Dark")
            box(bm, (s * 0.04, -0.115, 0.105), (0.018, 0.01, 0.018), mat="Eye_Glow")
        for i in range(-2, 3):
            box(bm, (i * 0.02, -0.092, 0.035), (0.012, 0.012, 0.02), mat="Eye_Dark")
        # шлем: купол сзади и сверху, по бокам щёчки
        blob(bm, (0, 0.04, 0.13), (0.13, 0.12, 0.12), "Metal", 8, 5)
        for s in (-1, 1):
            box(bm, (s * 0.11, -0.02, 0.08), (0.04, 0.13, 0.12), mat="Metal", bevel=0.01)
        # поднятое забрало на лбу
        box(bm, (0, -0.10, 0.215), (0.21, 0.05, 0.07), mat="Metal_Dark", bevel=0.012,
            extra_rotation=Matrix.Rotation(math.radians(-25), 4, 'X'))
        for s in (-1, 1):
            blob(bm, (s * 0.12, -0.04, 0.13), (0.02, 0.02, 0.02), "Gold", 6, 4)
        # синий гребень спереди назад
        crest = [(-0.11, 0.0), (-0.08, 0.10), (0.02, 0.14), (0.12, 0.10), (0.15, -0.02)]
        common.plate(bm, crest, Matrix.Translation((0, 0.0, 0.24)) @ Matrix.Rotation(math.pi / 2, 4, 'Z'),
                     0.025, -0.025, "Crest")

    def arm(s, sword):
        def build(bm):
            blob(bm, (0, 0, 0), (0.075, 0.075, 0.06), "Metal", 6, 4)
            bar(bm, (0, 0, -0.02), (0, -0.02, -0.17), 0.035, 0.035, "Bone")
            box(bm, (0, -0.015, -0.12), (0.065, 0.065, 0.06), mat="Metal_Dark", bevel=0.01)
            blob(bm, (0, -0.025, -0.19), (0.035, 0.035, 0.035), "Bone", 6, 4)
            if sword:
                box(bm, (0, -0.03, -0.19), (0.03, 0.04, 0.05), mat="Sandal_Dark")
                box(bm, (0, -0.06, -0.19), (0.10, 0.02, 0.025), mat="Gold")
                bar(bm, (0, -0.07, -0.19), (0, -0.30, -0.12), 0.02, 0.05, "Metal")
            else:
                # щит на левой руке
                with_shield = Matrix.Translation((0.03, -0.09, -0.12))
                shield_bm_offset(bm, with_shield)
        return build

    make_part("Leg_L", root, (0.07, 0, 0.23), m, leg(1))
    make_part("Leg_R", root, (-0.07, 0, 0.23), m, leg(-1))
    make_part("Body", root, (0, 0, 0.23), m, body)
    make_part("Head", root, (0, 0, 0.48), m, head)
    make_part("Arm_L", root, (0.17, 0, 0.42), m, arm(1, False))
    make_part("Arm_R", root, (-0.17, 0, 0.42), m, arm(-1, True))


def shield_bm_offset(bm, matrix):
    # щит строим отдельно и переносим на руку
    temp = bmesh.new()
    shield(temp, 0.0)
    bmesh.ops.transform(temp, matrix=matrix, verts=temp.verts[:])
    mesh = bpy.data.meshes.new("temp_shield")
    temp.to_mesh(mesh)
    temp.free()
    bm.from_mesh(mesh)
    bpy.data.meshes.remove(mesh)


def build_dragon(root):
    m = MATS

    def body(bm):
        blob(bm, (0, 0, 0), (0.17, 0.21, 0.15), "Scale")
        # светлое брюшко полосками
        for i in range(3):
            box(bm, (0, -0.10 + i * 0.08, -0.12 + i * 0.01), (0.16 - i * 0.02, 0.07, 0.05), mat="Belly", bevel=0.012)
        box(bm, (0, -0.15, -0.02), (0.14, 0.06, 0.12), mat="Belly", bevel=0.015)
        # гребень на спине
        for i in range(3):
            cone(bm, (0, -0.06 + i * 0.09, 0.13 - i * 0.01), (0, -0.04 + i * 0.09, 0.20 - i * 0.015), 0.03, "Horn")
        # короткие лапки
        for s in (-1, 1):
            bar(bm, (s * 0.08, -0.08, -0.10), (s * 0.09, -0.10, -0.20), 0.05, 0.05, "Scale_Dark")
            bar(bm, (s * 0.08, 0.10, -0.10), (s * 0.09, 0.08, -0.20), 0.055, 0.055, "Scale_Dark")
            box(bm, (s * 0.09, -0.12, -0.21), (0.06, 0.06, 0.03), mat="Horn")
            box(bm, (s * 0.09, 0.06, -0.21), (0.06, 0.06, 0.03), mat="Horn")

    def head(bm):
        blob(bm, (0, -0.06, 0.04), (0.14, 0.14, 0.12), "Scale")
        # морда
        box(bm, (0, -0.19, 0.0), (0.16, 0.12, 0.09), mat="Scale", bevel=0.03)
        box(bm, (0, -0.21, -0.04), (0.14, 0.09, 0.03), mat="Belly", bevel=0.01)
        for s in (-1, 1):
            box(bm, (s * 0.04, -0.255, 0.03), (0.02, 0.02, 0.015), mat="Eye_Dark")
            # рожки назад
            cone(bm, (s * 0.07, 0.0, 0.12), (s * 0.10, 0.12, 0.22), 0.035, "Horn")
            cone(bm, (s * 0.12, -0.02, 0.06), (s * 0.20, 0.03, 0.08), 0.025, "Scale_Dark")
        eyes(bm, 0.06, -0.19, 0.09, 0.055)

    def tail(bm):
        tube(bm, (0, 0, 0), (0, 0.16, 0.02), 0.08, 0.05, "Scale")
        tube(bm, (0, 0.16, 0.02), (0, 0.30, 0.07), 0.05, 0.025, "Scale_Dark")
        cone(bm, (0, 0.29, 0.07), (0, 0.37, 0.11), 0.05, "Horn")

    def wing(s):
        def build(bm):
            wing_shape(bm, s, "Scale_Dark", "Wing")
        return build

    make_part("Body", root, (0, 0, 0), m, body)
    make_part("Head", root, (0, -0.16, 0.10), m, head)
    make_part("Tail", root, (0, 0.17, -0.02), m, tail)
    make_part("Wing_L", root, (0.12, 0.0, 0.08), m, wing(1))
    make_part("Wing_R", root, (-0.12, 0.0, 0.08), m, wing(-1))


def build_ogre(root):
    m = MATS

    def leg(s):
        def build(bm):
            # штаны в полоску: хаки и темнее
            for i in range(5):
                mat = "Khaki"
                if i % 2 == 1:
                    mat = "Khaki_Dark"
                box(bm, (0, 0, -0.04 - i * 0.07), (0.20, 0.20, 0.07), mat=mat)
            box(bm, (0, -0.04, -0.38), (0.21, 0.28, 0.08), mat="Leather_Dark", bevel=0.02)
        return build

    def body(bm):
        # большой живот
        blob(bm, (0, -0.02, 0.24), (0.32, 0.27, 0.28), "Skin")
        blob(bm, (0, -0.10, 0.16), (0.22, 0.17, 0.17), "Skin_Light")
        # шорты в полоску на бёдрах
        for i in range(3):
            mat = "Khaki"
            if i % 2 == 1:
                mat = "Khaki_Dark"
            box(bm, (0, 0, 0.02 - i * 0.05 + 0.05), (0.56, 0.42, 0.05), mat=mat)
        # ремень и сумка на поясе
        box(bm, (0, 0, 0.11), (0.58, 0.46, 0.06), mat="Leather_Dark")
        box(bm, (0, -0.235, 0.11), (0.08, 0.02, 0.06), mat="Gold")
        box(bm, (0.20, -0.20, 0.05), (0.14, 0.09, 0.13), mat="Leather", bevel=0.02)
        box(bm, (0.20, -0.25, 0.09), (0.14, 0.02, 0.06), mat="Leather_Dark", bevel=0.01)
        blob(bm, (0.20, -0.262, 0.08), (0.015, 0.01, 0.015), "Gold", 6, 4)

    def head(bm):
        blob(bm, (0, -0.02, 0.11), (0.17, 0.16, 0.14), "Skin")
        box(bm, (0, -0.10, 0.02), (0.24, 0.14, 0.09), mat="Skin", bevel=0.03)
        for s in (-1, 1):
            cone(bm, (s * 0.07, -0.16, 0.05), (s * 0.08, -0.17, 0.12), 0.02, "Tusk")
            cone(bm, (s * 0.16, 0, 0.10), (s * 0.23, 0.02, 0.13), 0.035, "Skin_Dark")
        box(bm, (0, -0.165, 0.10), (0.06, 0.04, 0.05), mat="Skin_Dark", bevel=0.01)
        eyes(bm, 0.06, -0.167, 0.15, 0.045, white="Eye_Yellow")
        box(bm, (0, -0.155, 0.19), (0.22, 0.03, 0.03), mat="Skin_Dark")
        # коричневая кожаная шапка
        blob(bm, (0, 0.0, 0.20), (0.18, 0.17, 0.10), "Leather", 8, 5)
        box(bm, (0, -0.02, 0.18), (0.36, 0.34, 0.04), mat="Leather_Dark", bevel=0.01)
        box(bm, (0, -0.15, 0.24), (0.04, 0.02, 0.08), mat="Leather_Dark")

    def arm(s, club):
        def build(bm):
            blob(bm, (0, 0, -0.02), (0.10, 0.10, 0.10), "Skin", 6, 5)
            bar(bm, (0, 0, -0.05), (0, -0.04, -0.33), 0.13, 0.13, "Skin")
            box(bm, (0, -0.03, -0.25), (0.14, 0.14, 0.06), mat="Leather_Dark")
            blob(bm, (0, -0.05, -0.38), (0.085, 0.085, 0.085), "Skin_Dark", 6, 5)
            if club:
                # дубина из бревна с утолщением
                tube(bm, (0, -0.06, -0.48), (0, -0.20, -0.10), 0.04, 0.05, "Wood", 6)
                tube(bm, (0, -0.20, -0.10), (0, -0.30, 0.20), 0.07, 0.11, "Wood", 7)
                for i in range(3):
                    cone(bm, (0.06, -0.24 - i * 0.03, -0.02 + i * 0.09), (0.12, -0.25 - i * 0.03, 0.0 + i * 0.09), 0.02, "Leather_Dark")
        return build

    make_part("Leg_L", root, (0.15, 0, 0.42), m, leg(1))
    make_part("Leg_R", root, (-0.15, 0, 0.42), m, leg(-1))
    make_part("Body", root, (0, 0, 0.42), m, body)
    make_part("Head", root, (0, -0.03, 0.92), m, head)
    make_part("Arm_L", root, (0.34, 0, 0.85), m, arm(1, False))
    make_part("Arm_R", root, (-0.34, 0, 0.85), m, arm(-1, True))


# ---------- цвета мобов ----------

COMMON = {
    "Eye_White": "#F4F1E8", "Eye_Dark": "#22202A", "Leather": "#8A5A33", "Leather_Dark": "#4E3020",
    "Metal": "#BFC6CE", "Metal_Dark": "#6C7480", "Gold": "#F2C14E",
}

MOBS = [
    ("Goblin", build_goblin, {
        "Skin": "#B8D94A", "Skin_Dark": "#8DB532", "Tunic": "#7A4E2D", "Tunic_Light": "#9C6A3C",
    }),
    ("Orc", build_orc, {
        "Skin": "#D9483B", "Skin_Dark": "#A8342A", "Pants": "#5B3A24", "Tusk": "#F2EBD9",
        "Hair": "#2E2A30", "Eye_Yellow": "#FFD84A", "Wood": "#8A5A33",
    }),
    ("Skeleton", build_skeleton, {
        "Bone": "#E9E3D0", "Shield_Blue": "#2F64D6", "Shield_White": "#E8EEF5", "Crest": "#2F64D6",
        "Sandal": "#8A5A33", "Sandal_Dark": "#5E3B22", "Eye_Glow": "#7FD4FF",
    }),
    ("Dragon", build_dragon, {
        "Scale": "#F28C28", "Scale_Dark": "#D06A1A", "Belly": "#FFD27A", "Wing": "#E8553A", "Horn": "#F6E7C6",
    }),
    ("Ogre", build_ogre, {
        "Skin": "#8E4FC9", "Skin_Dark": "#6C38A0", "Skin_Light": "#A66FDB", "Khaki": "#B5A46E",
        "Khaki_Dark": "#7F7248", "Tusk": "#F2EBD9", "Eye_Yellow": "#FFD84A", "Wood": "#A0703F",
    }),
]

SPACING = 1.15
built = []
for index, (name, build, colors) in enumerate(MOBS):
    round_edges = name in {"Orc", "Ogre"}
    if rounded_fbx_only and not round_edges:
        continue
    # общие цвета + свои, в палитре до 16 штук
    all_colors = dict(COMMON)
    all_colors.update(colors)
    names = list(all_colors)
    MATS = common.create_materials(names, all_colors)

    root = common.empty_object(scene, name, None, ((index - 2) * SPACING, 0, 0), display='PLAIN_AXES', size=0.2)
    build(root)
    # дракончик на витрине висит в воздухе
    if name == "Dragon":
        root.location.z = 0.55
    print(name, "частей", len(root.children), "треугольников", common.triangle_count(root), "цветов", len(names))
    built.append((root, names, all_colors))

if not rounded_fbx_only:
    common.showcase_ground(scene, 8, 3, False)
    common.setup_world_and_sun(scene)
    scene.camera = common.add_camera(scene, (0.0, -7.6, 3.0), (0.1, 0, 0.5), 42)
    common.setup_render(scene, False, 1920, 1080)
    common.save_and_render(scene, out_dir, "Enemies_Final")

# палитра для Unity: у каждого моба своя текстура цветов
for root, names, colors in built:
    palette, uv_by_index = common.make_palette(root.name + "_Palette", names, colors, out_dir)
    for obj in root.children:
        if obj.type == 'MESH':
            common.apply_palette(obj, palette, uv_by_index)
    common.export_fbx(scene, root, out_dir)
