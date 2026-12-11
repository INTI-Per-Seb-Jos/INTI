"""
INTI — Edificaciones v1 (estilo PS2, low-poly). Costa norte, siglo XVI:
adobe, quincha, techo de paja (totora), piedra y madera de algarrobo.
Pivote en la base, centrado. En Blender el frente es -Y (en Unity queda hacia +Z).
Tamaños iguales a los del juego (PieceDatabase).
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/home/claude/blender/edificios"
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

PAL = {
    "Adobe1": (0.66, 0.50, 0.36), "Adobe2": (0.60, 0.45, 0.32), "Adobe3": (0.72, 0.56, 0.40),
    "Barro": (0.50, 0.38, 0.27), "Piedra1": (0.48, 0.46, 0.43), "Piedra2": (0.38, 0.37, 0.35),
    "Madera": (0.42, 0.29, 0.18), "MaderaOsc": (0.28, 0.19, 0.12),
    "Paja1": (0.78, 0.66, 0.40), "Paja2": (0.68, 0.56, 0.32), "Paja3": (0.58, 0.47, 0.27),
    "Tierra": (0.36, 0.26, 0.17), "TierraOsc": (0.26, 0.18, 0.12), "Ceniza": (0.30, 0.29, 0.28),
    "Estera": (0.70, 0.60, 0.38), "LanaRoja": (0.70, 0.15, 0.12), "LanaAmarilla": (0.90, 0.68, 0.15),
    "LanaVerde": (0.18, 0.45, 0.30), "LanaBlanca": (0.90, 0.88, 0.82), "Brote": (0.30, 0.55, 0.20),
    "Hoja": (0.22, 0.45, 0.16),
}
MATS = {}
for n, c in PAL.items():
    m = bpy.data.materials.new("INTI_" + n)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Roughness"].default_value = 0.92
    m.diffuse_color = (*c, 1)
    MATS[n] = m

class Model:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.mats = []
    def mi(self, matname):
        if matname not in self.mats: self.mats.append(matname)
        return self.mats.index(matname)
    def box(self, center, size, mat, rot_z=0.0, rot_x=0.0):
        r = bmesh.ops.create_cube(self.bm, size=1.0)
        M = Matrix.Translation(Vector(center)) @ Matrix.Rotation(rot_z, 4, 'Z') @ Matrix.Rotation(rot_x, 4, 'X') @ Matrix.Diagonal((*size, 1))
        bmesh.ops.transform(self.bm, matrix=M, verts=r["verts"])
        idx = self.mi(mat)
        for f in {f for v in r["verts"] for f in v.link_faces}: f.material_index = idx
    def cyl(self, a, b, r0, r1, sides, mat, cap=True):
        a, b = Vector(a), Vector(b)
        up = (b - a).normalized(); s1 = up.orthogonal().normalized(); s2 = up.cross(s1)
        ring0, ring1 = [], []
        for i in range(sides):
            ang = 2 * math.pi * i / sides
            d = s1 * math.cos(ang) + s2 * math.sin(ang)
            ring0.append(self.bm.verts.new(a + d * r0)); ring1.append(self.bm.verts.new(b + d * r1))
        idx = self.mi(mat)
        for i in range(sides):
            j = (i + 1) % sides
            self.bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i])).material_index = idx
        if cap:
            if r1 > 0.001: self.bm.faces.new(ring1).material_index = idx
            self.bm.faces.new(list(reversed(ring0))).material_index = idx
    def stone(self, center, size, mat, seed):
        rnd = random.Random(seed)
        tmp = bmesh.new(); bmesh.ops.create_icosphere(tmp, subdivisions=1, radius=1.0)
        vm = {}
        for v in tmp.verts:
            co = v.co * (1 + rnd.uniform(-0.25, 0.25))
            vm[v] = self.bm.verts.new(Vector((co.x * size[0], co.y * size[1], co.z * size[2])) + Vector(center))
        idx = self.mi(mat)
        for f in tmp.faces: self.bm.faces.new([vm[v] for v in f.verts]).material_index = idx
        tmp.free()
    def pyramid(self, base_center, half_x, half_y, height, mat, overhang=0.0, layers=1, mats=None):
        """Techo de paja a cuatro aguas (pirámide), opcionalmente en capas de tonos distintos."""
        bc = Vector(base_center)
        for L in range(layers):
            k = L / max(1, layers)
            hx = (half_x + overhang) * (1 - k * 0.15); hy = (half_y + overhang) * (1 - k * 0.15)
            z0 = bc.z + height * k * 0.35
            pts = [self.bm.verts.new(bc + Vector((sx * hx, sy * hy, z0 - bc.z))) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            apex = self.bm.verts.new(bc + Vector((0, 0, height)))
            idx = self.mi((mats[L % len(mats)]) if mats else mat)
            for i in range(4):
                self.bm.faces.new((pts[i], pts[(i + 1) % 4], apex)).material_index = idx
            self.bm.faces.new(list(reversed(pts))).material_index = idx
    def finish(self):
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        ob = bpy.data.objects.new(self.name, me); bpy.context.collection.objects.link(ob)
        for n in self.mats: me.materials.append(MATS[n])
        for p in me.polygons: p.use_smooth = False
        return ob

MODELS = []
rnd = random.Random(7)

# ------------------------------------------------------------------ Piso (2 × 0.2 × 2): baldosas de adobe con borde de piedra
m = Model("Pieza_Piso")
m.box((0, 0, 0.07), (2.0, 2.0, 0.14), "Barro")
for i in range(4):
    for j in range(4):
        x = -0.75 + i * 0.5; y = -0.75 + j * 0.5
        m.box((x, y, 0.16), (0.46, 0.46, 0.06 + rnd.uniform(0, 0.02)), rnd.choice(["Adobe1", "Adobe2", "Adobe3"]))
MODELS.append(m.finish())

# ------------------------------------------------------------------ Pared (2 × 2.2 × 0.2): adobe sobre cimiento de piedra, viga arriba
m = Model("Pieza_Pared")
m.box((0, 0, 1.1), (1.96, 0.16, 2.2), "Barro")                    # núcleo (mortero)
for i in range(5):                                                 # cimiento de piedras
    m.stone((-0.8 + i * 0.4, 0, 0.17), (0.21, 0.13, 0.17), rnd.choice(["Piedra1", "Piedra2"]), 100 + i)
row_h = 0.2
for r in range(9):                                                 # adobes en hileras trabadas
    z = 0.38 + r * row_h + row_h / 2
    off = 0.2 if r % 2 else 0.0
    x = -1.0 + off
    while x < 0.99:
        w = min(0.4, 1.0 - x)
        if x + w > -0.99 and w > 0.05:
            xa, xb = max(-1.0, x), min(1.0, x + w)
            m.box(((xa + xb) / 2, 0, z), (xb - xa - 0.03, 0.2, row_h - 0.03), rnd.choice(["Adobe1", "Adobe2", "Adobe3"]))
        x += 0.4
m.box((0, 0, 2.17), (2.0, 0.24, 0.1), "Madera")                   # viga
MODELS.append(m.finish())

# ------------------------------------------------------------------ Techo (2.2 × 0.15 × 2.2): paja sobre vigas
m = Model("Pieza_Techo")
for x in (-0.7, 0.0, 0.7):
    m.box((x, 0, 0.03), (0.1, 2.2, 0.08), "MaderaOsc")
m.box((0, 0, 0.11), (2.2, 2.2, 0.1), "Paja2")
for i in range(11):                                                # mechones de paja en el borde y encima
    for side in (-1, 1):
        x = -1.0 + i * 0.2
        m.box((x, side * 1.08, 0.12), (0.18, 0.12, 0.08), rnd.choice(["Paja1", "Paja3"]), rot_x=side * 0.3)
        m.box((side * 1.08, x, 0.12), (0.12, 0.18, 0.08), rnd.choice(["Paja1", "Paja3"]), rot_z=0, rot_x=0)
for i in range(18):
    m.box((rnd.uniform(-0.9, 0.9), rnd.uniform(-0.9, 0.9), 0.17), (0.35, 0.08, 0.04), rnd.choice(["Paja1", "Paja3"]), rot_z=rnd.uniform(0, 3.14))
MODELS.append(m.finish())

# ------------------------------------------------------------------ Fogón (1.2 × 0.4 × 1.2): anillo de piedras, leña cruzada, ceniza
m = Model("Pieza_Fogon")
m.cyl((0, 0, 0), (0, 0, 0.05), 0.5, 0.48, 10, "Ceniza")
for i in range(9):
    a = 2 * math.pi * i / 9
    m.stone((math.cos(a) * 0.5, math.sin(a) * 0.5, 0.1), (0.14, 0.12, 0.12), rnd.choice(["Piedra1", "Piedra2"]), 200 + i)
for k in range(4):
    a = k * math.pi / 4 + 0.2
    d = Vector((math.cos(a), math.sin(a), 0))
    m.cyl(-d * 0.32 + Vector((0, 0, 0.08)), d * 0.32 + Vector((0, 0, 0.16 + 0.03 * k)), 0.045, 0.04, 5, "MaderaOsc")
MODELS.append(m.finish())

# ------------------------------------------------------------------ Cama (1.1 × 0.5 × 2.1): marco de algarrobo, estera, manta de lana
m = Model("Pieza_Cama")
for sx in (-1, 1):
    for sy in (-1, 1):
        m.box((sx * 0.48, sy * 0.95, 0.15), (0.09, 0.09, 0.3), "MaderaOsc")
    m.box((sx * 0.48, 0, 0.3), (0.08, 2.0, 0.08), "Madera")
for sy in (-1, 1):
    m.box((0, sy * 0.95, 0.3), (1.0, 0.08, 0.08), "Madera")
m.box((0, 0, 0.36), (0.95, 1.95, 0.06), "Estera")
m.box((0, 0.25, 0.42), (0.98, 1.3, 0.06), "LanaRoja")            # manta con franjas andinas
for i, c in enumerate(["LanaAmarilla", "LanaVerde", "LanaBlanca", "LanaAmarilla"]):
    m.box((0, -0.25 + i * 0.32 + 0.1, 0.455), (0.99, 0.07, 0.02), c)
m.box((0, -0.7, 0.45), (0.7, 0.35, 0.12), "LanaBlanca")           # almohada (cabecera hacia -Y)
MODELS.append(m.finish())

# ------------------------------------------------------------------ Tumba: montículo de tierra, piedras y cruz de madera
m = Model("Pieza_Tumba")
m.stone((0, 0, 0.0), (0.5, 0.8, 0.22), "Tierra", 300)
for i in range(10):
    a = 2 * math.pi * i / 10
    m.stone((math.cos(a) * 0.55, math.sin(a) * 0.85, 0.05), (0.1, 0.1, 0.08), rnd.choice(["Piedra1", "Piedra2"]), 310 + i)
m.box((0, 0.7, 0.55), (0.08, 0.08, 1.0), "MaderaOsc")
m.box((0, 0.7, 0.8), (0.5, 0.07, 0.07), "MaderaOsc")
MODELS.append(m.finish())

# ------------------------------------------------------------------ Chacra (3 × 0.25 × 3): surcos de tierra con cerco de palos
m = Model("Pieza_Chacra")
m.box((0, 0, 0.06), (3.0, 3.0, 0.12), "TierraOsc")
for i in range(5):
    y = -1.2 + i * 0.6
    m.box((0, y, 0.17), (2.7, 0.32, 0.12), "Tierra")
for i in range(7):
    t = -1.45 + i * (2.9 / 6)
    for p in ((t, -1.48), (t, 1.48), (-1.48, t), (1.48, t)):
        m.cyl((p[0], p[1], 0), (p[0], p[1], 0.45), 0.035, 0.03, 5, "Madera")
for side in (-1, 1):
    m.box((0, side * 1.48, 0.32), (2.95, 0.04, 0.04), "Madera")
    m.box((side * 1.48, 0, 0.32), (0.04, 2.95, 0.04), "Madera")
MODELS.append(m.finish())

# ------------------------------------------------------------------ Cultivo (crece sobre la chacra; el juego lo escala)
m = Model("Pieza_Cultivo")
for i in range(5):
    y = -1.2 + i * 0.6
    for j in range(7):
        x = -1.2 + j * 0.4
        m.stone((x, y, 0.15), (0.14, 0.14, 0.15), rnd.choice(["Brote", "Hoja"]), 400 + i * 10 + j)
MODELS.append(m.finish())

# ------------------------------------------------------------------ Casa tallán (3.2 × 3.2): adobe, puerta, techo de paja a 4 aguas
m = Model("Casa_Tallan")
W, H = 3.2, 2.2
for sx, sy, sxz, syz in ((0, -1, W, 0.25), (0, 1, W, 0.25), (-1, 0, 0.25, W), (1, 0, 0.25, W)):
    if sy == -1:   # frente con puerta
        m.box((-1.0, -W / 2, H / 2), (1.2, 0.25, H), "Adobe1")
        m.box((1.0, -W / 2, H / 2), (1.2, 0.25, H), "Adobe1")
        m.box((0, -W / 2, H - 0.25), (0.8, 0.25, 0.5), "Adobe2")
        m.box((0, -W / 2 - 0.02, H - 0.52), (1.0, 0.3, 0.08), "Madera")   # dintel
    else:
        m.box((sx * W / 2, sy * W / 2, H / 2), (sxz, syz, H), "Adobe1" if sy else "Adobe2")
for i in range(4):                                      # zócalo de piedra
    a = i * math.pi / 2
    m.box((math.sin(a) * W / 2, math.cos(a) * W / 2, 0.15), (W + 0.06 if i % 2 == 0 else 0.3, 0.3 if i % 2 == 0 else W + 0.06, 0.3), "Piedra2")
m.box((0, 0, H + 0.05), (W + 0.2, W + 0.2, 0.1), "MaderaOsc")
m.pyramid((0, 0, H + 0.1), W / 2, W / 2, 1.5, "Paja2", overhang=0.45, layers=3, mats=["Paja3", "Paja2", "Paja1"])
MODELS.append(m.finish())

# ------------------------------------------------------------------ Collca (almacén): silo redondo de adobe con techo cónico
m = Model("Almacen_Collca")
m.cyl((0, 0, 0), (0, 0, 1.3), 0.85, 0.8, 10, "Adobe3")
m.cyl((0, 0, 0), (0, 0, 0.25), 0.9, 0.9, 10, "Piedra2")
m.box((0, -0.82, 0.55), (0.45, 0.1, 0.7), "MaderaOsc")      # puertita
m.cyl((0, 0, 1.25), (0, 0, 2.2), 1.1, 0.0, 10, "Paja2")
m.cyl((0, 0, 1.2), (0, 0, 1.5), 1.15, 0.95, 10, "Paja3")
MODELS.append(m.finish())

# ------------------------------------------------------------------ Exportar
for ob in MODELS:
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print(f"{ob.name}: {tris} triángulos")
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, ob.name + ".fbx"), use_selection=True,
        apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        object_types={"MESH"}, mesh_smooth_type="FACE", bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Edificios.blend"))

# ------------------------------------------------------------------ Vista previa: una casita armada con piezas + las demás
if "--preview" in sys.argv:
    for n, mm in MATS.items():
        c = PAL[n]; mm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (c[0]**2.2, c[1]**2.2, c[2]**2.2, 1)
    def place(name, loc, rz=0.0):
        src = bpy.data.objects[name]
        o = src.copy(); o.data = src.data; bpy.context.collection.objects.link(o)
        o.location = loc; o.rotation_euler = (0, 0, rz); o.hide_render = False; return o
    for ob in MODELS: ob.hide_render = True
    # Casa de jugador: 2×2 pisos, 3 paredes, techo
    for i in range(2):
        for j in range(2):
            place("Pieza_Piso", (i * 2 - 1, j * 2 - 1, 0))
    for i in range(2):
        place("Pieza_Pared", (i * 2 - 1, 2, 0.2))
        place("Pieza_Pared", (-2, i * 2 - 1, 0.2), math.pi / 2)
        place("Pieza_Pared", (2, i * 2 - 1, 0.2), math.pi / 2)
    for i in range(2):
        for j in range(2):
            place("Pieza_Techo", (i * 2 - 1, j * 2 - 1, 2.45))
    place("Pieza_Cama", (-1.1, 0.6, 0.2))
    place("Pieza_Fogon", (1.0, -2.8, 0))
    place("Pieza_Chacra", (5.2, -1.0, 0))
    c = place("Pieza_Cultivo", (5.2, -1.0, 0.1)); c.scale = (1, 1, 1)
    place("Pieza_Tumba", (3.3, -4.2, 0), 0.3)
    place("Casa_Tallan", (-7.0, 0.5, 0), 0.4)
    place("Almacen_Collca", (-3.8, -4.4, 0))
    world = bpy.data.worlds.new("W"); scene.world = world; world.color = (0.35, 0.34, 0.32)
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(52), math.radians(10), math.radians(-40)))
    bpy.context.active_object.data.energy = 3.5
    bpy.ops.mesh.primitive_plane_add(size=80)
    g = bpy.context.active_object; gm = bpy.data.materials.new("S"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.36**2.2, 0.47**2.2, 0.22**2.2, 1)
    g.data.materials.append(gm)
    scene.render.engine = "CYCLES"; scene.cycles.samples = 32; scene.cycles.device = "CPU"
    scene.render.resolution_x = 1600; scene.render.resolution_y = 900
    scene.view_settings.view_transform = "Standard"
    bpy.ops.object.camera_add(); cam = bpy.context.active_object; scene.camera = cam
    cam.data.lens = 32
    cam.location = (4.0, -16.0, 8.0)
    cam.rotation_euler = (Vector((-1.0, -0.5, 1.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, "preview_edificios.png")
    bpy.ops.render.render(write_still=True)
print("OK")
