"""Build the Elder Bark trough, its 256 px atlas and hammer icons in Blender."""
from math import atan2, cos, pi, sin, sqrt, tau
from pathlib import Path
from random import Random
import sys

import bpy
import bmesh
from mathutils import Vector

out = Path(sys.argv[sys.argv.index("--") + 1])
out.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.context.preferences.filepaths.save_version = 0
rng = Random(1086)
noise = [[rng.uniform(-1, 1) for x in range(256)] for y in range(256)]


def grain_radius(u, v):
    return sqrt(u*u+v*v) + .7*sin(.4*v) + .7*cos(.33*u)


def sap(x, y):
    # Only the large end cuts reach these rings. Leg ends share the inner 19 px.
    u, v = x-44, y-209
    if v >= 0 or y < 162 or x >= 90:
        return 0
    a, r = atan2(-v, u), grain_radius(u, v)
    strength = 0
    for radius, start, end in ((24.55,.82,1.87), (24.55,2.02,2.45),
                               (30.55,.22,.70), (30.55,1.04,1.37), (30.55,1.72,1.96)):
        taper = min(1, (a-start)*9, (end-a)*9)
        if taper > 0:
            edge = abs(r-radius)
            strength = max(strength, taper*(.83+.16*noise[y][x]) *
                           (.84*max(0, min(1, 1.19-edge)) + .16*max(0, 1-edge/2)))
    return strength


def sample(x, y):
    n = noise[y][x]
    block = noise[y // 3][x // 4]
    long = noise[y // 2][x // 12]
    if y < 92:  # Rough outer bark. Staggered ridges and small lichen colonies.
        line = y + 2.5*sin(.071*x + .16*y) + 1.6*cos(.1*y - .12*x) + .38*n
        groove = line % 8
        light = .48 if groove < 1.2 else (1.30 if groove < 2.3 else 1)
        shade = (.92 + .15*long + .16*n + .16*block + .15*cos(line*.22)) * light
        base = (110, 68, 42)
        if sin(.13*x - .07*y) + cos(.28*y + .10*x) + .38*n + .32*block > 1.95:
            base = (126, 128, 51)
    elif y < 162:  # Carved heartwood
        v = y + 1.4*cos(x*.08 + y*.24) + sin(.04*x - y*.5)
        shade = 1 + .062*n + .08*long + .06*block + .09*sin(v*1.8) + .045*sin(v*.5)
        if v % 10 < 1:
            shade *= .84
        base = (143, 88, 49)
        # Occlusion under the lip, leaving a lighter freshly cut edge.
        depth = min(109-abs(x-128), 26-abs(y-127))
        if depth >= 0:
            shade *= .95-.36*max(0, 1-depth/6)
        else:
            shade *= 1.13
    elif x < 90:  # Cross-grain cuts
        u, v = x - 44, y - 209
        r = grain_radius(u, v)
        shade = 1.03 + .10*n + .06*block + .13*sin(r*1.35)
        if r % 6 < 1.15:
            shade *= .7
        base = (213, 143, 74)
    elif x < 135:
        if y < 215:
            base = (84, 88, 97) if x < 126 else (151, 145, 134)
            shade = 1 + .16*n + .10*block + .17*long
        else:
            base = (185, 122, 65)
            shade = .85 + .22*cos((x-y)*1.66) + .11*n
    elif x < 188 or y < 188:
        shade = .96 + .10*n + .12*block + .22*sin(y*1.22 + .8*cos(x*.27)) + .13*long
        base = (154, 83, 38)
    else:  # UV centre at (222,222), unlit eddies within the knot.
        u, v = (x-221.5)/28, (y-221.5)/28
        r = sqrt(u*u + v*v)
        a = atan2(v, u)
        wave = 3*a + 14*r + sin(5*u - v*3) + .65*sin(a*5 - 7*r)
        w = (.5 + .5*cos(wave))**3 * .78 + .18*cos(wave*2.2)**4 + .05*n
        w = min(1, max(0, w*(1.18 - r*.62) + .62*max(0, 1-r*2.7)))
        return (13 + 195*w*w, 92 + 225*w, 54 + 165*w)
    return tuple(min(255, max(0, c*shade)) for c in base)


image = bpy.data.images.new("Elder", 256, 256, alpha=True)
image.alpha_mode = 'CHANNEL_PACKED'
pixels = []
for y in range(256):
    for x in range(256):
        pixels.extend(c/255 for c in sample(x, y))
        pixels.append(1 - sap(x, y))
image.pixels[:] = pixels
image.filepath_raw = str(out / "Elder.png")
image.file_format = 'PNG'
image.save()
image.pack()

# One atlas, one mesh and one draw material. All coordinates are in metres.
verts, polys, maps = [], [], []


def face(points, uv, normal):
    points = list(map(Vector, points))
    uv = list(uv)
    if (points[1]-points[0]).cross(points[2]-points[0]).dot(Vector(normal)) < 0:
        points.reverse()
        uv.reverse()
    polys.append(tuple(range(len(verts), len(verts)+len(points))))
    verts.extend(points)
    maps.append([(u/256, v/256) for u, v in uv])


def quad(x, y, w, h):
    return [(x, y), (x+w, y), (x+w, y+h), (x, y+h)]


def strip(a, b, n, uv, normal, closed=False):
    for i in range(n):
        j = (i+1) % len(a) if closed else i+1
        face([a[i], a[j], b[j], b[i]], uv(i), normal(i))


# Rounded half log. The only horizontal surface inside is the feed bed.
H, R, D, L = .83, .55, .49, .855
arcs = 18
angles = [pi*i/arcs for i in range(arcs+1)]
xs = [-L, -.825, -.72, -.51, -.29, 0, .29, .51, .72, .825, L]


def profile(x, a):
    raw = .007*cos(x*21 + a*11) + .004*cos(x*34 - a*17)
    edge = .021 if abs(x) == L else 0
    return (x, (R+raw-edge)*cos(a), H - (D+raw-edge)*sin(a))


def top(p):
    return (128+p[0]*140, 127+p[1]*54)


for k, x in enumerate(xs):
    cut = [profile(x, a) for a in angles]
    if k:
        strip(prev, cut, arcs, lambda i: [(128+p[0]*143, 3+j*84/arcs)
              for p, j in [(prev[i], i), (prev[i+1], i+1), (cut[i+1], i+1), (cut[i], i)]],
              lambda i: (0, cos(angles[i]), -sin(angles[i])))
    prev = cut

for s in (-1, 1):
    # Cut end grain and outer lip.
    outline = [profile(s*L, a) for a in angles]
    face(outline, [(44+p[1]*74, 210+(p[2]-H)*81) for p in outline], (s, 0, 0))
    for x, x1 in zip(xs, xs[1:]):
        pts = [profile(x, 0 if s>0 else pi), profile(x1, 0 if s>0 else pi),
               (x1, s*.497, H), (x, s*.497, H)]
        face(pts, map(top, pts), (0, 0, 1))
    pts = [(s*L, -.497, H), (s*L, .497, H), (s*.799, .497, H), (s*.799, -.497, H)]
    face(pts, map(top, pts), (0, 0, 1))

def rectangle(x, y, z):
    return [(-x, -y, z), (x, -y, z), (x, y, z), (-x, y, z)]


lip = rectangle(.799, .497, H)
bed = rectangle(.765, .463, .768)
for i in range(4):
    j = (i+1) % 4
    pts = [lip[i], lip[j], bed[j], bed[i]]
    face(pts, quad(5, 110+i*6, 223, 5), -(Vector(lip[i])+Vector(lip[j])) + Vector((0, 0, 2)))
face(bed, map(top, bed), (0, 0, 1))


def cylinder(start, end, radius, count, metal=False):
    a, b = Vector(start), Vector(end)
    w = (b-a).normalized()
    u = w.orthogonal().normalized()
    v = w.cross(u)
    dirs = [u*cos(i*tau/count)+v*sin(i*tau/count) for i in range(count)]
    ring = lambda p, r: [p+d*r for d in dirs]
    endpts = ring(b, radius)
    strip(ring(a, radius), endpts, count,
          lambda i: quad(94, 175, 6, 12) if metal else quad(9+i*11, 9, 10, 62),
          lambda i: dirs[i], True)
    cap = ring(b+w*radius*.23, radius*.73)
    strip(endpts, cap, count, lambda i: quad(117, 181, 9, 12) if metal else quad(22, 107, 5, 5),
          lambda i: w, True)
    def capuv(i):
        x, y, r = (129, 188, 3) if metal else (44, 209, 19)
        return (x+r*cos(i*tau/count), y+r*sin(i*tau/count))
    face(cap, map(capuv, range(count)), w)
    if not metal:
        face(ring(a, radius), map(capuv, range(count)), -w)


for s in (-1, 1):
    # A hammered half barrel band, raised bevel and five square pegs at either cut.
    section = [(0, -.009), (0, .022), (.009, .031), (.064, .031), (.073, .022), (.073, -.009)]
    def iron(a):
        return [(s*(L+depth), (R-.012-r)*cos(a), H-(D-.012-r)*sin(a)) for r, depth in section]
    for i, a in enumerate(angles[:-1]):
        radial = Vector((0, cos(a), -sin(a)))
        strip(iron(a), iron(angles[i+1]), len(section),
              lambda j: quad(94+j*6, 168+i%5*8, 5, 8),
              lambda j: [radial, radial+Vector((s,0,0)), (s,0,0), Vector((s,0,0))-radial, -radial, (-s,0,0)][j], True)
    for a in (0, pi):
        face(iron(a), [(108+depth*450, 169+r*480) for r, depth in section], (0,0,1))
    for i in range(5):
        a = .105+i*(pi-.21)/4
        p = Vector((s*(L+.027), .500*cos(a), H-.439*sin(a)))
        cylinder(p, p+Vector((s*.016,0,0)), .035, 4, True)

    # Four low X trestles, rounded poles and three turns of textured fibre rope.
    for sign in (-1, 1):
        x, y = s*.585, sign*.296
        for side in (-1, 1):
            cylinder((x-side*.166, y-side*.045, .04), (x+side*.164, y+side*.045, .456), .066, 9)
        for k in (-1, 0, 1):
            def cord(a):
                return [(x+(.091+.014*cos(b))*cos(a), y+(.117+.014*cos(b))*sin(a),
                         .237+k*.027+.014*sin(b)+.017*cos(a)) for b in [j*tau/5 for j in range(5)]]
            for i in range(12):
                a = i*tau/12
                strip(cord(a), cord(a+tau/12), 5, lambda j: quad(96+i%4*8, 218+6*j, 8, 6),
                      lambda j: (cos(a)*cos(j*tau/5), sin(a)*cos(j*tau/5), sin(j*tau/5)), True)


# The two ingrown oval knots and sap veins hug the curved surface.
for s in (-1, 1):
    def wood(x, h, d):
        return (s*x, s*(R*sqrt(max(0, 1-((H-h)/D)**2))+d), h)

    for direction in (-1, 1):
        for branch, (start, length, slope) in enumerate([(.14,.598,.035),(.337,.248,-.074),(.54,.19,.09)]):
            for i in range(13):
                t = i/12
                x = start+length*t
                z = .631 + .069*sin(x*15+.25)*.45 + .012*sin(x*48) + slope*t + rng.uniform(-.009,.009)
                width = (.011 if branch==0 else .006)*(1.15-t)
                edge = [wood(direction*x, z+f*width, d) for f,d in
                        [(-2.8,.005),(-1,.015),(1,.015),(2.8,.005)]]
                if i:
                    strip(last, edge, 3, lambda j: quad(219, 220, 3, 3) if j==1 else quad(4, 13, 7, 4),
                          lambda j: (0, s, .47))
                last = edge
    rings = [(1.38,-.023), (1.2,.026), (1.09,.056), (.96,.051), (.85,.023), (.74,.037), (.68,.027), (.64,.012)]
    count = 32
    def knot(a, r, d):
        x = r*.229*cos(a)*(1+.104*sin(a*5+.4))
        h = .625 + .16*x + .139*r*sin(a)*(1+.075*cos(3*a))
        return wood(x, h, d+.008*sin(4*a))
    for i in range(count):
        a = i*tau/count
        strip([knot(a,*p) for p in rings], [knot(a+tau/count,*p) for p in rings], len(rings)-1,
              lambda j: quad(139+i%8*5, 165+j*12, 5, 11) if j not in (0,3,6) else quad(6+i*6, 19, 6, 5),
              lambda j: (cos(a)*(.5 if j<2 else -.65), s, .3+sin(a)*(.65 if j<2 else -.84)))
        def swirl(b):
            return (222+26*cos(b), 222+26*sin(b))
        face([wood(0,.634,.043), knot(a,*rings[-1]), knot(a+tau/count,*rings[-1])],
             [(222,222),swirl(a),swirl(a+tau/count)], (0,s,.4))

mesh = bpy.data.meshes.new('ElderBarrel')
mesh.from_pydata(verts, [], polys)
layer = mesh.uv_layers.new()
for poly, uvs in zip(mesh.polygons, maps):
    for loop, uv in zip(poly.loop_indices, uvs):
        layer.data[loop].uv = uv
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
bm.to_mesh(mesh)
bm.free()
obj = bpy.data.objects.new("ElderBarrel", mesh)
scene.collection.objects.link(obj)
mat = bpy.data.materials.new("Elder")
mat.use_nodes = True
tree = mat.node_tree
bsdf = tree.nodes.get('Principled BSDF')
bsdf.inputs['Roughness'].default_value = .82
tex = tree.nodes.new('ShaderNodeTexImage')
tex.image = image
tex.interpolation = 'Closest'
tex.location = (-400, 300)
tree.links.new(tex.outputs[0], bsdf.inputs['Base Color'])
mesh.materials.append(mat)
bpy.ops.export_scene.fbx(filepath=str(out/'ElderBarrel.fbx'), object_types={'MESH'},
                         apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, bake_anim=False)

# Transparent hammer sprites and an editable scene with the atlas packed in.
def light(pos, power, size, color):
    bpy.ops.object.light_add(type='AREA', location=pos)
    lamp = bpy.context.object
    lamp.rotation_euler = (Vector((0, 0, .5))-lamp.location).to_track_quat('-Z','Y').to_euler()
    lamp.data.energy = power
    lamp.data.size = size
    lamp.data.color = color


light((-1.9,-2.4,3.6), 195, 2, (1,.93,.8))
light((2,-2,1.1), 48, 2.6, (.78,.85,1))
light((1.1,1.4,2.5), 110, 1.7, (1,.79,.48))
scene.world = bpy.data.worlds.new('Daylight')
scene.world.color = (.27,.265,.26)
bpy.ops.object.camera_add(location=(-2.2, -3.7, 2.23))
scene.camera = bpy.context.object
scene.camera.rotation_euler = (Vector((0,0,.42))-scene.camera.location).to_track_quat('-Z','Y').to_euler()
scene.camera.data.type = 'ORTHO'
scene.camera.data.ortho_scale = 2.21
scene.render.engine = 'CYCLES'
scene.cycles.samples = 16
scene.cycles.use_denoising = True
scene.view_settings.view_transform = 'Standard'
scene.render.film_transparent = True
scene.render.image_settings.color_mode = 'RGBA'
scene.render.resolution_percentage = 100
scene.render.resolution_x = scene.render.resolution_y = 128
original = image.pixels[:]
plain = list(original)
for y in range(188, 256):
    for x in range(188, 256):
        ix = 4*(y*256+x)
        plain[ix:ix+3] = [.32,.17,.075]
image.pixels[:] = plain
scene.render.filepath = str(out/'PlainIcon.png')
bpy.ops.render.render(write_still=True)
glowing = list(original)
for i in range(0, len(glowing), 4):
    mix = 1-original[i+3]
    if mix > 0:
        for j, tint in enumerate((.16, .91, .62)):
            glowing[i+j] = original[i+j]*(1-mix) + tint*mix
image.pixels[:] = glowing
image.pack()
tree.links.new(tex.outputs[0], bsdf.inputs['Emission Color'])
sep = tree.nodes.new('ShaderNodeSeparateColor')
sep.location = (-220, -300)
tree.links.new(tex.outputs[0], sep.inputs[0])
gt = tree.nodes.new('ShaderNodeMath')
gt.operation = 'GREATER_THAN'
gt.location = (-80,-300)
tree.links.new(sep.outputs[1],gt.inputs[0])
tree.links.new(sep.outputs[0],gt.inputs[1])
tree.links.new(gt.outputs[0],bsdf.inputs['Emission Strength'])
scene.render.filepath = str(out/'ElderIcon.png')
bpy.ops.render.render(write_still=True)
scene.render.resolution_x, scene.render.resolution_y = 1050, 800
scene.render.filepath = '//ElderPreview.png'
for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        area.spaces.active.region_3d.view_perspective = 'CAMERA'
        area.spaces.active.overlay.show_overlays = False
        area.spaces.active.shading.color_type = 'TEXTURE'
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'ElderBarrel.blend'), compress=True)
bpy.ops.render.render(write_still=True)
