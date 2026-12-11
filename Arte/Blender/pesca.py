"""
INTI — Zona de pesca tallán (estilo PS2): muelle de algarrobo, caballitos de totora,
secadero de pescado y matas de totora. Frente = -Y en Blender (+Z en Unity).
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/home/claude/blender/pesca"
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

PAL = {
    "Madera": (0.42, 0.29, 0.18), "MaderaOsc": (0.28, 0.19, 0.12), "MaderaGris": (0.48, 0.44, 0.38),
    "Totora1": (0.72, 0.62, 0.34), "Totora2": (0.62, 0.52, 0.27), "Totora3": (0.55, 0.47, 0.25),
    "TotoraVerde": (0.36, 0.48, 0.20), "TotoraVerde2": (0.45, 0.56, 0.24), "Cuerda": (0.55, 0.44, 0.28),
    "Pez": (0.62, 0.66, 0.70), "PezSeco": (0.62, 0.46, 0.28), "Red": (0.30, 0.26, 0.20),
}
MATS = {}
for n, c in PAL.items():
    m = bpy.data.materials.new("INTI_" + n); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.9
    m.diffuse_color = (*c, 1); MATS[n] = m

class Model:
    def __init__(self, name): self.name = name; self.bm = bmesh.new(); self.mats = []
    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def box(self, c, s, mat, rz=0.0, rx=0.0, ry=0.0):
        r = bmesh.ops.create_cube(self.bm, size=1.0)
        M = Matrix.Translation(Vector(c)) @ Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X') @ Matrix.Diagonal((*s, 1))
        bmesh.ops.transform(self.bm, matrix=M, verts=r["verts"]); i = self.mi(mat)
        for f in {f for v in r["verts"] for f in v.link_faces}: f.material_index = i
    def tube(self, pts, radii, sides, mat):
        """Haz de totora / tronco: anillos a lo largo de una curva."""
        i = self.mi(mat); rings = []
        for k, p in enumerate(pts):
            p = Vector(p)
            d = (Vector(pts[min(k + 1, len(pts) - 1)]) - Vector(pts[max(k - 1, 0)])).normalized()
            s1 = d.orthogonal().normalized(); s2 = d.cross(s1)
            rings.append([self.bm.verts.new(p + (s1 * math.cos(a) + s2 * math.sin(a)) * radii[k])
                          for a in [2 * math.pi * j / sides for j in range(sides)]])
        for k in range(len(rings) - 1):
            for j in range(sides):
                jj = (j + 1) % sides
                self.bm.faces.new((rings[k][j], rings[k][jj], rings[k + 1][jj], rings[k + 1][j])).material_index = i
        self.bm.faces.new(list(reversed(rings[0]))).material_index = i
        self.bm.faces.new(rings[-1]).material_index = i
    def blade(self, base, tip, w, mat):
        base, tip = Vector(base), Vector(tip)
        side = Vector((-(tip - base).y, (tip - base).x, 0)).normalized() * w
        if side.length < 1e-6: side = Vector((w, 0, 0))
        i = self.mi(mat)
        a = self.bm.verts.new(base - side); b = self.bm.verts.new(base + side); t = self.bm.verts.new(tip)
        self.bm.faces.new((a, b, t)).material_index = i
        a2 = self.bm.verts.new(base - side.cross(Vector((0, 0, 1)))); b2 = self.bm.verts.new(base + side.cross(Vector((0, 0, 1)))); t2 = self.bm.verts.new(tip)
        self.bm.faces.new((a2, b2, t2)).material_index = i
    def finish(self):
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        ob = bpy.data.objects.new(self.name, me); bpy.context.collection.objects.link(ob)
        for n in self.mats: me.materials.append(MATS[n])
        for p in me.polygons: p.use_smooth = False
        return ob

MODELS = []; rnd = random.Random(3)

# ------------------------------------------------------------------ Muelle: 6 m hacia -Y, tablas sobre pilotes
m = Model("Muelle")
L = 6.0
for i in range(int(L / 0.3)):
    y = -0.15 - i * 0.3
    m.box((rnd.uniform(-0.03, 0.03), y, 0.3), (1.3 + rnd.uniform(-0.1, 0.1), 0.26, 0.06), rnd.choice(["Madera", "MaderaGris"]), rz=rnd.uniform(-0.03, 0.03))
for sx in (-1, 1):
    m.box((sx * 0.55, -L / 2, 0.22), (0.1, L, 0.1), "MaderaOsc")
    for k in range(4):
        y = -0.4 - k * (L - 0.6) / 3
        m.tube([(sx * 0.6, y, -1.4), (sx * 0.6, y, 0.45)], [0.09, 0.08], 6, "MaderaOsc")
m.tube([(0.6, -L + 0.3, 0.45), (0.6, -L + 0.3, 1.1)], [0.07, 0.06], 6, "MaderaOsc")   # poste para amarrar
m.tube([(0.6, -L + 0.3, 0.9), (0.68, -L + 0.3, 0.88), (0.75, -L + 0.5, 0.5)], [0.025, 0.025, 0.02], 4, "Cuerda")
MODELS.append(m.finish())

# ------------------------------------------------------------------ Caballito de totora: haz alargado con proa curva hacia arriba
def caballito(name, seed):
    r = random.Random(seed)
    m = Model(name)
    n = 9
    pts = []; rad = []
    for k in range(n):
        t = k / (n - 1)
        y = -1.6 + t * 3.2
        z = 0.22 + (max(0, t - 0.6) / 0.4) ** 2 * 0.9          # la proa se levanta
        pts.append((0, y, z)); rad.append(0.24 * (1 - 0.85 * max(0, t - 0.55) / 0.45) * (0.75 + 0.25 * math.sin(t * math.pi)))
    m.tube(pts, rad, 8, "Totora1")
    for k in range(1, n - 2, 2):                              # amarres de cuerda
        m.tube([(-rad[k] - 0.01, pts[k][1], pts[k][2]), (0, pts[k][1], pts[k][2] + rad[k] + 0.01), (rad[k] + 0.01, pts[k][1], pts[k][2])],
               [0.015, 0.015, 0.015], 4, "Cuerda")
    # hueco para sentarse/carga (bulto más oscuro arriba)
    m.tube([(0, -1.2, 0.36), (0, 0.2, 0.36)], [0.12, 0.12], 6, "Totora2")
    m.tube([(0.35, -1.4, 0.05), (0.42, 0.9, 1.4)], [0.025, 0.02], 5, "Madera")   # remo (caña partida)
    MODELS.append(m.finish())

caballito("Caballito_Totora", 7)

# ------------------------------------------------------------------ Secadero de pescado
m = Model("Secadero")
for sx in (-1, 1):
    m.tube([(sx * 1.1, 0, 0), (sx * 1.1, 0, 1.6)], [0.06, 0.05], 6, "MaderaOsc")
m.tube([(-1.2, 0, 1.5), (1.2, 0, 1.5)], [0.04, 0.04], 6, "Madera")
m.tube([(-1.2, 0, 1.0), (1.2, 0, 1.0)], [0.035, 0.035], 6, "Madera")
for row, z in ((0, 1.5), (1, 1.0)):
    for i in range(6):
        x = -0.9 + i * 0.36
        mat = "PezSeco" if (i + row) % 2 else "Pez"
        m.box((x, 0, z - 0.2), (0.09, 0.04, 0.34), mat)
        m.box((x, 0, z - 0.42), (0.16, 0.02, 0.08), mat)   # cola
m.box((0, 0.05, 0.5), (2.0, 0.02, 0.8), "Red", rx=0.08)   # red colgada
MODELS.append(m.finish())

# ------------------------------------------------------------------ Mata de totora (crece en la orilla)
def totora(name, seed, n_blades):
    r = random.Random(seed)
    m = Model(name)
    for i in range(n_blades):
        a = r.uniform(0, 2 * math.pi); d = r.uniform(0, 0.45)
        base = (math.cos(a) * d, math.sin(a) * d, -0.3)
        h = r.uniform(1.1, 2.0)
        lean = r.uniform(0.05, 0.25)
        tip = (base[0] + math.cos(a) * lean, base[1] + math.sin(a) * lean, h)
        m.blade(base, tip, 0.03, r.choice(["TotoraVerde", "TotoraVerde2", "Totora3"]))
        if r.random() < 0.35:   # penacho
            m.box((tip[0], tip[1], tip[2] - 0.1), (0.05, 0.05, 0.16), "Totora2")
    MODELS.append(m.finish())

totora("Totora_A", 11, 26)
totora("Totora_B", 22, 18)

# ------------------------------------------------------------------ Exportar
for ob in MODELS:
    print(f"{ob.name}: {sum(len(p.vertices) - 2 for p in ob.data.polygons)} triángulos")
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, ob.name + ".fbx"), use_selection=True,
        apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        object_types={"MESH"}, mesh_smooth_type="FACE", bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Pesca.blend"))

if "--preview" in sys.argv:
    for n, mm in MATS.items():
        c = PAL[n]; mm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (c[0]**2.2, c[1]**2.2, c[2]**2.2, 1)
    def place(name, loc, rz=0.0, rx=0.0):
        src = bpy.data.objects[name]; o = src.copy(); o.data = src.data; bpy.context.collection.objects.link(o)
        o.location = loc; o.rotation_euler = (rx, 0, rz); o.hide_render = False; return o
    for ob in MODELS: ob.hide_render = True
    # agua (plano azul) y orilla
    bpy.ops.mesh.primitive_circle_add(vertices=32, radius=8, fill_type="NGON", location=(0, -6, -0.35))
    w = bpy.context.active_object; wm = bpy.data.materials.new("Agua"); wm.use_nodes = True
    wm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.05, 0.16, 0.22, 1)
    wm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.1
    w.data.materials.append(wm)
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, -0.6))
    g = bpy.context.active_object; gm = bpy.data.materials.new("Arena"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.62**2.2, 0.55**2.2, 0.38**2.2, 1)
    g.data.materials.append(gm)
    bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 14, 0.0))
    g2 = bpy.context.active_object; g2m = bpy.data.materials.new("Pasto"); g2m.use_nodes = True
    g2m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.36**2.2, 0.47**2.2, 0.22**2.2, 1)
    g2.data.materials.append(g2m)
    place("Muelle", (0, 0.5, -0.15))
    place("Caballito_Totora", (-2.6, 0.6, 0.6), rz=0.15, rx=math.radians(-70))
    place("Caballito_Totora", (-1.7, 0.8, 0.6), rz=-0.1, rx=math.radians(-72))
    place("Secadero", (2.8, 2.0, 0), rz=0.3)
    for i, (x, y) in enumerate([(-4.5, -1.5), (4.2, -2.5), (-6, -5), (6.5, -6.5), (-3.5, -10.5), (3.8, -12.0)]):
        place("Totora_A" if i % 2 else "Totora_B", (x, y, -0.1))
    world = bpy.data.worlds.new("W"); scene.world = world; world.color = (0.35, 0.34, 0.32)
    bpy.ops.object.light_add(type="SUN", rotation=(math.radians(52), math.radians(10), math.radians(-40))); bpy.context.active_object.data.energy = 3.5
    scene.render.engine = "CYCLES"; scene.cycles.samples = 32; scene.cycles.device = "CPU"
    scene.render.resolution_x = 1600; scene.render.resolution_y = 900; scene.view_settings.view_transform = "Standard"
    bpy.ops.object.camera_add(); cam = bpy.context.active_object; scene.camera = cam; cam.data.lens = 30
    cam.location = (9, 9, 6.5); cam.rotation_euler = (Vector((0, -4, 0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, "preview_pesca.png"); bpy.ops.render.render(write_still=True)
print("OK")
