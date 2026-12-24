# Wolf: implementation notes

## Files
- `Modeling/Animals/Wolf_PS1.fbx`: skinned mesh, rig and 20 clips (texture embedded)
- `Modeling/Animals/Wolf_PS1.blend`: source scene `Wolf`, with the IK controls and actions
- `Modeling/Animals/wolf_tex.png`: 128 x 128 texture (use point filtering)

## Model
788 triangles, 396 vertices, one material. 0.53 x 1.97 x 1.10 m (width, length, height), feet at ground level.
Rig: 26 deform bones under `Root`, at most 3 influences per vertex. Front is -Y in Blender.

## Clips (24 fps)
| Clip | Frames | Loop | Notes |
|---|---|---|---|
| Idle | 96 | yes | breathing, looks to both sides, ear flicks |
| Walk | 20 | yes | in place; move at 0.70 m/s |
| Run | 12 | yes | in place; move at 3.0 m/s |
| Attack | 24 | no | lunge and bite; jaws close around frame 12 (0.5 s), use that for damage |
| Howl | 72 | no | |
| Hit | 12 | no | |
| Death | 40 | no | topples to its right and holds the last frame |
| TurnLeft | 22 | no | root motion, +45 degrees to the left, paws step one at a time |
| TurnRight | 22 | no | mirror of TurnLeft |

## Injury and behaviour clips (24 fps, in place)
Authored by `Modeling/Pipeline/scripts/wolf_anims.py` (key poses as data). Rebake from `Modeling/`:
`blender -b Wolf_PS1.blend --python scripts/wolf_anims.py -- --save --export`. It leaves the nine clips above untouched.
Pre-change files: `Modeling/Backups/Wolf_PS1_before_injury_anims.*`.

| Clip | Frames | Loop | Notes |
|---|---|---|---|
| WalkInjured | 24 | yes | 0.5 m/s; right foreleg favoured; footfalls in phase with Walk |
| RunInjured | 14 | yes | 2.0 m/s; right foreleg barely loaded; footfalls in phase with Run |
| Crawl | 36 | yes | 0.2 m/s; forelegs haul, hindquarters drag |
| Collapse | 42 | no | ends on DownedIdle frame 0 |
| DownedIdle | 96 | yes | slumped half on its side, panting, one head lift |
| Eat | 96 | yes | starts and ends standing |
| Drink | 96 | yes | starts and ends standing |
| LieDown | 46 | no | Idle frame 0 to Rest frame 0 |
| Rest | 96 | yes | on its chest, hips rolled to the right |
| StandUp | 32 | no | Rest frame 0 to Idle frame 0 |
| Alert | 48 | yes | frozen, ears forward |
| LegBite | 36 | no | low lunge, jaws shut round a shin on frame 13, shake, let go after 25; mouth 0.92 m ahead, 0.31 m up |

## Hostility
Within `aggroRadius` (14 m) the wolf charges, then either lunge-bites (`Attack`) or clamps a leg (`LegBite`, share
`legBiteChance`); it gives up past `giveUpRadius`. Tuning is under Behaviour on `Wolf.asset`. Clip timing is repeated in
`AnimalBrain`, the mouth position in `AnimalField.MouthAhead` / `MouthHeight`: change them together.
Backup from before `LegBite`: `Modeling/Backups/Wolf_PS1_before_legbite.*`.

The three injured speeds are also set on `Wolf.asset` (`animation.injuredWalkClipSpeed`, `injuredRunClipSpeed`,
`crawlClipSpeed`) so playback matches the ground; change them together with the clips.

Lying poses let the mesh sink up to 6 cm into flat ground (8 cm for a few frames of Collapse).

## Root motion
The turn clips use root motion, but the game does not use them yet: it turns the wolf in code with root motion off.
Both start and end in the rest stance. There are no turn-while-walking or turn-while-running clips yet.

## Unity
- FBX and texture live in `Assets/Art/Wildlife/Wolf/`. **Primal > Wildlife > Rebuild Wolf Assets And Species** builds the
  material, controller and prefab; tuning is in `Assets/Primal/Resources/Wildlife/Wolf.asset`.
- Checked with **PRIMAL > Check Wildlife (Play Mode)**.
- Missing clips are listed in `ANIMATION_REQUESTS.md`.

## Limits
The mouth has no interior. The Jaw bone stretches the lower muzzle, so keep it under about 25 degrees.

`Modeling/Pipeline/scripts/wolf_build.py` is the old first-pass build and does not match this model. Do not run it.
