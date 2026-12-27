"""Paints the cave stone textures: python Tools/make_cave_stones.py

One stone per host rock of the ore deposits (Assets/Primal/Resources/NewWorldArt/Deposits), in the colours measured from
them. 256 px cover 5 m of cave, and every texture tiles. Up is up on the walls. A stone with layers has a second texture,
"_level", for floors and roofs, where layers are not seen from the side. Needs Pillow only.
"""
import math, os, random
from PIL import Image

SIZE = 256
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Art", "Textures", "CaveStones")

# Shades from dark to light, then the colour of cracks and of pits.
STONES = {
    "grey_stone": dict(shades=[(74, 74, 66), (82, 82, 74), (90, 90, 82), (99, 90, 82), (99, 99, 90), (107, 107, 99)], crack=(49, 49, 41), pit=(66, 66, 58),
                       cracks=11, pits=0, blocks=1.0),
    "sandstone": dict(shades=[(115, 66, 41), (132, 82, 49), (148, 90, 58), (156, 99, 66), (165, 107, 66), (173, 115, 74)], crack=(90, 49, 33), pit=(115, 66, 41),
                      cracks=8, pits=0, layers=[(14, 1.0), (7, 0.5)], blocks=0.2),
    "basalt": dict(shades=[(41, 41, 41), (49, 41, 41), (49, 49, 49), (58, 49, 49), (58, 58, 58), (66, 58, 66)], crack=(25, 25, 25), pit=(25, 25, 25),
                   cracks=8, pits=230, blocks=0.6),
    "limestone": dict(shades=[(123, 123, 107), (132, 132, 115), (140, 132, 115), (148, 140, 123), (156, 148, 132), (165, 156, 140)], crack=(99, 90, 82), pit=(107, 99, 90),
                      cracks=7, pits=130, layers=[(22, 0.45), (5, 0.35)], blocks=0.3),
    "coal_shale": dict(shades=[(66, 58, 58), (74, 66, 58), (82, 74, 66), (82, 74, 74), (90, 82, 74), (99, 90, 82)], crack=(41, 33, 33), pit=(58, 58, 49),
                       cracks=9, pits=90, layers=[(26, 0.45), (6, 0.3)], blocks=0.3),
    "tuff": dict(shades=[(66, 66, 58), (74, 66, 66), (74, 74, 66), (82, 82, 74), (90, 82, 82), (99, 90, 90)], crack=(41, 41, 41), pit=(49, 49, 49),
                 cracks=5, pits=260, blocks=0.4, patches=[(66, 66, 58), (74, 82, 66)]),
}


def noise(rng, across, up):
    """Smooth noise, about -1 to 1, that repeats over the texture. across, up: cells per side."""
    grid = [[rng.uniform(-1, 1) for _ in range(across)] for _ in range(up)]
    ease = lambda t: t * t * (3 - 2 * t)

    def at(x, y):
        u, v = x / SIZE * across, y / SIZE * up
        i, j = math.floor(u), math.floor(v)
        a, b = ease(u - i), ease(v - j)
        g = lambda p, q: grid[q % up][p % across]
        return (g(i, j) * (1 - a) + g(i + 1, j) * a) * (1 - b) + (g(i, j + 1) * (1 - a) + g(i + 1, j + 1) * a) * b
    return at


def paint(name, stone, level):
    rng = random.Random(name + (" level" if level else ""))
    broad, middle, fine, bend = noise(rng, 5, 5), noise(rng, 13, 13), noise(rng, 48, 48), noise(rng, 4, 4)
    value = [[0.42 * broad(x, y) + 0.34 * middle(x, y) + 0.22 * fine(x, y) + rng.uniform(-0.16, 0.16) for x in range(SIZE)] for y in range(SIZE)]

    # Faint blocks with straight sides, as on the ore deposits.
    for _ in range(int(90 * stone["blocks"])):
        w, h, x0, y0, by = rng.randint(14, 46), rng.randint(8, 26), rng.randrange(SIZE), rng.randrange(SIZE), rng.uniform(-0.3, 0.3)
        lean = rng.uniform(-0.5, 0.5)
        for y in range(h):
            for x in range(w):
                value[(y0 + y) % SIZE][int(x0 + x + lean * y) % SIZE] += by

    if not level:
        for count, strength in stone.get("layers", []):
            # Layers of uneven thickness, each with its own shade and a dark line under it.
            cuts = sorted((i + rng.uniform(-0.3, 0.3)) * SIZE / count for i in range(count))
            tone = [rng.uniform(-1, 1) for _ in cuts]
            for x in range(SIZE):
                for y in range(SIZE):
                    h = (y + 5 * bend(x, y) + 1.2 * middle(x, y)) % SIZE
                    k = next((i for i in range(count - 1, -1, -1) if h >= cuts[i]), count - 1)
                    value[y][x] += strength * (0.75 * tone[k] - (0.75 if (h - cuts[k]) % SIZE < 1.6 else 0))

    shades = stone["shades"]
    pick = lambda v: shades[max(0, min(len(shades) - 1, int((v + 0.95) / 1.9 * len(shades))))]
    image = [[pick(value[y][x]) for x in range(SIZE)] for y in range(SIZE)]

    if "patches" in stone:
        where = noise(rng, 9, 9)
        for y in range(SIZE):
            for x in range(SIZE):
                if where(x, y) + 0.25 * fine(x, y) > 0.6:
                    image[y][x] = stone["patches"][1 if value[y][x] > 0 else 0]

    for _ in range(stone["pits"]):
        x0, y0, w, h = rng.randrange(SIZE), rng.randrange(SIZE), rng.randint(1, 3), rng.randint(1, 3)
        for y in range(h):
            for x in range(w):
                image[(y0 + y) % SIZE][(x0 + x) % SIZE] = stone["pit"]

    # Cracks run nearly straight, with sudden small turns, and fork.
    todo = [(rng.uniform(0, SIZE), rng.uniform(0, SIZE), rng.uniform(0, 2 * math.pi), rng.randint(30, 95), True) for _ in range(stone["cracks"])]
    for x, y, way, length, forks in todo:
        turn = way
        for step in range(length):
            if rng.random() < 0.16:
                turn = way + rng.uniform(-0.75, 0.75)
            if rng.random() > 0.05 + 0.3 * step / length:
                image[int(y) % SIZE][int(x) % SIZE] = stone["crack"]
            if forks and step > 8 and rng.random() < 0.03:
                todo.append((x, y, way + rng.choice((-1, 1)) * rng.uniform(0.5, 1.0), rng.randint(8, 26), False))
            x, y = x + math.cos(turn), y + math.sin(turn)

    out = Image.new("RGB", (SIZE, SIZE))
    out.putdata([image[y][x] for y in range(SIZE) for x in range(SIZE)])
    out.save(os.path.join(OUT, name + ("_level" if level else "") + ".png"))


if __name__ == "__main__":
    for name, stone in STONES.items():
        paint(name, stone, False)
        if "layers" in stone:
            paint(name, stone, True)
