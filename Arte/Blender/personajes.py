"""
INTI — Personajes secundarios (estilo PS2, low-poly, piezas rígidas por hueso).
Mismo esqueleto y proporciones que el conquistador: comparten las 15 animaciones.
Uso: python3 personajes.py -- OUT_DIR NOMBRE
Nombres: Aldeano_Curaca, Aldeano_Pescador, Aldeana_Agricultora, Aldeano_Artesano, Aldeana_Tejedora, Canibal
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
OUT, NAME = args[0], args[1]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
RAD = math.radians

PALETTE = {
    "PielTallan": (0.62, 0.42, 0.30), "PielCanibal": (0.42, 0.28, 0.20), "Pelo": (0.06, 0.05, 0.05),
    "Ojos": (0.05, 0.04, 0.04), "Algodon": (0.90, 0.86, 0.76), "Rojo": (0.65, 0.14, 0.10),
    "Ocre": (0.72, 0.52, 0.20), "Azul": (0.20, 0.32, 0.55), "Verde": (0.20, 0.42, 0.28),
    "Marron": (0.36, 0.24, 0.15), "MarronOsc": (0.22, 0.15, 0.10), "Oro": (0.90, 0.70, 0.20),
    "Pluma1": (0.85, 0.20, 0.12), "Pluma2": (0.95, 0.75, 0.15), "Pluma3": (0.15, 0.50, 0.40),
    "Madera": (0.42, 0.29, 0.18), "Cuero": (0.50, 0.36, 0.22), "Hueso": (0.88, 0.84, 0.72),
    "PinturaRoja": (0.70, 0.08, 0.06), "PinturaNegra": (0.05, 0.05, 0.05), "Piedra": (0.45, 0.43, 0.40),
    "Ojota": (0.40, 0.28, 0.17), "Morado": (0.42, 0.20, 0.45), "Blanco": (0.95, 0.94, 0.90),
}
MATS = {}
for n, c in PALETTE.items():
    m = bpy.data.materials.new("INTI_" + n)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Metallic"].default_value = 0.7 if n == "Oro" else 0.0
    b.inputs["Roughness"].default_value = 0.35 if n == "Oro" else 0.9
    m.diffuse_color = (*c, 1)
    MATS[n] = m

PARTS = []

def finish(o, mat, bone):
    o.data.materials.append(MATS[mat])
    for p in o.data.polygons: p.use_smooth = False
    PARTS.append((o, bone)); return o

def box(name, center, size, mat, bone, bevel=0.0, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center, rotation=rot)
    o = bpy.context.active_object; o.name = name; o.scale = size
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    if bevel > 0:
        md = o.modifiers.new("b", "BEVEL"); md.width = bevel; md.segments = 1
        bpy.ops.object.modifier_apply(modifier="b")
    return finish(o, mat, bone)

def cyl(name, center, radius, depth, mat, bone, verts=8, rot=(0, 0, 0), scale=(1, 1, 1), r2=None):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=center, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=r2, depth=depth, location=center, rotation=rot)
    o = bpy.context.active_object; o.name = name; o.scale = scale
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, mat, bone)

def sphere(name, center, radius, mat, bone, seg=8, rings=5, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=center)
    o = bpy.context.active_object; o.name = name; o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat, bone)

# ================================================================== Cuerpo base andino
def body(skin, legs_mat=None, feet="Ojota", sleeves=None, female=False):
    legs_mat = legs_mat or skin
    for s, sx in (("L", 1), ("R", -1)):
        x = 0.105 * sx
        box(f"Pie_{s}", (x, -0.03, 0.04), (0.11, 0.24, 0.08), feet, f"Foot.{s}")
        box(f"Tira_{s}", (x, -0.06, 0.09), (0.115, 0.03, 0.03), feet, f"Foot.{s}")
        cyl(f"Pierna_{s}", (x, 0, 0.30), 0.055, 0.40, skin, f"LowerLeg.{s}", r2=0.065)
        cyl(f"Muslo_{s}", (x, 0, 0.70), 0.068, 0.40, legs_mat, f"UpperLeg.{s}", r2=0.08)
        # brazos (pose T)
        cyl(f"Hombro_{s}", (0.25 * sx, 0, 1.40), 0.07, 0.10, sleeves or skin, f"UpperArm.{s}", rot=(0, RAD(90), 0))
        cyl(f"BrazoSup_{s}", (0.37 * sx, 0, 1.40), 0.052, 0.22, skin, f"UpperArm.{s}", rot=(0, RAD(90), 0))
        cyl(f"Antebrazo_{s}", (0.585 * sx, 0, 1.40), 0.047, 0.24, skin, f"LowerArm.{s}", rot=(0, RAD(90), 0), r2=0.04)
        box(f"Mano_{s}", (0.76 * sx, 0, 1.40), (0.10, 0.06, 0.08), skin, f"Hand.{s}")
    cyl("Cuello", (0, 0, 1.49), 0.05, 0.08, skin, "Neck")
    box("Cabeza", (0, 0, 1.61), (0.18, 0.2, 0.21), skin, "Head", bevel=0.03)
    box("Nariz", (0, -0.11, 1.60), (0.035, 0.035, 0.05), skin, "Head")
    for sx in (1, -1):
        box(f"Ojo_{sx}", (0.042 * sx, -0.101, 1.635), (0.03, 0.01, 0.016), "Ojos", "Head")
        box(f"Ceja_{sx}", (0.042 * sx, -0.102, 1.66), (0.045, 0.01, 0.01), "Pelo", "Head")
    box("Pelo", (0, 0.03, 1.69), (0.2, 0.2, 0.08), "Pelo", "Head", bevel=0.02)
    box("PeloNuca", (0, 0.08, 1.6), (0.19, 0.07, 0.16), "Pelo", "Head")

def unku(mat, length_bottom=0.78, trims=(), torso_width=1.0):
    """Túnica andina: parte de arriba en el pecho, faldón en la cadera."""
    cyl("UnkuPecho", (0, 0, 1.22), 0.165 * torso_width, 0.36, mat, "Chest", scale=(1, 0.72, 1), r2=0.19 * torso_width)
    h = 1.06 - length_bottom
    cyl("UnkuFaldon", (0, 0, length_bottom + h / 2), 0.2, h, mat, "Hips", scale=(1, 0.78, 1), r2=0.17)
    for i, (z, tmat) in enumerate(trims):
        cyl(f"Franja{i}", (0, 0, z), 0.205 if z < 1.06 else 0.19, 0.04, tmat, "Hips" if z < 1.06 else "Chest", scale=(1, 0.8, 1))

def anaku(mat, belt_mat, shawl_mat):
    """Vestido andino largo con chumpi (faja) y lliclla (manta) con tupu."""
    cyl("AnakuPecho", (0, 0, 1.22), 0.16, 0.36, mat, "Chest", scale=(1, 0.72, 1), r2=0.18)
    cyl("AnakuFalda", (0, 0, 0.62), 0.27, 0.88, mat, "Hips", scale=(1, 0.85, 1), r2=0.17)
    cyl("Chumpi", (0, 0, 1.03), 0.18, 0.08, belt_mat, "Hips", scale=(1, 0.8, 1))
    box("Lliclla", (0, 0.02, 1.36), (0.42, 0.26, 0.14), shawl_mat, "Chest")
    sphere("Tupu", (0, -0.13, 1.33), 0.025, "Oro", "Chest", seg=6, rings=4)

def rig_and_export():
    bpy.ops.object.armature_add(location=(0, 0, 0))
    arm = bpy.context.active_object
    arm.name = NAME + "_Rig"; arm.data.name = NAME + "_Rig"
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.data.edit_bones; eb.remove(eb[0])
    def bone(n, h, t, parent=None):
        b = eb.new(n); b.head = Vector(h); b.tail = Vector(t)
        if parent: b.parent = eb[parent]; b.use_connect = False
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
    for o, b in PARTS:
        vg = o.vertex_groups.new(name=b); vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    bpy.ops.object.select_all(action="DESELECT")
    for o, _ in PARTS: o.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0][0]
    bpy.ops.object.join()
    body = bpy.context.active_object; body.name = NAME; body.data.name = NAME
    body.parent = arm
    md = body.modifiers.new("Armature", "ARMATURE"); md.object = arm
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66)); bpy.ops.object.mode_set(mode="OBJECT")
    print(f"{NAME}: {sum(len(p.vertices) - 2 for p in body.data.polygons)} triángulos")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + "_base.blend"))

# ================================================================== Personajes
if NAME == "Aldeano_Curaca":
    body("PielTallan", legs_mat="PielTallan", sleeves="Rojo")
    unku("Algodon", length_bottom=0.62, trims=[(0.66, "Rojo"), (0.74, "Ocre"), (1.30, "Rojo")])
    for i in range(4):   # tocapus (cuadros) en el pecho
        box(f"Tocapu{i}", ((i - 1.5) * 0.07, -0.15, 1.16), (0.055, 0.02, 0.055), "Rojo" if i % 2 else "Azul", "Chest")
    box("Pectoral", (0, -0.155, 1.33), (0.2, 0.02, 0.1), "Oro", "Chest", bevel=0.01)
    box("Capa", (0, 0.13, 1.0), (0.4, 0.04, 0.8), "Azul", "Chest")
    cyl("Llauto", (0, 0, 1.70), 0.115, 0.05, "Oro", "Head", verts=10, scale=(1, 1.1, 1))
    for i in range(7):   # abanico de plumas
        a = RAD(-45 + i * 15)
        box(f"Pluma{i}", (math.sin(a) * 0.1, 0.03, 1.78 + math.cos(a) * 0.07), (0.035, 0.015, 0.22),
            ["Pluma1", "Pluma2", "Pluma3"][i % 3], "Head", rot=(0, a, 0))
    for sx in (1, -1):
        cyl(f"Orejera{sx}", (0.1 * sx, 0, 1.60), 0.045, 0.02, "Oro", "Head", verts=10, rot=(0, RAD(90), 0))

elif NAME == "Aldeano_Pescador":
    body("PielTallan")
    cyl("Pecho", (0, 0, 1.22), 0.16, 0.36, "PielTallan", "Chest", scale=(1, 0.72, 1), r2=0.185)
    cyl("Taparrabo", (0, 0, 0.92), 0.19, 0.24, "Algodon", "Hips", scale=(1, 0.8, 1), r2=0.17)
    cyl("Faja", (0, 0, 1.04), 0.175, 0.05, "Rojo", "Hips", scale=(1, 0.8, 1))
    cyl("Vincha", (0, 0, 1.68), 0.108, 0.035, "Rojo", "Head", verts=10, scale=(1, 1.08, 1))
    cyl("Collar", (0, 0, 1.43), 0.1, 0.03, "Hueso", "Chest", verts=10, scale=(1, 0.9, 1))
    # remo de caballito de totora a la espalda
    box("RemoPalo", (0, 0.16, 1.15), (0.03, 0.03, 1.3), "Madera", "Chest", rot=(0, RAD(30), 0))
    box("RemoPala", (0.28, 0.16, 0.6), (0.12, 0.02, 0.3), "Madera", "Chest", rot=(0, RAD(30), 0))
    # red de pesca enrollada a la cintura
    cyl("Red", (-0.17, 0.05, 0.95), 0.07, 0.14, "Ocre", "Hips", verts=6)

elif NAME == "Aldeana_Agricultora":
    body("PielTallan", sleeves="Verde", female=True)
    anaku("MarronOsc", "Rojo", "Verde")
    for sx in (1, -1):   # trenzas
        box(f"Trenza{sx}", (0.07 * sx, 0.11, 1.42), (0.04, 0.04, 0.32), "Pelo", "Head")
    cyl("Vincha", (0, 0, 1.68), 0.108, 0.03, "Rojo", "Head", verts=10, scale=(1, 1.08, 1))
    # chaquitaclla (arado de pie) a la espalda
    box("ArmaPalo", (0, 0.15, 1.1), (0.03, 0.03, 1.2), "Madera", "Chest", rot=(0, RAD(-25), 0))
    box("ArmaPunta", (0.22, 0.15, 0.55), (0.04, 0.02, 0.14), "Piedra", "Chest", rot=(0, RAD(-25), 0))

elif NAME == "Aldeano_Artesano":
    body("PielTallan", sleeves="Ocre")
    unku("Ocre", length_bottom=0.68, trims=[(0.72, "Marron")])
    box("Mandil", (0, -0.14, 0.9), (0.24, 0.02, 0.32), "Cuero", "Hips")
    cyl("Vincha", (0, 0, 1.68), 0.108, 0.035, "Marron", "Head", verts=10, scale=(1, 1.08, 1))
    box("Chuspa", (0.2, 0.0, 0.92), (0.05, 0.14, 0.16), "Rojo", "Hips")   # bolsita de coca
    # cántaro de cerámica bajo el brazo
    sphere("Cantaro", (-0.22, 0.0, 1.05), 0.11, "Ocre", "Hips", seg=8, rings=6, scale=(1, 1, 1.1))
    cyl("CantaroCuello", (-0.22, 0.0, 1.18), 0.035, 0.08, "Ocre", "Hips", verts=6)

elif NAME == "Aldeana_Tejedora":
    body("PielTallan", sleeves="Azul", female=True)
    anaku("Azul", "Ocre", "Rojo")
    box("Ñañaca", (0, 0.03, 1.7), (0.22, 0.24, 0.1), "Blanco", "Head")          # paño en la cabeza
    box("ÑañacaCaida", (0, 0.12, 1.52), (0.22, 0.04, 0.3), "Blanco", "Head")
    # huso con lana en la mano izquierda
    cyl("Huso", (0.78, -0.05, 1.40), 0.012, 0.3, "Madera", "Hand.L", verts=5, rot=(RAD(90), 0, 0))
    sphere("Ovillo", (0.78, -0.1, 1.40), 0.05, "Blanco", "Hand.L", seg=6, rings=4)

elif NAME == "Canibal":
    body("PielCanibal")
    cyl("Pecho", (0, 0, 1.22), 0.175, 0.36, "PielCanibal", "Chest", scale=(1, 0.75, 1), r2=0.2)
    for i in range(3):   # pintura de guerra en el pecho
        box(f"Pintura{i}", (0, -0.15, 1.12 + i * 0.1), (0.3, 0.02, 0.03), "PinturaRoja", "Chest", rot=(0, RAD(8 * (i - 1)), 0))
    for s, sx in (("L", 1), ("R", -1)):
        box(f"PinturaBrazo_{s}", (0.4 * sx, 0, 1.40), (0.03, 0.11, 0.11), "PinturaNegra", f"UpperArm.{s}")
        box(f"PinturaPierna_{s}", (0.105 * sx, -0.06, 0.3), (0.12, 0.02, 0.04), "PinturaRoja", f"LowerLeg.{s}")
    cyl("Piel", (0, 0, 0.92), 0.2, 0.24, "Cuero", "Hips", verts=7, scale=(1, 0.82, 1), r2=0.17)
    cyl("Collar", (0, 0, 1.43), 0.11, 0.03, "Cuero", "Chest", verts=10, scale=(1, 0.9, 1))
    for i in range(7):   # collar de huesos
        a = RAD(-60 + i * 20)
        box(f"Hueso{i}", (math.sin(a) * 0.12, -math.cos(a) * 0.1, 1.38), (0.02, 0.02, 0.07), "Hueso", "Chest")
    box("Antifaz", (0, -0.103, 1.635), (0.17, 0.01, 0.04), "PinturaNegra", "Head")
    for i in range(6):   # pelo salvaje
        a = RAD(i * 60)
        box(f"Mecha{i}", (math.sin(a) * 0.07, math.cos(a) * 0.07 + 0.03, 1.76), (0.05, 0.05, 0.14), "Pelo", "Head",
            rot=(RAD(25) * math.cos(a), RAD(25) * math.sin(a), 0))
    # garrote con piedras (en la mano derecha, apunta adelante como la espada)
    hx = -0.77
    cyl("Mango", (hx, 0.02, 1.40), 0.022, 0.16, "Madera", "Hand.R", verts=6, rot=(RAD(90), 0, 0))
    cyl("Garrote", (hx, -0.34, 1.40), 0.04, 0.55, "Madera", "Hand.R", verts=7, rot=(RAD(90), 0, 0), r2=0.075)
    for i in range(4):
        a = i * math.pi / 2
        box(f"Puas{i}", (hx + math.cos(a) * 0.07, -0.52, 1.40 + math.sin(a) * 0.07), (0.05, 0.05, 0.05), "Piedra", "Hand.R",
            rot=(RAD(45), RAD(45), 0))
else:
    raise SystemExit("Personaje desconocido: " + NAME)

rig_and_export()
print("OK")
