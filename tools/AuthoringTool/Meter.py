"""Build with Build.ps1. Dimensions in mm, handle along Z, optics look along +Y."""
from pathlib import Path
import math
import random
import struct
import sys

import bpy
from mathutils import Vector

out = Path(sys.argv[-1])
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
# Paint, overmould, inserts, unpainted metal, optics, glass, markings, orange latch
yellow, rubber, graphite, steel, cyan, glass, white, orange = range(8)
palette = ['f5b322', '212732', '464e54', '98a5aa', '44f5ff', '092537', 'e4e6d9', 'f46523']
colors = [tuple(bytes.fromhex(c)) for c in palette]
materials = []
for i, rgb in enumerate(colors):
    mat = bpy.data.materials.new(str(i))
    mat.diffuse_color = (*[(c / 255) ** 2.2 for c in rgb], 1)
    mat.metallic = .72 if i == steel else .08
    mat.roughness = .22 if i in (glass, cyan) else .47
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Roughness'].default_value = mat.roughness
    shader.inputs['Metallic'].default_value = mat.metallic
    if i == cyan:
        shader.inputs['Emission Color'].default_value = mat.diffuse_color
        shader.inputs['Emission Strength'].default_value = 1.5
    materials.append(mat)


def part(color, pos, size, bevel=1, axis=None, angle=0):
    if axis:
        bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=.5, depth=1)
    else:
        bpy.ops.mesh.primitive_cube_add(size=1)
    obj = bpy.context.object
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.location = pos
    obj.rotation_euler = (math.radians(angle) if axis != 'y' else math.pi/2,
                          math.pi/2 if axis == 'x' else 0, 0)
    obj.data.materials.append(materials[color])
    if bevel and min(size) > 2:
        edge = obj.modifiers.new('Machined edges', 'BEVEL')
        edge.width = min(bevel, min(size)*.37)
        edge.segments = 2 if bevel >= 3 else 1
        bpy.ops.object.modifier_apply(modifier=edge.name)


# Palm, ribbed boot, lanyard socket and finger stop
part(rubber, (0, -17, -63), (42, 48, 151), 12)
for z in range(-119, -15, 11):
    part(graphite, (0, -17, z), (44, 49, 4), 1.8)
part(yellow, (0, -17, -139), (50, 56, 19), 6)
part(rubber, (0, -17, -150), (53, 58, 12), 4)
part(steel, (0, -46, -145), (13, 13, 3), 1, 'y')
part(glass, (0, -48, -145), (8, 8, 2), 0, 'y')
part(graphite, (0, -8, 6), (64, 87, 28), 8)
part(orange, (0, 12, -9), (24, 14, 28), 4, angle=-15)
# Cast shell with replaceable impact bumpers
part(yellow, (0, 14, 51), (94, 146, 86), 14)
part(rubber, (0, 76, 51), (99, 24, 91), 9)
part(graphite, (0, 89, 51), (76, 10, 64), 5)
for x, r in [(-14, 33), (19, 19)]:
    for color, y, d in [(steel, 95, r), (rubber, 98, r-4), (glass, 101, r-8), (cyan, 102, r-14)]:
        part(color, (x, y, 52), (d, d, 4), 1, 'y')
for side in [-1, 1]:
    def flank(color, x, y, z, width, height, angle=0):
        part(color, (side*x, y, z), (2, width, height), .6, angle=angle)
    flank(graphite, 47, 5, 51, 82, 29)
    for y in range(-23, 40, 10):
        flank(rubber, 48, y, 51, 5, 18, -22)
    for y in [-32, 48]:
        for z in [25, 77]:
            part(steel, (side*47, y, z), (8, 8, 3), .7, 'x')
            part(rubber, (side*49, y, z), (4, 4, 2), 0, 'x')
    for j in range(13):
        flank(rubber, 47, -20+j*4, 79, 1.5, 9 if j % 4 == 0 else 5)
# Hooded rear display with a reticle and level ticks, visible to the wearer
part(rubber, (0, -52, 51), (100, 26, 92), 10)
part(graphite, (0, -65, 53), (84, 9, 70), 4)
# The readout is printed into the glass material. Avoid floating metal marks.
part(glass, (0, -70, 61), (74, 3, 43), .8)
for side in [-1, 1]:
    part(rubber, (side*38, -71, 61), (5, 9, 47), 1.5)
    part(rubber, (0, -71, 61+side*22), (78, 9, 5), 1.5)
    part(rubber, (side*22, -70, 29), (17, 7, 10), 2)
part(orange, (0, -70, 29), (19, 7, 10), 2)
part(rubber, (0, 9, 94), (34, 86, 6), 2)
part(cyan, (0, 9, 97), (5, 68, 2), .5)
part(cyan, (0, 32, 97), (20, 4, 2), .5)

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.join()
obj = bpy.context.object
obj.name = 'SYMeter'
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
obj.scale = (.001,) * 3
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

# Fixed optical graticule. No pretend readings or stale measurement values.
def readout(x, y):
    u, v = abs(x), abs(y)
    r = math.hypot(u, v)
    # Centre pip, broken acquisition ring, amber horizontal datum and end stops.
    if r < 8 or (44 < r < 52 and min(u, v) > 10):
        return 176, 255, 255, 255
    if (v < 3 and 16 < u < 83) or (u < 3 and 16 < v < 70):
        return 38, 237, 255, 245
    if (u < 3 and 79 < v < 95) or (v < 4 and 92 < u < 181):
        return 255, 178, 45, 245
    if (172 < u < 178 and v < 18) or (100 < u < 171 and u % 18 < 4 and v < 11):
        return 133, 234, 255, 200
    if (180 < u < 198 and 76 < v < 82) or (192 < u < 198 and 56 < v < 82):
        return 74, 218, 249, 235
    if (u < 150 and 70 < v < 86 and u % 24 < 4 and (u % 72 < 4 or v > 77)):
        return 65, 161, 195, 160
    # Dim etched grid behind the illuminated scales, with a soft edge falloff.
    glow = max(0, 1 - r/195)
    grid = 16 if u % 24 < 1.6 or v % 24 < 1.6 else 0
    return 3, int(13 + glow*28 + grid), int(22 + glow*36 + grid), 24


# Use the same glass artwork in the inventory render and the in-game atlas.
screen = bpy.data.images.new("Graticule", 512, 256)
pixels = []
for y in range(256):
    for x in range(512):
        r, g, b, light = readout(x - 256, y - 128)
        pixels.extend(((r / 255)**2.2, (g / 255)**2.2, (b / 255)**2.2, 1))
screen.pixels.foreach_set(pixels)
display = bpy.data.materials.new("Display")
display.use_nodes = True
nodes = display.node_tree
shader = nodes.nodes.get("Principled BSDF")
tex = nodes.nodes.new("ShaderNodeTexImage")
tex.image = screen
nodes.links.new(tex.outputs["Color"], shader.inputs["Base Color"])
nodes.links.new(tex.outputs["Color"], shader.inputs["Emission Color"])
shader.inputs["Emission Strength"].default_value = 1.2
obj.data.materials.append(display)
mesh = obj.data
uv = mesh.uv_layers.active.data
for face in mesh.polygons:
    if face.normal.y < -.999 and face.center.y < -.071 and mesh.materials[face.material_index] == materials[glass]:
        face.material_index = len(mesh.materials) - 1
        for loop, point in zip(face.loop_indices, face.vertices):
            v = mesh.vertices[point].co
            uv[loop].uv = (.5 + v.x*12, .5 + (v.z-.061)*21.8)

# Render the inventory icon from the very same geometry.
scene.render.engine = 'CYCLES'
scene.cycles.samples = 20
scene.cycles.seed = 7
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = 256
scene.render.resolution_percentage = 100
scene.render.filepath = str(out / 'SYMeter.png')
scene.world = bpy.data.worlds.new('Studio')
scene.world.color = (.4, .45, .55)
target = Vector((0, .012, -.022))
for pos, energy in [((-.3, .45, .6), 6), ((.5, -.2, .4), 10), ((-.4, -.4, -.2), 3)]:
    bpy.ops.object.light_add(type='AREA', location=pos)
    lamp = bpy.context.object
    lamp.data.energy = energy
    lamp.data.size = .4
    lamp.rotation_euler = (target - lamp.location).to_track_quat('-Z', 'Y').to_euler()
bpy.ops.object.camera_add(location=(.58, -.64, .29))
cam = scene.camera = bpy.context.object
cam.data.type = 'ORTHO'
cam.data.ortho_scale = .298
cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
bpy.ops.render.render(write_still=True)

# A single atlas. Project each face along its dominant normal onto a padded swatch.
mesh = obj.data
uv = mesh.uv_layers.active.data
for face in mesh.polygons:
    is_display = mesh.materials[face.material_index] == display
    i = glass if is_display else int(mesh.materials[face.material_index].name)
    axes = sorted(range(3), key=lambda k: abs(face.normal[k]))[:2]
    coords = [mesh.vertices[v].co for v in face.vertices]
    def mapped(v, k):
        a = [p[k] for p in coords]
        return .1 + .8*(v[k]-min(a))/max(1e-8, max(a)-min(a))
    for loop, v in zip(face.loop_indices, coords):
        if is_display:
            # 72 x 41 mm rear display with a gutter around the active pixels.
            uv[loop].uv = (.5 + v.x*12, .75 + (v.z-.061)*10.9)
        else:
            uv[loop].uv = ((i%4 + mapped(v, axes[0]))/4, (i//4 + mapped(v, axes[1]))/4)
mesh.materials.clear()
mesh.materials.append(bpy.data.materials.new('SYMeter'))
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
bpy.ops.export_scene.fbx(filepath=str(out / 'SYMeter.fbx'), use_selection=True,
                         bake_space_transform=True, axis_forward='-Z', axis_up='Y',
                         use_triangles=True, bake_anim=False, mesh_smooth_type='FACE')

rng = random.Random(101)
maps = [bytearray(struct.pack('<BBBHHBHHHHBB', 0, 0, 2, 0, 0, 0, 0, 0, 512, 512, 32, 8))
        for _ in range(3)]
for y in range(256):
    for x in range(512):
        i = x//128 + y//128*4
        wear = min(x%128, y%128, 127-x%128, 127-y%128)
        chip = i == yellow and (wear < 15 and rng.random() < .32 or rng.random() < .003)
        r, g, b = colors[steel if chip else i]
        d = rng.randint(-7, 7)
        maps[0].extend([max(0, min(255, v+d)) for v in (b, g, r)] + [205 if chip or i == steel else 0])
        maps[1].extend([255, 128, 128, (200 if i in (glass, cyan) else 102)+d])
        # DirectXTex treats a TGA with entirely zero alpha as opaque. Mark one
        # unused padding pixel so the actual colour mask stays zero on every part.
        maps[2].extend([255, 170 if i == cyan else 0, 255, 255 if x == y == 0 else 0])

for y in range(256):
    for x in range(512):
        r, g, b, light = readout(x - 256, y - 128)
        maps[0].extend([b, g, r, 0])
        maps[1].extend([255, 128, 128, 85])
        maps[2].extend([255, light, 255, 0])
for data, suffix in zip(maps, ('cm', 'ng', 'add')):
    (out / ('SYMeter_' + suffix + '.tga')).write_bytes(data)
