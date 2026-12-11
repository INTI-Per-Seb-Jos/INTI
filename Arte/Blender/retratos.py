"""
INTI — Retratos ilustrados para los diálogos.
Estilo de ilustración indie: tinta gruesa, sombras duras de color frío, luz de borde,
trama de líneas en las sombras. El busto se modela aquí (más detalle que el modelo del juego),
se renderiza en varias pasadas (color, luz, borde, normales, piezas) y 'ilustrar.py' las
combina en un dibujo 2D.
Uso: python3 retratos.py -- OUT_DIR NOMBRE [ANCHO ALTO]
Nombres: Aldeano_Curaca, Aldeano_Pescador, Aldeana_Agricultora, Aldeano_Artesano, Aldeana_Tejedora
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix, Euler

args = sys.argv[sys.argv.index("--") + 1:]
OUT, NAME = args[0], args[1]
RES_X = int(args[2]) if len(args) > 2 else 768
RES_Y = int(args[3]) if len(args) > 3 else 1080
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
RAD = math.radians
scene = bpy.context.scene

# ================================================================== Materiales: solo guardan su color
def mat(name, color, flat=False):
    m = bpy.data.materials.get("M_" + name)
    if m: return m
    m = bpy.data.materials.new("M_" + name)
    m["base"] = color
    m["flat"] = 1 if flat else 0
    return m

OBJS = []
def _finish(o, m, smooth=True, group=None):
    o.data.materials.clear(); o.data.materials.append(m)
    for p in o.data.polygons: p.use_smooth = smooth
    if group is not None: group.append(o)
    OBJS.append(o)
    return o

def _place(o, center, scale, rot):
    o.scale = scale; o.rotation_euler = rot; o.location = center
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.transform_apply(location=True, scale=True, rotation=True)

def sphere(center, radius, m, scale=(1, 1, 1), rot=(0, 0, 0), seg=24, rings=16, smooth=True, deform=None, cut=None, group=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=(0, 0, 0))
    o = bpy.context.active_object
    if deform or cut:
        bm = bmesh.new(); bm.from_mesh(o.data)
        if deform:
            for v in bm.verts: v.co = deform(v.co.copy() / radius) * radius
        if cut:
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if cut(v.co / radius)], context="VERTS")
        bm.to_mesh(o.data); bm.free()
    _place(o, center, scale, rot)
    if cut:
        md = o.modifiers.new("solid", "SOLIDIFY"); md.thickness = 0.008; md.offset = -1
        bpy.ops.object.modifier_apply(modifier="solid")
    return _finish(o, m, smooth, group)

def cyl(center, r1, r2, depth, m, rot=(0, 0, 0), scale=(1, 1, 1), verts=24, smooth=True, group=None):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=(0, 0, 0))
    o = bpy.context.active_object
    _place(o, center, scale, rot)
    return _finish(o, m, smooth, group)

def box(center, size, m, rot=(0, 0, 0), bevel=0.0, group=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 0))
    o = bpy.context.active_object
    _place(o, center, size, rot)
    if bevel:
        md = o.modifiers.new("b", "BEVEL"); md.width = bevel; md.segments = 2
        bpy.ops.object.modifier_apply(modifier="b")
    return _finish(o, m, False, group)

def torus(center, r_major, r_minor, m, rot=(0, 0, 0), scale=(1, 1, 1), seg=32, group=None):
    bpy.ops.mesh.primitive_torus_add(major_radius=r_major, minor_radius=r_minor, major_segments=seg, minor_segments=8, location=(0, 0, 0))
    o = bpy.context.active_object
    _place(o, center, scale, rot)
    return _finish(o, m, True, group)

def tube(points, radius, m, r_end=None, group=None):
    cu = bpy.data.curves.new("t", "CURVE"); cu.dimensions = "3D"
    sp = cu.splines.new("BEZIER"); sp.bezier_points.add(len(points) - 1)
    for i, p in enumerate(points):
        bp = sp.bezier_points[i]; bp.co = tuple(p)
        bp.handle_left_type = bp.handle_right_type = "AUTO"
        k = i / max(1, len(points) - 1)
        bp.radius = 1.0 if r_end is None else (1 - k) + k * r_end / radius
    cu.bevel_depth = radius; cu.bevel_resolution = 3; cu.use_fill_caps = True; cu.resolution_u = 8
    o = bpy.data.objects.new("tubo", cu); scene.collection.objects.link(o)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.convert(target="MESH")
    return _finish(bpy.context.active_object, m, True, group)

def V(*a): return Vector(a)

def _inside(px, pz, poly):
    c = False; n = len(poly)
    for i in range(n):
        x1, z1 = poly[i]; x2, z2 = poly[(i + 1) % n]
        if (z1 > pz) != (z2 > pz) and px < (x2 - x1) * (pz - z1) / (z2 - z1 + 1e-12) + x1: c = not c
    return c

def decal(poly, m, target, layer, group, clip=None, res=0.0012):
    """Pintura sobre la piel (ojos, cejas, boca): se proyecta sobre la cabeza, sin tinta alrededor."""
    xs = [p[0] for p in poly]; zs = [p[1] for p in poly]
    x0, x1, z0, z1 = min(xs) - res, max(xs) + res, min(zs) - res, max(zs) + res
    nx = max(2, int((x1 - x0) / res) + 1); nz = max(2, int((z1 - z0) / res) + 1)
    bm = bmesh.new()
    grid = [[bm.verts.new((x0 + (x1 - x0) * i / (nx - 1), -0.3, z0 + (z1 - z0) * k / (nz - 1))) for k in range(nz)] for i in range(nx)]
    for i in range(nx - 1):
        for k in range(nz - 1):
            cx = x0 + (x1 - x0) * (i + 0.5) / (nx - 1); cz = z0 + (z1 - z0) * (k + 0.5) / (nz - 1)
            if _inside(cx, cz, poly) and (clip is None or _inside(cx, cz, clip)):
                bm.faces.new((grid[i][k], grid[i + 1][k], grid[i + 1][k + 1], grid[i][k + 1]))
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    me = bpy.data.meshes.new("decal"); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("Decal", me); scene.collection.objects.link(o)
    sw = o.modifiers.new("sw", "SHRINKWRAP"); sw.target = target; sw.wrap_method = "PROJECT"
    sw.use_project_y = True; sw.use_negative_direction = True; sw.use_positive_direction = True
    sw.offset = 0.0009 * layer
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.modifier_apply(modifier="sw")
    o["skin_of"] = target.name
    return _finish(o, m, True, group)

# ================================================================== Anatomía estilizada (mira hacia -Y; Z arriba)
HZ = 1.62   # centro de la cabeza

def head(skin, hair_m, brow_c, female=False, jaw=1.0, age=0.0, fierce=0.0, smile=0.0, hair="corto", nose=1.0, paint=None):
    g = []
    W = 0.086 if female else 0.093
    def shape(c):
        x, y, z = c.x, c.y, c.z
        z *= 1.2; y *= 1.08
        if z < 0:
            k = min(1.0, -z / 1.2)
            x *= 1 - 0.34 * k * jaw
            if y < 0: y -= 0.08 * k
        if -0.25 < z < 0.4 and abs(x) > 0.55: x *= 1.07
        if y < -0.62: y = -0.62 + (y + 0.62) * 0.45
        if z > 0.8: z = 0.8 + (z - 0.8) * 0.7
        return V(x, y, z)
    sphere((0, 0, HZ), 1.0, skin, scale=(W, W, W), deform=shape, seg=32, rings=24, group=g)
    def nose_shape(c):
        x, y, z = c.x, c.y, c.z
        x *= 0.7 + 0.6 * max(0.0, -z)
        if z > 0: y *= 1 - 0.35 * z
        return V(x, y, z)
    nk = nose * (0.8 if female else 1.0)
    hs0 = g[0]
    sphere((0, -0.078, HZ - 0.012), 1.0, skin, scale=(0.02 * nk, 0.025 * nk, 0.046 * nk), deform=nose_shape, seg=14, rings=10, group=g)["skin_of"] = hs0.name
    for sx in (1, -1):
        sphere((0.014 * sx * nk, -0.086, HZ - 0.044), 0.01 * nk, skin, seg=10, rings=6, group=g)["skin_of"] = hs0.name
        sphere((0.092 * sx, 0.004, HZ - 0.005), 1.0, skin, scale=(0.012, 0.022, 0.034), seg=12, rings=8, group=g)
    hs = g[0]
    INK = mat("TintaCara", (0.07, 0.035, 0.03), flat=True)
    white = mat("Blanco_ojo", (0.94, 0.89, 0.80), flat=True)
    iris = mat("Iris", (0.22, 0.12, 0.07), flat=True)
    glint = mat("Brillo", (1.0, 0.98, 0.92), flat=True)
    sb = skin["base"]
    lipm = mat("Labio_" + skin.name + ("F" if female else ""), (min(1, sb[0] * 0.82 + 0.1 * female), sb[1] * 0.52, sb[2] * 0.5), flat=True)
    shade = mat("Sombra_" + skin.name, (sb[0] * 0.62, sb[1] * 0.48, sb[2] * 0.52), flat=True)
    def arc(cx, cz, w, h, n=10, a0=0.0, a1=math.pi):
        return [(cx + math.cos(a0 + (a1 - a0) * t / n) * w, cz + math.sin(a0 + (a1 - a0) * t / n) * h) for t in range(n + 1)]
    for sx in (1, -1):
        ex, ez = 0.036 * sx, HZ + 0.014
        tilt = 0.004 + 0.002 * female        # esquina de afuera más alta (ojo almendrado)
        def pt(dx, dz): return (ex + dx * sx, ez + dz + tilt * max(0, dx) / 0.022)
        up = [pt(0.022 * math.cos(math.pi * t / 12), 0.0095 * math.sin(math.pi * t / 12)) for t in range(13)]
        lo = [pt(-0.022 * math.cos(math.pi * t / 12), -0.006 * math.sin(math.pi * t / 12)) for t in range(1, 12)]
        almond = up + lo
        decal(almond, white, hs, 1, g)
        decal([(ex - 0.002 * sx + math.cos(a) * 0.0078, ez + 0.0005 + math.sin(a) * 0.0078) for a in [k * math.pi / 8 for k in range(16)]], iris, hs, 2, g, clip=almond)
        decal([(ex - 0.0035 * sx + math.cos(a) * 0.0032, ez + 0.001 + math.sin(a) * 0.0032) for a in [k * math.pi / 6 for k in range(12)]], INK, hs, 3, g, clip=almond)
        decal([(ex - 0.005 * sx + math.cos(a) * 0.0018, ez + 0.004 + math.sin(a) * 0.0018) for a in [k * math.pi / 4 for k in range(8)]], glint, hs, 4, g)
        # línea del párpado superior (tinta), con cola en las mujeres
        th = 0.0032 if not female else 0.0042
        lid = up + [pt(0.022 + (0.009 if female else 0.002), 0.004 + (0.004 if female else 0))] + [(x, z + th) for (x, z) in reversed(up)]
        decal(lid, INK, hs, 5, g)
        # pliegue del párpado (sombra)
        decal([pt(-0.018, 0.0135), pt(0.0, 0.0165), pt(0.018, 0.0135), pt(0.018, 0.0155), pt(0.0, 0.0185), pt(-0.018, 0.0155)], shade, hs, 1, g)
        # ceja: cuña gruesa adentro, fina afuera; más bajas si es feroz
        bz = HZ + 0.036 - 0.004 * fierce
        bt = (0.0075 if not female else 0.0045)
        decal([(0.012 * sx, bz - 0.002 - 0.004 * fierce), (0.03 * sx, bz + 0.003), (0.058 * sx, bz - 0.004),
               (0.058 * sx, bz - 0.0015), (0.03 * sx, bz + 0.003 + bt), (0.012 * sx, bz - 0.002 + bt)], mat("Ceja", brow_c, flat=True), hs, 2, g)
        if paint:
            decal([(0.022 * sx, HZ - 0.008), (0.062 * sx, HZ - 0.012), (0.062 * sx, HZ - 0.02), (0.022 * sx, HZ - 0.015)], mat("Pintura", paint, flat=True), hs, 1, g)
        if age > 0:
            decal([(0.028 * sx, HZ - 0.004), (0.05 * sx, HZ - 0.001), (0.05 * sx, HZ + 0.001), (0.028 * sx, HZ - 0.002)], shade, hs, 1, g)
            decal([(0.028 * sx, HZ - 0.03), (0.035 * sx, HZ - 0.07), (0.037 * sx, HZ - 0.07), (0.031 * sx, HZ - 0.03)], shade, hs, 1, g)
            decal([(0.062 * sx, HZ + 0.012), (0.07 * sx, HZ + 0.02), (0.071 * sx, HZ + 0.018), (0.064 * sx, HZ + 0.01)], shade, hs, 1, g)
    # boca: línea con las comisuras (sonrisa) y labio inferior
    mz = HZ - 0.058
    cw = 0.021
    up_s = 0.004 * smile
    mouth = [(-cw, mz + up_s), (-cw * 0.5, mz - 0.0015), (0, mz - 0.001), (cw * 0.5, mz - 0.0015), (cw, mz + up_s)]
    mline = mouth + [(x, z + 0.0028) for (x, z) in reversed(mouth)]
    decal([(-cw * 0.7, mz - 0.002), (cw * 0.7, mz - 0.002), (cw * 0.45, mz - 0.011 - 0.002 * female), (-cw * 0.45, mz - 0.011 - 0.002 * female)], lipm, hs, 1, g)
    if female:
        decal([(-cw * 0.8, mz + 0.001), (-cw * 0.2, mz + 0.006), (0, mz + 0.004), (cw * 0.2, mz + 0.006), (cw * 0.8, mz + 0.001)], lipm, hs, 1, g)
    decal(mline, INK, hs, 3, g)
    decal([(-0.009, mz - 0.019), (0.009, mz - 0.019), (0.006, mz - 0.022), (-0.006, mz - 0.022)], shade, hs, 1, g)   # sombra del mentón
    face_cut = lambda c: c.y < -0.25 and c.z < 0.45 and abs(c.x) < 0.92
    if hair in ("corto", "largo", "trenzas", "salvaje"):
        sphere((0, 0.008, HZ + 0.012), 1.0, hair_m, scale=(W * 1.12, W * 1.12, W * 1.18), cut=face_cut, seg=28, rings=20, group=g)
    if hair == "largo":
        tube([V(0, 0.07, HZ + 0.02), V(0, 0.1, HZ - 0.15), V(0, 0.08, HZ - 0.32)], 0.07, hair_m, r_end=0.05, group=g)
    if hair == "trenzas":
        for sx in (1, -1):
            pts = [V(0.08 * sx, 0.0, HZ - 0.03), V(0.12 * sx, -0.07, HZ - 0.2), V(0.12 * sx, -0.12, HZ - 0.4)]
            tube(pts, 0.024, hair_m, r_end=0.016, group=g)
            for i in range(1, 6):
                p = pts[1].lerp(pts[2], i / 6)
                sphere(tuple(p), 0.023, hair_m, seg=10, rings=6, group=g)
            sphere((0.12 * sx, -0.125, HZ - 0.42), 0.02, mat("Lana", (0.8, 0.15, 0.12)), seg=8, rings=6, group=g)
    return g

def bust(skin, cloth, broad=1.0, female=False, bare=False, group=None):
    g = group if group is not None else []
    cyl((0, 0.008, HZ - 0.13), 0.043 if female else 0.05, 0.047 if female else 0.055, 0.14, skin, group=g)
    w = (0.17 if female else 0.2) * broad
    top = skin if bare else cloth
    def chest(c):
        x, y, z = c.x, c.y, c.z
        x *= 1.0 + 0.18 * max(0.0, z)
        if z > 0.55: z = 0.55 + (z - 0.55) * 0.5
        return V(x, y, z)
    sphere((0, 0.012, HZ - 0.37), 1.0, top, scale=(w, 0.125 * broad, 0.26), deform=chest, seg=32, rings=20, group=g)
    for sx in (1, -1):
        sphere((w * 0.84 * sx, 0.015, HZ - 0.255), 1.0, top, scale=(0.068 * broad, 0.07 * broad, 0.06 * broad), group=g)
    if bare:
        for sx in (1, -1):
            sphere((0.07 * sx, -0.07, HZ - 0.31), 1.0, skin, scale=(0.08, 0.035, 0.05), group=g)
        cyl((0, -0.03, HZ - 0.56), 0.14, 0.15, 0.24, skin, scale=(1, 0.7, 1), group=g)
    return g

def arm(skin, sx, sleeve=None, broad=1.0, pose="abajo", group=None):
    g = group if group is not None else []
    sh = V(0.19 * broad * sx, 0.015, HZ - 0.26)
    if pose == "abajo":
        el = sh + V(0.015 * sx, 0.03, -0.3); wr = el + V(-0.02 * sx, -0.04, -0.28)
    elif pose == "pecho":
        el = sh + V(0.06 * sx, -0.02, -0.29); wr = V(0.05 * sx, -0.19, HZ - 0.42)
    else:
        el = sh + V(0.09 * sx, -0.06, -0.25); wr = V(0.2 * sx, -0.22, HZ - 0.32)
    tube([sh, (sh + el) / 2 + V(0.01 * sx, 0, 0), el], 0.056 * broad, skin, r_end=0.048 * broad, group=g)
    tube([el, wr], 0.047 * broad, skin, r_end=0.036 * broad, group=g)
    if sleeve:
        tube([sh + V(0, 0, 0.02), sh + (el - sh) * 0.45], 0.07 * broad, sleeve, r_end=0.064 * broad, group=g)
    if pose == "abajo":
        return wr
    d = (wr - el).normalized()
    hc = wr + d * 0.04
    sphere(tuple(hc), 1.0, skin, scale=(0.045, 0.035, 0.05), seg=14, rings=10, group=g)
    for i in range(4):
        sphere(tuple(hc + V(-0.03 * sx + 0.018 * i * sx, -0.034, 0.012 - 0.008 * i)), 0.016, skin, seg=8, rings=6, group=g)
    sphere(tuple(hc + V(-0.042 * sx, -0.022, 0.035)), 1.0, skin, scale=(0.015, 0.015, 0.027), seg=8, rings=6, group=g)
    return hc

def unku(cloth, trim, broad=1.0, tocapus=None, group=None):
    g = group if group is not None else []
    cyl((0, 0.012, HZ - 0.72), 0.215 * broad, 0.24 * broad, 0.36, cloth, scale=(1, 0.62, 1), verts=40, group=g)
    torus((0, 0.012, HZ - 0.205), 0.075, 0.016, trim, scale=(1.25, 0.95, 1), group=g)
    for z in (HZ - 0.68, HZ - 0.72):
        cyl((0, 0.012, z), 0.236 * broad, 0.239 * broad, 0.022, trim, scale=(1, 0.645, 1), verts=40, group=g)
    if tocapus:
        for i, c in enumerate(tocapus):
            x = (i - (len(tocapus) - 1) / 2) * 0.058
            box((x, -0.136 * broad, HZ - 0.58), (0.048, 0.014, 0.048), mat(f"Tocapu{i}", c), rot=(RAD(-5), 0, 0), group=g)
            box((x, -0.144 * broad, HZ - 0.58), (0.02, 0.006, 0.02), mat("TocapuC", (0.97, 0.87, 0.6), flat=True), rot=(RAD(-5), 0, 0), group=g)
    return g

def necklace(m, r=0.12, n=15, z=None, bead=0.015, group=None):
    z = HZ - 0.215 if z is None else z
    for i in range(n):
        a = RAD(-155 + i * (310 / (n - 1)))
        sphere((math.sin(a) * r, -math.cos(a) * r * 0.72 + 0.01, z - 0.03 * (1 - abs(math.sin(a)))), bead, m, seg=10, rings=6, group=group)

def rotate_group(objs, pivot, euler):
    R = Euler(euler).to_matrix().to_4x4()
    M = Matrix.Translation(pivot) @ R @ Matrix.Translation(-pivot)
    for o in objs:
        o.data.transform(M)

# ================================================================== Personajes
PIEL = (0.68, 0.45, 0.31)
PELO = (0.08, 0.065, 0.07)
ORO = (0.96, 0.74, 0.24)
pose_head = (RAD(5), 0, RAD(8))
twist = RAD(10)

if NAME == "Aldeano_Curaca":
    skin = mat("Piel", PIEL); gold = mat("Oro", ORO); gold2 = mat("OroOsc", (0.78, 0.5, 0.12))
    cloth = mat("Algodon", (0.93, 0.87, 0.73)); red = mat("Rojo", (0.74, 0.14, 0.10)); blue = mat("Azul", (0.20, 0.32, 0.62))
    H = head(skin, mat("Pelo", PELO), PELO, age=1.0, jaw=1.1)
    B = bust(skin, cloth, broad=1.08)
    unku(cloth, red, broad=1.08, tocapus=[(0.74, 0.14, 0.10), (0.20, 0.32, 0.62), ORO, (0.20, 0.32, 0.62), (0.74, 0.14, 0.10)], group=B)
    arm(skin, -1, red, 1.08, "abajo", group=B)
    hand = arm(skin, 1, red, 1.08, "arriba", group=B)
    sphere((0, 0.07, HZ - 0.3), 1.0, blue, scale=(0.29, 0.15, 0.24), cut=lambda c: c.y < -0.15, group=B)
    cyl((0, -0.135, HZ - 0.36), 0.075, 0.075, 0.014, gold, rot=(RAD(82), 0, 0), verts=32, group=B)
    cyl((0, -0.145, HZ - 0.36), 0.038, 0.038, 0.012, gold2, rot=(RAD(82), 0, 0), group=B)
    for i in range(12):
        a = RAD(i * 30)
        box((math.sin(a) * 0.062, -0.142, HZ - 0.36 + math.cos(a) * 0.062), (0.014, 0.008, 0.03), gold, rot=(0, -a, 0), group=B)
    torus((0, 0.0, HZ + 0.075), 0.1, 0.014, mat("Llauto", (0.88, 0.66, 0.2)), scale=(1, 1.04, 1), group=H)
    for i in range(7):
        box((-0.03 + i * 0.01, -0.1, HZ + 0.06), (0.008, 0.006, 0.035), red, group=H)
    for i in range(11):
        a = RAD(-62 + i * 12.4)
        c = [(0.88, 0.2, 0.1), (0.99, 0.8, 0.18), (0.08, 0.56, 0.44)][i % 3]
        sphere((math.sin(a) * 0.1, 0.03, HZ + 0.13 + math.cos(a) * 0.08), 1.0, mat(f"Pluma{i % 3}", c),
               scale=(0.018, 0.007, 0.085), rot=(0, a, 0), seg=12, rings=8, group=H)
    for sx in (1, -1):
        cyl((0.095 * sx, 0.0, HZ - 0.005), 0.034, 0.034, 0.014, gold, rot=(0, RAD(90), 0), verts=24, group=H)
        cyl((0.101 * sx, 0.0, HZ - 0.005), 0.018, 0.018, 0.006, gold2, rot=(0, RAD(90), 0), group=H)
    cyl(tuple(hand + V(0, -0.01, -0.2)), 0.015, 0.015, 0.95, mat("Madera", (0.45, 0.28, 0.15)), group=B)
    sphere(tuple(hand + V(0, -0.01, 0.3)), 0.045, gold, group=B)
    for i in range(4):
        box(tuple(hand + V(0, -0.01, 0.3)), (0.12, 0.012, 0.012), gold, rot=(0, RAD(45 * i), 0), group=B)

elif NAME == "Aldeano_Pescador":
    skin = mat("Piel", (0.64, 0.40, 0.26)); hair = mat("Pelo", PELO); net = mat("Red", (0.78, 0.62, 0.36))
    fish = mat("Pez", (0.55, 0.70, 0.80))
    H = head(skin, hair, PELO, jaw=0.9, smile=1.0, nose=0.9, paint=(0.75, 0.12, 0.08))
    B = bust(skin, None, broad=1.0, bare=True)
    arm(skin, -1, None, 1.0, "abajo", group=B)
    hand = arm(skin, 1, None, 1.0, "arriba", group=B)
    torus((0, 0, HZ + 0.06), 0.098, 0.016, mat("Vincha", (0.75, 0.15, 0.1)), scale=(1, 1.05, 1), group=H)
    necklace(mat("Concha", (0.95, 0.9, 0.8)), r=0.11, n=13, bead=0.017, group=B)
    sphere((0, -0.12, HZ - 0.3), 1.0, mat("Mullu", (0.88, 0.32, 0.26)), scale=(0.035, 0.015, 0.045), group=B)
    tube([V(-0.16, -0.06, HZ - 0.2), V(-0.02, -0.15, HZ - 0.4), V(0.16, -0.1, HZ - 0.62)], 0.016, net, group=B)   # cuerda de pesca
    for k in range(4):
        sphere(tuple(V(-0.16, -0.06, HZ - 0.2).lerp(V(0.16, -0.1, HZ - 0.62), 0.2 + k * 0.2) + V(0, -0.06, 0)), 0.02, mat("Flotador", (0.9, 0.8, 0.5)), group=B)
    torus((0, -0.01, HZ - 0.68), 0.15, 0.02, mat("Faja", (0.75, 0.15, 0.1)), scale=(1, 0.7, 1), group=B)
    sphere(tuple(hand + V(0.02, -0.03, 0.1)), 1.0, fish, scale=(0.02, 0.04, 0.11), seg=16, rings=10, group=B)
    for sx2 in (1, -1):
        box(tuple(hand + V(0.02 + 0.025 * sx2, -0.03, 0.27)), (0.05, 0.01, 0.025), fish, rot=(0, RAD(35 * sx2), 0), group=B)
    box(tuple(hand + V(0.02, -0.06, 0.12)), (0.01, 0.008, 0.16), mat("Lomo", (0.3, 0.42, 0.55)), group=B)
    sphere(tuple(hand + V(0.02, -0.065, 0.02)), 0.008, mat("Ojo", (0.06, 0.035, 0.03), flat=True), group=B)

elif NAME == "Aldeana_Agricultora":
    skin = mat("Piel", (0.70, 0.46, 0.32)); hair = mat("Pelo", PELO)
    green = mat("Verde", (0.22, 0.50, 0.32)); brown = mat("Anaku", (0.34, 0.21, 0.14)); red = mat("Rojo", (0.76, 0.16, 0.10))
    ocre = mat("Ocre", (0.9, 0.65, 0.2)); gold = mat("Oro", ORO)
    H = head(skin, hair, PELO, female=True, jaw=0.75, smile=0.6, hair="trenzas")
    B = bust(skin, brown, broad=0.92, female=True)
    arm(skin, -1, green, 0.92, "abajo", group=B)
    hand = arm(skin, 1, green, 0.92, "pecho", group=B)
    sphere((0, 0.04, HZ - 0.29), 1.0, green, scale=(0.24, 0.155, 0.16), cut=lambda c: c.y < -0.55 and c.z < 0.3, group=B)
    for i, mm in enumerate((red, ocre, red)):
        torus((0, 0.04, HZ - 0.36 - i * 0.025), 0.2, 0.006, mm, scale=(1.15, 0.75, 1), group=B)
    cyl((0, -0.16, HZ - 0.3), 0.022, 0.022, 0.01, gold, rot=(RAD(85), 0, 0), group=B)
    cyl((0.0, -0.16, HZ - 0.25), 0.004, 0.004, 0.11, gold, rot=(RAD(20), 0, 0), group=B)
    cyl((0, 0.012, HZ - 0.6), 0.19, 0.25, 0.4, brown, scale=(1, 0.64, 1), verts=40, group=B)
    torus((0, 0.012, HZ - 0.58), 0.16, 0.02, red, scale=(1.12, 0.72, 1), group=B)
    sphere(tuple(hand + V(0.0, -0.045, 0.08)), 1.0, mat("Maiz", (0.96, 0.8, 0.22)), scale=(0.032, 0.032, 0.09), seg=12, rings=10, group=B)
    for i in range(3):
        sphere(tuple(hand + V(0.015 * (i - 1), -0.03, -0.02)), 1.0, mat("Panca", (0.8, 0.74, 0.46)), scale=(0.02, 0.01, 0.07), rot=(0, RAD(25 * (i - 1)), 0), group=B)
    for sx in (1, -1):
        sphere((0.088 * sx, -0.01, HZ - 0.045), 0.016, gold, group=H)

elif NAME == "Aldeano_Artesano":
    skin = mat("Piel", (0.62, 0.40, 0.27)); hair = mat("Pelo", PELO)
    ocre = mat("Ocre", (0.82, 0.58, 0.22)); brown = mat("Marron", (0.42, 0.26, 0.15))
    clay = mat("Ceramica", (0.80, 0.46, 0.25))
    H = head(skin, hair, PELO, jaw=1.0, age=0.4, hair="largo", nose=1.15)
    B = bust(skin, ocre, broad=1.0)
    unku(ocre, brown, broad=1.0, group=B)
    arm(skin, -1, ocre, 1.0, "abajo", group=B)
    hand = arm(skin, 1, ocre, 1.0, "arriba", group=B)
    torus((0, 0, HZ + 0.06), 0.098, 0.014, brown, scale=(1, 1.05, 1), group=H)
    pot = hand + V(0.0, -0.06, 0.13)
    sphere(tuple(pot), 1.0, clay, scale=(0.09, 0.09, 0.08), seg=24, rings=14, group=B)
    cyl(tuple(pot + V(0, 0, 0.09)), 0.03, 0.035, 0.06, clay, group=B)
    torus(tuple(pot), 0.089, 0.007, mat("Engobe", (0.96, 0.88, 0.7)), group=B)
    torus(tuple(pot + V(0, 0, 0.035)), 0.079, 0.005, mat("EngobeR", (0.55, 0.12, 0.08)), group=B)
    necklace(mat("Semilla", (0.68, 0.13, 0.1)), r=0.105, n=11, bead=0.013, group=B)

elif NAME == "Aldeana_Tejedora":
    skin = mat("Piel", (0.69, 0.45, 0.31)); hair = mat("Pelo", PELO)
    blue = mat("Azul", (0.18, 0.28, 0.58)); red = mat("Rojo", (0.76, 0.15, 0.11)); white = mat("Manto", (0.95, 0.93, 0.86))
    ocre = mat("Ocre", (0.9, 0.65, 0.2)); wool = mat("Lana", (0.93, 0.89, 0.8))
    H = head(skin, hair, PELO, female=True, jaw=0.7, age=0.6, smile=0.3, hair="corto")
    B = bust(skin, blue, broad=0.92, female=True)
    arm(skin, -1, blue, 0.92, "abajo", group=B)
    hand = arm(skin, 1, blue, 0.92, "arriba", group=B)
    sphere((0, 0.02, HZ + 0.03), 1.0, white, scale=(0.115, 0.12, 0.12), cut=lambda c: c.y < -0.2 and c.z < 0.5, group=H)
    for sx in (1, -1):
        tube([V(0.1 * sx, 0.0, HZ + 0.02), V(0.13 * sx, 0.04, HZ - 0.15), V(0.18 * sx, 0.06, HZ - 0.3)], 0.035, white, r_end=0.05, group=H)
    for i in range(5):
        box((-0.06 + i * 0.03, -0.1, HZ + 0.075), (0.026, 0.01, 0.014), [red, ocre][i % 2], group=H)
    sphere((0, 0.04, HZ - 0.28), 1.0, red, scale=(0.22, 0.15, 0.14), cut=lambda c: c.y < -0.55 and c.z < 0.3, group=B)
    cyl(tuple(hand + V(0, -0.02, 0.05)), 0.006, 0.006, 0.36, mat("Madera", (0.45, 0.28, 0.15)), rot=(RAD(15), 0, 0), group=B)
    sphere(tuple(hand + V(0, -0.035, 0.13)), 0.055, wool, seg=16, rings=12, group=B)
    tube([hand + V(0, -0.04, 0.18), hand + V(0.15, -0.05, 0.26), hand + V(0.25, -0.04, 0.2)], 0.004, wool, group=B)
    necklace(mat("Chaquira", (0.85, 0.2, 0.15)), r=0.1, n=13, bead=0.011, group=B)
else:
    raise SystemExit("Retrato desconocido: " + NAME)

def scale_group(objs, pivot, k):
    M = Matrix.Translation(pivot) @ Matrix.Scale(k, 4) @ Matrix.Translation(-pivot)
    for o in objs: o.data.transform(M)
scale_group(H, V(0, 0.01, HZ - 0.11), 1.22)
for o in H: o.data.transform(Matrix.Translation(V(0, 0, -0.03)))   # cuello más corto
rotate_group(H, V(0, 0.01, HZ - 0.12), pose_head)
rotate_group(OBJS, V(0, 0, HZ - 0.5), (0, 0, twist))

# ================================================================== Pasadas de render
cam_data = bpy.data.cameras.new("Cam"); cam = bpy.data.objects.new("Cam", cam_data); scene.collection.objects.link(cam)
scene.camera = cam
cam_data.type = "ORTHO"; cam_data.ortho_scale = 0.98
target = V(0.02, 0, HZ - 0.2)
a = RAD(-24)
cam.location = target + V(math.sin(a) * 4, -math.cos(a) * 4, 0.25)
cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()

scene.render.engine = "CYCLES"; scene.cycles.device = "CPU"; scene.cycles.use_denoising = False
scene.render.resolution_x = RES_X; scene.render.resolution_y = RES_Y
scene.render.film_transparent = True
scene.view_settings.view_transform = "Standard"
scene.render.image_settings.file_format = "PNG"; scene.render.image_settings.color_mode = "RGBA"
world = bpy.data.worlds.new("W"); scene.world = world; world.color = (0, 0, 0)

def lin(c): return tuple(x ** 2.2 for x in c)

def set_materials(mode):
    for i, o in enumerate(OBJS): o.pass_index = i + 1
    for o in OBJS:
        if "skin_of" in o: o.pass_index = bpy.data.objects[o["skin_of"]].pass_index
    for m in bpy.data.materials:
        if "base" not in m: continue
        m.use_nodes = True
        nt = m.node_tree; nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        e = nt.nodes.new("ShaderNodeEmission")
        nt.links.new(e.outputs[0], out.inputs[0])
        if mode == "color":
            e.inputs["Color"].default_value = (*lin(tuple(m["base"])), 1)
        elif mode == "light":
            if m.name == "M_Brillo":
                e.inputs["Color"].default_value = (1, 1, 1, 1)
            else:
                d = nt.nodes.new("ShaderNodeBsdfDiffuse"); d.inputs["Color"].default_value = (0.8, 0.8, 0.8, 1)
                nt.links.new(d.outputs[0], out.inputs[0])
        elif mode == "normal":
            geo = nt.nodes.new("ShaderNodeNewGeometry")
            vt = nt.nodes.new("ShaderNodeVectorTransform"); vt.vector_type = "NORMAL"
            vt.convert_from = "WORLD"; vt.convert_to = "CAMERA"
            mp = nt.nodes.new("ShaderNodeVectorMath"); mp.operation = "MULTIPLY_ADD"
            mp.inputs[1].default_value = (0.5, 0.5, 0.5); mp.inputs[2].default_value = (0.5, 0.5, 0.5)
            nt.links.new(geo.outputs["Normal"], vt.inputs[0]); nt.links.new(vt.outputs[0], mp.inputs[0])
            nt.links.new(mp.outputs[0], e.inputs["Color"])
        elif mode == "id":
            oi = nt.nodes.new("ShaderNodeObjectInfo")
            md = nt.nodes.new("ShaderNodeMath"); md.operation = "MODULO"; md.inputs[1].default_value = 16.0
            d1 = nt.nodes.new("ShaderNodeMath"); d1.operation = "DIVIDE"; d1.inputs[1].default_value = 16.0
            fl = nt.nodes.new("ShaderNodeMath"); fl.operation = "DIVIDE"; fl.inputs[1].default_value = 16.0
            fl2 = nt.nodes.new("ShaderNodeMath"); fl2.operation = "FLOOR"
            d2 = nt.nodes.new("ShaderNodeMath"); d2.operation = "DIVIDE"; d2.inputs[1].default_value = 16.0
            comb = nt.nodes.new("ShaderNodeCombineColor")
            nt.links.new(oi.outputs["Object Index"], md.inputs[0]); nt.links.new(md.outputs[0], d1.inputs[0])
            nt.links.new(oi.outputs["Object Index"], fl.inputs[0]); nt.links.new(fl.outputs[0], fl2.inputs[0])
            nt.links.new(fl2.outputs[0], d2.inputs[0])
            nt.links.new(d1.outputs[0], comb.inputs[0]); nt.links.new(d2.outputs[0], comb.inputs[1])
            nt.links.new(comb.outputs[0], e.inputs["Color"])
        elif mode == "depth":
            cd = nt.nodes.new("ShaderNodeCameraData")
            mp = nt.nodes.new("ShaderNodeMapRange")
            mp.inputs["From Min"].default_value = 3.4; mp.inputs["From Max"].default_value = 4.6
            nt.links.new(cd.outputs["View Z Depth"], mp.inputs["Value"]); nt.links.new(mp.outputs[0], e.inputs["Color"])

LIGHTS = {}
def add_sun(name, rot, energy):
    d = bpy.data.lights.new(name, "SUN"); d.energy = energy; d.angle = RAD(2)
    o = bpy.data.objects.new(name, d); scene.collection.objects.link(o); o.rotation_euler = rot
    LIGHTS[name] = o
add_sun("Llave", (RAD(48), RAD(0), RAD(-55)), 3.0)
add_sun("Borde", (RAD(-75), RAD(0), RAD(-30)), 3.0)

def render(mode, path, samples, lights=()):
    set_materials(mode)
    for n, o in LIGHTS.items(): o.hide_render = n not in lights
    scene.cycles.samples = samples
    scene.cycles.filter_width = 0.01 if mode in ("id", "normal", "depth") else 1.0
    scene.view_settings.view_transform = "Raw" if mode in ("id", "normal", "depth") else "Standard"
    scene.render.filepath = os.path.join(OUT, f"{NAME}_{path}.png")
    bpy.ops.render.render(write_still=True)

render("color", "color", 4)
render("id", "id", 1)
render("normal", "normal", 1)
render("depth", "depth", 1)
render("light", "llave", 48, ("Llave",))
render("light", "borde", 32, ("Borde",))
print("OK pasadas")
