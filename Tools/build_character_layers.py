"""Losslessly pack source appearance art into face index maps and shared palettes.

Skin and hair are palette selections; face controls the index map. Injury decals
belong after palette lookup in the character shader, never in this palette.
Run with Python + Pillow from the project root. Source artwork stays in Modeling.
"""
from pathlib import Path
from shutil import copyfile
from PIL import Image

# The female bodies are bare; the hide dress is a separate overlay the shader applies while it is worn.
SOURCE = {'M': Path('Modeling/Items/Variants'), 'F': Path('Modeling/Characters/Nude_F')}
OUTPUT = Path('Assets/Resources/Characters/Layers')
OUTPUT.mkdir(parents=True, exist_ok=True)

for gender in 'MF':
    colors, lookup, faces = [], {}, []
    for face in range(1, 4):
        variants = [list(Image.open(SOURCE[gender] / f'{gender}_F{face}_H{hair}_S{skin}_tex.png').convert('RGB').get_flattened_data())
                    for hair in range(1, 5) for skin in range(1, 6)]
        indices = []
        for pixel in zip(*variants):
            if pixel not in lookup:
                lookup[pixel] = len(colors)
                colors.append(pixel)
            indices.append(lookup[pixel])
        faces.append((indices, variants))
    rows = (len(colors) + 255) // 256
    assert rows <= 256, 'Index map exceeds two-channel encoding'
    palette = Image.new('RGB', (256, rows * 20))
    for index, variants in enumerate(colors):
        for choice, color in enumerate(variants):
            palette.putpixel((index % 256, index // 256 + rows * choice), color)
    palette.save(OUTPUT / f'{gender}_palette.png')
    for face, (indices, variants) in enumerate(faces, 1):
        image = Image.new('RGB', (128, 128))
        image.putdata([(i % 256, i // 256, 0) for i in indices])
        image.save(OUTPUT / f'{gender}_face{face}_index.png')
        # Verify every source pixel for every skin/hair combination after decoding.
        for choice, source in enumerate(variants):
            decoded = [palette.getpixel((i % 256, i // 256 + rows * choice)) for i in indices]
            assert decoded == source, f'Appearance roundtrip failed: {gender}, {face}, {choice}'
    print(f'{gender}: 3 face maps + 1 palette; {len(colors)} color entries; all 60 variants verified pixel-for-pixel')
copyfile(SOURCE['F'] / 'F_dress.png', OUTPUT / 'F_dress.png')
