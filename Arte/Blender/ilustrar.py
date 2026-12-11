"""
INTI — Convierte las pasadas de 'retratos.py' en una ilustración 2D:
dos tonos de luz + sombra profunda (de color frío), luz de borde, trama en las sombras
y tinta gruesa en contornos y pliegues.
Uso: python3 ilustrar.py DIR NOMBRE SALIDA.png
"""
import sys
import numpy as np
from PIL import Image, ImageFilter

D, NAME, OUTP = sys.argv[1], sys.argv[2], sys.argv[3]

def load(p, mode="RGBA"):
    return np.asarray(Image.open(f"{D}/{NAME}_{p}.png").convert(mode)).astype(np.float32) / 255.0

col = load("color"); alpha = col[..., 3]
albedo = col[..., :3]
ids = load("id")[..., :3]
nrm = load("normal")[..., :3] * 2 - 1
depth = load("depth", "L")
key = load("llave", "L")
rim = load("borde", "L")
H, W = alpha.shape
solid = alpha > 0.5

# ---------------------------------------------------------------- Luz en bandas (con un poco de suavizado: sin ruido)
def blur(a, r):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255
def median(a, s):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.MedianFilter(s))).astype(np.float32) / 255

k = median(key, 5); k = blur(k, 1.2)
r = median(rim, 5); r = blur(r, 1.0)

def band(x, t, soft=0.03):
    return np.clip((x - t + soft) / (2 * soft), 0, 1)

lit = band(k, 0.42)            # 1 = iluminado
deep = 1 - band(k, 0.12)        # 1 = sombra profunda
rimm = band(r, 0.38) * (1 - lit * 0.6)

warm = np.array([1.08, 1.0, 0.9])
shadow_tint = np.array([0.50, 0.40, 0.62])
deep_tint = np.array([0.30, 0.22, 0.40])
rim_col = np.array([0.62, 0.88, 1.0])

c_lit = np.clip(albedo * warm, 0, 1)
c_sh = albedo * shadow_tint + np.array([0.02, 0.01, 0.05])
c_deep = albedo * deep_tint + np.array([0.01, 0.0, 0.03])
img = c_sh * (1 - lit[..., None]) + c_lit * lit[..., None]
img = img * (1 - deep[..., None] * (1 - lit[..., None])) + c_deep * (deep[..., None] * (1 - lit[..., None]))
img = img * (1 - rimm[..., None] * 0.85) + (rim_col * 0.55 + albedo * 0.45) * rimm[..., None] * 0.85 + rim_col * rimm[..., None] * 0.12

# Brillos (metal/oro): donde la luz es muy fuerte
hl = band(k, 0.9, 0.02)
img = img + hl[..., None] * 0.18

# ---------------------------------------------------------------- Trama de líneas en la sombra
yy, xx = np.mgrid[0:H, 0:W]
s = H / 1080.0
hatch = (((xx + yy) / (9 * s)) % 1.0) < 0.22
hatch2 = (((xx - yy) / (9 * s)) % 1.0) < 0.22
shadow_amt = (1 - lit)
hmask = hatch * (shadow_amt > 0.5) + hatch2 * (deep > 0.5)
hmask = hmask * (1 - rimm)
img = img * (1 - 0.22 * hmask[..., None])

# ---------------------------------------------------------------- Tinta
def diff(a, axis, shift):
    return np.abs(a - np.roll(a, shift, axis=axis))

id_key = np.round(ids[..., 0] * 16) + 16 * np.round(ids[..., 1] * 16)
edge_id = np.zeros((H, W), bool)
edge_n = np.zeros((H, W), bool)
edge_d = np.zeros((H, W), bool)
for ax in (0, 1):
    for sh in (1, -1):
        edge_id |= (np.roll(id_key, sh, axis=ax) != id_key)
        dn = np.sum(nrm * np.roll(nrm, sh, axis=ax), axis=-1)
        edge_n |= dn < 0.55
        edge_d |= diff(depth, ax, sh) > 0.035
both_solid = solid & np.roll(solid, 1, 0) & np.roll(solid, -1, 0) & np.roll(solid, 1, 1) & np.roll(solid, -1, 1)
inner = (edge_id | edge_n | edge_d) & both_solid

def dilate(m, r):
    im = Image.fromarray((m * 255).astype(np.uint8))
    return np.asarray(im.filter(ImageFilter.MaxFilter(r))).astype(np.float32) / 255

line_w = max(3, int(round(3 * s)) | 1)
ink_inner = blur(dilate(inner.astype(np.float32), line_w), 0.6 * s)
# contorno exterior más grueso
outer_src = solid.astype(np.float32)
grown = dilate(outer_src, max(5, int(round(7 * s)) | 1))
outer = np.clip(grown - outer_src * 0.0, 0, 1)
ink_col = np.array([0.07, 0.03, 0.03])
img = img * (1 - ink_inner[..., None]) + ink_col * ink_inner[..., None]

out_alpha = np.maximum(alpha, blur(grown, 0.6 * s))
edge_zone = np.clip(out_alpha - alpha, 0, 1)
img = img * (1 - edge_zone[..., None]) + ink_col * edge_zone[..., None]

rgba = np.dstack([np.clip(img, 0, 1), out_alpha])
Image.fromarray((rgba * 255).astype(np.uint8), "RGBA").save(OUTP)
print("OK", OUTP)
