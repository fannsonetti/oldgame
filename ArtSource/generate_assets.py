"""Generates PRIMAL's main-menu placeholder textures and audio.

Run:  uv run --no-project --with numpy --with pillow python ArtSource/generate_assets.py
Outputs into Assets/Art/Textures and Assets/Audio. Everything is deterministic (fixed seeds).
Loops are filtered with circular FFT convolution, so they are seamless by construction.
"""
import os, wave
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEX = os.path.join(ROOT, "Assets", "Art", "Textures")
AUD = os.path.join(ROOT, "Assets", "Audio")
os.makedirs(TEX, exist_ok=True); os.makedirs(AUD, exist_ok=True)
rng = np.random.default_rng(1997)

# ---------------------------------------------------------------- textures
def vnoise(size, cells, seed):
    """Tileable value noise in [0,1], size x size."""
    r = np.random.default_rng(seed).random((cells, cells))
    t = np.arange(size) * cells / size
    i0 = np.floor(t).astype(int); f = t - i0; f = f * f * (3 - 2 * f)
    i1 = (i0 + 1) % cells
    a = r[i0][:, i0]; b = r[i0][:, i1]; c = r[i1][:, i0]; d = r[i1][:, i1]
    fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def fbm(size, seed, octaves=(4, 8, 16, 32), w=(0.5, 0.25, 0.15, 0.1)):
    return sum(vnoise(size, o, seed + k) * wk for k, (o, wk) in enumerate(zip(octaves, w))) / sum(w)

def ramp(v, *stops):
    """Map v in [0,1] through colour stops [(t,(r,g,b)),...]."""
    ts = [s[0] for s in stops]; cs = np.array([s[1] for s in stops], float)
    out = np.stack([np.interp(v, ts, cs[:, k]) for k in range(3)], -1)
    return out

def quant(rgb, levels=32):
    return (np.round(np.clip(rgb, 0, 255) / 255 * (levels - 1)) / (levels - 1) * 255).astype(np.uint8)

def save(name, rgb, alpha=None):
    img = quant(rgb)
    if alpha is not None:
        img = np.dstack([img, (np.clip(alpha, 0, 1) * 255).astype(np.uint8)])
    Image.fromarray(img).save(os.path.join(TEX, name + ".png"))

S = 64
n = fbm(S, 10)
specks = (np.random.default_rng(11).random((S, S)) > 0.93) * 0.25
save("forest_floor", ramp(np.clip(n + specks, 0, 1), (0, (34, 36, 22)), (0.45, (58, 60, 33)), (0.7, (82, 70, 42)), (1, (110, 92, 58))))

y = np.arange(S)[:, None]; x = np.arange(32)[None, :]
streak = vnoise(64, 8, 20)[:, :32] * 0.5 + np.tile(vnoise(32, 16, 21)[0], (S, 1)) * 0.5
save("bark", ramp(streak, (0, (30, 22, 16)), (0.5, (62, 45, 30)), (1, (96, 74, 52))))

needles = fbm(S, 30, (8, 16, 32, 64), (0.3, 0.3, 0.2, 0.2))
bands = (np.sin(np.arange(S)[:, None] / S * np.pi * 8) * 0.5 + 0.5) * 0.35
save("pine_foliage", ramp(np.clip(needles - bands + 0.2, 0, 1), (0, (12, 24, 16)), (0.5, (26, 46, 28)), (1, (52, 74, 40))))

leaves = fbm(S, 40, (8, 16, 32, 64), (0.2, 0.3, 0.3, 0.2))
save("leaves", ramp(leaves, (0, (20, 30, 14)), (0.55, (44, 58, 24)), (1, (86, 92, 40))))

rock = fbm(S, 50); moss = np.clip((fbm(S, 55) - 0.55) * 4, 0, 1)
rc = ramp(rock, (0, (54, 52, 50)), (0.5, (88, 85, 80)), (1, (128, 122, 112)))
rc = rc * (1 - moss[..., None] * 0.6) + np.array([46, 58, 30]) * moss[..., None] * 0.6
save("rock", rc)

save("log", ramp(vnoise(64, 6, 60) * 0.5 + np.tile(vnoise(64, 24, 61)[0], (S, 1)) * 0.5,
                 (0, (40, 28, 18)), (0.5, (76, 54, 34)), (1, (116, 86, 56))))

hide = fbm(S, 70)
hc = ramp(hide, (0, (96, 70, 46)), (0.5, (136, 104, 70)), (1, (170, 136, 96)))
hc[::16, :] *= 0.55  # stitched seams
save("hide", hc)

save("mountain", ramp(fbm(32, 80, (2, 4, 8, 16)), (0, (40, 42, 52)), (1, (70, 70, 80))))

# grass tuft (cutout)
g = np.zeros((32, 32)); gc = np.zeros((32, 32, 3))
gr = np.random.default_rng(90)
for _ in range(14):
    x0 = gr.integers(2, 30); h = gr.integers(12, 31); lean = gr.uniform(-0.35, 0.35)
    for yy in range(h):
        xx = int(round(x0 + lean * yy))
        if 0 <= xx < 32:
            g[31 - yy, xx] = 1
            t = yy / h
            gc[31 - yy, xx] = np.array([30, 44, 20]) * (1 - t) + np.array([92, 104, 48]) * t
save("grass_tuft", gc, g)

# soft particle sprites
yy, xx = np.mgrid[0:16, 0:16]; d = np.hypot(xx - 7.5, yy - 7.5) / 7.5
blob = np.clip(1 - d, 0, 1) ** 1.6
save("flame", np.dstack([np.full((16, 16), 255.0), 200 * blob + 55, 90 * blob]), blob)
save("smoke", np.full((16, 16, 3), 120.0), blob * 0.8)

# ---------------------------------------------------------------- audio
SR = 22050

def write(name, sig, stereo=False):
    sig = np.asarray(sig, float)
    peak = np.max(np.abs(sig)) or 1
    sig = sig / peak * 0.89
    data = (sig * 32767).astype("<i2")
    if stereo: data = data.T.reshape(-1)
    with wave.open(os.path.join(AUD, name + ".wav"), "wb") as w:
        w.setnchannels(2 if stereo else 1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(data.tobytes())

def spectral(sig, fn):
    """Circular filter: multiply spectrum by fn(freqs)."""
    F = np.fft.rfft(sig); f = np.fft.rfftfreq(len(sig), 1 / SR)
    return np.fft.irfft(F * fn(f), len(sig))

lp = lambda fc, order=2: (lambda f: 1 / np.sqrt(1 + (f / fc) ** (2 * order)))
hp = lambda fc, order=2: (lambda f: 1 / np.sqrt(1 + (fc / np.maximum(f, 1e-3)) ** (2 * order)))
bp = lambda lo, hi: (lambda f: lp(hi)(f) * hp(lo)(f))

def reverb(sig, seconds=2.5, mix=0.35, seed=5, circular=True):
    n = len(sig); L = int(seconds * SR)
    ir = np.random.default_rng(seed).standard_normal(L) * np.exp(-np.arange(L) / (L / 6))
    ir = spectral(np.pad(ir, (0, max(0, n - L))) if circular else ir, lp(3500))[:max(n, L)]
    if circular:
        wet = np.fft.irfft(np.fft.rfft(sig) * np.fft.rfft(ir[:n], n), n)
    else:
        m = n + L
        wet = np.fft.irfft(np.fft.rfft(sig, m) * np.fft.rfft(ir, m), m)
        sig = np.pad(sig, (0, L))
    wet = wet / (np.max(np.abs(wet)) or 1) * np.max(np.abs(sig))
    return sig * (1 - mix) + wet * mix

def env(n, a, r):
    e = np.ones(n); A = int(a * SR); R = int(r * SR)
    e[:A] = np.linspace(0, 1, A) if A else 1
    if R: e[-R:] *= np.linspace(1, 0, R)
    return e

t_of = lambda n: np.arange(n) / SR

# fire loop (10 s)
N = SR * 10; t = t_of(N)
rumble = spectral(rng.standard_normal(N), lp(180, 1)) * 0.5
hiss = spectral(rng.standard_normal(N), bp(1500, 6000)) * 0.08 * (0.6 + 0.4 * np.sin(2 * np.pi * t * 0.3) ** 2)
crack = np.zeros(N)
for _ in range(220):
    p = rng.integers(0, N); L = rng.integers(40, 260); amp = rng.uniform(0.2, 1) ** 2
    if rng.random() < 0.06: amp *= 3; L *= 3  # occasional pop
    idx = (p + np.arange(L)) % N
    crack[idx] += rng.standard_normal(L) * np.exp(-np.arange(L) / (L / 5)) * amp
crack = spectral(crack, bp(600, 7000))
write("fire_loop", rumble + hiss + crack * 0.9)

# wind + forest loop (24 s, stereo)
N = SR * 24; t = t_of(N)
gust = lambda ph: 0.55 + 0.45 * np.sin(2 * np.pi * t / 24 * 2 + ph) * np.sin(2 * np.pi * t / 24 * 3 + ph * 2)
chans = []
for ph in (0.0, 1.3):
    w = spectral(rng.standard_normal(N), bp(80, 700)) * gust(ph)
    leaves_ = spectral(rng.standard_normal(N), bp(2500, 8000)) * 0.25 * gust(ph + 0.7) ** 3
    chans.append(w + leaves_)
write("wind_loop", np.array(chans), stereo=True)

# minimal music loop (64 s, stereo): drone + sparse breathy flute
N = SR * 64; t = t_of(N)
drone = (np.sin(2 * np.pi * 55 * t) + 0.5 * np.sin(2 * np.pi * 82.41 * t + 0.3 * np.sin(2 * np.pi * 0.05 * t))
         + 0.25 * np.sin(2 * np.pi * 110.3 * t)) * (0.6 + 0.4 * np.sin(2 * np.pi * t / 32) ** 2)
pad = spectral(rng.standard_normal(N), lambda f: np.exp(-((f - 220) / 30) ** 2) + np.exp(-((f - 330) / 30) ** 2)) * 3
flute = np.zeros(N)
notes = [220.0, 261.63, 293.66, 329.63, 392.0]
phrase = [(4, 2, 3.0), (7.5, 1, 2.0), (10, 0, 4.0), (26, 3, 2.5), (29, 2, 1.5), (31, 4, 1.0), (32.5, 3, 4.5),
          (46, 1, 2.5), (49, 2, 2.0), (52, 0, 5.0)]
for st, ni, du in phrase:
    L = int(du * SR); tt = t_of(L)
    vib = 1 + 0.004 * np.sin(2 * np.pi * 5 * tt) * np.clip(tt / 0.6, 0, 1)
    ph = 2 * np.cumsum(np.pi * notes[ni] * vib / SR)
    tone = np.sin(ph) + 0.15 * np.sin(2 * ph)
    breath = spectral(np.random.default_rng(int(st)).standard_normal(L), bp(900, 3000)) * 0.2
    e = env(L, 0.35, du * 0.55)
    s = int(st * SR)
    flute[s:s + L] += (tone + breath) * e
flute = spectral(flute, lp(2500))
mono = drone * 0.5 + pad * 0.25 + flute * 0.35
L_ = reverb(mono, 4.0, 0.45, 7); R_ = reverb(np.roll(mono, int(0.013 * SR)), 4.0, 0.45, 8)
write("music_loop", np.array([L_, R_]), stereo=True)

# distant animals (one-shots with tails)
def owl():
    out = []
    for f0, du, gap in [(380, 0.32, 0.18), (360, 0.55, 0.0)]:
        L = int(du * SR); tt = t_of(L)
        f = f0 * (1 + 0.04 * np.sin(np.pi * tt / du))
        out.append(np.sin(2 * np.pi * np.cumsum(f) / SR) * env(L, 0.05, du * 0.6))
        out.append(np.zeros(int(gap * SR)))
    return reverb(spectral(np.concatenate(out), lp(1500)), 2.5, 0.5, 9, circular=False)
write("animal_owl", owl())

def wolf():
    du = 4.2; L = int(du * SR); tt = t_of(L)
    f = np.interp(tt, [0, 0.6, 2.2, 4.2], [330, 560, 520, 380]) * (1 + 0.012 * np.sin(2 * np.pi * 5.5 * tt))
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = (np.sin(ph) + 0.3 * np.sin(2 * ph) + 0.1 * np.sin(3 * ph)) * env(L, 0.5, 1.6)
    return reverb(spectral(s, lp(1800)), 3.5, 0.6, 10, circular=False)
write("animal_wolf", wolf())

def bird():
    out = []
    for k in range(5):
        L = int(0.09 * SR); tt = t_of(L)
        f = np.linspace(3200, 2300, L) + 200 * k
        out += [np.sin(2 * np.pi * np.cumsum(f) / SR) * np.sin(np.pi * tt / 0.09) ** 2, np.zeros(int(0.06 * SR))]
    return reverb(np.concatenate(out), 1.5, 0.5, 11, circular=False)
write("animal_bird", bird())

def twig():
    L = int(0.05 * SR)
    s = rng.standard_normal(L) * np.exp(-np.arange(L) / (L / 8))
    return reverb(np.pad(spectral(s, bp(800, 5000)), (0, SR // 4)), 1.2, 0.4, 12, circular=False)
write("forest_twig", twig())

# UI
def ui(f1, f2, du, noise=0.1):
    L = int(du * SR); tt = t_of(L); e = np.exp(-tt / (du / 6))
    s = (np.sin(2 * np.pi * f1 * tt) + 0.4 * np.sin(2 * np.pi * f2 * tt)) * e
    s += spectral(rng.standard_normal(L), bp(1000, 5000)) * noise * np.exp(-tt / 0.004)
    s = np.concatenate([s * env(L, 0.001, 0.01), np.zeros(SR // 20)])
    return reverb(s, 0.4, 0.15, 13, circular=False)
write("ui_hover", ui(1350, 2700, 0.035, 0.05))
write("ui_select", ui(190, 470, 0.16, 0.3))
write("ui_back", ui(140, 300, 0.14, 0.2))
print("done")
