# Production contract, 2026-12-20 expansion

Read FORMAT.md first. This file wins where they differ.

## Workspaces
Every agent works only inside its own full copy of the library: `Customization/_work/<agent>/`. All tools there run on that copy.
Never write to the shared `Customization/`, to another workspace, to `Adult_Appearance/`, `Backups/`, Unity `Assets/` or git. Do not run `build_viewer.js` without an output path in your workspace.
Integration takes **only the files and groups you own** (below). Everything else in your copy is discarded, so do not rely on changing it.

| Agent | Workspace | Owns |
|---|---|---|
| 1 | `features` | `features/eyes.json`, `noses.json`, `mouths.json`, `brows.json` |
| 2 | `skins` | `features/skins.json`, `data/anatomy.json` (new, loaded as `lib.anatomy`), and in `compositor.js` only: step 1 (skin) of `compose`, `tintBody`, and new helper functions beside `tintBody` |
| 3 | `details` | `features/details.json`; in `features/hair.json` the items with `"group":"Painted"` |
| 4 | `hair` | in `features/hair.json` the items with `"group":"Modelled"`; the hair shapes in `data/hair_meshes.json`; Blender scene `Work | Hair` |
| 5 | `beards` | in `features/beards.json` the items with `"group":"Painted"` |
| 6 | `beardmesh` | in `features/beards.json` the items with `"group":"Modelled"`; the `beard-*` and `moustache-*` shapes; Blender scene `Work | Beards` |

Archived items live in `archive/*.json` of your copy: read them there, copy what you restore (drop `rejected`), and do not edit the archive. Item ids already in use keep their id. Never run `archive/write_features.js`.

## Counts after integration (exact)
eyes 15, noses 9, mouths 12, brows 9, skins 6, details 21 (Complexion 6, Scars 6, Paint 9), hair 27 (Painted 12, Modelled 15), beards 21 (Painted 12, Modelled 9). "None", "Bald" and "Clean shaven" are extra choices and are not counted. Detail groups are named exactly `Complexion`, `Scars`, `Paint`.

## Texture rules
- Nearest filtering, whole texels, no gradients finer than one texel, no anti-aliasing. One head atlas 128x64 (charts in `compositor.js`). Native head density: 79 texels/m on M, 73.5 on F. Body about 45 texels/m, 128x128 each.
- Sex-specific dimensions: M has one centre column (odd designs), F two (even designs). Supply both and draw each for its own head. Never scale a sprite.
- Pigment only through tokens (role x multiplier). Roles: skin, iris, sclera, lash, lip, cavity, tongue, teeth, hair, paint. Never fixed colours. Iris is always `I` at full strength and sclera its own role, both visible in every eye.
- The items `original-m` and `original-f` are untouchable in every category, as are `weathered` and `warm` on the head they came from: `tools/check_all.js` proves the two original faces texel for texel.
- Modelled hair and beards read the tiles `strand`, `curl`, `braid` of the same atlas at **48 texels/m (median 41-58)**, the same on M and F: coarser than before, level with the body. UVs stay inside their tile; strands run along V, down the hair.
- Hair must read on dark, blond and white pigment.

## Extension points (already in place, frozen; nobody but agent 2 edits compositor.js, within its sections)
- `cover.tile`: an array of equal strings of hair tokens (`H h j`, or the item's own `tokens`; `.` leaves skin) repeated over the covered area, for painted curls, rows and partings. `tileY` shifts it.
- `layers` on hair and beards: exact sprites drawn over the `cover`, same layer format as details (`anchor` eye/brow/nose/mouth/chin/hair, `even`/`odd` or `rows` with `side` and `q`), with hair tokens.
- `cover` may be an array of covers with their own pattern and alpha. `nape: true` continues hair on the neck (hair), or the beard under the jaw (beards).
- `tintBody(src,cfg,neck,lib,ctx)` receives `ctx = {model, part, sex, tex}`.

## Modelled shapes
- Build in the live Blender through the Blender MCP, in small steps, with `tools/blender_work.py` (class `Work`), in your own scene only. Blender is shared with another agent and the user: never switch the window's scene, never call `bpy.ops` that depend on the active scene or window (edit with bmesh and bpy.data), never touch other scenes or datablocks, never save the live file (`Work.save` writes your scene alone). No AI generators, no imported models. Short calls only: a long call blocks the other agent.
- Coordinates: rig space, front is -Y, up is +Z, the character's left is +X. M and F heads differ in shape: fit each one.
- Every separate piece starts inside or on the head, or on another attached piece (gap at most 3 mm). Nothing floats, no visible holes between a shape and the painted hair under it. Paint first; add geometry only where the silhouette needs it. Low-poly, angular, matching the bodies.
- Weights: `Head`, blending to `Chest` only where long hair lies on the back or chest. After changing such a shape: `node tools/fit_keys.js <mesh>` then `node tools/settle.js`.
- `node tools/check_meshes.js <mesh,...>` must pass: density, floating pieces, weights.

## Checks before you report
`node tools/check_all.js`, `node tools/check_twins.js`, `node tools/check_features.js <category>` (face parts), `node tools/check_meshes.js` (shapes).
Then look at your work, at real size and enlarged: `tools/judge_sheets.js <category> <dir>` and `tools/turn.js <hair|beards> <ids|all> <out.png> [stress]` (front, 3/4, side, back 3/4, back). Put pictures in your workspace's `review/`.
The numbers passing is not the goal. The user judges by eye: every asset must be recognisable for its name at game size, distinct from its neighbours, and fit both sexes.

## Report
State your final ids, files changed, checks passed, and any known weakness. Plain and short.
