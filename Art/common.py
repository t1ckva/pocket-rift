# Общие функции для генераторов моделей в Blender (башни, колодец, карта).
# Подключается в генераторе так:
#   sys.path.append(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
#   import common

import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

# имя материала -> его номер в списке материалов объекта
MATERIAL_INDEX = {}


# ---------- запуск ----------

def read_args():
    # аргументы после "--": --mode final/greybox --out папка
    mode = "final"
    out_dir = os.getcwd()
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
        for i in range(len(args) - 1):
            if args[i] == "--mode":
                mode = args[i + 1]
            if args[i] == "--out":
                out_dir = args[i + 1]
    os.makedirs(out_dir, exist_ok=True)
    return mode, out_dir


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    # без резервных копий .blend1
    bpy.context.preferences.filepaths.save_version = 0
    return bpy.context.scene


# ---------- цвета и материалы ----------

def hex_to_linear(hex_color):
    # цвет из #RRGGBB в линейный (так его хранит Blender)
    hex_color = hex_color.lstrip("#")
    result = []
    for i in (0, 2, 4):
        c = int(hex_color[i:i + 2], 16) / 255
        if c <= 0.04045:
            result.append(c / 12.92)
        else:
            result.append(((c + 0.055) / 1.055) ** 2.4)
    return tuple(result)


def new_material(name, hex_color, roughness=0.85, emission=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    color = hex_to_linear(hex_color)

    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (color[0], color[1], color[2], 1)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = 0.3

    # светящийся материал
    if emission > 0:
        bsdf.inputs["Emission Color"].default_value = (color[0], color[1], color[2], 1)
        bsdf.inputs["Emission Strength"].default_value = emission

    # цвет для режима Solid и грейбокса
    mat.diffuse_color = (color[0], color[1], color[2], 1)
    return mat


def create_materials(names, colors):
    # материалы по списку имён, заодно запоминаем их номера
    MATERIAL_INDEX.clear()
    materials = []
    for name in names:
        MATERIAL_INDEX[name] = len(materials)
        materials.append(new_material(name, colors[name]))
    return materials


def add_material(materials, name, material):
    # дополнительный материал в конец списка (например, светящийся кристалл)
    MATERIAL_INDEX[name] = len(materials)
    materials.append(material)


def set_material(verts, name):
    # всем граням этих вершин ставим материал
    for v in verts:
        if not v.is_valid:
            continue
        for face in v.link_faces:
            face.material_index = MATERIAL_INDEX[name]


# ---------- простые формы ----------

def apothem(radius, segments=8):
    # расстояние от центра до середины грани многоугольника
    return radius * math.cos(math.pi / segments)


def prism(bm, r_bottom, r_top, z_bottom, z_top, mat, segments=8):
    # восьмиугольная призма, плоская грань смотрит вперёд (-Y)
    matrix = Matrix.Translation((0, 0, (z_bottom + z_top) / 2)) @ Matrix.Rotation(math.pi / segments, 4, 'Z')
    result = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                                   radius1=r_bottom, radius2=r_top, depth=z_top - z_bottom, matrix=matrix)
    set_material(result['verts'], mat)


def cylinder(bm, matrix, r_bottom, r_top, depth, segments, mat):
    # цилиндр или конус вдоль оси Z, повёрнутый матрицей
    result = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                                   radius1=r_bottom, radius2=r_top, depth=depth, matrix=matrix)
    # у конуса вершина собирается в одну точку
    if r_top == 0:
        bmesh.ops.remove_doubles(bm, verts=result['verts'], dist=0.00001)
    set_material(result['verts'], mat)


def box(bm, center, size, rot_z=0.0, mat="Stone_Light", bevel=0.0, extra_rotation=None, bevel_segments=1):
    matrix = Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, 'Z')
    if extra_rotation is not None:
        matrix = matrix @ extra_rotation
    matrix = matrix @ Matrix.Diagonal((size[0], size[1], size[2], 1))

    result = bmesh.ops.create_cube(bm, size=1.0, matrix=matrix)
    set_material(result['verts'], mat)

    # скос рёбер
    if bevel > 0:
        edges = []
        for v in result['verts']:
            for e in v.link_edges:
                if e not in edges:
                    edges.append(e)
        bmesh.ops.bevel(bm, geom=list(result['verts']) + edges, offset=bevel, segments=bevel_segments,
                        affect='EDGES', profile=0.5, material=MATERIAL_INDEX[mat])


def spike(bm, base, angle, tilt, length, radius, mat, segments=4):
    # шип из точки base: angle - направление по кругу, tilt - наклон от вертикали
    matrix = (Matrix.Translation(base) @ Matrix.Rotation(angle, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
              @ Matrix.Translation((0, 0, length / 2)) @ Matrix.Rotation(math.pi / 4, 4, 'Z'))
    cylinder(bm, matrix, radius, 0.0, length, segments, mat)


def plate(bm, points, matrix, y_back, y_front, mat, scale_x=1.0, scale_z=1.0):
    # плоская фигура по точкам (x, z) с толщиной по Y (лицо смотрит в -Y)
    back = []
    front = []
    for x, z in points:
        back.append(bm.verts.new(matrix @ Vector((x * scale_x, y_back, z * scale_z))))
    for x, z in points:
        front.append(bm.verts.new(matrix @ Vector((x * scale_x, y_front, z * scale_z))))

    count = len(points)
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((front[i], back[i], back[j], front[j]))
    set_material(front + back, mat)


def gem(bm, height, radius, sides=6, matrix=Matrix.Identity(4), mat=None):
    # кристалл: верхушка, два кольца, низ
    top = bm.verts.new(matrix @ Vector((0, 0, height * 0.5)))
    bottom = bm.verts.new(matrix @ Vector((0, 0, -height * 0.5)))

    ring_a = []
    ring_b = []
    for i in range(sides):
        angle = 2 * math.pi * i / sides
        ring_a.append(bm.verts.new(matrix @ Vector((radius * 0.78 * math.cos(angle), radius * 0.78 * math.sin(angle), height * 0.2))))
    for i in range(sides):
        angle = 2 * math.pi * i / sides
        ring_b.append(bm.verts.new(matrix @ Vector((radius * math.cos(angle), radius * math.sin(angle), -height * 0.05))))

    for i in range(sides):
        j = (i + 1) % sides
        bm.faces.new((ring_a[i], ring_a[j], top))
        bm.faces.new((ring_a[i], ring_b[i], ring_b[j], ring_a[j]))
        bm.faces.new((ring_b[j], ring_b[i], bottom))

    if mat is not None:
        set_material([top, bottom] + ring_a + ring_b, mat)


# ---------- объекты сцены ----------

def to_object(scene, name, bm, materials, parent, location=(0, 0, 0)):
    # готовый bmesh -> объект в сцене
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for mat in materials:
        mesh.materials.append(mat)

    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    obj.parent = parent
    obj.location = location
    return obj


def empty_object(scene, name, parent, location, display='SPHERE', size=0.12):
    # пустышка-маркер (точка выстрела, корень башни и т.д.)
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = display
    obj.empty_display_size = size
    scene.collection.objects.link(obj)
    obj.parent = parent
    obj.location = location
    return obj


def triangle_count(root):
    count = 0
    for obj in root.children:
        if obj.type == 'MESH':
            obj.data.calc_loop_triangles()
            count += len(obj.data.loop_triangles)
    return count


# ---------- витрина для рендера: клетчатая трава, свет, камера ----------

def showcase_ground(scene, width, height, greybox):
    if greybox:
        colors = ("#B4B4B4", "#A6A6A6", "#8C8C8C")
    else:
        colors = ("#97D14F", "#80BF42", "#8A5A33")
    materials = []
    for i in range(3):
        materials.append(new_material("Showcase_" + str(i), colors[i]))

    bm = bmesh.new()
    verts = []
    for i in range(width + 1):
        column = []
        for j in range(height + 1):
            column.append(bm.verts.new((-width / 2 + i, -height / 2 + j, 0)))
        verts.append(column)

    # клетки в шахматном порядке
    for i in range(width):
        for j in range(height):
            face = bm.faces.new((verts[i][j], verts[i + 1][j], verts[i + 1][j + 1], verts[i][j + 1]))
            face.material_index = (i + j) % 2

    # бортик земли вниз
    edges = [e for e in bm.edges if e.is_boundary]
    result = bmesh.ops.extrude_edge_only(bm, edges=edges)
    for item in result['geom']:
        if isinstance(item, bmesh.types.BMVert):
            item.co.z = -0.35
        if isinstance(item, bmesh.types.BMFace):
            item.material_index = 2

    return to_object(scene, "Showcase_Ground", bm, materials, None)


def setup_world_and_sun(scene):
    world = bpy.data.worlds.new("World")
    scene.world = world
    world.color = hex_to_linear("#CFE8F5")
    world.use_nodes = True
    sky = hex_to_linear("#CFE8F5")
    background = world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (sky[0], sky[1], sky[2], 1)
    background.inputs[1].default_value = 0.9

    sun_data = bpy.data.lights.new("Sun", 'SUN')
    sun_data.energy = 3.2
    sun_data.angle = math.radians(8)
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(48), math.radians(-12), math.radians(-30))
    scene.collection.objects.link(sun)


def add_camera(scene, location, target, lens, name="Camera"):
    data = bpy.data.cameras.new(name)
    data.lens = lens
    data.clip_end = 500
    camera = bpy.data.objects.new(name, data)
    camera.location = location
    # поворачиваем камеру на точку target
    direction = Vector(target) - Vector(location)
    camera.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(camera)
    return camera


def add_point_light(scene, name, location, hex_color, energy, size):
    data = bpy.data.lights.new(name, 'POINT')
    data.color = hex_to_linear(hex_color)
    data.energy = energy
    data.shadow_soft_size = size
    light = bpy.data.objects.new(name, data)
    light.location = location
    scene.collection.objects.link(light)


def setup_render(scene, greybox, width, height):
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.view_settings.view_transform = 'Standard'

    if greybox:
        # грейбокс: серый Workbench с затенением
        scene.render.engine = 'BLENDER_WORKBENCH'
        shading = scene.display.shading
        shading.light = 'STUDIO'
        shading.color_type = 'MATERIAL'
        shading.show_cavity = True
        shading.cavity_type = 'BOTH'
        shading.show_shadows = True
        scene.display.render_aa = '16'
    else:
        scene.render.engine = 'BLENDER_EEVEE'
        scene.eevee.taa_render_samples = 48


def save_and_render(scene, out_dir, file_name):
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, file_name + ".blend"))
    scene.render.filepath = os.path.join(out_dir, file_name + "_levels.png")
    bpy.ops.render.render(write_still=True)
    print("рендер:", scene.render.filepath)


# ---------- палитра и экспорт для Unity ----------

def make_palette(name, names, colors, out_dir):
    # все цвета в одной текстуре 32x32 (4x4 клетки), чтобы в Unity был один материал
    cells = 4
    cell_px = 8
    size = cells * cell_px
    image = bpy.data.images.new(name, size, size, alpha=False)
    pixels = [0.0] * (size * size * 4)
    uv_by_index = {}

    for index in range(len(names)):
        cx = index % cells
        cy = index // cells
        hex_color = colors[names[index]].lstrip("#")
        r = int(hex_color[0:2], 16) / 255
        g = int(hex_color[2:4], 16) / 255
        b = int(hex_color[4:6], 16) / 255
        for y in range(cy * cell_px, (cy + 1) * cell_px):
            for x in range(cx * cell_px, (cx + 1) * cell_px):
                p = (y * size + x) * 4
                pixels[p] = r
                pixels[p + 1] = g
                pixels[p + 2] = b
                pixels[p + 3] = 1.0
        # центр клетки этого цвета
        uv_by_index[index] = ((cx + 0.5) / cells, (cy + 0.5) / cells)

    image.pixels = pixels
    image.filepath_raw = os.path.join(out_dir, name + ".png")
    image.file_format = 'PNG'
    image.save()

    palette = bpy.data.materials.new(name)
    palette.use_nodes = True
    bsdf = palette.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 0.85
    texture = palette.node_tree.nodes.new('ShaderNodeTexImage')
    texture.image = image
    # без размытия, иначе соседние цвета смешаются
    texture.interpolation = 'Closest'
    palette.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
    return palette, uv_by_index


def apply_palette(obj, palette, uv_by_index, glow_index=-1, glow_material=None):
    # грани получают UV на клетку своего цвета; светящиеся грани остаются отдельным материалом
    mesh = obj.data
    uv_layer = mesh.uv_layers.new(name="UVMap")
    is_glow = []
    for poly in mesh.polygons:
        glow = poly.material_index == glow_index
        is_glow.append(glow)
        for loop in poly.loop_indices:
            if glow:
                uv_layer.data[loop].uv = (0.5, 0.5)
            else:
                uv_layer.data[loop].uv = uv_by_index[poly.material_index]

    has_palette = False in is_glow
    has_glow = True in is_glow
    mesh.materials.clear()
    if has_palette:
        mesh.materials.append(palette)
    if has_glow:
        mesh.materials.append(glow_material)

    for i in range(len(mesh.polygons)):
        if is_glow[i] and has_palette:
            mesh.polygons[i].material_index = 1
        else:
            mesh.polygons[i].material_index = 0


def export_fbx(scene, root, out_dir):
    # корень в ноль, выделяем башню и экспортируем в FBX для Unity (ось Y вверх)
    old_location = root.location.copy()
    root.location = (0, 0, 0)
    bpy.context.view_layer.update()

    for obj in scene.objects:
        obj.select_set(False)
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(child.type in {'MESH', 'EMPTY'})

    path = os.path.join(out_dir, root.name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                             apply_scale_options='FBX_SCALE_UNITS', apply_unit_scale=True,
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             mesh_smooth_type='FACE', add_leaf_bones=False,
                             path_mode='COPY', embed_textures=True)
    root.location = old_location
    print("экспорт:", path)
