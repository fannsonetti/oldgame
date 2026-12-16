"""The approved deposits again in another host rock. exec() in the live Blender after variant_lib.py.

Same mesh, same UVs, same ore down to the pixel: only the stone's tile and the tint where the ore fades into it change.
Names: Deposit_Copper_Sandstone, Deposit_Copper_Sandstone_Medium; ore_copper_sandstone, ore_copper_sandstone_medium.
"""
ROCK = dict(GreyStone=GREY, Limestone=LIME, Sandstone=SAND, Basalt=BAS)
ALT = dict(Copper='Sandstone', Iron='Basalt', Zinc='Limestone', Lead='GreyStone', Silver='Basalt', Gold='GreyStone', Nickel='Basalt', Titanium='Basalt')
LIFT = dict(Titanium=(1.36, 1.39, 1.38))                                           # black ore on black rock: the ashy basalt that already sits under the obsidian


def dresser(name, size):
    host = ALT[name]; full = '_'.join(x for x in (name, host, size) if x); i = list(ALT).index(name); tile = ROCK[host]
    def dress(m):
        m.pattern = m.tex; m.name, m.tex, m.group = 'Deposit_' + full, 'ore_' + full.lower(), 'Deposit hosts'; m.at = Vector((('', 'Medium', 'Small').index(size) * 3.4, i * 3.4, 0)); m.info['host'] = host
        if m.tex not in bpy.data.images: bpy.data.images.new(m.tex, 4, 4)
        m.mats['Rock'] = (m.tex,)
        img = bpy.data.images.load((ROOT if tile.endswith('bare') else ROOT.replace('Deposits', 'Environment')) + '\\Textures\\' + tile + '.png')
        m.tile = np.array(img.pixels[:]).reshape(img.size[1], img.size[0], 4)[..., :3] * 255 * np.array(LIFT.get(name, (1, 1, 1))); bpy.data.images.remove(img)
        m.stain = tuple(.55 * np.array(PAINT[name][0][0][0], float) + .45 * m.tile.mean((0, 1)))      # between the ore's main colour and the new stone
    return dress


def build_host(name, size=''):
    dress = dresser(name, size)
    if size: return build_variant(name, size, dress)
    o = ORES[name]
    with Ore(name, o['base'], (0, 0, 0), o.get('turn', 0)) as m:
        dress(m)
        for yaw, elev, half, kw in o['chunks']: m.chunk(yaw, elev, half, **kw)
        paint_ore(m, o['tones'], **dict(o['look'], stain=m.stain))
