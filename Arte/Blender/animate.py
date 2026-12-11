"""
INTI — Animaciones del conquistador (clave por clave, estilo PS2).
Cada rotación se escribe en EJES DEL MUNDO (como si el personaje estuviera en su pose de descanso):
  X = izquierda del personaje, -Y = adelante, Z = arriba.
  Piernas:  -X = hacia adelante.   Tronco/cabeza: +X = inclinarse adelante.
  Brazo izq: +Y = bajar.  Brazo der: -Y = bajar.   (en Z: izq -Z adelante, der +Z adelante)
Las acciones duran lo mismo que el combate del juego (ataques, esquiva, parry).
"""
import bpy, math, os, sys
from mathutils import Quaternion, Vector

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/home/claude/blender/out"
PREVIEW = "--preview" in sys.argv
NAME = sys.argv[sys.argv.index("--name") + 1] if "--name" in sys.argv else "Conquistador"
bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, NAME + "_base.blend"))
scene = bpy.context.scene
FPS = 30
scene.render.fps = FPS
arm = bpy.data.objects[NAME + "_Rig"]
bones = [b.name for b in arm.pose.bones]
REST = {b.name: b.bone.matrix_local.to_quaternion() for b in arm.pose.bones}
AX = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}

def world_rot(ops):
    q = Quaternion()
    for axis, deg in ops:
        q = Quaternion(AX[axis], math.radians(deg)) @ q
    return q

def local_rot(bone, ops):
    r = REST[bone]
    return r.inverted() @ world_rot(ops) @ r

# ------------------------------------------------------------------ Pose base (de pie, brazos abajo, espada lista)
BASE = {
    "UpperArm.L": [("Y", 72), ("Z", -8)],
    "LowerArm.L": [("Z", -15)],
    "UpperArm.R": [("Y", -68), ("Z", 12)],
    "LowerArm.R": [("Z", 30)],
    "Hand.R":     [("X", 20)],
}

def merge(*poses):
    out = {}
    for p in poses:
        for k, v in p.items():
            out[k] = v
    return out

def key_pose(frame, pose, hips_drop=0.0, hips_fwd=0.0):
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        ops = pose.get(pb.name, [])
        pb.rotation_quaternion = local_rot(pb.name, ops) if ops else Quaternion()
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        if pb.name == "Hips":
            # Hips: Y local = arriba del mundo, Z local = adelante/atrás
            pb.location = (0.0, -hips_drop, hips_fwd)
            pb.keyframe_insert("location", frame=frame)

def make_action(name, keys, loop=False):
    """keys: lista de (frame, pose_dict, hips_drop, hips_fwd)."""
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data_create()
    arm.animation_data.action = act
    for k in keys:
        f, pose = k[0], k[1]
        drop = k[2] if len(k) > 2 else 0.0
        fwd = k[3] if len(k) > 3 else 0.0
        key_pose(f, merge(BASE, pose), drop, fwd)
    act.frame_range = (keys[0][0], keys[-1][0])
    print(f"  {name}: {keys[-1][0] - keys[0][0]} cuadros{' (loop)' if loop else ''}")
    return act

def sec(s):  # segundos → cuadro
    return int(round(s * FPS))

ACTIONS = []

# ---------------- Idle (respira)
ACTIONS.append(make_action("Idle", [
    (0,  {"Chest": [("X", 0)]}),
    (30, {"Chest": [("X", 3)], "Head": [("X", -2)], "UpperArm.L": [("Y", 70), ("Z", -8)], "UpperArm.R": [("Y", -66), ("Z", 12)]}, 0.01),
    (60, {"Chest": [("X", 0)]}),
], loop=True))

# ---------------- Caminar (4 m/s, 1 s por ciclo)
def walk_pose(phase, amp_leg, amp_arm, lean, knee, bob, arm_bend=0):
    s = math.sin(phase)
    pose = {
        "UpperLeg.L": [("X", -amp_leg * s)],
        "UpperLeg.R": [("X", amp_leg * s)],
        "LowerLeg.L": [("X", knee * max(0, -math.sin(phase - 1.2)))],
        "LowerLeg.R": [("X", knee * max(0, math.sin(phase - 1.2)))],
        "Spine": [("X", lean), ("Z", 4 * s)],
        "Chest": [("Z", -6 * s)],
        "UpperArm.L": [("Y", 72), ("X", -amp_arm * -s)],   # brazo opuesto a la pierna
        "LowerArm.L": [("Z", -15 - arm_bend)],
        "UpperArm.R": [("Y", -68), ("Z", 12), ("X", -amp_arm * s * 0.5)],
    }
    if arm_bend:
        pose["LowerArm.R"] = [("Z", 30 + arm_bend)]
    return pose, bob * abs(math.cos(phase))

def cycle(name, frames, **kw):
    keys = []
    steps = 8
    for i in range(steps + 1):
        ph = 2 * math.pi * i / steps
        pose, drop = walk_pose(ph, **kw)
        keys.append((round(frames * i / steps), pose, drop))
    return make_action(name, keys, loop=True)

ACTIONS.append(cycle("Walk", 30, amp_leg=28, amp_arm=22, lean=4, knee=35, bob=0.03))
ACTIONS.append(cycle("Run", 20, amp_leg=45, amp_arm=35, lean=14, knee=70, bob=0.06, arm_bend=25))

# ---------------- Caer / saltar
ACTIONS.append(make_action("Fall", [
    (0, {"UpperLeg.L": [("X", -25)], "LowerLeg.L": [("X", 40)], "UpperLeg.R": [("X", 10)], "LowerLeg.R": [("X", 25)],
         "UpperArm.L": [("Y", 40)], "UpperArm.R": [("Y", -40), ("Z", 12)]}),
    (10, {"UpperLeg.L": [("X", -30)], "LowerLeg.L": [("X", 45)], "UpperLeg.R": [("X", 5)], "LowerLeg.R": [("X", 30)],
          "UpperArm.L": [("Y", 35)], "UpperArm.R": [("Y", -35), ("Z", 12)]}),
    (20, {"UpperLeg.L": [("X", -25)], "LowerLeg.L": [("X", 40)], "UpperLeg.R": [("X", 10)], "LowerLeg.R": [("X", 25)],
          "UpperArm.L": [("Y", 40)], "UpperArm.R": [("Y", -40), ("Z", 12)]}),
], loop=True))

# Postura de guardia (piernas abiertas) que comparten los ataques
STANCE = {"UpperLeg.L": [("X", -15), ("Y", 6)], "LowerLeg.L": [("X", 15)],
          "UpperLeg.R": [("X", 12), ("Y", -6)], "LowerLeg.R": [("X", 10)]}

def attack(name, windup, active, recovery, wind_pose, hit_pose, follow=None):
    """Los cuadros clave caen justo en los tiempos del combate del juego."""
    f1 = sec(windup); f2 = f1 + max(2, sec(active)); f3 = f2 + sec(recovery)
    keys = [(0, {})]
    keys.append((f1, merge(STANCE, wind_pose), 0.04))
    keys.append((f2, merge(STANCE, hit_pose), 0.06, -0.05))
    if follow:
        keys.append((f2 + max(1, sec(recovery) // 3), merge(STANCE, follow), 0.05, -0.04))
    keys.append((f3, {}))
    return make_action(name, keys)

# ---------------- Combo ligero (tiempos de la Espada de hierro)
ACTIONS.append(attack("Light1", 0.12, 0.12, 0.22,
    {"UpperArm.R": [("Y", -10), ("Z", -55)], "LowerArm.R": [("Z", 10)], "Chest": [("Z", 25)], "Spine": [("Z", 10)]},
    {"UpperArm.R": [("Y", -15), ("Z", 95)], "LowerArm.R": [("Z", 10)], "Chest": [("Z", -30)], "Spine": [("Z", -10), ("X", 8)]},
    {"UpperArm.R": [("Y", -25), ("Z", 110)], "Chest": [("Z", -35)], "Spine": [("Z", -12), ("X", 8)]}))
ACTIONS.append(attack("Light2", 0.10, 0.12, 0.22,
    {"UpperArm.R": [("Y", -5), ("Z", 105)], "LowerArm.R": [("Z", 40)], "Chest": [("Z", -30)], "Spine": [("Z", -10)]},
    {"UpperArm.R": [("Y", -10), ("Z", -40)], "LowerArm.R": [("Z", 0)], "Chest": [("Z", 25)], "Spine": [("Z", 10), ("X", 8)]},
    {"UpperArm.R": [("Y", -20), ("Z", -55)], "Chest": [("Z", 30)]}))
ACTIONS.append(attack("Light3", 0.18, 0.14, 0.45,
    {"UpperArm.R": [("Y", -40), ("Z", -20)], "LowerArm.R": [("Z", 90)], "Chest": [("Z", 25)], "Spine": [("X", -5)],
     "UpperArm.L": [("Y", 30), ("Z", -50)]},
    {"UpperArm.R": [("Y", -5), ("Z", 85)], "LowerArm.R": [("Z", 0)], "Chest": [("Z", -10), ("X", 10)], "Spine": [("X", 12)],
     "UpperArm.L": [("Y", 40), ("Z", 30)], "UpperLeg.L": [("X", -40)], "LowerLeg.L": [("X", 30)], "UpperLeg.R": [("X", 25)]}))
# ---------------- Golpe fuerte (por encima de la cabeza)
ACTIONS.append(attack("Heavy", 0.45, 0.18, 0.60,
    {"UpperArm.R": [("Y", 70), ("Z", 50)], "LowerArm.R": [("Z", 40)], "UpperArm.L": [("Y", 10), ("Z", -60)],
     "Spine": [("X", -12)], "Chest": [("X", -8)], "Head": [("X", -8)]},
    {"UpperArm.R": [("Y", -40), ("Z", 80)], "LowerArm.R": [("Z", 0)], "UpperArm.L": [("Y", 60), ("Z", -20)],
     "Spine": [("X", 22)], "Chest": [("X", 12)], "UpperLeg.L": [("X", -45)], "LowerLeg.L": [("X", 45)], "UpperLeg.R": [("X", 25)]},
    {"UpperArm.R": [("Y", -55), ("Z", 75)], "Spine": [("X", 25)], "Chest": [("X", 12)]}))

# ---------------- Esquiva (0.35 s): agachado y lanzado
ACTIONS.append(make_action("Dodge", [
    (0, {}),
    (3, {"Spine": [("X", 30)], "Chest": [("X", 15)], "UpperLeg.L": [("X", -60)], "LowerLeg.L": [("X", 80)],
         "UpperLeg.R": [("X", -20)], "LowerLeg.R": [("X", 90)], "UpperArm.L": [("Y", 50), ("Z", -40)],
         "UpperArm.R": [("Y", -50), ("Z", 40)], "Head": [("X", 15)]}, 0.35),
    (8, {"Spine": [("X", 25)], "UpperLeg.L": [("X", -50)], "LowerLeg.L": [("X", 70)],
         "UpperLeg.R": [("X", -10)], "LowerLeg.R": [("X", 80)], "UpperArm.L": [("Y", 55), ("Z", -30)],
         "UpperArm.R": [("Y", -55), ("Z", 30)]}, 0.3),
    (11, {}),
]))

# ---------------- Parry (levanta la espada cruzada)
GUARD = {"UpperArm.R": [("Y", -30), ("Z", 70)], "LowerArm.R": [("Z", 80)], "Hand.R": [("Y", 60)],
         "UpperArm.L": [("Y", 60), ("Z", -40)], "Spine": [("X", -4)]}
ACTIONS.append(make_action("Parry", [
    (0, {}),
    (2, merge(STANCE, GUARD), 0.05),
    (7, merge(STANCE, GUARD), 0.05),
    (12, {}),
]))
# ---------------- Bloqueo (mantener la guardia)
ACTIONS.append(make_action("Block", [
    (0, merge(STANCE, GUARD), 0.08),
    (15, merge(STANCE, GUARD, {"Chest": [("X", 3)]}), 0.09),
    (30, merge(STANCE, GUARD), 0.08),
], loop=True))

# ---------------- Lanzar magia (0.6 s) y definitivo (1.1 s)
ACTIONS.append(make_action("Cast", [
    (0, {}),
    (6, {"UpperArm.L": [("Y", 20), ("Z", -20)], "LowerArm.L": [("Z", -60)], "Chest": [("X", -8), ("Z", 15)],
         "UpperArm.R": [("Y", -60), ("Z", -10)]}),
    (10, {"UpperArm.L": [("Y", 5), ("Z", -80)], "LowerArm.L": [("Z", 0)], "Chest": [("X", 8), ("Z", -10)],
          "Spine": [("X", 6)], "UpperArm.R": [("Y", -60), ("Z", -15)], "UpperLeg.L": [("X", -25)], "UpperLeg.R": [("X", 15)]}, 0.03),
    (14, {"UpperArm.L": [("Y", 5), ("Z", -82)], "Chest": [("X", 8), ("Z", -10)], "UpperArm.R": [("Y", -60), ("Z", -15)],
          "UpperLeg.L": [("X", -25)], "UpperLeg.R": [("X", 15)]}, 0.03),
    (18, {}),
]))
ACTIONS.append(make_action("CastUlt", [
    (0, {}),
    (8, {"UpperArm.L": [("Y", 30), ("Z", -30)], "UpperArm.R": [("Y", -30), ("Z", 30)], "Spine": [("X", 15)],
         "Chest": [("X", 10)], "Head": [("X", 20)], "UpperLeg.L": [("X", -20), ("Y", 10)], "LowerLeg.L": [("X", 30)],
         "UpperLeg.R": [("X", 10), ("Y", -10)], "LowerLeg.R": [("X", 30)]}, 0.15),
    (16, {"UpperArm.L": [("Y", -75)], "UpperArm.R": [("Y", 75), ("Z", 10)], "Spine": [("X", -12)], "Chest": [("X", -10)],
          "Head": [("X", -20)], "UpperLeg.L": [("Y", 10)], "UpperLeg.R": [("Y", -10)]}, -0.03),
    (26, {"UpperArm.L": [("Y", -78)], "UpperArm.R": [("Y", 78), ("Z", 10)], "Spine": [("X", -12)], "Chest": [("X", -10)],
          "Head": [("X", -20)], "UpperLeg.L": [("Y", 10)], "UpperLeg.R": [("Y", -10)]}, -0.03),
    (33, {}),
]))

# ---------------- Recibir golpe y morir
ACTIONS.append(make_action("Hit", [
    (0, {}),
    (3, {"Spine": [("X", -15), ("Z", 8)], "Chest": [("X", -10)], "Head": [("X", -20)], "UpperArm.L": [("Y", 50)],
         "UpperArm.R": [("Y", -50), ("Z", 12)], "UpperLeg.R": [("X", 15)]}, 0.03),
    (10, {}),
]))
ACTIONS.append(make_action("Death", [
    (0, {}),
    (6, {"Spine": [("X", -20)], "Head": [("X", -25)], "UpperLeg.L": [("X", -10)], "LowerLeg.L": [("X", 40)],
         "LowerLeg.R": [("X", 50)], "UpperArm.L": [("Y", 30)], "UpperArm.R": [("Y", -30)]}, 0.25),
    (18, {"Hips": [("X", -88)], "Spine": [("X", -5)], "Head": [("X", -10)], "UpperLeg.L": [("X", -10)],
          "LowerLeg.L": [("X", 10)], "UpperArm.L": [("Y", 10), ("Z", 30)], "UpperArm.R": [("Y", -10), ("Z", -25)]}, 0.78),
    (24, {"Hips": [("X", -90)], "Head": [("X", -5)], "UpperArm.L": [("Y", 5), ("Z", 35)],
          "UpperArm.R": [("Y", -5), ("Z", -30)]}, 0.80),
]))

# ---------------- Puñetazos (sin arma)
FISTS = {"UpperArm.R": [("Y", -55), ("Z", 55)], "LowerArm.R": [("Z", 105)], "Hand.R": [("X", 0)],
         "UpperArm.L": [("Y", 55), ("Z", -55)], "LowerArm.L": [("Z", -105)], "Spine": [("X", 6)]}
ACTIONS.append(make_action("FistIdle", [
    (0, merge(STANCE, FISTS), 0.04), (20, merge(STANCE, FISTS, {"Chest": [("X", 3)]}), 0.06), (40, merge(STANCE, FISTS), 0.04),
], loop=True))
ACTIONS.append(attack("Punch1", 0.08, 0.08, 0.18,      # directo de izquierda
    merge(FISTS, {"Chest": [("Z", 12)]}),
    merge(FISTS, {"UpperArm.L": [("Y", 0), ("Z", -88)], "LowerArm.L": [("Z", 0)], "Chest": [("Z", -18)], "Spine": [("X", 8)]})))
ACTIONS.append(attack("Punch2", 0.08, 0.08, 0.20,      # cruzado de derecha
    merge(FISTS, {"Chest": [("Z", -15)]}),
    merge(FISTS, {"UpperArm.R": [("Y", 0), ("Z", 88)], "LowerArm.R": [("Z", 0)], "Chest": [("Z", 22)], "Spine": [("X", 8), ("Z", 8)],
                  "UpperLeg.R": [("X", 15)]})))
ACTIONS.append(attack("Punch3", 0.14, 0.10, 0.35,      # gancho hacia arriba
    merge(FISTS, {"UpperArm.R": [("Y", -75), ("Z", 30)], "LowerArm.R": [("Z", 60)], "Spine": [("X", 14)], "Chest": [("Z", -12)]}),
    merge(FISTS, {"UpperArm.R": [("Y", 35), ("Z", 70)], "LowerArm.R": [("Z", 95)], "Spine": [("X", -10)], "Chest": [("Z", 18), ("X", -6)],
                  "Head": [("X", -8)]})))
ACTIONS.append(attack("PunchHeavy", 0.35, 0.15, 0.50,  # golpe fuerte con todo el cuerpo
    merge(FISTS, {"UpperArm.R": [("Y", -10), ("Z", -45)], "LowerArm.R": [("Z", 70)], "Chest": [("Z", 35)], "Spine": [("Z", 12), ("X", -6)]}),
    merge(FISTS, {"UpperArm.R": [("Y", -5), ("Z", 100)], "LowerArm.R": [("Z", 10)], "Chest": [("Z", -35)], "Spine": [("Z", -12), ("X", 14)],
                  "UpperLeg.L": [("X", -40)], "LowerLeg.L": [("X", 35)], "UpperLeg.R": [("X", 25)]}),
    merge(FISTS, {"UpperArm.R": [("Y", -15), ("Z", 110)], "Chest": [("Z", -38)], "Spine": [("X", 14)]})))

# ------------------------------------------------------------------ Exportar con todas las animaciones
arm.animation_data.action = bpy.data.actions["Idle"]
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + ".blend"))
bpy.ops.object.select_all(action="DESELECT")
for o in (arm, bpy.data.objects[NAME]):
    o.select_set(True)
if "Espada" in bpy.data.objects:
    bpy.data.objects["Espada"].select_set(True)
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

# ------------------------------------------------------------------ Vista previa: hoja de cuadros de cada animación
world = bpy.data.worlds.new("W"); scene.world = world
world.color = (0.55, 0.45, 0.35)
bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), math.radians(10), math.radians(-35)))
bpy.context.active_object.data.energy = 3.5
scene.render.engine = "CYCLES"; scene.cycles.samples = 6; scene.cycles.device = "CPU"
scene.cycles.use_denoising = False
scene.render.resolution_x = 260; scene.render.resolution_y = 300
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
bpy.ops.object.camera_add(); cam = bpy.context.active_object; scene.camera = cam
cam.data.type = "ORTHO"; cam.data.ortho_scale = 2.6
a = math.radians(35)
cam.location = (math.sin(a) * 6, -math.cos(a) * 6, 1.3)
cam.rotation_euler = (Vector((0, 0, 0.9)) - cam.location).to_track_quat("-Z", "Y").to_euler()

PREV = os.path.join(OUT, "frames"); os.makedirs(PREV, exist_ok=True)
for name in [a for a in sys.argv[sys.argv.index("--preview") + 1:] if not a.startswith("--")]:
    act = bpy.data.actions[name]
    arm.animation_data.action = act
    start, end = int(act.frame_range[0]), int(act.frame_range[1])
    n = 6
    for i in range(n):
        f = start + round((end - start) * i / (n - 1))
        scene.frame_set(f)
        scene.render.filepath = os.path.join(PREV, f"{name}_{i}.png")
        bpy.ops.render.render(write_still=True)
print("PREVIEW OK")
