# Survivor feature format

Every customization part is data. `compositor.js` turns a set of ids and colours into one 128x64 head atlas (nearest filtering).
Nothing is stored as a finished face. The same definitions work on both head frames, male (M) and female (F), at each frame's native texel density.

## Front chart landmarks (column, row)

| | centre | eye row | brow row | nose tip row | mouth row | chin row | inner eye distance |
|---|---|---|---|---|---|---|---|
| M | one centre column (11), odd | 11 | 10 | 15 | 18 | 23 | 3 |
| F | two centre columns (10, 11), even | 9 | 8 | 12 | 14 | 17 | 2 |

The face is about 19 texels wide on M and 13 on F. The eye row is the row of the original one-pixel-high eyes.

## Files

`features/<category>.json` = `{"category": "...", "items": [...]}`. Every item has a unique `id` (kebab-case) and a short `name`.

### Side features (eyes, brows)
```json
{"id":"round-2x2","name":"Round 2x2","size":"2x2","y":0,"rows":["WI","WI"],
 "states":{"half":{"y":0,"rows":["EE","WI"]},"closed":{"y":0,"rows":["DD","GG"]}}}
```
`rows` is the eye on the VIEWER'S LEFT. The LAST column is nearest the nose. The other eye is mirrored automatically.
`y` is the offset of the first row from the landmark row (negative = up). All rows of one item have equal length.

### Centred features (noses, mouths)
```json
{"id":"plain","name":"Plain","y":0,"even":["MMMM"],"odd":["MMMMM"],
 "states":{"open":{"y":0,"even":["mKKm",".MM."],"odd":["mKKKm",".MMM."]}}}
```
`even` (even width) is used on F, `odd` (odd width) on M. Supply both; they must read as the same design.

### Tokens (one character = one texel)
`.` transparent.
Skin: `A` strong highlight, `B` highlight, `C` base, `D` soft shadow, `E` shadow, `F` deep shadow, `G` darkest.
Eyes: `W` white, `V` shaded white, `I` iris, `P` pupil/lash (near black). Every eye uses the one iris token, so a chosen iris colour is identical in every style. Every eye must show sclera or iris texels that follow their own palettes.
Mouth: `M` lip, `N` light lip, `m` dark lip, `K` mouth cavity, `T` tongue, `t` teeth, `u` shaded teeth.
Hair pigment: `H`, `h` dark, `j` light.
Tokens are multipliers on a palette colour, so every pixel recolours. An item may add its own, for exact originals:
`"tokens":{"a":["skin",1.06,1.09,1.07]}` = role, then red/green/blue multipliers. Roles: skin, iris, sclera, lash, lip, cavity, tongue, teeth, hair, fixed.
Role base colours: skin 140,92,60 / iris 36,28,20 / sclera 148,132,100 / lash 20,12,8 / lip 98,56,44 (skin x .70 .61 .74) / hair 52,36,22.

`over: true` (details): drawn after the nose, eyes and brows, for scars that cross them.
`exact` brow texels on the eye row are drawn under the eyes, so another eye style is never covered by the original brow.

### States
Optional alternates for future animation, same layout as the item: eyes `half`, `closed`; mouths `open`, `wide`, `smile`.
The compositor derives `half` and `closed` for eyes that do not supply them.

### Other item fields
`layers`: several sprites in one item, each with its own `anchor` (eye, brow, nose, mouth, chin, hair), `y`, `q` (columns from the centre), `side` (L/R) and `alpha`.
Paint tokens `X`, `x` follow the paint colour. `exact` data in `data/exact.json` holds the untouched texels of the two original faces, used on the head they came from.

## Areas (hair, beards)
`cover` paints pigment by place on the head, so it fits both frames: `areas` with `th` (degrees from the front, 180 = back) and `top`/`bottom` curves in face height
(0 chin, 1 mouth, 2 nose, 3 eyes, 4 hairline, 5 crown). `pattern`: strand, curl, rows, fuzz. `mesh` names a modelled shape in `data/hair_meshes.json`; it reads the same atlas and pigment. `nape`: hair continues on the neck.
`cover.tile` (with `tileY`) stamps a small token pattern over the covered area, for strands, plaits and curls. `layers` on hair and beards are drawn after the cover.
`group` is `Painted` or `Modelled`. A Modelled item names a `mesh`; a Painted one never does.

## Texel density
Head 79 (M) / 73.5 (F) texels per metre, body about 45. All modelled hair and beards sit at about 48, so they match each other and the body.

## Skins
A skin is a surface, the body type is anatomy. `data/anatomy.json` (from `tools/build_anatomy.js`) marks where the anatomy of each of the six bodies lies, so one skin reads the same on all of them, face and body.
Complexion, scars and paint are separate details on top and do not change the skin or its pigment.

## Library size
15 eyes, 9 noses, 12 mouths, 9 brows, 6 skins, 6 complexion, 6 scars, 9 paint, 12 painted and 15 modelled hairstyles, 12 painted and 9 modelled beards. `tools/check_counts.js` holds these numbers.

## Aging
One age value, 20 to 90. `features/aging.json` lists skin marks with the years over which each fades in. Greying is in `compositor.js` (GREY), body and posture curves in `engine.js` (AGE, BEND).
`Age | Settle <Body>` shapes keep long hair on the back as the spine curves. In Blender use only the one that matches the body.

## Commands
`node tools/check_all.js` originals, every item and state, age continuity
`node tools/check_features.js eyes|noses|mouths` sprite rules
`node tools/review.js <category> out.png` contact sheet
`node tools/fit_keys.js <shape,...>` then `node tools/settle.js` after changing a hair mesh
`node tools/check_counts.js` library size, unique ids and names, no missing or unused shapes
`node tools/check_meshes.js` density, floating pieces and weights of modelled shapes
`node tools/check_skins.js` skins on every body, neck seam
`node tools/check_twins.js` no two items draw the same thing
`node tools/turn.js hair|beards <ids|all> out.png [stress]` turnaround on both sexes
`node tools/skin_sheet.js out.png ...` skins on bodies
`tools/blender_work.py` builds and exports modelled shapes in the live Blender session; sources and build scripts are in `sources/`
`node tools/build_viewer.js` rebuilds `Adult_Appearance/Survivor_Viewer.html`
`node tools/judge_sheets.js <category> <dir>` numbered sheets of every asset on the survivor models, for blind visual review

## Palettes
`features/palettes.json` holds the curated colours for skin, hair, iris, sclera, lip and paint. The first of each is the original. The viewer offers only these.
`colours.sclera` is independent of the iris. `offsets` (eye, brow, nose and mouth position) still work in the compositor but have no controls.

## Archive
`archive/<category>.json` keeps every rejected item complete, with the reason. `archive/votes.json` holds the three judges' votes, `archive/hair_meshes.json` the shapes only rejected items used, `archive/palettes_before.json` the earlier palettes.
To restore an item, move its line back to `features/` (and its mesh to `data/hair_meshes.json`), remove `rejected`, then run check_all and build_viewer. Nothing in the archive is loaded.
`archive/write_features.js` is the old generator. Do not run it: it would bring back rejected items.
