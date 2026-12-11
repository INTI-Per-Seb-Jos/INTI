"""
INTI — Animales para cazar (estilo PS2, low-poly, piezas rígidas por hueso).
Modelo + esqueleto + animaciones (Idle, Walk, Run, Hit, Death) en un solo FBX.
Mira hacia -Y (igual que los personajes), los pies en Z = 0.
Uso: python3 animales.py -- OUT_DIR NOMBRE [--preview]
Nombres: Conejo, Venado
"""
import bpy, math, os, sys
from mathutils import Quaternion, Vector

args = sys.argv[sys.argv.index("--") + 1:]
OUT, NAME = args[0], args[1]
PREVIEW = "--preview" in sys.argv
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
RAD = math.radians
FPS = 30
bpy.context.scene.render.fps = FPS

PALETTE = {
    "PelajeConejo": (0.52, 0.42, 0.32), "PelajeConejoOsc": (0.36, 0.28, 0.21),
    "PelajeVenado": (0.60, 0.40, 0.23), "PelajeVenadoOsc": (0.40, 0.26, 0.15),
    "Blanco": (0.93, 0.91, 0.86), "Rosado": (0.85, 0.55, 0.55), "Negro": (0.04, 0.04, 0.04),
    "Pezuna": (0.14, 0.11, 0.09), "Cuerno": (0.80, 0.74, 0.60),
}
MATS = {}
for n, c in PALETTE.items():
    m = bpy.data.materials.new("INTI_" + n)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Roughness"].default_value = 0.95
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

def cyl(name, center, radius, depth, mat, bone, verts=7, rot=(0, 0, 0), scale=(1, 1, 1), r2=None):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=center, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=r2, depth=depth, location=center, rotation=rot)
    o = bpy.context.active_object; o.name = name; o.scale = scale
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, mat, bone)

def sphere(name, center, radius, mat, bone, seg=8, rings=6, scale=(1, 1, 1), rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=center, rotation=rot)
    o = bpy.context.active_object; o.name = name; o.scale = scale
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, mat, bone)

BONES = []   # (nombre, cabeza, cola, padre)
def bone(n, h, t, parent=None): BONES.append((n, h, t, parent))

# ================================================================== Modelos
if NAME == "Conejo":
    F, D, W = "PelajeConejo", "PelajeConejoOsc", "Blanco"
    # cuerpo: trasero (Hips) y pecho (Spine)
    sphere("Trasero", (0, 0.05, 0.15), 0.12, F, "Hips", seg=10, rings=7, scale=(0.95, 1.1, 0.9))
    sphere("Lomo", (0, 0.02, 0.21), 0.07, D, "Hips", scale=(0.9, 1.4, 0.6))
    sphere("Pecho", (0, -0.07, 0.15), 0.085, F, "Spine", seg=8, rings=6, scale=(0.95, 1.0, 1.05))
    sphere("Panza", (0, -0.03, 0.09), 0.07, W, "Spine", scale=(0.9, 1.4, 0.6))
    # cabeza
    sphere("Cabeza", (0, -0.16, 0.235), 0.068, F, "Head", seg=8, rings=6, scale=(0.9, 1.2, 0.95))
    sphere("Hocico", (0, -0.225, 0.215), 0.035, W, "Head", seg=6, rings=4, scale=(1.1, 0.9, 0.8))
    box("Nariz", (0, -0.257, 0.228), (0.02, 0.012, 0.014), "Rosado", "Head")
    for sx in (1, -1):
        box(f"Ojo{sx}", (0.052 * sx, -0.19, 0.255), (0.012, 0.022, 0.022), "Negro", "Head")
    for s, sx in (("L", 1), ("R", -1)):
        # orejas largas
        box(f"Oreja_{s}", (0.028 * sx, -0.125, 0.36), (0.038, 0.016, 0.16), F, f"Ear.{s}", bevel=0.006, rot=(RAD(-12), RAD(8 * sx), 0))
        box(f"OrejaDentro_{s}", (0.028 * sx, -0.134, 0.36), (0.022, 0.004, 0.12), "Rosado", f"Ear.{s}", rot=(RAD(-12), RAD(8 * sx), 0))
        # patas delanteras
        cyl(f"PataDel_{s}", (0.042 * sx, -0.09, 0.055), 0.018, 0.11, F, f"FrontLeg.{s}")
        box(f"ManoDel_{s}", (0.042 * sx, -0.1, 0.01), (0.03, 0.045, 0.02), W, f"FrontLeg.{s}")
        # patas traseras: muslo grande y pie largo
        sphere(f"Muslo_{s}", (0.085 * sx, 0.06, 0.1), 0.06, F, f"Thigh.{s}", scale=(0.55, 1.2, 1.0))
        box(f"Pie_{s}", (0.08 * sx, 0.0, 0.015), (0.04, 0.13, 0.03), W, f"BackFoot.{s}", bevel=0.005)
    sphere("Cola", (0, 0.185, 0.19), 0.038, W, "Tail", seg=6, rings=4)

    bone("Hips", (0, 0.05, 0.15), (0, 0.05, 0.25))
    bone("Spine", (0, 0.0, 0.16), (0, -0.1, 0.17), "Hips")
    bone("Head", (0, -0.12, 0.2), (0, -0.24, 0.22), "Spine")
    bone("Tail", (0, 0.16, 0.18), (0, 0.22, 0.19), "Hips")
    for s, sx in (("L", 1), ("R", -1)):
        bone(f"Ear.{s}", (0.025 * sx, -0.14, 0.28), (0.03 * sx, -0.12, 0.43), "Head")
        bone(f"FrontLeg.{s}", (0.042 * sx, -0.085, 0.11), (0.042 * sx, -0.09, 0.0), "Spine")
        bone(f"Thigh.{s}", (0.08 * sx, 0.07, 0.14), (0.08 * sx, 0.06, 0.03), "Hips")
        bone(f"BackFoot.{s}", (0.08 * sx, 0.06, 0.03), (0.08 * sx, -0.06, 0.01), f"Thigh.{s}")

elif NAME == "Venado":
    F, D, W = "PelajeVenado", "PelajeVenadoOsc", "Blanco"
    # tronco
    sphere("Grupa", (0, 0.28, 0.88), 1.0, F, "Hips", seg=10, rings=7, scale=(0.24, 0.36, 0.25))
    sphere("Torso", (0, -0.14, 0.9), 1.0, F, "Spine", seg=10, rings=7, scale=(0.25, 0.38, 0.27))
    box("Lomo", (0, 0.05, 1.12), (0.16, 0.7, 0.05), D, "Spine", bevel=0.02)
    box("Panza", (0, 0.05, 0.66), (0.2, 0.6, 0.06), W, "Spine", bevel=0.02)
    # cuello y cabeza
    cyl("Cuello", (0, -0.45, 1.16), 0.1, 0.46, F, "Neck", verts=8, rot=(RAD(28), 0, 0), r2=0.075)
    box("Garganta", (0, -0.49, 1.08), (0.1, 0.08, 0.2), W, "Neck", rot=(RAD(28), 0, 0))
    box("Cabeza", (0, -0.6, 1.36), (0.16, 0.2, 0.16), F, "Head", bevel=0.03)
    box("Hocico", (0, -0.74, 1.31), (0.1, 0.14, 0.1), F, "Head", bevel=0.02, rot=(RAD(10), 0, 0))
    box("HocicoClaro", (0, -0.75, 1.27), (0.09, 0.12, 0.04), W, "Head", rot=(RAD(10), 0, 0))
    box("Nariz", (0, -0.815, 1.3), (0.06, 0.02, 0.04), "Negro", "Head")
    for sx in (1, -1):
        box(f"Ojo{sx}", (0.082 * sx, -0.64, 1.39), (0.012, 0.03, 0.025), "Negro", "Head")
        box(f"Mancha{sx}", (0.083 * sx, -0.64, 1.42), (0.006, 0.05, 0.012), W, "Head")
    for s, sx in (("L", 1), ("R", -1)):
        box(f"Oreja_{s}", (0.13 * sx, -0.54, 1.47), (0.1, 0.03, 0.16), F, f"Ear.{s}", bevel=0.01, rot=(0, RAD(-35 * sx), 0))
        box(f"OrejaDentro_{s}", (0.13 * sx, -0.556, 1.47), (0.06, 0.005, 0.11), W, f"Ear.{s}", rot=(0, RAD(-35 * sx), 0))
        # cornamenta (venado de cola blanca)
        cyl(f"Cuerno_{s}", (0.06 * sx, -0.56, 1.52), 0.014, 0.18, "Cuerno", "Head", verts=5, rot=(RAD(-20), RAD(25 * sx), 0), r2=0.01)
        cyl(f"CuernoArco_{s}", (0.12 * sx, -0.62, 1.63), 0.011, 0.2, "Cuerno", "Head", verts=5, rot=(RAD(-70), RAD(20 * sx), 0), r2=0.006)
        cyl(f"CuernoPunta_{s}", (0.1 * sx, -0.6, 1.68), 0.009, 0.12, "Cuerno", "Head", verts=5, rot=(RAD(10), RAD(10 * sx), 0), r2=0.004)
        # patas delanteras
        cyl(f"BrazoDel_{s}", (0.13 * sx, -0.3, 0.64), 0.07, 0.36, F, f"FrontUpper.{s}", r2=0.045)
        cyl(f"CanillaDel_{s}", (0.13 * sx, -0.3, 0.25), 0.03, 0.42, F, f"FrontLower.{s}")
        box(f"PezunaDel_{s}", (0.13 * sx, -0.31, 0.03), (0.06, 0.08, 0.06), "Pezuna", f"FrontLower.{s}")
        # patas traseras
        cyl(f"MusloTras_{s}", (0.13 * sx, 0.4, 0.68), 0.09, 0.38, F, f"BackUpper.{s}", r2=0.05)
        cyl(f"CanillaTras_{s}", (0.13 * sx, 0.44, 0.26), 0.03, 0.44, F, f"BackLower.{s}")
        box(f"PezunaTras_{s}", (0.13 * sx, 0.43, 0.03), (0.06, 0.08, 0.06), "Pezuna", f"BackLower.{s}")
    box("Cola", (0, 0.64, 0.92), (0.1, 0.14, 0.05), D, "Tail", bevel=0.015, rot=(RAD(-35), 0, 0))
    box("ColaBlanca", (0, 0.645, 0.89), (0.09, 0.13, 0.03), W, "Tail", rot=(RAD(-35), 0, 0))

    bone("Hips", (0, 0.3, 0.88), (0, 0.3, 0.98))
    bone("Spine", (0, 0.1, 0.9), (0, -0.32, 0.95), "Hips")
    bone("Neck", (0, -0.36, 1.0), (0, -0.52, 1.3), "Spine")
    bone("Head", (0, -0.52, 1.3), (0, -0.8, 1.3), "Neck")
    bone("Tail", (0, 0.58, 0.97), (0, 0.7, 0.88), "Hips")
    for s, sx in (("L", 1), ("R", -1)):
        bone(f"Ear.{s}", (0.08 * sx, -0.54, 1.42), (0.18 * sx, -0.54, 1.52), "Head")
        bone(f"FrontUpper.{s}", (0.13 * sx, -0.3, 0.82), (0.13 * sx, -0.3, 0.46), "Spine")
        bone(f"FrontLower.{s}", (0.13 * sx, -0.3, 0.46), (0.13 * sx, -0.3, 0.0), f"FrontUpper.{s}")
        bone(f"BackUpper.{s}", (0.13 * sx, 0.38, 0.86), (0.13 * sx, 0.44, 0.48), "Hips")
        bone(f"BackLower.{s}", (0.13 * sx, 0.44, 0.48), (0.13 * sx, 0.43, 0.0), f"BackUpper.{s}")
else:
    raise SystemExit("Animal desconocido: " + NAME)

# ================================================================== Esqueleto y piel rígida
bpy.ops.object.armature_add(location=(0, 0, 0))
arm = bpy.context.active_object
arm.name = NAME + "_Rig"; arm.data.name = NAME + "_Rig"
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones; eb.remove(eb[0])
for n, h, t, p in BONES:
    b = eb.new(n); b.head = Vector(h); b.tail = Vector(t)
    if p: b.parent = eb[p]; b.use_connect = False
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

# ================================================================== Animaciones
# Rotaciones en ejes del mundo: X = pata hacia atrás (+) / adelante (-); cabeza/cuello +X = bajar.
# Y = rodar de costado. Z = girar a los lados.
REST = {b.name: b.bone.matrix_local.to_quaternion() for b in arm.pose.bones}
AX = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}

def local_rot(bn, ops):
    q = Quaternion()
    for axis, deg in ops:
        q = Quaternion(AX[axis], math.radians(deg)) @ q
    r = REST[bn]
    return r.inverted() @ q @ r

def key_pose(frame, pose, up=0.0):
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        ops = pose.get(pb.name, [])
        pb.rotation_quaternion = local_rot(pb.name, ops) if ops else Quaternion()
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        if pb.name == "Hips":
            pb.location = (0.0, up, 0.0)          # Y local de la cadera = arriba
            pb.keyframe_insert("location", frame=frame)

def make_action(name, keys):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    for k in keys:
        key_pose(k[0], k[1], k[2] if len(k) > 2 else 0.0)
    act.frame_range = (keys[0][0], keys[-1][0])
    print(f"  {name}: {keys[-1][0]} cuadros")

def both(prefix, ops, ops_r=None):
    return {f"{prefix}.L": ops, f"{prefix}.R": ops_r if ops_r is not None else ops}

def M(*ds):
    out = {}
    for d in ds: out.update(d)
    return out

def cyclic(name, frames, fn, step=2):
    """Ciclo generado por una función de fase t (0..1) → (pose, altura)."""
    keys = []
    for f in list(range(0, frames, step)) + [frames]:
        pose, up = fn((f % frames) / frames)
        keys.append((f, pose, up))
    make_action(name, keys)

S = lambda t, ph=0.0: math.sin(2 * math.pi * (t + ph))

if NAME == "Conejo":
    def hop(t, big):
        # 0: agachado, 0.3: impulso (patas atrás, en el aire), 0.6: aterriza con las delanteras, 0.85: recoge
        a = 1.6 if big else 1.0
        push = max(0.0, S(t, 0.0)) ** 0.7          # máximo en t≈0.25
        land = max(0.0, S(t, -0.35)) ** 0.7        # máximo en t≈0.6
        gather = max(0.0, S(t, -0.6))             # máximo en t≈0.85
        pitch = (-14 * push + 10 * land) * a
        pose = M(
            {"Hips": [("X", pitch)]},
            both("Thigh", [("X", (55 * push - 35 * gather) * a)]),
            both("BackFoot", [("X", (40 * push - 20 * gather) * a)]),
            both("FrontLeg", [("X", (-45 * push + 25 * land - 10 * gather) * a)]),
            {"Head": [("X", -pitch * 0.6)]},
            both("Ear", [("X", -18 * push * a)]),
            {"Tail": [("X", -20 * push)]},
        )
        up = (0.07 * push + 0.02 * land) * (1.5 if big else 1.0)
        return pose, up
    cyclic("Walk", 15, lambda t: hop(t, False), step=1)
    cyclic("Run", 11, lambda t: hop(t, True), step=1)
    make_action("Idle", [
        (0, {}),
        (12, M({"Head": [("X", 10)]}, both("Ear", [("Z", 8)], [("Z", -8)]))),
        (18, M({"Head": [("X", 14)]}, both("Ear", [("Z", 8)], [("Z", -8)]))),
        (24, M({"Head": [("X", 10)]})),
        (36, M({"Head": [("X", -6), ("Z", 15)]}, {"Ear.L": [("X", -25)]})),
        (44, M({"Head": [("X", -6), ("Z", 15)]}, both("Ear", [("X", -25)]))),
        (52, {"Spine": [("X", 3)]}),
        (60, {}),
    ])
    make_action("Hit", [
        (0, {}),
        (3, M({"Hips": [("X", -18)], "Head": [("X", -10)]}, both("Ear", [("X", -45)]), both("Thigh", [("X", 30)])), 0.06),
        (9, {}),
    ])
    limp = M(both("FrontLeg", [("X", 35)]), both("Thigh", [("X", -25)]), both("BackFoot", [("X", 20)]),
             {"Head": [("X", 25)]}, both("Ear", [("X", -50)]))
    make_action("Death", [
        (0, {}),
        (6, M({"Hips": [("Y", 40), ("X", -15)]}, both("Ear", [("X", -40)])), 0.05),
        (16, M(limp, {"Hips": [("Y", 88)]}), -0.06),
        (24, M(limp, {"Hips": [("Y", 90)]}), -0.06),
    ])

elif NAME == "Venado":
    def walk(t):
        a = S(t); b = S(t, 0.5)
        lift = lambda s: max(0.0, s)
        pose = M(
            {"FrontUpper.L": [("X", -22 * a)], "FrontLower.L": [("X", 35 * lift(S(t, -0.15)))]},
            {"FrontUpper.R": [("X", -22 * b)], "FrontLower.R": [("X", 35 * lift(S(t, 0.35)))]},
            {"BackUpper.L": [("X", -20 * b)], "BackLower.L": [("X", 25 * lift(S(t, 0.35)))]},
            {"BackUpper.R": [("X", -20 * a)], "BackLower.R": [("X", 25 * lift(S(t, -0.15)))]},
            {"Neck": [("X", 4 * S(t * 2))], "Head": [("X", -3 * S(t * 2))], "Tail": [("Z", 8 * S(t))]},
        )
        return pose, 0.015 * S(t * 2)
    def gallop(t):
        f = S(t); bk = S(t, 0.45)
        pose = M(
            both("FrontUpper", [("X", -45 * f)], [("X", -45 * S(t, 0.06))]),
            both("FrontLower", [("X", 60 * max(0.0, S(t, -0.2)))]),
            both("BackUpper", [("X", -40 * bk)], [("X", -40 * S(t, 0.51))]),
            both("BackLower", [("X", 50 * max(0.0, S(t, 0.25)))]),
            {"Hips": [("X", 10 * S(t, 0.2))], "Neck": [("X", -15 + 12 * S(t, 0.1))], "Head": [("X", 10 * S(t, 0.1))]},
            both("Ear", [("X", -25)]), {"Tail": [("X", -40)]},
        )
        return pose, 0.12 * max(0.0, S(t, 0.2)) - 0.03
    cyclic("Walk", 30, walk, step=2)
    cyclic("Run", 17, gallop, step=1)
    graze = M({"Neck": [("X", 60)], "Head": [("X", 25)]})
    make_action("Idle", [
        (0, {}),
        (10, both("Ear", [("Z", 12)], [("Z", -12)])),
        (20, {"Tail": [("Z", 20)]}),
        (25, {"Tail": [("Z", -20)]}),
        (32, {}),
        (45, graze), (55, M(graze, {"Head": [("X", 30), ("Z", 8)]})), (65, M(graze, {"Head": [("X", 22), ("Z", -8)]})),
        (75, graze),
        (88, M({"Neck": [("X", -8)]}, both("Ear", [("X", 15)]))),
        (100, {}),
    ])
    make_action("Hit", [
        (0, {}),
        (3, M({"Hips": [("X", -10)], "Neck": [("X", -25)]}, both("Ear", [("X", -40)]),
              both("BackUpper", [("X", 25)]), both("FrontUpper", [("X", -20)])), 0.08),
        (10, {}),
    ])
    limp = M(both("FrontUpper", [("X", -30)]), both("FrontLower", [("X", 50)]),
             both("BackUpper", [("X", -20)]), both("BackLower", [("X", 30)]),
             {"Neck": [("X", 30)], "Head": [("X", 20)]}, both("Ear", [("X", -40)]))
    make_action("Death", [
        (0, {}),
        (6, M({"Hips": [("X", -12)]}, both("FrontLower", [("X", 60)]), both("FrontUpper", [("X", 20)])), -0.15),
        (14, M(limp, {"Hips": [("Y", 60)]}), -0.4),
        (22, M(limp, {"Hips": [("Y", 88)]}), -0.6),
        (28, M(limp, {"Hips": [("Y", 90)]}), -0.6),
    ])

# ================================================================== Exportar
arm.animation_data.action = bpy.data.actions["Idle"]
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
bpy.ops.object.select_all(action="DESELECT")
arm.select_set(True); body.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT, NAME + ".fbx"),
    use_selection=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", object_types={"ARMATURE", "MESH"},
    add_leaf_bones=False, mesh_smooth_type="FACE", use_armature_deform_only=True,
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, bake_anim_step=1.0)
print("FBX OK")

if not PREVIEW:
    sys.exit(0)

# ================================================================== Vista previa
scene = bpy.context.scene
world = bpy.data.worlds.new("W"); scene.world = world; world.color = (0.55, 0.45, 0.35)
for m in MATS.values():   # en Unity los colores se ven en sRGB: igualar la vista previa
    c = m.diffuse_color
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (c[0] ** 2.2, c[1] ** 2.2, c[2] ** 2.2, 1)
bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), math.radians(10), math.radians(-35)))
bpy.context.active_object.data.energy = 3.5
scene.render.engine = "CYCLES"; scene.cycles.samples = 6; scene.cycles.device = "CPU"; scene.cycles.use_denoising = False
scene.render.resolution_x = 240; scene.render.resolution_y = 200
scene.view_settings.view_transform = "Standard"
bpy.ops.object.camera_add(); cam = bpy.context.active_object; scene.camera = cam
size = 0.7 if NAME == "Conejo" else 2.4
cam.data.type = "ORTHO"; cam.data.ortho_scale = size
a = math.radians(60)
target = Vector((0, 0, size * 0.32))
cam.location = target + Vector((math.sin(a) * 6, -math.cos(a) * 6, 1.8))
cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
PREV = os.path.join(OUT, "frames"); os.makedirs(PREV, exist_ok=True)
for name in ("Idle", "Walk", "Run", "Hit", "Death"):
    act = bpy.data.actions[name]; arm.animation_data.action = act
    s, e = int(act.frame_range[0]), int(act.frame_range[1])
    for i in range(4):
        scene.frame_set(s + round((e - s) * i / 3))
        scene.render.filepath = os.path.join(PREV, f"{NAME}_{name}_{i}.png")
        bpy.ops.render.render(write_still=True)
print("PREVIEW OK")
