# Wolf animations needed (Tier 2)

For the modeling and animation agent. Follow `.claude/rules/animating_rules.md`.

## Delivery
- Source: `Modeling/Animals/Wolf_PS1.blend`, rig `Wolf_Rig`. Export to `Modeling/Animals/Wolf_PS1.fbx`.
- Clip names must match the table exactly (they import as the part after `|`).
- In place, no root motion. Loops start and end on the same pose.
- The rules ask for 30 fps; the nine existing clips are 24 fps. Say which you used.
- Locomotion loops start on the same footfall as the healthy `Walk` / `Run` (same normalised phase),
  because Unity blends healthy and injured gaits frame-for-frame.
- Legs share one health pool, so injured gaits must read as "hurt legs" without depending on which leg was hit.
  Favouring one foreleg is acceptable.

After export: copy the FBX over `Assets/Art/Wildlife/Wolf/Wolf.fbx`, then run
**Primal > Wildlife > Rebuild Wolf Assets And Species**. New clips are wired in by name; no code changes.
Report each injured clip's authored ground speed.

## Priority 1 and 2: delivered 2026-12-01
All eleven clips exist at 24 fps and are wired in; see `IMPLEMENTATION_NOTES.md`.

## Priority 3: quality
| Clip | Description |
|---|---|
| `Run` (re-author) | The wolf flees at 5.4 m/s but `Run` was authored at 3.0 m/s, so it plays 1.8x fast. A gallop authored near 5.4 m/s fixes it; then set `runClipSpeed` on `Resources/Wildlife/Wolf.asset` and rebuild. |

## Not needed now
- `Death`: dead wolves ragdoll.
- `TurnLeft` / `TurnRight`: exist but are not used; the game turns the wolf in code. Turning while walking and
  running, and standing turns that suit code-driven rotation, can come later.
- `Howl`: exists, reserved for pack behaviour. (`Attack` and `LegBite` are in use.)
- Hind-leg and per-leg injury variants: belong to the Tier 3 work.

## Rabbit (Tier 1)
Nothing needed.

## Open
- Elbows and hocks bend to about 140 degrees in the lying clips with one edge ring each; add rings (rules, section 1)
  if close-ups look too angular.
