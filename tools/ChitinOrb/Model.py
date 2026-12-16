"""Blender 5.3. Rebuild the chitin orb, its source scene and transparent inventory sprite."""
from math import cos, sin, tau, pi
from pathlib import Path
from random import Random
import sys

import bpy
import bmesh


out = Path(sys.argv[sys.argv.index("--") + 1])
out.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
rng = Random(713)


def paint(name, size, sample, roughness):
    path = out / (name + ".png")
    image = bpy.data.images.new(name, size, size, alpha=False)
    pixels = []
    for y in range(size):
        for x in range(size):
            pixels.extend(min(1, max(0, c / 255)) for c in sample(x, y))
            pixels.append(1)
    image.pixels[:] = pixels
    image.filepath_raw = str(path)
    image.file_format = 'PNG'
    image.save()
    image.pack()
    if roughness is None:
        return
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    shader = tree.nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = roughness
    tex = tree.nodes.new('ShaderNodeTexImage')
    tex.image = image
    tex.interpolation = 'Closest'
    tex.location = (-350, 300)
    tree.links.new(tex.outputs[0], shader.inputs["Base Color"])
    return material


# A shell plate has a dark lip, amber facets and a polished cut edge. Four
# variations across the atlas include a bone-coloured marker on each hoop.
def shell_pixel(x, y):
    row = y % 16
    shade = (1.0, .86, .74, 1.0)[y//16]
    if row < 2 or row >= 14:
        shade *= 1.32
    shade *= .78 + .24*sin(x*pi/84) + .05*cos(.4*x + .7*row)
    if x < 5:
        shade *= .57
    if x >= 59:
        shade *= 1.32
    base = (236, 190, 126) if y >= 48 else (177, 96, 49)
    return [v*shade + rng.uniform(-10, 10) for v in base]


# Seamless, domain-warped currents and a separate signed flow field. Both
# textures are generated here, including the maps used by the Unity shader.
def current(x, y):
    u = x*tau/128
    v = y*tau/128
    a = u + .56*sin(2*v + cos(u)) + .18*sin(3*u - 4*v)
    b = v + .48*cos(2*u + sin(v)) + .21*cos(3*v + 3*u)
    return a, b


def gel_pixel(x, y):
    a, b = current(x, y)
    streak = .5 + .25*cos(3*a - 4*b) + .16*sin(a + 7*b) + .09*cos(9*a - 13*b)
    v = streak**2 + rng.uniform(-.042, .042)
    return 6 + 157*v, 83 + 235*v, 80 + 158*v


def flow_pixel(x, y):
    a, b = current(x, y)
    return (128 + 85*cos(2*a + b) + 35*sin(4*b),
            128 + 80*sin(2*b - a) + 40*cos(3*a), 255)


shell_mat = paint("Chitin", 64, shell_pixel, .48)
core_mat = paint("SeaGlass", 128, gel_pixel, .29)
paint("Flow", 128, flow_pixel, None)
bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=20, radius=.309*1.4)
core = bpy.context.object
core.name = core.data.name = "Core"
core.data.materials.append(core_mat)
for face in core.data.polygons:
    face.use_smooth = True

# One continuous hoop, shared by the inner and outer orbits. Each cross
# section swells toward the end of its plate before dropping to the next lip.
verts, faces, uvs = [], [], []
plates = 24
section = [(.64, -1), (1, -.48), (1, .48), (.64, 1),
           (-.64, 1), (-1, .48), (-1, -.48), (-.64, -1)]
profile = [(0, .78), (.40, .94), (.88, 1.10), (1, .78)]
for k in range(plates):
    atlas = 3 if k in (3, 14) else rng.randrange(3)
    for step, (t, scale) in enumerate(profile):
        angle = (k + t)*tau/plates
        for side, (r, z) in enumerate(section):
            radius = .49 + .016*r*scale
            verts.append((radius*cos(angle), -.020*z*scale, radius*sin(angle)))
            if not step:
                continue
            n = len(section)
            i = len(verts) - 1
            j = i+1 if side+1 < n else i+1-n
            faces.append((i-n, j-n, j, i))
            u0, u1 = (.01 + s*.98 for s in (profile[step-1][0], t))
            v0, v1 = ((16*atlas + 1 + s*14/n)/64 for s in (side, side+1))
            uvs.append(((u0,v0), (u0,v1), (u1,v1), (u1,v0)))

mesh = bpy.data.meshes.new("Ring")
mesh.from_pydata(verts, [], faces)
layer = mesh.uv_layers.new()
for face, coords in zip(mesh.polygons, uvs):
    for loop, xy in zip(face.loop_indices, coords):
        layer.data[loop].uv = xy
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
assert all(e.is_manifold for e in bm.edges)
bm.to_mesh(mesh)
bm.free()
mesh.materials.append(shell_mat)
shell = bpy.data.objects.new("Ring", mesh)
scene.collection.objects.link(shell)

bpy.ops.export_scene.fbx(filepath=str(out/"Orb.fbx"), object_types={'MESH'},
                         use_mesh_modifiers=True, bake_space_transform=True,
                         apply_scale_options='FBX_SCALE_UNITS', bake_anim=False)

# Pose the second instance for the still inventory icon only. The front
# arc runs below the portrait area. The game rotates both rings freely.
outer = shell.copy()
scene.collection.objects.link(outer)
outer.name = "OuterRing"
outer.scale = (1.11,)*3
outer.rotation_euler = (-pi*.23, 0, 0)
shell.rotation_euler = (.08, 0, .28)


def light(name, pos, power, size, color):
    bpy.ops.object.light_add(type='AREA', location=pos)
    lamp = bpy.context.object
    lamp.name = name
    lamp.rotation_euler = (-lamp.location).to_track_quat('-Z', 'Y').to_euler()
    lamp.data.energy = power
    lamp.data.size = size
    lamp.data.color = color


light("Overcast sun", (-1.3,-1.2,2.2), 81, 1.05, (1,.94,.84))
light("Sea fill", (1.5,-1,.2), 18, 2.5, (.69,.88,1))
light("Backlight", (.4,1.2,1.4), 17, 1.5, (1,.83,.68))
scene.world = bpy.data.worlds.new("Mist")
scene.world.color = (.18,.18,.20)
bpy.ops.object.camera_add(location=(0,-3,0), rotation=(pi/2,0,0))
scene.camera = bpy.context.object
scene.camera.data.type = 'ORTHO'
scene.camera.data.ortho_scale = 1.16
scene.render.engine = 'CYCLES'
scene.cycles.samples = 64
scene.cycles.use_denoising = True
scene.view_settings.view_transform = 'Standard'
scene.render.film_transparent = True
scene.render.image_settings.color_mode = 'RGBA'
scene.render.resolution_percentage = 100
scene.render.resolution_x = scene.render.resolution_y = 128
scene.render.filepath = str(out/"Icon.png")
bpy.ops.render.render(write_still=True)
scene.render.resolution_x = scene.render.resolution_y = 800
scene.render.filepath = "//Front.png"
for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        area.spaces.active.region_3d.view_perspective = 'CAMERA'
        area.spaces.active.overlay.show_overlays = False
        area.spaces.active.shading.color_type = 'TEXTURE'
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(out/"Chitin-Orb.blend"), compress=True)
bpy.ops.render.render(write_still=True)
