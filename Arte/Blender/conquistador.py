"""
INTI — Avatar v1: conquistador (estilo PS2, low-poly).
Partes rígidas (cada pieza pegada a un hueso, como en PS2), en pose T para Unity Humanoid.
Pies en z=0, mira hacia -Y (frente de Blender). Unidades: metros (~1.8 m de alto).
"""
import bpy, bmesh, math, sys, os
from mathutils import Vector

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/home/claude/blender/out"
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ------------------------------------------------------------------ Paleta
PALETTE = {
    "Piel":       (0.78, 0.58, 0.44),
    "Barba":      (0.18, 0.11, 0.07),
    "Acero":      (0.62, 0.64, 0.66),
    "AceroOscuro":(0.32, 0.33, 0.35),
    "Bronce":     (0.72, 0.52, 0.22),
    "Jubon":      (0.45, 0.10, 0.10),   # rojo vino
    "Calzas":     (0.30, 0.22, 0.14),
    "Greguescos": (0.70, 0.52, 0.18),   # ocre
    "Cuero":      (0.33, 0.20, 0.10),
    "Botas":      (0.16, 0.10, 0.06),
    "Lino":       (0.90, 0.87, 0.78),
    "Pluma":      (0.85, 0.15, 0.12),
}
MATS = {}
for name, c in PALETTE.items():
    m = bpy.data.materials.new("INTI_" + name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*c, 1)
    bsdf.inputs["Roughness"].default_value = 0.35 if "Acero" in name or name == "Bronce" else 0.85
    bsdf.inputs["Metallic"].default_value = 0.8 if "Acero" in name or name == "Bronce" else 0.0
    m.diffuse_color = (*c, 1)
    MATS[name] = m

PARTS = []  # (obj, bone)

def finish(obj, mat, bone):
    obj.data.materials.append(MATS[mat])
    for p in obj.data.polygons:
        p.use_smooth = False   # facetado estilo PS2
    PARTS.append((obj, bone))
    return obj

def box(name, center, size, mat, bone, bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center)
    o = bpy.context.active_object
    o.name = name
    o.scale = size
    bpy.ops.object.transform_apply(scale=True)
    if bevel > 0:
        mod = o.modifiers.new("b", "BEVEL"); mod.width = bevel; mod.segments = 1
        bpy.ops.object.modifier_apply(modifier="b")
    return finish(o, mat, bone)

def cyl(name, center, radius, depth, mat, bone, verts=8, rot=(0, 0, 0), scale=(1, 1, 1), r2=None):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=center, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=r2, depth=depth, location=center, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, mat, bone)

def sphere(name, center, radius, mat, bone, seg=8, rings=5, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=center)
    o = bpy.context.active_object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat, bone)

RAD = math.radians
for s, sx in (("L", 1), ("R", -1)):
    x = 0.105 * sx
    # ---------------- Piernas
    box(f"Bota_{s}", (x, -0.03, 0.06), (0.13, 0.26, 0.12), "Botas", f"Foot.{s}")
    cyl(f"Cana_{s}", (x, 0, 0.30), 0.065, 0.40, "Botas", f"LowerLeg.{s}", r2=0.072)
    box(f"Vuelta_{s}", (x, 0, 0.48), (0.16, 0.16, 0.06), "Cuero", f"LowerLeg.{s}")
    cyl(f"Muslo_{s}", (x, 0, 0.70), 0.072, 0.40, "Calzas", f"UpperLeg.{s}", r2=0.085)
    # ---------------- Brazos (pose T)
    ax = 0.20 * sx
    cyl(f"Hombrera_{s}", (0.25 * sx, 0, 1.40), 0.085, 0.12, "Acero", f"UpperArm.{s}", rot=(0, RAD(90), 0), r2=0.07)
    cyl(f"Manga_{s}", (0.37 * sx, 0, 1.40), 0.058, 0.22, "Jubon", f"UpperArm.{s}", rot=(0, RAD(90), 0))
    cyl(f"Brazal_{s}", (0.585 * sx, 0, 1.40), 0.055, 0.24, "Acero", f"LowerArm.{s}", rot=(0, RAD(90), 0), r2=0.047)
    box(f"Guante_{s}", (0.76 * sx, 0, 1.40), (0.12, 0.07, 0.09), "Cuero", f"Hand.{s}")
    box(f"Pulgar_{s}", (0.73 * sx, -0.05, 1.41), (0.05, 0.04, 0.035), "Cuero", f"Hand.{s}")

# ---------------- Cadera y torso
cyl("Greguescos", (0, 0, 0.93), 0.20, 0.20, "Greguescos", "Hips", r2=0.17, scale=(1, 0.8, 1))
cyl("Cinturon", (0, 0, 1.04), 0.175, 0.05, "Cuero", "Hips", scale=(1, 0.8, 1))
box("Hebilla", (0, -0.14, 1.04), (0.06, 0.02, 0.05), "Bronce", "Hips")
cyl("Jubon", (0, 0, 1.22), 0.17, 0.34, "Jubon", "Spine", scale=(1, 0.75, 1), r2=0.20)
# Coraza (peto) con quilla frontal
cyl("Peto", (0, 0, 1.25), 0.185, 0.30, "Acero", "Chest", scale=(1, 0.78, 1), r2=0.205)
box("Quilla", (0, -0.155, 1.25), (0.03, 0.03, 0.28), "AceroOscuro", "Chest")
cyl("Faldar", (0, 0, 1.085), 0.19, 0.06, "AceroOscuro", "Spine", scale=(1, 0.8, 1), r2=0.18)
cyl("Gorguera", (0, 0, 1.43), 0.11, 0.06, "Lino", "Neck", verts=10, scale=(1, 0.9, 1), r2=0.13)

# ---------------- Cabeza
cyl("Cuello", (0, 0, 1.49), 0.055, 0.08, "Piel", "Neck")
box("Cabeza", (0, 0, 1.61), (0.19, 0.21, 0.22), "Piel", "Head", bevel=0.03)
box("Nariz", (0, -0.115, 1.60), (0.035, 0.04, 0.05), "Piel", "Head")
box("Barba", (0, -0.075, 1.53), (0.17, 0.09, 0.10), "Barba", "Head", bevel=0.02)
box("Bigote", (0, -0.112, 1.575), (0.10, 0.02, 0.02), "Barba", "Head")
for sx in (1, -1):
    box(f"Ojo_{sx}", (0.045 * sx, -0.106, 1.635), (0.03, 0.01, 0.018), "Barba", "Head")
    box(f"Ceja_{sx}", (0.045 * sx, -0.107, 1.66), (0.05, 0.012, 0.012), "Barba", "Head")

# ---------------- Morrión (casco con ala de barco y cresta)
dome = sphere("MorrionCopa", (0, 0, 1.72), 0.125, "Acero", "Head", seg=10, rings=6, scale=(1, 1.15, 1.15))
box("Pelo", (0, 0.07, 1.62), (0.18, 0.09, 0.17), "Barba", "Head", bevel=0.02)
cyl("MorrionAla", (0, 0, 1.70), 0.21, 0.025, "Acero", "Head", verts=12, scale=(0.75, 1.35, 1))
# ala levantada adelante y atrás (como un barco)
bm = bmesh.new(); bm.from_mesh(bpy.data.objects["MorrionAla"].data)
for v in bm.verts:
    v.co.z += (abs(v.co.y) / 0.28) ** 2 * 0.07
bm.to_mesh(bpy.data.objects["MorrionAla"].data); bm.free()
box("MorrionCresta", (0, 0, 1.86), (0.02, 0.24, 0.07), "Acero", "Head")
box("MorrionRemache", (0, -0.13, 1.71), (0.04, 0.02, 0.03), "Bronce", "Head")
cyl("Pluma", (0, 0.12, 1.88), 0.03, 0.16, "Pluma", "Head", verts=5, rot=(RAD(-35), 0, 0), r2=0.005)

# ---------------- Espada envainada (cadera izquierda) y daga
cyl("Vaina", (0.22, 0.05, 0.78), 0.022, 0.62, "Cuero", "Hips", verts=6, rot=(RAD(-20), 0, 0))
# Espada en la mano derecha: la hoja apunta hacia adelante (-Y) desde el puño
hx = -0.77
cyl("Empunadura", (hx, 0.02, 1.40), 0.017, 0.14, "Cuero", "Hand.R", verts=6, rot=(RAD(90), 0, 0))
sphere("Pomo", (hx, 0.10, 1.40), 0.024, "Bronce", "Hand.R", seg=6, rings=4)
box("Guarda", (hx, -0.06, 1.40), (0.03, 0.025, 0.20), "AceroOscuro", "Hand.R")
box("Hoja", (hx, -0.46, 1.40), (0.012, 0.78, 0.045), "Acero", "Hand.R")
cyl("Punta", (hx, -0.87, 1.40), 0.026, 0.06, "Acero", "Hand.R", verts=4, rot=(RAD(90), 0, 0), r2=0.0, scale=(0.5, 1, 1))
cyl("Daga", (-0.18, 0.10, 0.96), 0.018, 0.22, "Cuero", "Hips", verts=6)

# ------------------------------------------------------------------ Esqueleto (nombres Humanoid de Unity)
bpy.ops.object.armature_add(location=(0, 0, 0))
arm = bpy.context.active_object
arm.name = "Conquistador_Rig"
arm.data.name = "Conquistador_Rig"
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
eb.remove(eb[0])

def bone(name, head, tail, parent=None):
    b = eb.new(name)
    b.head = Vector(head); b.tail = Vector(tail)
    if parent: b.parent = eb[parent]; b.use_connect = False
    return b

bone("Hips", (0, 0, 0.95), (0, 0, 1.06))
bone("Spine", (0, 0, 1.06), (0, 0, 1.22), "Hips")
bone("Chest", (0, 0, 1.22), (0, 0, 1.42), "Spine")
bone("Neck", (0, 0, 1.42), (0, 0, 1.51), "Chest")
bone("Head", (0, 0, 1.51), (0, 0, 1.80), "Neck")
for s, sx in (("L", 1), ("R", -1)):
    bone(f"Shoulder.{s}", (0.04 * sx, 0, 1.40), (0.19 * sx, 0, 1.40), "Chest")
    bone(f"UpperArm.{s}", (0.19 * sx, 0, 1.40), (0.47 * sx, 0, 1.40), f"Shoulder.{s}")
    bone(f"LowerArm.{s}", (0.47 * sx, 0, 1.40), (0.70 * sx, 0, 1.40), f"UpperArm.{s}")
    bone(f"Hand.{s}", (0.70 * sx, 0, 1.40), (0.82 * sx, 0, 1.40), f"LowerArm.{s}")
    bone(f"UpperLeg.{s}", (0.105 * sx, 0, 0.92), (0.105 * sx, 0, 0.50), "Hips")
    bone(f"LowerLeg.{s}", (0.105 * sx, 0, 0.50), (0.105 * sx, 0, 0.09), f"UpperLeg.{s}")
    bone(f"Foot.{s}", (0.105 * sx, 0, 0.09), (0.105 * sx, -0.14, 0.03), f"LowerLeg.{s}")
    bone(f"Toes.{s}", (0.105 * sx, -0.14, 0.03), (0.105 * sx, -0.20, 0.03), f"Foot.{s}")
bpy.ops.object.mode_set(mode="OBJECT")

# ------------------------------------------------------------------ Pesos rígidos y unir en una sola malla
for o, b in PARTS:
    vg = o.vertex_groups.new(name=b)
    vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")

# La espada es un objeto aparte, colgado del hueso de la mano: el juego la muestra solo si la llevas
SWORD_NAMES = {"Empunadura", "Pomo", "Guarda", "Hoja", "Punta"}
sword_parts = [o for o, _ in PARTS if o.name in SWORD_NAMES]
PARTS[:] = [(o, b) for o, b in PARTS if o.name not in SWORD_NAMES]
bpy.ops.object.select_all(action="DESELECT")
for o in sword_parts: o.select_set(True)
bpy.context.view_layer.objects.active = sword_parts[0]
bpy.ops.object.join()
espada = bpy.context.active_object
espada.name = "Espada"; espada.data.name = "Espada"
for vg in list(espada.vertex_groups): espada.vertex_groups.remove(vg)
mw = espada.matrix_world.copy()
espada.parent = arm; espada.parent_type = "BONE"; espada.parent_bone = "Hand.R"
bpy.context.view_layer.update()
espada.matrix_world = mw

bpy.ops.object.select_all(action="DESELECT")
for o, _ in PARTS:
    o.select_set(True)
bpy.context.view_layer.objects.active = PARTS[0][0]
bpy.ops.object.join()
body = bpy.context.active_object
body.name = "Conquistador"
body.data.name = "Conquistador"
body.parent = arm
mod = body.modifiers.new("Armature", "ARMATURE"); mod.object = arm

# UVs simples (cada color es su propio material; las texturas pixeladas vendrán después)
bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66)); bpy.ops.object.mode_set(mode="OBJECT")

tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
print(f"TRIS={tris} VERTS={len(body.data.vertices)}")

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Conquistador_base.blend"))
print("OK")
