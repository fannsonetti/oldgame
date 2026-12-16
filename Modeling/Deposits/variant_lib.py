"""A medium and a small variant of each approved deposit. exec() in the live Blender after mineral_lib.py; the bases are never touched.

Every variant is cut anew: its own stone, its own chunks. Only the stone tile and the mineral colours come from the approved base.
Facets stay the size they are on the bases, so a smaller rock has fewer of them, and the texture keeps 64 texels a metre.
Names: Deposit_Copper_Medium, ore_copper_medium.
"""
XN, YN = (-1, 0, 0), (0, -1, 0)
GREY, LIME, SAND, BAS = 'rock_granite_bare', 'rock_limestone', 'rock_sandstone', 'rock_basalt'
HOST = dict(Copper=GREY, Tin=GREY, Iron=GREY, Zinc=GREY, Silver=GREY, Nickel=GREY, Titanium=GREY, Lead=LIME, Coal=LIME, Gold=SAND, Platinum=BAS, Sulfur=BAS, Quartz=GREY, Obsidian=BAS)
TONE = dict(Coal=(.60, .59, .61), Sulfur=(1.12, 1.14, 1.12), Obsidian=(1.45, 1.52, 1.47))                # what mineral_lib.py multiplies the tile by
PAINT = {k: (o['tones'], {a: b for a, b in o['look'].items() if a not in ('spots', 'veins', 'halo')}) for k, o in ORES.items()}
PAINT['Coal'] = [((35, 35, 35), 4), ((45, 44, 43), 1.4), ((25, 25, 26), 1.6)], dict(stain=(66, 64, 63), edge=1.5, tone=.3, scale=4)
PAINT['Sulfur'] = [((186, 172, 80), 3), ((208, 197, 120), 1.5), ((163, 146, 62), 1.8), ((132, 112, 66), .8)], dict(stain=(92, 86, 58), pure={3: (174, 150, 74)}, edge=1.12, tone=.1)
CUBE, SHALE = dict(cuts=1, rough=.1), dict(cuts=4, rough=.26)                                            # galena breaks in cubes, coal in rough blocks

# stone: rock_mesh solids (centre, half sizes, cutting planes, roughness, yaw). chunks: yaw, elevation, half sizes, chunk()'s options. -90 is the front.
VARIANTS = {
    'Copper': dict(
        Medium=dict(tris=52, halo=.2, stone=[((.1, 0, .12), (.74, .66, .98), [((1, -.2, .35), .6), ((-1, .1, .75), .5), ((.1, -1, .3), .62), ((0, 1, .3), .66)], .13, 20)],    # a wedge leaning right, ore down its long slope
            chunks=[(-112, 46, (.27, .20, .25), dict(turn=35, tilt=(8, 6), out=-.2, aim=(-.1, 0, .3))), (-62, 18, (.19, .23, .22), dict(turn=-15, out=-.25, aim=(.1, 0, .2))), (-165, 18, (.18, .15, .19), dict(turn=12, out=-.2)), (60, 40, (.21, .17, .20), dict(turn=40, out=-.25))],
            spots=[(.2, -.4, .6, .22)]),
        Small=dict(tris=32, halo=.16, stone=[((-.12, 0, .0), (.46, .44, .40), [((-.3, 0, 1), .62), ((.2, -1, .2), .7)], .14, 0), ((.28, -.06, .0), (.30, .32, .26), [((.4, 0, 1), .6)], .12, 30)],  # one big nodule on a low split cobble
            chunks=[(-70, 56, (.21, .18, .20), dict(turn=20, tilt=(-10, 8), out=-.05, aim=(-.1, 0, .12))), (-25, 22, (.13, .11, .13), dict(turn=48, out=-.15, aim=(.2, -.05, .08)))])),
    'Tin': dict(
        Medium=dict(tris=52, halo=.19, stone=[((-.26, .02, .16), (.58, .62, .78), [(Z, .62), (XN, .66), (YN, .66), ((1, 0, .2), .72)], .08, 12), ((.42, -.04, .04), (.50, .54, .42), [(Z, .62), (X, .68), ((.1, -1, .1), .72)], .08, -8)],   # a step: tall block, low block
            chunks=[(-78, 30, (.20, .26, .22), dict(turn=8, out=-.2, aim=(.28, 0, .22))), (-112, 40, (.22, .17, .20), dict(turn=-20, tilt=(6, 0), out=-.22, aim=(-.3, 0, .35))), (-20, 40, (.15, .13, .16), dict(turn=30, out=-.15, aim=(.4, 0, .1))), (100, 26, (.22, .18, .21), dict(turn=15, out=-.28, aim=(-.1, 0, .25)))]),
        Small=dict(tris=30, halo=.15, stone=[((0, 0, .02), (.62, .42, .36), [((.45, 0, 1), .46), ((-1, .2, .3), .72), (YN, .74)], .09, 25)],                            # a tilted slab, ore along its raised edge
            chunks=[(-150, 40, (.15, .13, .17), dict(turn=-12, tilt=(0, 10), out=-.3, aim=(-.10, 0, .08))), (-75, 30, (.15, .13, .15), dict(turn=32, out=-.2, aim=(-.02, 0, .1))), (-20, 30, (.10, .09, .11), dict(turn=10, out=-.1, aim=(.2, 0, .02)))])),
    'Iron': dict(
        Medium=dict(tris=60, halo=.2, stone=[((-.40, .06, .06), (.56, .60, .60), [((-.6, 0, 1), .66), ((-.2, -1, .3), .7)], .14, 0), ((.42, -.02, .12), (.50, .56, .84), [((.5, .1, 1), .62), ((1, -.4, .2), .66)], .13, 30)],   # two humps, a big block jammed in the saddle
            chunks=[(-92, 52, (.29, .22, .28), dict(turn=14, tilt=(-6, 12), out=-.02, aim=(-.02, -.12, .25))), (-38, 24, (.18, .15, .19), dict(turn=-32, out=-.2, aim=(.4, 0, .3))), (-140, 22, (.16, .19, .18), dict(turn=20, out=-.2, aim=(-.35, 0, .15))), (96, 34, (.22, .18, .21), dict(turn=-18, out=-.2, aim=(.2, 0, .25)))]),
        Small=dict(tris=30, halo=.16, stone=[((0, 0, .06), (.42, .40, .62), [((.7, -.3, .6), .5), ((-.8, .1, .5), .6), ((.1, 1, .3), .66)], .12, 10)],                     # a stubby point, ore collar at its foot
            chunks=[(-118, 12, (.19, .15, .18), dict(turn=-25, out=-.1, aim=(0, 0, .12))), (-40, 30, (.14, .17, .15), dict(turn=15, out=-.2, aim=(0, 0, .18))), (70, 20, (.12, .11, .13), dict(turn=40, out=-.2, aim=(0, 0, .12)))])),
    'Zinc': dict(
        Medium=dict(tris=52, halo=.19, stone=[((0, 0, .08), (1.02, .52, .58), [((.1, -.6, 1), .56), ((1, 0, .5), .72), ((-1, 0, .15), .76), ((0, 1, .4), .64)], .09, -14)],  # a long low ridge, ore strung along it
            chunks=[(-100, 58, (.22, .18, .23), dict(turn=-10, out=-.12, aim=(-.42, .04, .15))), (-80, 40, (.25, .19, .22), dict(turn=24, tilt=(8, 0), out=-.2, aim=(.12, 0, .2))), (-58, 30, (.14, .12, .15), dict(turn=-30, out=-.15, aim=(.55, -.1, .12))), (84, 30, (.19, .16, .19), dict(turn=8, out=-.22, aim=(.1, 0, .2)))]),
        Small=dict(tris=28, halo=.15, stone=[((0, 0, .02), (.46, .44, .46), [(Z, .6), (X, .66), ((-1, -.2, 0), .66), ((0, -1, .15), .62)], .07, 28)],                       # a square cobble with a tooth of ore on top
            chunks=[(-60, 78, (.17, .13, .19), dict(turn=20, tilt=(16, -18), out=.02, aim=(-.04, .02, .1))), (-100, 16, (.16, .13, .15), dict(turn=-14, out=-.25, aim=(.04, 0, .08))), (30, 18, (.11, .10, .12), dict(turn=30, out=-.2, aim=(0, .05, .08)))])),
    'Lead': dict(
        Medium=dict(tris=62, halo=.19, stone=[((-.06, .02, .04), (.86, .72, .42), [(Z, .62), ((-1, .3, .1), .74), ((.3, -1, 0), .76)], .18, 6), ((.16, .08, .46), (.52, .50, .42), [((.35, 0, 1), .6), ((-1, -.2, .2), .66)], .2, 32)],  # a knob on a ledge, cubes set on the ledge
            chunks=[(-128, 48, (.22, .20, .22), dict(turn=18, out=.0, aim=(-.32, -.18, .12), **CUBE)), (-72, 24, (.20, .19, .21), dict(turn=40, tilt=(6, 0), out=-.15, aim=(.14, 0, .42), **CUBE)), (-48, 12, (.15, .14, .16), dict(turn=8, out=-.15, aim=(.2, 0, .1), **CUBE)), (80, 26, (.20, .18, .20), dict(turn=25, out=-.2, aim=(.1, 0, .25), **CUBE))]),
        Small=dict(tris=32, halo=.15, stone=[((0, 0, .04), (.54, .48, .46), [((-.4, .1, 1), .64), ((1, -.5, .2), .7)], .24, 50)],                                           # a rounded cobble, two cubes grown together
            chunks=[(-100, 40, (.17, .16, .17), dict(turn=12, out=-.05, aim=(-.1, 0, .12), **CUBE)), (-62, 22, (.13, .12, .14), dict(turn=52, tilt=(10, 6), out=-.02, aim=(.08, 0, .1), **CUBE)), (110, 36, (.11, .10, .11), dict(turn=30, out=-.15, aim=(0, 0, .1), **CUBE))])),
    'Silver': dict(
        Medium=dict(tris=56, halo=.19, stone=[((-.20, .04, .16), (.48, .50, 1.18), [((1, .1, .35), .52), ((-1, .1, .3), .56), ((0, -1, .35), .58), ((0, 1, .3), .6)], .1, 14), ((.36, -.08, .04), (.44, .44, .70), [((1, .1, .5), .58), ((-.2, -1, .5), .6)], .1, -20)],  # a tall and a short fang
            chunks=[(-70, 26, (.21, .17, .24), dict(turn=18, tilt=(4, -6), out=-.12, aim=(.14, -.1, .28))), (-108, 14, (.17, .21, .20), dict(turn=-12, out=-.25, aim=(-.22, 0, .62))), (-165, 14, (.14, .13, .16), dict(turn=32, out=-.2, aim=(-.2, 0, .2))), (88, 18, (.19, .15, .19), dict(turn=12, out=-.28, aim=(-.15, 0, .4)))]),
        Small=dict(tris=28, halo=.15, stone=[((0, 0, .03), (.62, .36, .50), [((-.8, 0, 1), .5), ((1, -.1, .2), .66), ((0, -1, .3), .62)], .1, -22)],                         # a shark-fin wedge
            chunks=[(-95, 24, (.19, .14, .17), dict(turn=-24, out=-.2, aim=(.08, 0, .12))), (-150, 42, (.12, .11, .14), dict(turn=20, out=-.1, aim=(-.2, 0, .06))), (80, 30, (.13, .11, .13), dict(turn=10, out=-.2, aim=(.12, 0, .12)))])),
    'Gold': dict(
        Medium=dict(tris=72, halo=.18, stone=[((-.02, 0, .06), (.66, .60, .46), [(Z, .62), (X, .68), ((-1, .1, 0), .7), (YN, .68)], .07, 10), ((.04, .03, .42), (.46, .44, .28), [(Z, .64), ((0, 0, -1), .64), (XN, .7), (YN, .7)], .07, -12), ((.00, .0, .72), (.60, .54, .30), [(Z, .6), ((0, 0, -1), .55), (X, .7), ((-.2, -1, 0), .68)], .08, 24)],  # a hoodoo: cap, worn neck, foot
            chunks=[(-84, 12, (.23, .18, .20), dict(turn=-16, out=-.1, aim=(.02, 0, .44))), (-130, 20, (.17, .14, .18), dict(turn=28, out=-.15, aim=(-.08, 0, .72))), (-42, 18, (.17, .15, .17), dict(turn=10, out=-.2, aim=(.1, 0, .12))), (92, 16, (.20, .16, .19), dict(turn=-20, out=-.2, aim=(0, 0, .42)))],
            veins=[((-.4, -.45, .12), (.3, -.45, .22), .035)]),
        Small=dict(tris=38, halo=.10, stone=[((0, 0, .0), (.68, .52, .30), [(Z, .62), (X, .72), ((-1, .4, 0), .7), (YN, .7)], .07, -10), ((-.14, .05, .24), (.38, .34, .20), [(Z, .6), (X, .68), (YN, .7)], .08, 14)],   # two thin beds, ore wedged on the step
            chunks=[(-58, 42, (.15, .12, .14), dict(turn=34, tilt=(0, 8), out=-.05, aim=(.18, -.06, .12))), (-115, 22, (.10, .09, .11), dict(turn=-18, out=-.2, aim=(-.14, 0, .24))), (95, 24, (.11, .09, .11), dict(turn=14, out=-.2, aim=(-.05, 0, .14)))])),
    'Platinum': dict(
        Medium=dict(tris=58, halo=.17, stone=[((0, .02, .12), (.66, .70, 1.0), [((1, -.5, .6), .5), ((-1, -.3, .5), .56), ((.1, 1, .5), .6)], .24, 35)],                        # a steep dark crag, ore stacked up its ridge
            chunks=[(-92, 44, (.21, .18, .23), dict(turn=12, tilt=(0, 8), out=-.15, aim=(0, 0, .5))), (-62, 12, (.24, .18, .22), dict(turn=-20, out=-.22, aim=(.05, 0, .25))), (-140, 12, (.16, .14, .17), dict(turn=30, out=-.2, aim=(0, 0, .2))), (75, 28, (.20, .16, .20), dict(turn=20, out=-.25, aim=(0, 0, .35)))]),
        Small=dict(tris=32, halo=.14, stone=[((0, 0, .02), (.60, .46, .36), [((.2, -.3, 1), .58), ((-1, -.3, .3), .68)], .16, -15)],                                          # a flat clinker with one proud nugget
            chunks=[(-50, 62, (.17, .15, .19), dict(turn=-28, tilt=(-8, 10), out=.02, aim=(.12, 0, .06))), (-122, 26, (.14, .12, .14), dict(turn=22, out=-.18, aim=(-.1, 0, .08))), (100, 28, (.11, .10, .12), dict(turn=5, out=-.15, aim=(0, 0, .08)))])),
    'Nickel': dict(
        Medium=dict(tris=72, halo=.13, stone=[((-.36, .16, .10), (.50, .50, .66), [((-.3, .2, 1), .66), ((-1, -.2, .2), .72)], .1, 10), ((.34, .20, .04), (.48, .46, .48), [((.4, 0, 1), .64)], .1, 40), ((.04, -.34, .0), (.42, .38, .34), [((0, -.4, 1), .6)], .1, -20)],  # three boulders sharing one seam of ore
            chunks=[(-88, 50, (.22, .18, .22), dict(turn=-14, tilt=(6, 6), out=.0, aim=(.02, -.12, .22))), (-118, 34, (.19, .15, .19), dict(turn=26, out=-.2, aim=(-.38, .1, .3))), (-30, 30, (.16, .14, .17), dict(turn=-34, out=-.2, aim=(.38, .15, .14))), (96, 30, (.21, .17, .20), dict(turn=18, out=-.25, aim=(-.1, .2, .2)))]),
        Small=dict(tris=30, halo=.10, stone=[((0, 0, .08), (.48, .44, .54), [((.3, -.2, 1), .74), ((-.9, -.6, .1), .7)], .12, 0)],                                            # an egg of stone, ore wrapped round its shoulder
            chunks=[(-125, 26, (.18, .14, .16), dict(turn=-32, out=-.22, aim=(0, 0, .14))), (-58, 42, (.14, .16, .15), dict(turn=18, out=-.2, aim=(0, 0, .16))), (20, 24, (.12, .10, .12), dict(turn=40, out=-.2, aim=(0, 0, .12)))])),
    'Titanium': dict(
        Medium=dict(tris=50, halo=.14, stone=[((.04, 0, .18), (.60, .50, 1.02), [((-.45, 0, 1), .6), (X, .6), ((-1, -.2, 0), .64), ((0, -1, .1), .62), ((0, 1, .2), .64)], .08, -18)],  # a standing block with a sheared top
            chunks=[(-98, 8, (.22, .18, .21), dict(turn=20, out=-.22, aim=(0, 0, .28))), (-72, 22, (.17, .20, .19), dict(turn=-10, out=-.2, aim=(.12, 0, .56))), (-168, 40, (.18, .15, .18), dict(turn=30, out=-.15, aim=(-.05, 0, .45))), (86, 14, (.20, .17, .20), dict(turn=14, out=-.25, aim=(0, 0, .4)))]),
        Small=dict(tris=34, halo=.10, stone=[((-.16, .04, .02), (.40, .40, .42), [((-.2, 0, 1), .58), (XN, .68), (YN, .66)], .07, 16), ((.30, -.10, .0), (.28, .28, .24), [(Z, .62), (X, .7)], .07, 48)],  # a split block, ore filling the split
            chunks=[(-68, 50, (.13, .16, .16), dict(turn=16, tilt=(4, 12), out=-.02, aim=(.10, -.10, .10))), (-132, 24, (.14, .12, .14), dict(turn=-22, out=-.2, aim=(-.14, 0, .12))), (80, 28, (.13, .11, .13), dict(turn=34, out=-.2, aim=(-.05, 0, .1)))])),
    'Coal': dict(
        Medium=dict(tris=58, halo=.14, stone=[((.0, .02, .02), (.84, .60, .36), [(Z, .62), ((1, -.3, .1), .74), ((-1, .2, .2), .74), (YN, .74)], .12, 12), ((-.28, .10, .40), (.42, .42, .34), [((-.3, 0, 1), .6), (X, .7)], .13, -20)],   # a seam: blocks in a row between two beds
            chunks=[(-66, 40, (.26, .20, .24), dict(turn=-12, tilt=(6, -6), out=.05, aim=(.26, -.08, .18), **SHALE)), (-112, 22, (.21, .18, .21), dict(turn=22, out=-.1, aim=(-.22, 0, .30), **SHALE)), (-22, 24, (.16, .15, .17), dict(turn=44, out=-.1, aim=(.4, .05, .08), **SHALE)), (92, 30, (.23, .19, .22), dict(turn=-18, out=-.15, aim=(.05, .05, .2), **SHALE))]),
        Small=dict(tris=28, halo=.13, stone=[((0, 0, -.02), (.56, .48, .30), [((.15, 0, 1), .6), ((-1, -.4, .2), .72)], .14, -30)],                                            # mostly one shattered lump
            chunks=[(-85, 66, (.23, .18, .21), dict(turn=25, tilt=(-6, 10), out=.08, aim=(-.04, 0, .05), **SHALE)), (-30, 24, (.14, .12, .14), dict(turn=-20, out=-.05, aim=(.12, 0, .04), **SHALE)), (-158, 24, (.12, .11, .13), dict(turn=10, out=-.05, aim=(-.1, 0, .04), **SHALE))])),
    'Sulfur': dict(
        Medium=dict(tris=66, halo=.18, stone=[((-.44, .02, .06), (.44, .50, .62), [((-.5, -.2, 1), .62), ((-1, .3, .3), .7)], .2, 10), ((.10, .28, .06), (.50, .40, .74), [((.1, .5, 1), .62)], .2, 0), ((.50, -.10, .0), (.40, .44, .40), [((.6, -.2, 1), .6)], .2, 30)],  # a broken vent: three rocks round a yellow throat
            chunks=[(-90, 58, (.24, .20, .22), dict(turn=8, tilt=(10, 0), out=-.02, aim=(.04, -.12, .12))), (-100, 36, (.17, .14, .18), dict(turn=-24, out=-.2, aim=(.10, .2, .45))), (-128, 30, (.15, .13, .16), dict(turn=30, out=-.2, aim=(-.42, 0, .24))), (88, 30, (.20, .17, .19), dict(turn=12, out=-.25, aim=(.0, .2, .25)))]),
        Small=dict(tris=30, halo=.15, stone=[((0, 0, .03), (.50, .46, .42), [((.6, -.3, 1), .52), ((-1, .1, .2), .7)], .22, 20)],                                             # a cinder with a crust down one face
            chunks=[(-52, 46, (.19, .15, .16), dict(turn=-18, tilt=(0, -8), out=-.12, aim=(.04, 0, .1))), (-112, 18, (.12, .14, .13), dict(turn=24, out=-.18, aim=(0, 0, .08))), (95, 40, (.12, .10, .12), dict(turn=0, out=-.15, aim=(-.06, 0, .1)))])),
    # quartz: foot, yaw, elevation, radius, length, spin, options. obsidian: foot, yaw, elevation, across, deep, length, turn, slant[, sides]
    'Quartz': dict(
        Medium=dict(tris=32, halo=.2, stone=[((-.04, 0, -.03), (.66, .52, .30), [((-.1, .05, 1), .6), ((-1, .2, .1), .76)], .16, -20)],                                          # one long crystal lying over a short fan
            crystals=[((-.16, .02, .0), 18, 50, .25, 1.16, 8, dict(skew=(.2, .1))), ((-.26, .06, .0), 150, 66, .19, .74, 22, dict(ridge=.14)), ((-.10, -.22, .0), -108, 46, .21, .66, 5, dict(skew=(-.1, .2))),
                      ((.22, -.20, .0), -48, 34, .17, .56, 16, dict(ridge=.1)), ((-.42, -.10, .0), -170, 26, .13, .46, 0, {}), ((.02, .28, .0), 88, 44, .18, .62, 18, dict(skew=(.1, 0)))]),
        Small=dict(tris=20, halo=.18, stone=[((0, 0, -.06), (.40, .35, .22), [((.1, .1, 1), .62)], .16, 40)],                                                                    # twin points and a few stubs
            crystals=[((.05, .03, .0), 72, 80, .185, .76, 12, dict(skew=(.1, -.1))), ((-.10, .0, .0), 172, 60, .165, .56, 28, dict(ridge=.12)), ((.08, -.12, .0), -62, 40, .145, .44, 5, {}), ((.12, .10, .0), 20, 34, .11, .38, 10, dict(skew=(.1, 0))), ((-.06, .16, .0), 112, 38, .11, .36, 20, dict(ridge=.1))])),
    'Obsidian': dict(
        Medium=dict(tris=34, halo=.15, stone=[((0, 0, -.02), (.80, .52, .28), [((.05, 0, 1), .6), ((1, .2, .1), .76)], .2, 18)],                                                 # a jagged wall of blades, highest at one end
            crystals=[((-.34, .04, -.05), 120, 78, .34, .28, .92, 40, .9), ((.02, .02, -.05), 60, 74, .32, .28, .70, -10, .7, 6), ((.36, .02, -.05), 4, 60, .28, .24, .60, 65, .8), ((-.20, -.24, -.05), -112, 50, .28, .22, .50, 20, .7),
                      ((.20, -.24, -.03), -70, 40, .20, .17, .46, 50, .6), ((.0, .26, -.05), 92, 52, .30, .22, .50, -25, .8)]),
        Small=dict(tris=20, halo=.13, stone=[((0, 0, -.05), (.43, .36, .21), [((0, .1, 1), .62)], .2, -35)],                                                                     # one fat core, two splinters
            crystals=[((-.02, .04, -.05), 20, 72, .31, .27, .54, 30, 1.0, 6), ((.18, -.12, -.03), -38, 44, .19, .16, .42, 70, .7), ((-.18, -.08, -.03), -150, 44, .18, .16, .40, 10, .8)])),
}


def build_variant(name, size, dress=None):
    v = VARIANTS[name][size]; full = name + '_' + size; at = (5 + 2.6 * list(VARIANTS[name]).index(size), 3.0 * list(VARIANTS).index(name), 0)
    with Mineral(full, at, HOST[name], v['stone'], v['tris'], TONE.get(name, (1, 1, 1))) as m:
        m.group = 'Deposit variants'; m.info['base'] = 'Deposit_' + name
        if dress: dress(m)
        for yaw, elev, half, kw in v.get('chunks', ()): m.chunk(yaw, elev, half, **kw)
        if name == 'Quartz':
            for *a, kw in v['crystals']: m.quartz(*a, **kw)
            paint_pure(m, quartz_skin(m), [((176, 172, 167), 3), ((200, 197, 192), 1.5), ((150, 145, 139), 1.6), ((126, 116, 102), .6)], halo=v['halo'])
        elif name == 'Obsidian':
            for a in v['crystals']: m.shard(*a)
            paint_pure(m, glass_skin(m), [((30, 27, 36), 3), ((42, 36, 52), 1.3), ((24, 22, 28), 1.4)], halo=v['halo'])
        else:
            tones, look = PAINT[name]; look = dict(look, stain=getattr(m, "stain", look["stain"])); paint_ore(m, tones, halo=v['halo'], spots=v.get('spots', ()), veins=v.get('veins', ()), **look)
