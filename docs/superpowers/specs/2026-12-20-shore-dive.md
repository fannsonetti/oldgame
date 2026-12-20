# Diving in from land

The jump button decides by itself between a jump and a dive. There is no dive button. Builds on `2026-12-19-swimming-and-tides-design.md`.

## When it is a dive

`PlayerMotor.CanDive` (`PlayerDiving.cs`) looks once on the press, and again as the feet leave the ground. The way is where the keys point, else where the body moves, else where it faces.

1. The body stands, is not hauling, and is dry or in water up to the thighs (0.95 m). Never while swimming.
2. Three lanes of downward sphere casts, 0.4 m apart, out to `diveClearance` (5 m). Ground above the water after the first water in a lane is a bank: jump. Ground under water does not count. Slopes too steep to stand on do not count.
3. The leap is thrown along its real arc with sphere casts. Anything in the way: jump.
4. Where it comes down, and for 2.1 m beyond, the water must be `diveDepth` (1.35 m) deep, more after a higher fall. Ice: jump. If it is too thin there, a slow diver tries a harder push, up to `divePushMost` (5 m/s).

Water levels are the live ones, tide and waves included, so a borderline spot can change with the waves.

## The dive

- Windup 0.1 s at a run to 0.22 s from standing, then one ballistic arc with the speed the body had (at least `divePush`).
- The body pitches along its velocity. Thin water limits the pitch, so the dive is flat there.
- Under water the fall is spent within the depth there is, forward speed fades to swimming speed, and after 0.5 to 0.8 s `Swim` has the body again.
- `MotorState.diving` carries it to other machines in the spare values of the swim byte. All players need the same build.

## Animation, splash, sound

- Clip `Swim_Shore_Dive` (`Dive_Male.fbx`, `Dive_Female.fbx`, set "Dive" in `CombatClipBuilder`), 0.5 s, from the jump crouch to the glide of the underwater stroke. Reference: a swimmer's standing racing start. `CharacterPresentation.shoreDiveClip` names the clip.
- The splash sound is the one `WaterSound` already had. The drops are new (`Splash()` in `CharacterSwimAnimation.cs`); no water splash existed.

## Debug view

Console: `showdive`. Green: ground on this side. Blue: water. Orange: far bank. Red: blocked or too shallow. White: the arc. Cyan: depth at the entry. The text gives the verdict and why.

## Checked (`PlanetSwimTrialDive`, play mode, GamePlanet)

- Standing, walking, sprinting; banks 2, 4.2, 5.8 and 9 m off; water 0.4, 0.7, 2 and 3 m deep; a rock face; facing inland; cliffs of 6 and 16 m; walking off an edge; jump while swimming.
- Real beaches, lakes and rivers: about 35,000 looks, none dived at a bank within 5 m. One leap at each. 0.2 to 0.3 ms a look.
- Joint and clearance checks on both rigs; seen on Stocky, Broad and Lean bodies.

Not checked: how another player sees it over the network, the sound by ear, the Preset Map.

## Known

A river spot had a dry pocket, about 3 m across, with water 2.3 m above its ground on both sides. It is in the planet's water (`PlanetGround`), not in the dive.
