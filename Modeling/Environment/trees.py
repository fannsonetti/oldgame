"""The tree species. Each function builds one variant; BUILD at the bottom holds every variant's numbers.
exec after environment_lib.py (and the textures), then build('Spruce_A') or build() for all."""

def spruce(m, h, r0, levels, spread, lean=0, tint=(1, 1, 1), bare=.16, gaps=0.):
    """Taiga spruce: a straight spire, whorls of drooping sprays from near the ground, shorter toward a thin leader."""
    t = Trunk(m, r0, .05, h, lean, m.U(0, 360), crown=h * bare + .2, mat='bark_spruce', wander=.05)
    flare(m, t, 5, .5, r0 * 2.6 + .25, r0 * .42, crest=2)
    yaw = m.U(0, 360)
    for i in range(levels):
        f = i / (levels - 1); z = h * (bare + (.95 - bare) * f ** .95); n = 6 if f < .3 else 5 if f < .65 else 4 if f < .9 else 3
        L = spread * (1 - f) ** .75 + .42
        for b in range(n):
            if gaps and m.rng.random() < gaps and f < .6: continue
            a = yaw + b * 360 / n + m.U(-14, 14); l = min(2.0, L * m.U(.76, 1.12)); d = yaw_dir(a, 2 + 30 * f ** 2)
            bough(m, 'Pine Foliage', t.at(z + m.U(-.2, .2)) + d * t.r(z) * .3, d, l, 1.95 * (l / 2) ** .72, 'spruce', tint, (.5 + .25 * f, .85 + .15 * f), (.2 + .4 * f, .5 + .5 * f), droop=.62 - .2 * f,
                  segs=2 if l > 1 else 1, ridge=.3)
        yaw += 360 / n / 2 + 11
    for b in range(2):                                    # dead snags under the skirt
        d = yaw_dir(yaw + b * 170, -8); z = h * bare * .8; tube(m, 'Tree Bark', t.mat, [t.at(z), t.at(z) + d * .7], [.03, 0], 3, t.tint, (0, .1))
    for b in range(3): bough(m, 'Pine Foliage', t.at(h * .94), yaw_dir(yaw + b * 120, 84), .95, .5, 'spruce', tint, (.8, 1), (1, 1), droop=0, segs=1, ridge=.12, squash=.46)


def pine(m, h, r0, clumps, lean=3, tint=(1, 1, 1), first=.5, reach=1.9):
    """Scots pine: a long bare orange bole, a few heavy crooked limbs, and flat plates of needles high up."""
    t = Trunk(m, r0, r0 * .3, h, lean, m.U(0, 360), crown=h * first + .2, mat='bark_pine', wander=.16, tint=(.8, .84, .9), top_tint=(1, .96, .9))
    flare(m, t, 5, .52, r0 * 2.7 + .3, r0 * .42, crest=2)
    yaw = m.U(0, 360); heart = t.at(h * .78)
    for i in range(clumps):
        f = i / max(1, clumps - 1); z = h * (first + (.95 - first) * f); a = yaw + i * 137.5 + m.U(-15, 15)
        L = reach * (1.12 - .62 * f) * m.U(.8, 1.15); d = yaw_dir(a, 6 + 42 * f)
        path = bend(m, t.at(z), d, L, 3, .35, .16); r = max(.045, t.r(z) * .42)
        tube(m, 'Tree Bark', t.mat, path, [r, r * .75, r * .5, r * .2], 4, (1, .92, .86), (.1, .5))
        clump(m, 'Pine Foliage', path[-1] + UP * .12, m.U(1.0, 1.25) * (1.05 - .2 * f), 'pine', heart, 6, .42, tint, span=h * .4, size=1.95)
    clump(m, 'Pine Foliage', t.at(h) + UP * .15, 1.15, 'pine', heart, 7, .6, tint, span=h * .4, size=1.95)
    for b in range(3):
        z = h * first * m.U(.62, .95); d = yaw_dir(m.U(0, 360), m.U(-5, 25)); tube(m, 'Tree Bark', t.mat, [t.at(z), t.at(z) + d * m.U(.35, .75)], [.04, 0], 3, (.75, .72, .7), (0, .1))


def mountain_pine(m, h, r0, lean, sweep, tint=(1, 1, 1)):
    """Krummholz: a short, thick, wind-bent pine, every bough streaming to the lee side."""
    t = Trunk(m, r0, r0 * .42, h * .62, lean, 0, crown=h * .3 + .2, mat='bark_pine', wander=.1, tint=(.78, .78, .8), rough=.09)
    flare(m, t, 6, .55, r0 * 3.3 + .3, r0 * .44, crest=3)
    path = bend(m, t.at(h * .62), t.dir + Vector((sweep, 0, .2)), h * .5, 3, .1, .22); r = t.r1
    tube(m, 'Tree Bark', t.mat, path, [r, r * .8, r * .55, r * .2], 5, t.tint, (.1, .4)); heart = t.at(h * .55) + Vector((sweep * .6, 0, 0))
    for i in range(6):
        f = i / 5; a = (i * 137.5) % 360; d = (yaw_dir(a, 10 + 20 * f) + Vector((sweep * .9, 0, 0))).normalized()
        q = bend(m, t.at(h * (.28 + .32 * f)), d, (1.5 - .5 * f) * m.U(.8, 1.2), 2, .3, .25); rr = t.r(h * .4) * .4
        tube(m, 'Tree Bark', t.mat, q, [rr, rr * .7, rr * .25], 4, t.tint, (.05, .35)); clump(m, 'Pine Foliage', q[-1] + UP * .1, m.U(.8, 1.0), 'mugo', heart, 6, .5, tint, span=h * .6, size=1.6)
    clump(m, 'Pine Foliage', path[-1], .95, 'mugo', heart, 7, .6, tint, span=h * .6, size=1.6)
    d = yaw_dir(170, 35); q = bend(m, t.at(h * .5), d, .9, 2, .1, .3); tube(m, 'Tree Bark', 'bark_pine', q, [.06, .04, 0], 4, (1, 1, 1), (0, .1))   # the windward side is dead


def fork_crown(m, t, part, cell, limbs, length, elev, radius, tint, mat=None, flat=.7, lift=.4, cards=7, size=None, top=True, wild=.18, sides=5, extra=0, first=.0, shade=(.5, 1.)):
    """The bole divides: crooked limbs rise out of its head, each ending in a leafy mass; `extra` limbs carry a second mass half way."""
    head = t.at(t.h); yaw = m.U(0, 360); heart = head + UP * length * .35
    for i in range(limbs):
        a = yaw + i * 360 / limbs + m.U(-22, 22); d = yaw_dir(a, m.U(*elev)); L = length * m.U(.8, 1.18)
        z = t.h * (1 - first * (i / limbs)) - .05
        path = bend(m, t.at(z) - d * t.r1 * .2, d, L, 3, lift, wild); r = t.r(z) * m.U(.55, .72)
        tube(m, 'Tree Bark', t.mat, path, [r, r * .72, r * .46, r * .16], sides, t.top_tint, (t.sway, .6), start_shade=.9)
        clump(m, part, path[-1] + UP * radius * .15, radius * m.U(.88, 1.12), cell, heart, cards, flat, tint, shade, span=length * 2, size=size)
        if i < extra:
            q = yaw_dir(a + m.rng.choice([-70, 70]), m.U(15, 45)); p2 = bend(m, path[1], q, L * .62, 2, .3, wild)
            tube(m, 'Tree Bark', t.mat, p2, [r * .5, r * .35, r * .12], 4, t.top_tint, (t.sway, .6)); clump(m, part, p2[-1], radius * .82, cell, heart, max(5, cards - 1), flat, tint, shade, span=length * 2, size=size)
    if top: clump(m, part, head + t.dir * length * .85, radius * 1.1, cell, heart, cards + 1, flat, tint, shade, span=length * 2, size=size)


def oak(m, h, r0, limbs=4, reach=1.9, radius=1.35, lean=4, tint=(1, 1, 1), extra=2, roots=6):
    """Oak: a stout bole forking low into heavy limbs under a broad, lumpy crown."""
    t = Trunk(m, r0, r0 * .58, h, lean, m.U(0, 360), crown=h - .35, mat='bark_oak', rough=.08, sway=.35)
    flare(m, t, roots, .62, r0 * 3.1 + .35, r0 * .36)
    fork_crown(m, t, 'Leaves', 'oak', limbs, reach, (18, 52), radius, tint, extra=extra, first=.25)


def birch(m, h, r0, lean=3, tint=(1, 1, 1), tiers=6, reach=1.3):
    """Birch: a slim white stem carried right through the crown, fine rising boughs and airy drooping sprays."""
    t = Trunk(m, r0, r0 * .3, h, lean, m.U(0, 360), crown=h * .42 + .2, mat='bark_birch', rough=.04, wander=.14, sway=.45)
    flare(m, t, 4, .24, r0 * 2.4 + .2, r0 * .42, crest=2, k=.6)
    yaw = m.U(0, 360); heart = t.at(h * .5)
    for i in range(tiers):
        f = i / (tiers - 1); z = h * (.42 + .54 * f); d = yaw_dir(yaw + i * 137.5, 34 + 18 * f); L = reach * (1.1 - .55 * f) * m.U(.85, 1.15)
        path = bend(m, t.at(z), d, L, 2, -.1, .12); r = t.r(z) * .45
        tube(m, 'Tree Bark', t.mat, path, [r, r * .6, 0], 4, (.62, .56, .52), (.2, .6))
        clump(m, 'Leaves', path[-1] - UP * .15, (.78 + .45 * math.sin(f * 2.6)) * m.U(.85, 1.1), 'birch', heart, 6, 1.05, tint, (.6, 1), .85, span=h * .7, size=1.35 + .4 * math.sin(f * 2.6))
    clump(m, 'Leaves', t.at(h) + UP * .2, .95, 'birch', heart, 7, 1.25, tint, (.6, 1), .9, span=h * .5, size=1.6)


def willow(m, h, r0, lean=8, limbs=5, reach=2.2, tint=(1, 1, 1)):
    """Willow: a leaning, furrowed bole, arching limbs, and curtains of withies hanging nearly to the water."""
    t = Trunk(m, r0, r0 * .62, h, lean, m.U(0, 360), crown=h - .3, mat='bark_mossy', rough=.11, sway=.3)
    flare(m, t, 7, .6, r0 * 3.3 + .4, r0 * .34, arch=.06)
    head = t.at(h); heart = head + UP * .2; yaw = m.U(0, 360)
    for i in range(limbs):
        a = yaw + i * 360 / limbs + m.U(-18, 18); path = bend(m, head - UP * .1, yaw_dir(a, m.U(46, 62)), reach * m.U(.9, 1.15), 3, -.75, .1); r = t.r1 * .58
        tube(m, 'Tree Bark', t.mat, path, [r, r * .7, r * .42, r * .12], 5, t.tint, (.3, .6))
        for j, p in ((1, path[1]), (2, path[2]), (3, path[3])):
            for s in (-1, 1):
                b = math.radians(a + s * (26 + 22 * (j < 3))); out = Vector((math.cos(b), math.sin(b), 0)); side = Vector((-out.y, out.x, 0)); drop = min(2, (1.5 + .2 * j) * m.U(.85, 1.12))
                card(m, 'Leaves', p + out * .17 * j + UP * (.28 - drop / 2), (side + out * s * .35).normalized(), (UP - out * .16).normalized(), 1.7, drop, 'willow', heart, tint, (.62, 1), .95, solid='top', span=4, bump=.16)
                if j > 1: card(m, 'Leaves', p + out * (.17 * j + .06) - UP * (drop * .45 + m.U(.55, .8)), (side - out * s * .2).normalized(), UP, 1.5, min(2, t.foot.z + p.z - .1, 1.75), 'willow', heart, tint, (.6, .95), 1, solid='top', span=4)
        clump(m, 'Leaves', path[2] + UP * .25, 1.05, 'birch', heart, 5, .45, (.9, .95, .9), (.65, 1), .7, span=4, size=1.8)
    clump(m, 'Leaves', head + UP * reach * .62, 1.2, 'birch', heart, 6, .5, (.9, .95, .9), (.65, 1), .7, span=4, size=1.9)


def palm(m, h, r0, lean, fronds=10, tint=(1, 1, 1)):
    """Shore palm: a ringed, leaning stem swollen at the foot, a head of arching fronds and a skirt of dead ones."""
    t = Trunk(m, r0, r0 * .6, h, lean, m.U(0, 360), crown=h - .15, mat='bark_palm', rough=.03, wander=.12, sway=.4)
    flare(m, t, 7, .2, r0 * 1.9 + .06, r0 * .42, crest=2, spread=.12, segs=2, plank=True)
    head = t.at(h); yaw = m.U(0, 360); heart = head - UP * .8
    tube(m, 'Tree Bark', t.mat, [head - UP * .05, head + UP * .22, head + UP * .5], [r0 * .85, r0 * .75, 0], 6, (.9, .95, .7), (.4, .4))
    for i in range(fronds + 3):
        dead = i >= fronds; a = yaw + i * 137.5; up = (62 - 52 * i / fronds) if not dead else -42
        bough(m, 'Leaves', head + UP * (.32 if not dead else .02), yaw_dir(a, up), m.U(2.4, 2.9) if not dead else 1.5, .95 if not dead else .8, 'palm', (.95, .8, .62) if dead else tint, (.65, 1), (.4, 1),
              droop=.5 if not dead else .25, ridge=.2, heart=heart, segs=3 if not dead else 2)


def cypress(m, h, r0, lean=1, tiers=8, tint=(1, 1, 1), knees=5, reach=1.8):
    """Swamp cypress: a fluted, buttressed foot that stands in water, root knees, flat feathery tiers hung with moss."""
    t = Trunk(m, r0, r0 * .3, h, lean, m.U(0, 360), crown=h * .5 + .2, mat='bark_mossy', rough=.06, wander=.08, sway=.25)
    flare(m, t, 8, 1.3, r0 * 2.3 + .35, r0 * .34, spread=.15, inner=.75, segs=3)
    for i in range(knees):                                # knees: rounded pegs the roots push up out of the mud
        a = m.U(0, math.tau); d = r0 * 2 + m.U(.55, 1.15); z = m.U(.22, .55); c = Vector((math.cos(a) * d, math.sin(a) * d, -.15)); w = m.U(.09, .14)
        tube(m, 'Stump Roots', t.mat, [c, c + UP * (z * .7 + .15), c + Vector((m.U(-.04, .04), m.U(-.04, .04), z + .15))], [w, w * .7, 0], 5, (.9, .88, .84), (0, 0), start_shade=.6)
    yaw = m.U(0, 360); heart = t.at(h * .5)
    for i in range(tiers):
        f = i / (tiers - 1)
        for s in range(4 if f < .7 else 3):
            a = yaw + i * 38 + s * (90 if f < .7 else 120) + m.U(-14, 14); z = h * (.5 + .46 * f) + m.U(-.25, .25); l = min(2, reach * (1.1 - .6 * f) * m.U(.8, 1.15)); d = yaw_dir(a, 14 + 22 * f)
            p = t.at(z); bough(m, 'Leaves', p, d, l, min(1.9, l * 1.05), 'cypress', tint, (.75, 1), (.2, .7), droop=.3, ridge=.12, heart=heart)
            if s == 0 and f < .8:
                tube(m, 'Tree Bark', t.mat, [p, p + d * l * .75 - UP * l * .1], [.05, 0], 3, t.tint, (.1, .4)); q = p + d * l * .6; side = d.cross(UP).normalized()
                card(m, 'Leaves', q - UP * .42, (d + side * .5).normalized(), UP, 1.0, .9, 'moss', heart, (1, 1, 1), (.75, 1), .9, solid='top', span=3)
    for b in range(3): bough(m, 'Leaves', t.at(h * .95), yaw_dir(yaw + b * 120, 76), 1.0, .7, 'cypress', tint, (.8, 1), (1, 1), droop=0, segs=1, squash=.6)


def emergent(m, h, r0, tiers=2, tint=(1, 1, 1), lean=1, reach=2.7, radius=1.75, fins=5):
    """Rainforest giant: a huge clean bole on plank buttresses, mossy below, with separate layered crowns far overhead."""
    t = Trunk(m, r0, r0 * .46, h * .86, lean, m.U(0, 360), crown=h * .58 + .2, mat='bark_mossy', rough=.05, wander=.12, sway=.2)
    flare(m, t, fins, 1.5 * (r0 / .5), r0 * 3.1 + .4, r0 * .26, spread=.18, inner=.75, segs=3, crest=2, plank=True)
    flare(m, t, 4, .3, r0 * 4 + .4, r0 * .2, crest=2)
    yaw = m.U(0, 360); heart = t.at(h * .52)
    for i in range(tiers):
        f = i / max(1, tiers); z = h * (.58 + .26 * f)
        for s in range(3):
            a = yaw + s * 120 + i * 60 + m.U(-18, 18); d = yaw_dir(a, 20 + 16 * f); path = bend(m, t.at(z), d, reach * (1 - .18 * f) * m.U(.85, 1.15), 3, .35, .12); r = t.r(z) * .5
            tube(m, 'Tree Bark', t.mat, path, [r, r * .7, r * .46, r * .15], 5, t.tint, (.1, .5)); clump(m, 'Leaves', path[-1] + UP * .25, radius * m.U(.9, 1.1), 'broad', heart, 8, .5, tint, (.5, .95), span=h * .4, size=2)
    head = t.at(t.h)
    for s in range(3):
        path = bend(m, head - UP * .1, yaw_dir(yaw + 30 + s * 120, 52), reach * .62, 2, .2, .1); r = t.r1 * .62
        tube(m, 'Tree Bark', t.mat, path, [r, r * .6, r * .2], 5, t.tint, (.2, .5)); clump(m, 'Leaves', path[-1] + UP * .3, radius * .95, 'broad', heart, 8, .55, tint, (.55, 1), span=h * .4, size=2)
    clump(m, 'Leaves', head + UP * reach * .75, radius, 'broad', heart, 8, .6, tint, (.6, 1), span=h * .4, size=2)


def acacia(m, h, r0, lean, limbs=4, spread=2.5, tint=(1, 1, 1)):
    """Umbrella acacia: the bole leans and splits into wide-angled limbs that all stop at one level, under a thin flat roof."""
    t = Trunk(m, r0, r0 * .6, h * .5, lean, m.U(0, 360), crown=h * .5 - .25, mat='bark_acacia', rough=.08, sway=.3)
    flare(m, t, 5, .5, r0 * 2.8 + .3, r0 * .42, crest=2)
    head = t.at(t.h); yaw = m.U(0, 360); top = h; heart = Vector((head.x, head.y, h - 2.2))
    for i in range(limbs):
        a = yaw + i * 360 / limbs + m.U(-20, 20); R = spread * m.U(.75, 1.05); out = yaw_dir(a, 0); end = Vector((head.x, head.y, top)) + out * R; r = t.r1 * .62
        knee = head.lerp(end, .45) + UP * m.U(-.25, .1) + out * .18; path = [head - UP * .08, knee, head.lerp(end, .78) + UP * .08, end]
        tube(m, 'Tree Bark', t.mat, path, [r, r * .7, r * .45, r * .15], 5, t.tint, (.3, .5))
        for s in (-1, 1):
            e = Vector((head.x, head.y, top + m.U(-.1, .2))) + yaw_dir(a + s * 34, 0) * R * .72; tube(m, 'Tree Bark', t.mat, [knee, e], [r * .42, 0], 3, t.tint, (.3, .5))
        clump(m, 'Leaves', end + UP * .1, 1.25, 'acacia', heart, 5, .2, tint, (.6, 1), .6, span=3, size=2, bump=.12)
        clump(m, 'Leaves', Vector((head.x, head.y, top + .22)) + yaw_dir(a + 40, 0) * R * .5, 1.2, 'acacia', heart, 4, .2, tint, (.65, 1), .6, span=3, size=2, bump=.12)


def baobab(m, h, r0, limbs=6, tint=(1, 1, 1), lean=2):
    """Baobab: a swollen grey barrel, then stubby limbs like roots in the air, each with a small tuft of leaves."""
    t = Trunk(m, r0, r0 * .72, h * .66, lean, m.U(0, 360), crown=h * .66 - .3, mat='bark_baobab', rough=.07, sway=.1, cap=True)
    flare(m, t, 7, .9, r0 * 1.9 + .3, r0 * .3, spread=.15)
    head = t.at(t.h); yaw = m.U(0, 360); heart = head + UP
    for i in range(limbs):
        a = yaw + i * 360 / limbs + m.U(-14, 14); out = yaw_dir(a, 0); s = head + out * t.r1 * .5 - UP * .22; r = t.r1 * m.U(.36, .46)
        path = bend(m, s, yaw_dir(a, m.U(26, 60)), h * .34 * m.U(.85, 1.2), 3, .35, .2); tube(m, 'Tree Bark', t.mat, path, [r, r * .62, r * .36, r * .12], 5, t.tint, (.1, .4), start_shade=.9)
        for k in (-1, 1):
            q = bend(m, path[2], yaw_dir(a + k * 48, m.U(20, 50)), h * .15, 2, .3, .2); tube(m, 'Tree Bark', t.mat, q, [r * .34, r * .2, 0], 4, t.tint, (.2, .5)); clump(m, 'Leaves', q[-1], .5, 'baobab', heart, 3, .6, tint, (.65, 1), .6, span=3, size=1.05)
        clump(m, 'Leaves', path[-1], .6, 'baobab', heart, 4, .6, tint, (.65, 1), .6, span=3, size=1.2)


def dead(m, h, r0, limbs=4, lean=5, mat='bark_dead', twigs=True, snapped=False, tint=(1, 1, 1), wild=.3, elev=(15, 55)):
    """A standing dead tree: barkless and bleached (or burnt black), crooked broken limbs, bare twigs."""
    t = Trunk(m, r0, r0 * (.62 if snapped else .42), h, lean, m.U(0, 360), crown=h * .55 + .2, mat=mat, rough=.1, wander=.14, sway=.15, tint=tint)
    flare(m, t, 6, .55, r0 * 3.2 + .35, r0 * .34, arch=.05)
    head = t.at(h); yaw = m.U(0, 360); r = t.r1
    if snapped:                                           # the top broke off: a crown of splinters
        for i in range(5):
            o = yaw_dir(yaw + i * 72, 0); tube(m, 'Tree Bark', mat, [head + o * r * .55 - UP * .12, head + o * r * m.U(.3, .75) + UP * m.U(.25, .85)], [r * .5, 0], 3, tint, (.1, .1), start_shade=.9)
    else:
        path = bend(m, head - t.dir * .05, t.dir + Vector((m.U(-.3, .3), m.U(-.3, .3), 0)), h * .34, 3, .1, wild); tube(m, 'Tree Bark', mat, path, [r, r * .7, r * .4, 0], 5, tint, (.15, .4), start_shade=1)
    for i in range(limbs):
        f = i / max(1, limbs - 1); z = h * (.55 + .4 * f); a = yaw + i * 137.5; L = (.9 + h * .3) * (1.1 - .4 * f) * m.U(.8, 1.2); broken = m.rng.random() < .25; q = t.r(z) * .58
        path = bend(m, t.at(z), yaw_dir(a, m.U(*elev)), L * (.5 if broken else 1), 3, .25, wild); tube(m, 'Tree Bark', mat, path, [q, q * .72, q * .5, q * .34 if broken else 0], 4, tint, (.05, .35))
        if broken: continue
        s = bend(m, path[1], yaw_dir(a + m.rng.choice([-60, 60]), m.U(25, 60)), L * .5, 2, .2, wild); tube(m, 'Tree Bark', mat, s, [q * .42, q * .28, 0], 3, tint, (.1, .35))
        if twigs:
            d = (path[3] - path[1]).normalized(); w = min(1.8, L)
            card(m, 'Leaves', path[2] + d * w * .42, d.cross(UP).normalized(), d, w, w, 'twigs', head, tint, (.9, 1), .4, solid='low')


BUILD = {
    'Spruce_A': (spruce, dict(h=8.5, r0=.30, levels=10, spread=1.6, bare=.21)),
    'Spruce_B': (spruce, dict(h=11.5, r0=.37, levels=14, spread=1.9, bare=.2, lean=1, tint=(.94, 1, .95), gaps=.1)),
    'Spruce_C': (spruce, dict(h=13.5, r0=.36, levels=16, spread=1.25, bare=.15, tint=(.88, .96, 1))),
    'ScotsPine_A': (pine, dict(h=7.5, r0=.30, clumps=5, lean=4, first=.48)),
    'ScotsPine_B': (pine, dict(h=10, r0=.36, clumps=6, lean=2, first=.58, reach=2.1)),
    'ScotsPine_C': (pine, dict(h=12.5, r0=.42, clumps=7, lean=5, first=.6, reach=2.3, tint=(.95, 1, .9))),
    'MountainPine_A': (mountain_pine, dict(h=3.4, r0=.24, lean=10, sweep=.6)),
    'MountainPine_B': (mountain_pine, dict(h=4.8, r0=.33, lean=6, sweep=.35, tint=(.92, .98, 1))),
    'Oak_A': (oak, dict(h=3.4, r0=.34, limbs=4, reach=1.7, radius=1.3)),
    'Oak_B': (oak, dict(h=4.3, r0=.42, limbs=5, reach=2.1, radius=1.45, extra=3, tint=(.94, 1, .9))),
    'Oak_C': (oak, dict(h=5.6, r0=.38, limbs=4, reach=2.0, radius=1.4, lean=6, extra=4, tint=(1, .97, .85))),
    'Birch_A': (birch, dict(h=5.2, r0=.17, tiers=5)),
    'Birch_B': (birch, dict(h=7.2, r0=.22, tiers=7, reach=1.5, lean=5, tint=(1, 1, .9))),
    'Birch_C': (birch, dict(h=6.3, r0=.19, tiers=6, lean=9, reach=1.2, tint=(.92, 1, .95))),
    'Willow_A': (willow, dict(h=2.7, r0=.42)),
    'Willow_B': (willow, dict(h=3.6, r0=.52, lean=13, limbs=6, reach=2.5, tint=(.94, 1, .92))),
    'Palm_A': (palm, dict(h=4.6, r0=.21, lean=5)),
    'Palm_B': (palm, dict(h=6.4, r0=.24, lean=12, fronds=11)),
    'Cypress_A': (cypress, dict(h=10, r0=.46)),
    'Cypress_B': (cypress, dict(h=13.5, r0=.58, tiers=10, reach=1.95, knees=7, tint=(.94, 1, .92))),
    'Emergent_A': (emergent, dict(h=13, r0=.48, tiers=2, reach=2.2, radius=1.5)),
    'Emergent_B': (emergent, dict(h=17, r0=.58, tiers=2, fins=6, tint=(.92, 1, .96))),
    'Emergent_C': (emergent, dict(h=21, r0=.68, tiers=2, reach=3.2, radius=1.95, fins=6, lean=2, tint=(1, 1, .9))),
    'Acacia_A': (acacia, dict(h=4.2, r0=.24, lean=6, limbs=3, spread=2.0)),
    'Acacia_B': (acacia, dict(h=5.4, r0=.30, lean=9, limbs=4, spread=2.7)),
    'Acacia_C': (acacia, dict(h=6.6, r0=.34, lean=4, limbs=5, spread=3.1, tint=(.95, 1, .9))),
    'Baobab_A': (baobab, dict(h=6.2, r0=.95)),
    'Baobab_B': (baobab, dict(h=8.2, r0=1.2, limbs=7, lean=3, tint=(1, .97, .9))),
    'DeadTree_A': (dead, dict(h=3.8, r0=.28, limbs=6)),
    'DeadTree_B': (dead, dict(h=5.2, r0=.36, limbs=6, lean=3, snapped=True)),
    'DeadTree_C': (dead, dict(h=2.6, r0=.32, limbs=5, lean=15, wild=.42, elev=(5, 40), tint=(1, .94, .86))),
    'CharredTree_A': (dead, dict(h=4.4, r0=.3, limbs=4, mat='bark_char', twigs=False, snapped=True, lean=4)),
    'CharredTree_B': (dead, dict(h=5.8, r0=.34, limbs=7, mat='bark_char', twigs=False, lean=2)),
}
KIND = dict(Spruce='Pine', ScotsPine='Pine', MountainPine='Pine', Oak='Broadleaf', Birch='Broadleaf', Willow='Broadleaf', Palm='Broadleaf', Cypress='Tall', Emergent='Tall',
            Acacia='Acacia', Baobab='Acacia', DeadTree='Dead', CharredTree='Dead')


def build(*names, gap=8.0):
    order = list(BUILD)
    for n in names or order:
        fn, kw = BUILD[n]; i = order.index(n)
        with Model(n, (i * gap, 0, 0), 'Trees', kind=KIND[n.rsplit('_', 1)[0]], protoHeight=kw['h']) as m: fn(m, **kw)
