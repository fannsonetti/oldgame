# Primal humpback

The whale measures 15.056 m from chin to fluke. The editable Blender file contains the production scene, packed pixel textures and shape drivers. The FBX uses relative PNG paths. Keep Textures beside it. Use nearest filtering, sRGB base color and two-sided rendering for thin baleen and oral tissue. Source coordinates are in metres with the nose along Blender -X and dorsal side +Z. FBX uses -Z forward and Y up.

## Pose controls

Select Humpback in Object Mode. In Object Properties > Custom Properties, set Gape and Pouch from 0 to 1. Start both at zero. Set Gape to 0.45 for partial opening or 1 for full opening. Increase Pouch to 1 for engulfment. Reduce Pouch before closing. The drivers coordinate the tongue, cheeks, folded baleen, lower jaw, chin, throat and attached details.

FBX stores the rig and relative blend shapes. Blender drivers do not transfer. On every mesh exposing these shapes, set Gape to g and Pouch to g times p for normalized controls g and p. Multiply by 100 for percentage-based systems. Do not add a second jaw rotation to the skin. Jaw_CTRL tracks the approximate hinge in Blender and has no skin weights. The morphs already include the jaw motion.

## Skeleton

- Root handles whole-body positioning, banking, diving and breaching.
- Chest carries Skull, both pectoral chains and the axial chain. Skull carries Jaw_CTRL. Keep skull pitch modest during tail beats.
- Spine > Lumbar > Caudal_01 > Caudal_02 > Peduncle > Flukes runs toward the tail. Local X bends vertically. Local Z steers laterally. Rotate in local bone space. Start a slow wave at the trunk, delay the tail and counter-pitch the flukes. Use lateral bend for turning.
- Pec1.L > Pec2.L > Pec3.L and the corresponding R chain control the flippers independently. L lies on the positive Y side of the source model. Use the first joint for elevation and sweep and smaller distal rotations for flex.

## Tested poses

The review images use static poses. For the upward stroke, local X rotations from Spine through Flukes were 0.05, 0.10, 0.14, 0.16, 0.14 and -0.30 radians. Reverse the signs for the downward stroke. Each axial joint also used 0.04 radians of steering. These are test values, not hard limits.

The model has 16 bones, 81 bound meshes, 10,752 triangles and 26 images. No unweighted vertices were found. The mouth sweep sampled 265 combinations of gape and expansion, excluding the attached tongue rim along the mandible. A separate chin test covered 303 combinations. Seven evaluated poses checked the seam, including both stroke directions. The shared rim coincided in those poses. The tests sample the supported controls and do not guarantee arbitrary independent morph combinations.

FBX reimport retained all 25 morph-bearing meshes. At full gape and expansion, tongue, jaw, chin, baleen, rostrum and mantle coordinates matched the source within 0.000001 m. The set contains no baked clips or gameplay logic.
