# Overworld integration record, 2026-12-22

New planets are overworlds (`environmentRevision` 2). Saved planets keep their own revision and land. Interfaces: `2026-12-21-overworld-contracts.md`; biomes: `2026-12-21-biome-profiles.md`; the shared systems' own checks: `2026-12-21-planetary-gate.md`.

## Checks

| What | How | Result |
|---|---|---|
| Older worlds | lab `baseline` | 36 of 36 unchanged |
| The seven planets saved on the development computer (revisions 0 and 1, 1 to 128 km2) | generated again, compared with the land in their files | all the same |
| Seeds 1, 2, 7, 42 at 16 km2; others at 4 to 128 km2; hot, cold, dry, high and low sea, flat and rugged | lab `check` | see Known failures |
| Planet surface, planet ground, world generator | menu PRIMAL/World | 34, 17 and 58 checks, 0 failures |
| Bounded procedural worlds | PRIMAL/World/Check Procedural Worlds (6 minutes; starting Play stops it) | 13 checks, 0 failures |
| Look and map, sea ice, poles | PRIMAL/World/Trials/Look and Map | 40 checks, 0 failures |
| Animals, sleep, herds across the seam | Trials/Animals | 23 checks, 0 failures |
| Tides, swimming, diving, under ice | Trials/Tides and Swimming (12 minutes) | 58 checks, 0 failures |
| Digging, shaping, save and reload | Trials/Digging | 70 checks, 0 failures |
| Five players in built programs on one overworld: seam, herds, plants, digging, swimming, leaving and joining again | PRIMAL/World/Build Shared Planet Trial, then `sh Tools/WorldLab/party.sh` | 412 checks, 0 failures |
| Once round the planet to the east and once over both poles, in GamePlanet | Trials/Round the Planet | Both walks 5,632 of 5,632 m, back at the start to the millimetre, ground in every frame |
| Swimming under the edge of the sea ice in the shallows | Trials/Under the Edge of the Ice | 6 of 6 could turn back; 0 of 12 came up through the ice |
| Sprinting through the densest rainforest, woodland and taiga, 100 to 144 m each | Trials/Frame Times on the Run | median 5 to 10 ms, 99% under 17, worst 42; no frame over 50 ms (editor, 16 km2) |
| Every biome, twelve borders between biomes, 4, 16 and 128 km2, on the ground | PRIMAL/World/Take Planet Views | reviewed; 7 to 11 ms a frame in the editor, standing still |
| Creation page, orbits, in-game map | looked at in the game | same planet in each |

The trials used to dig and share on the older looping planet; they now use an overworld. The digging trial picks ground clear of rocks and digs along the slope.

## Known failures of the lab checks

Single points or small samples, none seen as a fault on the ground:

- 4 km2: seed 101 (flint .8 a hectare in the snow), 102 (8 of 24 desert palms away from water).
- 4 km2, seed 463: one metre of 6,501 along a sea fall steps.
- 8 km2: seed 22 (damp badlands; conifer density at the treeline), 28 (36% gentle ground, 38% asked).
- 16 km2, seed 18: rain changes by 32 between two cells where 30 is allowed.

## Known limits

- Some seeds put nearly all land in one mass. Desert sand is 2 to 4% of the land, alpine meadow under 1%, salt flats practically absent.
- Waterfalls are steep cascades: the water surface has a point every 4 m.
- With `rivers` at 0, lakes keep their outlets.
- Sandstone is red everywhere, also under snow.
- Badlands can meet green land directly on steep edges.
- Wildlife follows paint names, so none is stocked on sand, ash or volcanic rock.
- There are no hot springs or other geothermal features on planets.
- The creation preview does not show the tides setting.
- The older Create World page still makes the older looping planet.
- The ground shader is long (about 1,265 instructions). Frame rate was measured on one computer only.
