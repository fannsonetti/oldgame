# Unity handoff for the five approved wildlife models

Start from `main` at or after `808ffd2e`. The [asset delivery in PR #21](https://github.com/fannsonetti/oldgame/pull/21) uses Git LFS. Run `git lfs pull --include="Modeling/Animals/Wildlife/**"` in the Unity checkout before copying assets.

## Asset paths

Paths in the table are relative to `Modeling/Animals/Wildlife/`. Each species folder also contains `NOTES.md` for rig details and known limits, and `check.json` for dimensions and mesh counts.

| Species | Rigged FBX | Color texture | Blender source |
| --- | --- | --- | --- |
| Fox | `Fox/Fox_Rigged.fbx` | `Fox/fox_tex.png` (256²) | `Fox/Fox_PS1.blend` |
| Ibex | `Ibex/Ibex_Rigged.fbx` | `Ibex/ibex_tex.png` (256²) | `Ibex/Ibex_PS1.blend` |
| Monitor | `Monitor/Monitor_Rigged.fbx` | `Monitor/monitor_tex.png` (256²) | `Monitor/Monitor_PS1.blend` |
| Ostrich | `Ostrich/Ostrich_Rigged.fbx` | `Ostrich/ostrich_tex.png` (512²) | `Ostrich/Ostrich_PS1.blend` |
| Rattlesnake | `Rattlesnake/Rattlesnake_Rigged.fbx` | `Rattlesnake/rattlesnake_tex.png` (512²) | `Rattlesnake/Rattlesnake_PS1.blend` |

## Import and build the prefabs

1. Copy each FBX and PNG into `Assets/Art/Wildlife/<Species>/`. Keep the Blender sources under `Modeling/` for animation and re-export. Commit the Unity-generated `.meta` files with the imported assets.
2. Verify the import in the Inspector. The existing wildlife postprocessor applies a Generic rig, creates an avatar from the model, uses the `Root` motion node, bakes axis conversion, and keeps bone transforms available for hitboxes. Check that each avatar resolves the root, the visual faces the prefab's +Z direction, the feet or belly meet the ground, and the size matches `dims_xyz_m` in `check.json` after Blender-to-Unity axis conversion.
3. Create a `Primal/PS1 Lit` material per species and assign its PNG to `_MainTex`. Confirm point filtering, no mipmaps, and uncompressed import, consistent with the project's art postprocessor. Check the face and markings in game lighting.
4. Create a prefab with the rigged visual and its Animator under the gameplay root. Use the [existing wildlife asset builder](../Assets/Primal/Editor/Wildlife/AnimalAssetBuilder.cs) as a reference for material assignment, avatar binding, and bone-driven hitboxes. Keep Animator root motion disabled so the wildlife runtime drives movement.

## Author and wire animation

The delivered FBXs contain skinned rigs and no animation stacks. Open the Blender files for pose references and author the clips each species needs for its configured behavior. Start with idle and locomotion. Build the species-specific clips when their behavior calls for them.

| Species | Poses documented in the source | Integration detail |
| --- | --- | --- |
| Fox | Walk, Sniff, MouthOpen | Check paw contact and brush clearance through locomotion. |
| Ibex | Walk, HeadDown, MouthOpen | Check horn clearance and hoof contact through slopes and head-down poses. |
| Monitor | Walk, MouthOpen, TongueFlick | Keep the belly and tail clear of the ground and check the tongue retracts on exit. |
| Ostrich | Walk, Graze, MouthOpen, WingsOut | Check head and neck reach during grazing and animate wings or tail where the display needs movement. |
| Rattlesnake | MouthOpen, Strike, Slither | Rest starts coiled. Key both spine chains through uncoiling and check for body intersections through the transition. |

Export the animation with the same skeleton and bone names as the rigged FBX. Build the controllers around the [existing animation driver](../Assets/Primal/Scripts/Wildlife/AnimalAnimationDriver.cs) and set authored ground speeds in the species animation config so gait speed matches movement. Validate the transitions in play mode, including coil-to-slither and strike recovery for Rattlesnake.

## Register and verify in gameplay

1. Create one `AnimalSpecies` asset per model in `Assets/Primal/Resources/Wildlife/`. The existing `AnimalField` discovers species from this folder. Assign each prefab and a unique, stable `networkId`. Configure body dimensions, movement, anatomy regions, and hitboxes to match the imported rig. Agree on biome, population, and behavior values before enabling natural spawning.
2. Spawn each species through the existing `AnimalField` in a test session on `GamePlanet`. Verify material, facing, scale, ground contact, hitboxes, animation transitions, and behavior. On curved ground, watch for clipped legs, tails, and the snake's belly. If natural spawning is enabled, verify the configured biomes and host-to-guest species identity.
3. Run `PRIMAL/Check Wildlife (Play Mode)` and the existing encounter checks with `-batchmode -executeMethod Primal.WildlifeEncounterChecks.Run -quit`. Record a per-species smoke test as well so the new imports and controllers have explicit coverage.
