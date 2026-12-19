# Swimming, diving and lunar tides

Status: approved by the owner on 2026-12-19 ("Build it"), and built on `dagsi/swimming-and-tides`. There is no boat in this work. The owner approved the swim animations on 2026-12-19.

## Approach

- **Chosen:** one tide formula, evaluated from the poses of `SolarOrbits`, that everything asks for the water level. Only the tide strength is shared between machines.
- **Not chosen:** a tide table per world (it drifts from the moon in the sky), or a simulated flow of water (costly, and has to be sent to every guest).

## Tides (`Planet/Tides.cs`)

- The tide at a direction d on the planet is h = dᵀMd. M adds the moon's pull and 0.46 of it for the sun. That gives two equal, opposite bulges, spring tides at new and full moon, and neap tides at the half moons. The planet's spin is already in the directions.
- `OrbitalView.Update` sets it every frame from the shared clock's poses. Nothing new is simulated.
- Default strength 100 %: about +1.0 m to -0.5 m at spring tide, and 0.53 m to -0.03 m at neap. Range 0 to 300 %.
- The sea reaches a place only if it is joined to the sea by ground low enough (`Share`, a flood fill over the plan). Low land cut off from the sea stays dry.
- River mouths fill when the tide is above the river. Lakes and upstream rivers do not change.
- Sea ice is a mesh of its own, and rises and falls with the tide.

**Ask `World.Current.SurfaceAt(at, out level, out fresh, out speed)` for the water now.** `TryWater` is the mean level, for growth and building. Anything that floats, a future boat included, uses `SurfaceAt`.

## Swimming (`Gameplay/PlayerSwimming.cs`)

- The water lifts a body 1.3 m deep, and it stands again at 1.12 m. It floats with its feet 1.38 m down.
- Crouch, or swimming forward while looking 32° down, dives. A dived body stays down at its depth until it swims up. Under water it swims where the camera looks. Jump climbs, and at the surface pulls the body onto a low edge.
- Surface speeds are 1.9 m/s and 3.1 m/s sprinting; under water 1.8 and 2.9. Broken limbs and heavy loads slow them.
- Sea ice is a lid. The way out is a hole in it.
- Breath lasts 45 s, shorter when sprinting, and comes back in about 4 s. Without breath the body takes 8 damage a second. The breath dial shows only while breath is short.
- The waterline crosses the picture pixel by pixel; light, haze and sound change with depth. Stones and flint lie on the seabed.

## Animation (`Gameplay/CharacterSwimAnimation.cs`)

Six keyframed clips, baked for all six bodies: `Swim_Surface_Idle`, `Swim_Surface_Stroke` (front crawl, head up), `Swim_Under_Idle`, `Swim_Under_Stroke` (breaststroke), `Swim_Dive`, `Swim_Rise`.

- The key poses are in `clips_swim.py`, beside the other modeling sources. `Swim_{Male,Female}.fbx` are the exports, and *PRIMAL / Animation / Build Combat Clips* builds them with the rest.
- References are named in the script: the water polo crawl, breaststroke, the eggbeater kick and the head-first surface dive.
- Arms busy with a blow, food or a pickup keep their own pose.

## Saves and shared play

- `world.tide` holds the strength. Saves without it load with 100. It is not part of a world's identity, so changing it never makes a save count as another world.
- The clock message carries the strength. A body's state carries whether it swims, how far it is dived, and its pitch. **Host and guests need the same build.**

## Limits

- Tides exist only on looping planets. Preset Map and bounded Procedural worlds have swimming and diving at a fixed sea level.
- Animals and mushroom visions still use the mean level.
- The console command `tide 0-300` changes the strength; so does the Tides slider when choosing a world.

## Checks

`PlanetSwimTrial` (add it in play mode in `GamePlanet`; `Sea` and `Swim` choose the halves) and the swimmer step of `PlanetSharedTrial`.
