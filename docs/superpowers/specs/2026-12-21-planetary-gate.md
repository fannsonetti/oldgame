# Planetary gate, 2026-12-21

The shared planetary systems for overworld planets (environment revision 2), integrated and checked before any biome work. Result: **open**. No blocking failure.

## Evidence

| What | How | Result |
|---|---|---|
| Old worlds unchanged | lab `baseline` | 36 of 36 |
| 4, 8, 16, 32, 64, 128 km2; 3 to 8 seeds each at 4–32, 2 to 4 above | lab `check` | 10 failures in 1,798 checks, single points |
| temp ±25, moist ±25, sea 20/75, rough and mountains 0/100, two mixed extremes | lab `check` | 3 failures in 1,674 checks, single points |
| Planet surface, planet ground, world generator, procedural worlds (all older revisions) | Unity menu PRIMAL/World | 122 checks, 0 failures |
| Every biome, coast, ice, river, lake and cliff on the ground | PRIMAL/World/Take Planet Views | 7 to 18 ms a frame in the editor |

Covered by the lab checks: continents and open fold points, climate gradients, poles that differ, joined drainage and level lakes, tiles that meet exactly (across folds too), plants and rocks on their ground, and that map, globe and preview colours agree with the walked ground at 500 places a world.

Plans take 0.2 to 0.5 s at 16 km2 and 1.3 to 3.9 s at 128 km2.

## Stable interfaces

- Fields and seed streams: `2026-12-21-overworld-contracts.md`.
- Biomes: `2026-12-21-biome-profiles.md`. One file a biome.
- Colours: `WorldGen/Overworld/Palette.cs`. Frozen ground: `PlanetGround.FrozenGround`. Cliff rocks: `OutcropField`.

## Assets

Existing models cover every biome so far: spruce, pines, oak, birch, willow, palm, cypress, emergent, acacia, baobab, dead and charred trees, cacti, four rock families, stumps, logs, ferns, reeds, flowers, mushrooms, kelp, seagrass, seaweed, coral, sponge, anemone. No model was requested.

## Known limits

- The 13 single-point failures of the sweep are fixed. In one, the sand check mistook snow over sandstone for sand, so its limit was raised. Wider seeds found four more at 8 km2: water steps (seeds 22, 26), water over dry ground (27), little flat ground (28); and a sharp rain edge at 16 km2 (18). Open.
- Waterfalls are steep cascades: the water surface has one point every 4 m.
- True desert is 1 to 3 % of land at default settings.
- Some seeds put nearly all land in one mass.
- The creation preview does not show the tides setting.
- Not yet checked: multiplayer, saves, the orbital view in the game, a built player, and frame rate while running through dense forest.
