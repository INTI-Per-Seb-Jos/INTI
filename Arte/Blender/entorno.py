"""
INTI — Entorno v1 (estilo PS2, low-poly, caras planas).
Árboles de la costa norte (algarrobo, huarango, molle), rocas y plantas recolectables.
Cada modelo se exporta a su propio FBX. Base en z=0. Unidades: metros.
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/home/claude/blender/entorno"
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

PAL = {
    "Corteza":      (0.32, 0.22, 0.14),
    "CortezaOsc":   (0.22, 0.15, 0.10),
    "CortezaClara": (0.45, 0.36, 0.26),
    "Hoja1":        (0.20, 0.36, 0.14),
    "Hoja2":        (0.27, 0.44, 0.17),
    "Hoja3":        (0.35, 0.50, 0.20),
    "HojaSeca":     (0.48, 0.50, 0.22),
    "Molle1":       (0.32, 0.50, 0.24),
    "Molle2":       (0.40, 0.58, 0.28),
    "Baya":         (0.75, 0.15, 0.20),
    "Roca1":        (0.47, 0.44, 0.40),
    "Roca2":        (0.38, 0.36, 0.33),
    "Musgo":        (0.36, 0.42, 0.22),
    "Maguey1":      (0.36, 0.52, 0.42),
    "Maguey2":      (0.44, 0.60, 0.48),
    "PapaHoja":     (0.20, 0.40, 0.16),
    "FlorBlanca":   (0.92, 0.90, 0.85),
    "FlorMorada":   (0.55, 0.35, 0.70),
    "Camote":       (0.25, 0.45, 0.18),
    "CamoteFlor":   (0.80, 0.55, 0.85),
    "Tierra":       (0.40, 0.30, 0.20),
}
MATS = {}
for n, c in PAL.items():
    m = bpy.data.materials.new("INTI_" + n)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Roughness"].default_value = 0.9
    m.diffuse_color = (*c, 1)
    MATS[n] = m

def new_obj(name):
    me = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob

def finish(ob, bm, mats):
    """mats: lista de nombres; cada cara ya tiene su material_index."""
    bm.to_mesh(ob.data); bm.free()
    for n in mats:
        ob.data.materials.append(MATS[n])
    for p in ob.data.polygons:
        p.use_smooth = False
    return ob

def add_cyl(bm, a, b, r0, r1, sides, mat_index):
    """Tronco/rama: cilindro cónico de a a b."""
    a, b = Vector(a), Vector(b)
    axis = (b - a)
    up = axis.normalized()
    side = up.orthogonal().normalized()
    side2 = up.cross(side)
    ring0, ring1 = [], []
    for i in range(sides):
        ang = 2 * math.pi * i / sides
        d = side * math.cos(ang) + side2 * math.sin(ang)
        ring0.append(bm.verts.new(a + d * r0))
        ring1.append(bm.verts.new(b + d * r1))
    for i in range(sides):
        j = (i + 1) % sides
        f = bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        f.material_index = mat_index
    top = bm.faces.new(ring1); top.material_index = mat_index
    return ring1

def add_blob(bm, center, radius, scale, seed, mats_idx, subdiv=1, rough=0.25):
    """Copa de hojas / roca: icosfera deformada, cada cara con un tono al azar."""
    rnd = random.Random(seed)
    tmp = bmesh.new()
    bmesh.ops.create_icosphere(tmp, subdivisions=subdiv, radius=radius)
    for v in tmp.verts:
        v.co *= 1.0 + rnd.uniform(-rough, rough)
        v.co = Vector((v.co.x * scale[0], v.co.y * scale[1], v.co.z * scale[2])) + Vector(center)
    vmap = {}
    for v in tmp.verts:
        vmap[v] = bm.verts.new(v.co)
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v] for v in f.verts])
        nf.material_index = rnd.choice(mats_idx)
    tmp.free()

def branchy_trunk(bm, base, height, lean, branches, rnd, r_base, mat):
    """Tronco torcido con ramas; devuelve las puntas de las ramas (para poner copas)."""
    tips = []
    p0 = Vector(base)
    segs = 3
    pts = [p0]
    for s in range(1, segs + 1):
        k = s / segs
        pts.append(Vector((lean[0] * k + rnd.uniform(-0.15, 0.15), lean[1] * k + rnd.uniform(-0.15, 0.15), height * k)))
    for s in range(segs):
        r0 = r_base * (1 - 0.25 * s); r1 = r_base * (1 - 0.25 * (s + 1))
        add_cyl(bm, pts[s], pts[s + 1], r0, r1, 6, mat)
    top = pts[-1]
    for i in range(branches):
        ang = 2 * math.pi * i / branches + rnd.uniform(-0.4, 0.4)
        length = rnd.uniform(1.0, 1.8)
        start = pts[-2].lerp(top, rnd.uniform(0.3, 0.9))
        end = start + Vector((math.cos(ang) * length, math.sin(ang) * length, rnd.uniform(0.4, 1.1)))
        add_cyl(bm, start, end, r_base * 0.45, r_base * 0.25, 5, mat)
        tips.append(end)
    tips.append(top)
    return tips

MODELS = []

# ------------------------------------------------------------------ Árboles
def algarrobo(name, seed):
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    tips = branchy_trunk(bm, (0, 0, 0), rnd.uniform(2.2, 2.8), (rnd.uniform(-0.6, 0.6), rnd.uniform(-0.6, 0.6)), 4, rnd, 0.28, 0)
    for t in tips:   # copa ancha, achatada, en varias masas
        add_blob(bm, t + Vector((0, 0, 0.35)), rnd.uniform(0.9, 1.3), (1.4, 1.4, 0.65), rnd.random() * 1000, [1, 2, 3], subdiv=1, rough=0.25)
    finish(ob, bm, ["Corteza", "Hoja1", "Hoja2", "Hoja3"])
    MODELS.append(ob)

def huarango(name, seed):
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    tips = branchy_trunk(bm, (0, 0, 0), 3.4, (rnd.uniform(-0.4, 0.4), rnd.uniform(-0.4, 0.4)), 5, rnd, 0.3, 0)
    top = tips[-1]
    # copa en "sombrilla": capas planas y anchas, más una de hojas secas
    add_blob(bm, top + Vector((0, 0, 0.6)), 2.2, (1.5, 1.5, 0.28), seed + 1, [1, 2], subdiv=1, rough=0.2)
    add_blob(bm, top + Vector((0.4, -0.3, 1.0)), 1.6, (1.4, 1.4, 0.25), seed + 2, [2, 3, 4], subdiv=1, rough=0.2)
    for t in tips[:-1]:
        add_blob(bm, t + Vector((0, 0, 0.2)), 0.8, (1.3, 1.3, 0.45), rnd.random() * 1000, [1, 2, 3], subdiv=1, rough=0.25)
    finish(ob, bm, ["CortezaOsc", "Hoja1", "Hoja2", "Hoja3", "HojaSeca"])
    MODELS.append(ob)

def molle(name, seed):
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    tips = branchy_trunk(bm, (0, 0, 0), 2.6, (rnd.uniform(-0.3, 0.3), rnd.uniform(-0.3, 0.3)), 3, rnd, 0.24, 0)
    top = tips[-1]
    # copa redonda y "llorona" (cae hacia abajo), verde claro con bayas rojas
    add_blob(bm, top + Vector((0, 0, 0.3)), 1.6, (1.1, 1.1, 1.0), seed + 1, [1, 2], subdiv=1, rough=0.22)
    for i in range(7):
        a = 2 * math.pi * i / 7
        add_blob(bm, top + Vector((math.cos(a) * 1.4, math.sin(a) * 1.4, -0.7)), 0.7, (0.8, 0.8, 1.4), seed + 10 + i, [1, 2], subdiv=1, rough=0.3)
    for i in range(14):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(1.2, 1.9)
        add_blob(bm, top + Vector((math.cos(a) * r, math.sin(a) * r, rnd.uniform(-1.0, 0.6))), 0.09, (1, 1, 1), seed + 30 + i, [3], subdiv=0, rough=0.0)
    finish(ob, bm, ["CortezaClara", "Molle1", "Molle2", "Baya"])
    MODELS.append(ob)

algarrobo("Arbol_Algarrobo_A", 11)
algarrobo("Arbol_Algarrobo_B", 23)
huarango("Arbol_Huarango", 37)
molle("Arbol_Molle", 41)

# ------------------------------------------------------------------ Rocas
def roca(name, seed, scale):
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    add_blob(bm, (0, 0, 0), 0.8, scale, seed, [0, 1], subdiv=1, rough=0.3)
    if rnd.random() < 0.8:  # roca pequeña al lado
        add_blob(bm, (scale[0] * 0.8, rnd.uniform(-0.4, 0.4), -0.1), 0.35, (1.2, 1.0, 0.8), seed + 5, [0, 1], subdiv=1, rough=0.3)
    # Apoyar en el suelo y poner musgo en las caras de arriba
    minz = min(v.co.z for v in bm.verts)
    for v in bm.verts:
        v.co.z -= minz + 0.08
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z > 0.75 and rnd.random() < 0.55:
            f.material_index = 2
    finish(ob, bm, ["Roca1", "Roca2", "Musgo"])
    MODELS.append(ob)

roca("Roca_A", 101, (1.0, 0.85, 0.6))
roca("Roca_B", 202, (0.8, 0.8, 0.9))
roca("Roca_C", 303, (1.3, 0.7, 0.45))

# ------------------------------------------------------------------ Plantas recolectables
def maguey(name, seed):
    """Da fibra: roseta de hojas largas y puntiagudas."""
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    n = 13
    for i in range(n):
        a = 2 * math.pi * i / n + rnd.uniform(-0.15, 0.15)
        tilt = rnd.uniform(0.45, 1.1)
        length = rnd.uniform(0.7, 1.0)
        d = Vector((math.cos(a), math.sin(a), 0))
        tip = d * math.cos(tilt) * length + Vector((0, 0, math.sin(tilt) * length))
        side = Vector((-d.y, d.x, 0)) * 0.09
        base = Vector((0, 0, 0.05)) + d * 0.08
        v0 = bm.verts.new(base - side); v1 = bm.verts.new(base + side)
        v2 = bm.verts.new(base + Vector((0, 0, 0.06))); v3 = bm.verts.new(tip)
        mi = rnd.choice([0, 1])
        for tri in ((v0, v1, v3), (v1, v2, v3), (v2, v0, v3)):
            f = bm.faces.new(tri); f.material_index = mi
    finish(ob, bm, ["Maguey1", "Maguey2"])
    MODELS.append(ob)

def mata_papa(name, seed):
    """Puede dar papa: matita redonda con flores blancas y moradas."""
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    for i in range(6):
        a = 2 * math.pi * i / 6
        add_blob(bm, (math.cos(a) * 0.22, math.sin(a) * 0.22, 0.25 + rnd.uniform(0, 0.12)), 0.2, (1, 1, 0.8), seed + i, [0], subdiv=1, rough=0.25)
    add_blob(bm, (0, 0, 0.42), 0.22, (1, 1, 0.8), seed + 9, [0], subdiv=1, rough=0.25)
    for i in range(9):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.1, 0.35)
        add_blob(bm, (math.cos(a) * r, math.sin(a) * r, rnd.uniform(0.45, 0.6)), 0.045, (1, 1, 1), seed + 20 + i, [rnd.choice([1, 2])], subdiv=0, rough=0)
    finish(ob, bm, ["PapaHoja", "FlorBlanca", "FlorMorada"])
    MODELS.append(ob)

def camote(name, seed):
    """Puede dar camote: guía rastrera de hojas, baja y extendida, con flores lilas."""
    rnd = random.Random(seed)
    ob = new_obj(name); bm = bmesh.new()
    for i in range(12):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.0, 0.6)
        add_blob(bm, (math.cos(a) * r, math.sin(a) * r, 0.1), 0.16, (1.2, 1.2, 0.45), seed + i, [0], subdiv=1, rough=0.2)
    for i in range(5):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.1, 0.5)
        add_blob(bm, (math.cos(a) * r, math.sin(a) * r, 0.2), 0.05, (1, 1, 1), seed + 40 + i, [1], subdiv=0, rough=0)
    finish(ob, bm, ["Camote", "CamoteFlor"])
    MODELS.append(ob)

maguey("Planta_Maguey", 501)
mata_papa("Planta_Papa", 602)
camote("Planta_Camote", 703)

for ob in MODELS:
    if ob.name.startswith("Planta_Papa") or ob.name.startswith("Planta_Camote"):
        ob.data.transform(Matrix.Scale(1.4, 4))

# ------------------------------------------------------------------ Exportar cada modelo
for ob in MODELS:
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print(f"{ob.name}: {tris} triángulos")
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, ob.name + ".fbx"), use_selection=True,
        apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        object_types={"MESH"}, mesh_smooth_type="FACE", bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Entorno.blend"))

# ------------------------------------------------------------------ Vista previa: todos en fila
if "--preview" in sys.argv:
    # Solo para la vista previa: mismos colores que mostrará Unity (sRGB → lineal)
    for n, m in MATS.items():
        c = PAL[n]
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (c[0] ** 2.2, c[1] ** 2.2, c[2] ** 2.2, 1)
    x = 0.0
    spacing = {"Arbol": 5.5, "Roca": 2.8, "Planta": 1.8}
    prev = None
    for ob in MODELS:
        kind = ob.name.split("_")[0]
        if prev is not None:
            x += (spacing[prev] + spacing[kind]) * 0.5
        ob.location = (x, 0, 0)
        prev = kind
    world = bpy.data.worlds.new("W"); scene.world = world
    world.color = (0.35, 0.34, 0.32)
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), math.radians(8), math.radians(-30)))
    bpy.context.active_object.data.energy = 3.5
    bpy.ops.mesh.primitive_plane_add(size=200, location=(x / 2, 0, 0))
    g = bpy.context.active_object
    gm = bpy.data.materials.new("Suelo"); gm.diffuse_color = (0.36, 0.47, 0.22, 1)
    gm.use_nodes = True; gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.36**2.2, 0.47**2.2, 0.22**2.2, 1)
    g.data.materials.append(gm)
    scene.render.engine = "CYCLES"; scene.cycles.samples = 24; scene.cycles.device = "CPU"
    scene.render.resolution_x = 1800; scene.render.resolution_y = 700
    scene.view_settings.view_transform = "Standard"
    bpy.ops.object.camera_add(); cam = bpy.context.active_object; scene.camera = cam
    cam.data.type = "ORTHO"; cam.data.ortho_scale = x + 7
    cam.location = (x / 2, -30, 10)
    cam.rotation_euler = (Vector((x / 2, 0, 2.2)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, "preview_entorno.png")
    bpy.ops.render.render(write_still=True)
print("OK")
