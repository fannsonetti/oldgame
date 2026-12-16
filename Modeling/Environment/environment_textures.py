"""Paints the environment textures (exec after environment_lib.py in the live Blender). 64 texels per metre, 15-bit colour, point filtered.
Bark and cactus tiles are 32x64, stone 64x64, end grain 64x64, and all foliage shares one 1024x512 cutout atlas (env_foliage)."""

def wrap_noise(rs, h, w, sy, sx):
    """Blocky value noise that tiles: one value per sy x sx cell."""
    return np.kron(rs.uniform(-1, 1, (h // sy, w // sx)), np.ones((sy, sx)))[..., None]

def bark_tex(name, base, seed, crack=.62, furrows=6, var=.10, plates=None, bands=None, flecks=None):
    """Vertical furrows that wander but stay tileable; plates = height of the horizontal breaks."""
    rs = np.random.RandomState(seed); H, W = 64, 32
    a = np.ones((H, W, 3)) * np.array(base, float)
    a *= 1 + wrap_noise(rs, H, W, 8, 2) * var + wrap_noise(rs, H, W, 2, 1) * var * .6 + wrap_noise(rs, H, W, 16, 8) * var * .5
    for f in range(furrows):
        x = f * W / furrows + rs.uniform(-1, 1); ph, am, hz = rs.uniform(0, 6.28), rs.uniform(.6, 2.2), rs.randint(1, 4)
        for y in range(H):
            xx = int(round(x + am * math.sin(ph + hz * y / H * math.tau))) % W
            if rs.rand() < .9: a[y, xx] *= crack
            if rs.rand() < .5: a[y, (xx + 1) % W] *= crack * .5 + .5
            if rs.rand() < .6: a[y, (xx - 1) % W] *= 1.14
        if plates:
            for y in range(rs.randint(0, plates), H, plates):
                x1 = int((f + 1) * W / furrows)
                for xx in range(int(x), x1): a[(y + rs.randint(0, 2)) % H, xx % W] *= crack
    if bands:                                         # birch lenticels, palm leaf scars
        bands(a, rs)
    if flecks:
        col, n, size = flecks
        for _ in range(n):
            x, y, w, h = rs.randint(0, W), rs.randint(0, H), rs.randint(1, size + 1), rs.randint(1, size * 2)
            for j in range(h):
                for i in range(w):
                    if rs.rand() < .75: a[(y + j) % H, (x + i) % W] = np.array(col) * rs.uniform(.82, 1.15)
    return save_image(name, a)

def birch_bands(a, rs):
    for _ in range(26):
        x, y, w = rs.randint(0, 32), rs.randint(0, 64), rs.randint(2, 9)
        for i in range(w): a[y, (x + i) % 32] = (52, 46, 40)
    for _ in range(2):                                # black diamonds where boughs fell away
        x, y = rs.randint(0, 32), rs.randint(6, 58)
        for j in range(-3, 4):
            for i in range(-(5 - abs(j) * 2), 4 - abs(j)): a[(y + j) % 64, (x + i) % 32] = np.array((40, 35, 31)) * rs.uniform(.8, 1.25)

def palm_bands(a, rs):
    for y in range(0, 64, 8):
        for x in range(32):
            k = (y + (x // 4) % 2) % 64; a[k, x] *= .55; a[(k + 1) % 64, x] *= .78; a[(k - 1) % 64, x] *= 1.18

def paint_barks():
    bark_tex('bark_oak', (72, 55, 39), 1, furrows=7, plates=16)
    bark_tex('bark_spruce', (70, 53, 43), 2, crack=.7, furrows=9, plates=8, var=.13)
    bark_tex('bark_pine', (92, 66, 46), 3, crack=.55, furrows=5, plates=11, var=.12)
    bark_tex('bark_birch', (168, 162, 148), 4, crack=.93, furrows=3, var=.05, bands=birch_bands)
    bark_tex('bark_mossy', (62, 52, 37), 5, furrows=7, plates=21, flecks=((58, 74, 30), 46, 4))
    bark_tex('bark_acacia', (86, 66, 46), 6, crack=.55, furrows=8, plates=9)
    bark_tex('bark_baobab', (112, 94, 80), 7, crack=.84, furrows=4, var=.07)
    bark_tex('bark_palm', (108, 90, 66), 8, crack=.85, furrows=6, var=.08, bands=palm_bands)
    bark_tex('bark_dead', (118, 108, 94), 9, crack=.6, furrows=9, var=.08)
    bark_tex('bark_char', (34, 30, 29), 10, crack=.5, furrows=6, plates=8, var=.2, flecks=((84, 80, 76), 12, 2))

def paint_wood():
    """Hewn end grain, centred on the pith: rings, a few drying checks. And split / torn fibre for side faces."""
    yy, xx = np.mgrid[0:64, 0:64] + .5 - 32; rs = np.random.RandomState(21)
    ang = np.arctan2(yy, xx); r = np.hypot(xx * 1.06, yy) + 1.1 * np.sin(ang * 3 + 1) + .7 * np.sin(ang * 5)
    for name, col, ring, age in (('wood_endgrain', (164, 126, 80), .80, 0), ('wood_endgrain_old', (112, 98, 80), .74, 1)):
        a = np.ones((64, 64, 3)) * np.array(col, float); a *= 1 + rs.uniform(-.06, .06, (64, 64, 1))
        a[(r % 4) < 1.2] *= ring; a[r < 7] *= .86; a[r < 2] *= .7
        cut = np.zeros((64, 64), bool)
        for k in range(6 + age * 3):                  # checks run out from the pith
            t = rs.uniform(0, math.tau); l = rs.uniform(9, 26)
            for q in np.arange(rs.uniform(1, 6), l, .5):
                x, y = int(32 + math.cos(t + .06 * math.sin(q)) * q), int(32 + math.sin(t) * q)
                if 0 <= x < 64 and 0 <= y < 64: cut[y, x] = True
        a[cut] *= .62
        if age: a *= 1 + wrap_noise(rs, 64, 64, 4, 4) * .12
        save_image(name, a)
    for name, col, seed in (('wood_split', (158, 118, 72), 22), ('wood_split_old', (104, 90, 72), 23)):
        rs = np.random.RandomState(seed); a = np.ones((64, 32, 3)) * np.array(col, float)
        a *= 1 + rs.uniform(-.17, .12, (1, 32, 1)) + wrap_noise(rs, 64, 32, 8, 1) * .10
        a[:, rs.rand(32) < .16] *= .72; save_image(name, a)

def paint_stone():
    """64x64 tiles. Broken planes of tone, fissures, grit; sandstone is bedded, basalt pitted, limestone pale with solution holes."""
    def stone(name, base, seed, var=.10, cracks=5, grit=.05, beds=None, pits=0, lichen=None, seam=.74):
        rs = np.random.RandomState(seed); n = 64; a = np.ones((n, n, 3)) * np.array(base, float)
        pts = rs.uniform(0, n, (15, 2)); tone = rs.uniform(-var, var, 15); yy, xx = np.mgrid[0:n, 0:n]
        dx = np.abs(xx[..., None] - pts[:, 0]); dy = np.abs(yy[..., None] - pts[:, 1]); dx = np.minimum(dx, n - dx); dy = np.minimum(dy, n - dy)
        a *= 1 + tone[np.argmin(dx + dy * 1.2, 2)][..., None]
        a *= 1 + wrap_noise(rs, n, n, 2, 2) * grit + wrap_noise(rs, n, n, 1, 1) * grit * .8 + wrap_noise(rs, n, n, 8, 8) * grit
        if beds is not None:
            y = 0
            while y < n:
                h = rs.randint(3, 10); a[y:y + h] *= np.array(beds[rs.randint(len(beds))])
                for x in range(n):
                    if rs.rand() < .8: a[(y + int(1.3 * math.sin(x / n * math.tau * 2))) % n, x] *= seam
                y += h
        for _ in range(cracks):
            x, y, t = rs.uniform(0, n), rs.uniform(0, n), rs.uniform(0, math.tau)
            for i in range(rs.randint(10, 34)):
                if i % 5 == 0: t += rs.uniform(-.8, .8)
                x += math.cos(t); y += math.sin(t); a[int(y) % n, int(x) % n] *= .66; a[int(y + 1) % n, int(x) % n] *= 1.1
        for _ in range(pits):
            x, y, s = rs.randint(0, n), rs.randint(0, n), rs.randint(1, 4)
            for j in range(s):
                for i in range(s): a[(y + j) % n, (x + i) % n] *= .62
            a[(y - 1) % n, x] *= 1.18
        if lichen:
            for _ in range(13):
                x, y, s = rs.randint(0, n), rs.randint(0, n), rs.uniform(1.5, 4.5)
                for j in range(-5, 6):
                    for i in range(-5, 6):
                        if math.hypot(i, j) < s * rs.uniform(.6, 1.1): a[(y + j) % n, (x + i) % n] = np.array(lichen) * rs.uniform(.85, 1.15)
        save_image(name, a)
    stone('rock_granite', (96, 93, 86), 31, lichen=(104, 108, 78))
    stone('rock_sandstone', (134, 98, 70), 32, var=.05, cracks=3, beds=((1, 1, 1), (1.08, 1.07, 1.04), (.90, .87, .85), (1.1, 1.1, 1.08)), seam=.84)
    stone('rock_basalt', (50, 47, 48), 33, var=.12, cracks=4, pits=46)
    stone('rock_limestone', (148, 143, 126), 34, var=.06, cracks=6, pits=20, beds=((1, 1, 1), (.95, .95, .94), (1.04, 1.04, 1.03)), seam=.9)

def paint_cactus():
    """One tile is one rib: a pale spined crest between two dark furrows (u), 64 texels a metre up (v)."""
    for name, base, spine, seed in (('cactus_skin', (70, 92, 50), (196, 184, 140), 41), ('cactus_pad', (84, 106, 54), (206, 190, 134), 42)):
        rs = np.random.RandomState(seed); a = np.ones((64, 32, 3)) * np.array(base, float); x = np.arange(32)
        a *= 1 + wrap_noise(rs, 64, 32, 4, 4) * .07 + wrap_noise(rs, 64, 32, 1, 1) * .05
        if name == 'cactus_skin':
            rib = np.abs((x % 8) - 3.5) / 3.5; a *= (1.2 - .55 * rib ** 1.5)[None, :, None]
            for c in range(4):
                for y in range((c % 2) * 3, 64, 6): a[y, c * 8 + 3:c * 8 + 5] = spine; a[(y + 1) % 64, c * 8 + 2 + 3 * (y % 4 > 1)] = np.array(spine) * .85
        else:
            for y in range(0, 64, 8):
                for c in range(0, 32, 8):
                    q = (c + (y // 8 % 2) * 4 + 2) % 32; a[y + 2, q] = spine; a[y + 3, q] = np.array(spine) * .9; a[y + 2, (q + 1) % 32] = np.array(spine) * .75; a[y + 1, q] *= .6
        save_image(name, a)

# ---------------------------------------------------------------- foliage atlas

def paint_foliage():
    A = np.zeros((AH, AW, 4)); CELLS.clear()
    def blob_leaf(a, x, y, t, l, w, col):
        """One leaf sprite: a pointed ellipse, its lower half darker."""
        c, s = math.cos(t), math.sin(t); R = int(l) + 2; h, W = a.shape[:2]
        for j in range(-R, R + 1):
            for i in range(-R, R + 1):
                u, v = (i * c + j * s) / l, (-i * s + j * c) / w
                if abs(u) <= 1 and abs(v) <= (1 - u * u):
                    yy, xx = int(y + j), int(x + i)
                    if 0 <= yy < h and 0 <= xx < W: a[yy, xx, :3] = np.array(col) * (.84 if v < -.15 else 1.0) * (1.18 if abs(v) < .16 else 1); a[yy, xx, 3] = 1
    def cell(name, x, y, w, h): CELLS[name] = (x, y, w, h); return A[y:y + h, x:x + w]
    def mass(name, x, y, col, seed, n, l, wd, gap=.0, ragged=.25, S=128, lobes=7):
        """A round spray of leaves, dark at the back, bright on top, with a ragged lobed edge."""
        rs = np.random.RandomState(seed); a = cell(name, x, y, S, S); ph = rs.uniform(0, 6.28); r = S / 2 - 3; n = int(n * (S / 128) ** 2); mid = S / 2
        for i in range(n):
            k = i / n; t = rs.uniform(0, math.tau)
            edge = r * (1 - ragged * (.5 + .5 * math.sin(t * lobes + ph)) * rs.uniform(.6, 1))
            d = edge * math.sqrt(rs.uniform(0, 1)) * (1 if k < .55 else .95)
            px, py = mid + math.cos(t) * d, mid + math.sin(t) * d
            if gap and math.sin(px * .21 + ph) * math.sin(py * .19 + ph * 2) > 1 - gap: continue
            s = (.52 + .62 * k) * (.88 + .24 * py / S) * rs.uniform(.88, 1.12)
            ll = l * rs.uniform(.75, 1.2); px, py = min(max(px, ll + 1), S - 1 - ll), min(max(py, ll + 1), S - 1 - ll)
            blob_leaf(a, px, py, t + rs.uniform(-.9, .9), ll, wd * rs.uniform(.8, 1.15), np.array(col) * s)
    mass('oak', 0, 0, (66, 84, 33), 1, 620, 4.6, 2.7, gap=.18)
    mass('birch', 128, 0, (88, 104, 42), 2, 900, 3.4, 2.2, gap=.3, ragged=.35, lobes=9)
    mass('broad', 256, 0, (44, 72, 34), 3, 330, 7.0, 3.2, gap=.12, ragged=.3)
    mass('acacia', 0, 128, (92, 98, 46), 4, 1700, 2.6, 1.6, gap=.25, ragged=.35, lobes=8)
    mass('baobab', 128, 128, (80, 92, 40), 5, 460, 5.0, 2.3, gap=.35, ragged=.4, lobes=6)

    # the same leaves at the same size in smaller sprays, so a 1.5 m or 1 m card is not a cropped (straight-edged) 2 m one
    for i, (n, args) in enumerate(dict(oak=((66, 84, 33), 1, 620, 4.6, 2.7, .18, .25), birch=((88, 104, 42), 2, 900, 3.4, 2.2, .3, .35), broad=((44, 72, 34), 3, 330, 7.0, 3.2, .12, .3),
                                       acacia=((92, 98, 46), 4, 1700, 2.6, 1.6, .25, .35), baobab=((80, 92, 40), 5, 460, 5.0, 2.3, .35, .4)).items()):
        mass(n + '_96', 512 + i * 96, 0, *args, S=96, lobes=6); mass(n + '_64', 512 + i * 64, 192, *args, S=64, lobes=5)

    def needles(a, x, y, t, l, col, rs):
        for q in np.arange(0, l, .7):
            yy, xx = int(y + math.sin(t) * q), int(x + math.cos(t) * q)
            if 0 <= yy < a.shape[0] and 0 <= xx < a.shape[1]: a[yy, xx, :3] = np.array(col) * (.8 + .35 * q / l); a[yy, xx, 3] = 1
    def tuft(name, x, y, col, seed, tufts, l, S=128):
        """Pine: separate star-shaped tufts of long needles with sky between them."""
        rs = np.random.RandomState(seed); a = cell(name, x, y, S, S); r = S / 2 - l - 2; tufts = int(tufts * (S / 128) ** 2)
        for i in range(tufts):
            k = i / tufts; t = rs.uniform(0, math.tau); d = r * math.sqrt(rs.uniform(0, 1)); px, py = S / 2 + math.cos(t) * d, S / 2 + math.sin(t) * d
            for _ in range(30): needles(a, px, py, rs.uniform(0, math.tau), l * rs.uniform(.6, 1), np.array(col) * (.5 + .6 * k) * (.86 + .28 * py / S) * rs.uniform(.85, 1.15), rs)
    tuft('pine', 256, 128, (50, 70, 40), 6, 56, 10)
    tuft('mugo', 384, 128, (56, 72, 36), 7, 92, 8)
    tuft('pine_96', 512, 96, (50, 70, 40), 16, 60, 10, 96); tuft('mugo_96', 608, 96, (56, 72, 36), 17, 96, 8, 96)

    def spray(name, x, y, col, seed, hang, w=128, h=128, dens=1.):
        """A conifer bough seen from above: a stem along +x, side shoots swept forward, needles on all of it. Widest near the trunk."""
        rs = np.random.RandomState(seed); a = cell(name, x, y, w, h); mid = h / 2
        for q in np.arange(1, w - 4, 2.6 / dens):
            for sgn in (-1, 1):
                reach = (mid - 3) * (1 - q / w) ** .72 * rs.uniform(.66, 1.0) + 3; ang = math.radians(hang * rs.uniform(.8, 1.15))
                for s in np.arange(0, reach / math.sin(ang), 1.5):
                    px, py = q + math.cos(ang) * s, mid + sgn * math.sin(ang) * s
                    if px > w - 3: break
                    k = .6 + .5 * s / (mid) + rs.uniform(-.12, .12)
                    for nn in (-1, 1): needles(a, px, py, sgn * ang + nn * .8, rs.uniform(2, 4), np.array(col) * k, rs)
        for q in range(0, w - 14): a[int(mid + rs.randint(-1, 1)), q, :3] = (58, 44, 32); a[int(mid), q, 3] = 1
    spray('spruce', 0, 256, (40, 60, 38), 8, 48)
    spray('cypress', 128, 256, (74, 88, 42), 9, 62, dens=.8)

    # willow: curtains of hanging withies, thinning to the hem (top of the cell = where they hang from)
    rs = np.random.RandomState(10); a = cell('willow', 384, 0, 128, 128)
    for i in range(54):
        x = rs.uniform(3, 125); l = rs.uniform(60, 126) * (1 - .25 * abs(x - 64) / 64); k = .6 + .5 * i / 54; ph = rs.uniform(0, 6)
        for q in range(int(l)):
            y = 127 - q; xx = x + 1.6 * math.sin(q * .06 + ph)
            if 0 <= int(xx) < 128: a[y, int(xx), :3] = np.array((84, 84, 40)) * k; a[y, int(xx), 3] = 1
            if q % 4 == i % 4: blob_leaf(a, xx + rs.uniform(-2, 2), max(4, y), -1.57 + rs.uniform(-.5, .5), 3.6, 1.3, np.array((86, 102, 46)) * k * rs.uniform(.88, 1.12))
    # palm frond: 3 m along +x, leaflets swept to the tip
    rs = np.random.RandomState(11); a = cell('palm', 256, 256, 192, 64)
    for q in np.arange(10, 184, 4):
        for sgn in (-1, 1):
            reach = 30 * math.sin(min(1, (q + 14) / 70) * 1.57) * (1 - max(0, (q - 90) / 112)) * rs.uniform(.85, 1); k = rs.uniform(.75, 1.15)
            for s in np.arange(0, reach, .7):
                px, py = int(q + s * .62), int(32 + sgn * s)
                for i in range(3 if s < reach * .7 else 1):
                    if px + i < 192 and 0 <= py < 64: a[py, px + i, :3] = np.array((82, 100, 44)) * k * (.78 + .12 * i + .25 * s / 30); a[py, px + i, 3] = 1
    a[31:33, 0:186, :3] = (122, 112, 62); a[31:33, 0:186, 3] = 1
    # bare twigs, growing up from the bottom middle
    rs = np.random.RandomState(12); a = cell('twigs', 0, 384, 128, 128)
    def twig(x, y, t, l, w, depth):
        for q in np.arange(0, l, .6):
            t += rs.uniform(-.06, .06); x += math.cos(t) * .6; y += math.sin(t) * .6
            for i in range(max(1, int(w))):
                if 0 <= int(y) < 128 and 0 <= int(x) + i < 128: a[int(y), int(x) + i, :3] = np.array((108, 97, 82)) * (.8 + .2 * i) * rs.uniform(.9, 1.05); a[int(y), int(x) + i, 3] = 1
            if depth and rs.rand() < .045: twig(x, y, t + rs.choice([-1, 1]) * rs.uniform(.4, .9), l * rs.uniform(.35, .6), w - 1, depth - 1)
    for t in (1.57, 1.15, 2.0): twig(63, 0, t, 84, 3, 3)
    # hanging moss and lichen, from the top edge
    rs = np.random.RandomState(13); a = cell('moss', 256, 320, 128, 64)
    for x in range(128):
        l = 20 + 26 * abs(math.sin(x * .09)) * rs.uniform(.6, 1) + 14 * rs.rand()
        for q in range(int(l)):
            if rs.rand() < .93 - .5 * q / 64: a[63 - q, x, :3] = np.array((94, 100, 62)) * rs.uniform(.75, 1.1) * (1 - .3 * q / 64); a[63 - q, x, 3] = 1
    # an opaque leaf mass for the distant hulls
    rs = np.random.RandomState(14); a = cell('mass', 128, 384, 128, 128); a[..., :3] = (70, 72, 64); a[..., 3] = 1
    for i in range(900): blob_leaf(a, rs.uniform(0, 128), rs.uniform(0, 128), rs.uniform(0, 6.28), 4.5, 2.5, np.array((142, 146, 128)) * rs.uniform(.55, 1.1))
    empty = A[..., 3] < .5; A[empty, :3] = (50, 62, 30)      # no dark rims where a sample slips off a leaf
    save_image('env_foliage', A)
