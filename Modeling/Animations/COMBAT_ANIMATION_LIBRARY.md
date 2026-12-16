# Primal combat animation library

Conventional baked keyframe combat animation library. Status (2026-11-30): **all seven archetypes authored, validated, exported and connected to gameplay** at 30 fps: 41 clips per Avg rig, 246 per-body Unity clips. `CharacterCombatAnimation` samples the matching body's clips over procedural locomotion, with the older `Animations/WeaponSwings` library retained as a fallback for rigs without the new clips.

Gameplay uses relaxed/ready idles and transitions, alternating knife slash/stab, left jab/right cross, each weapon's attack, axe harvest on trees, and bow nock/draw/hold/release. The first attack raises the weapon during its windup; contact frames map to the existing weapon clock, preserving injury speed, hit-stop and rebound. Three seconds without combat returns to relaxed carry. Healthy stationary legs use the authored stance on flat ground; moving, crouched, airborne and injured locomotion keeps the procedural legs. Weapon placement uses the authored hand socket offsets below, and keyed fingers suppress the overlapping Fist blend shapes. Run **PRIMAL / Animation / Check Combat Integration** outside Play Mode for the six-body integration checks.

Attack playback maps the authored load, contact and follow-through keys to the gameplay windup, impact and recovery boundaries. The spiked club is turned 90 degrees around its shaft in the grip (mirrored for the left hand) so its flint teeth lead the horizontal club swing; the plain club's broad face leads by default.

## Completion validation (2026-11-30)

- `validation_report.json`: all 82 male/female source actions pass `check_clip2` at half-frame intervals, including joints, mesh/weapon clearances, elbow deformation and planted feet. Weapon proxies use the current models' dimensions; this does not replace a visual review of every weapon variant.
- `continuity_report.json`: 120 idle, attack and transition endpoint checks pass; maximum bone-matrix component difference is 0.0000571.
- `unity_validation.csv`: all six bodies have 41 Legacy clips at 30 fps, finite curves and valid body-bone bindings, sampled at 60 Hz (3,359 samples per body). Bone local translations remain unchanged except Hips. Optional `Prop.L/R` sockets are absent from the body prefabs as documented below and are excluded from the binding check.
- Grounded-foot drift after Unity retargeting: Male Avg 3.06 mm, Lean 14.07 mm, Stocky 17.27 mm; Female Avg 2.77 mm, Lean 13.38 mm, Broad 16.71 mm. These measured residuals remain a limitation of rotation-only retargeting.
- Maul transitions now carry the haft farther outside the shoulder to maintain torso clearance. The maul attack was rebaked with the current solver. The original live work is preserved in `Modeling/Backups/combat_before_completion_2026-11-30.blend`.
- Corrected the source scene from 24 to the intended 30 fps before the final exports. `CombatClipBuilder` now loops `Bow_Hold`, as well as all idle clips. Existing review videos were not regenerated for every archetype; source validation and endpoint checks cover intermediate frames numerically, with contact-sheet visual checks.

Every archetype includes `Idle_Relaxed`, `Idle_Ready`, `Relaxed_To_Ready` and `Ready_To_Relaxed`. Additional actions: Swing1H Horizontal; Unarmed JabL/CrossR; Chop1H Chop/Harvest; Blade1H Slash/Stab; Thrust2H Thrust; Overhead2H Overhead; Bow Nock/Draw/Hold/Release.

Thrust2H (2026-12-03): the shaft points straight ahead (yaw within 1 deg, pitch 11 deg) and the rear grip travels along it (`line()` in `clips_spear.py`); front hand 0.37 m up the shaft, rear elbow 13-16 cm out from the shoulder (was 22). 0 violations on both Avg rigs. Known limit: rotation-only retargeting leaves the front hand 6-9 cm off the shaft on Lean, Stocky and Broad. Previous files: `Modeling/Backups/pre_thrustfix_2026-12-03/`.

## Files

| What | Where |
| --- | --- |
| Blender source (male + female Avg rigs, Club, review cameras) | `Modeling/Animations/Primal_CombatAnims.blend` |
| Pose helpers (IK-placed key poses, FK swings, grip, foot planting) | `Modeling/Animations/combat_rig.py` |
| Swing1H key poses | `Modeling/Animations/clips_club.py` |
| FBX exports | `Modeling/Animations/Export/Combat_Male.fbx`, `Combat_Female.fbx` |
| Unity imports (Legacy, keyframe reduction off) | `Assets/Primal/Resources/Animations/Combat/Combat_{Male,Female}.fbx` |
| **Per-body clips to use** | `Assets/Primal/Resources/Animations/Combat/<Body>/<Clip>.anim` (six bodies) |
| Per-body clip builder | menu **PRIMAL / Animation / Build Combat Clips** (`Assets/Primal/Editor/Animations/CombatClipBuilder.cs`) |
| Review videos (2×2 views: front ¾, right side, top, back ¾; male and female) | `Modeling/Animations/Review/Club/Club_Review_NormalSpeed.mp4`, `Club_Review_SlowMotion_4x.mp4` |

To rebuild, bake in Blender (`cr.bake_all` then `cr.export_fbx`), copy both FBX files into the Unity folder, and run the menu item.

## Naming

`<Archetype>_<Action>[_<Variant>]`. Clip names describe the motion, not the weapon. Weapons map to archetypes.

| Archetype | Weapons | Planned clips |
| --- | --- | --- |
| `Unarmed` | fists | `Unarmed_Idle`, `Unarmed_Attack_JabL`, `Unarmed_Attack_CrossR` |
| `Swing1H` ✅ | Club, Jawbone/Spiked Club, future maces | `Swing1H_Idle_Relaxed`, `Swing1H_Idle_Ready`, `Swing1H_Relaxed_To_Ready`, `Swing1H_Ready_To_Relaxed`, `Swing1H_Attack_Horizontal` |
| `Chop1H` | Hand Axe, Stone Axe, Antler Pick | `Chop1H_Idle`, `Chop1H_Attack_Chop`, `Chop1H_Harvest` (wood) |
| `Blade1H` | Bone Knife | `Blade1H_Idle`, `Blade1H_Attack_Slash`, `Blade1H_Attack_Stab` |
| `Thrust2H` | Spear, Harpoon | `Thrust2H_Idle`, `Thrust2H_Attack_Thrust` |
| `Overhead2H` | Stone Maul | `Overhead2H_Idle`, `Overhead2H_Attack_Overhead` |
| `Bow` | Bow + Arrow | `Bow_Idle`, `Bow_Nock`, `Bow_Draw`, `Bow_Hold` (loop), `Bow_Release` |

Idle clips (`*_Idle_*`) loop. Each weapon archetype has a relaxed idle (default, weapon carried) and a ready idle (combat stance). Attacks start and end on the ready idle's frame 0, so they chain without a blend.

Suggested flow for gameplay:

1. `Idle_Relaxed`, then `Relaxed_To_Ready` when combat starts or an attack is requested. The attack can start on its last frame.
2. `Idle_Ready` between attacks.
3. After a few seconds without attacking, `Ready_To_Relaxed`, then `Idle_Relaxed`.

| Clip | Frames | Notes |
| --- | --- | --- |
| `Swing1H_Idle_Relaxed` | 90, loop | Club in the right hand at hip height (0.86 m male Avg), elbow about 28°, wrist neutral. The head points straight forward, 34° above horizontal. The free arm hangs relaxed. Feet are side by side (right foot slightly back). |
| `Swing1H_Relaxed_To_Ready` | 14 | Weight moves onto the left foot (4). The right foot steps back and turns out (in the air 5–10, lands 11) while the club lifts to the shoulder. |
| `Swing1H_Idle_Ready` | 60, loop | Combat stance (the former `Swing1H_Idle`). |
| `Swing1H_Ready_To_Relaxed` | 20 | The club lowers in front, away from the face. The right foot steps forward beside the left (in the air 6–12) and the body straightens. |

## Grip and weapon orientation standard

- **Weapon model:** grip at the origin, length along **+Y**, working face **+X** in Unity. This is the existing `HANDLING.md` convention; in Blender it is +Z length, +X face.
- **Grip bones `Prop.R` / `Prop.L`:** non-deforming children of `Hand.R` / `Hand.L` in the clip skeletons. Their +Y is the shaft (toward the head) and +X is the working face. The grip is a diagonal "swinging" grip: the shaft leaves the thumb side, leaning 35° toward the fingertips. The handle sits across the closed fist.
  - The game bodies have no Prop bones. Add a child of `Hand.R` (and `Hand.L` for two-handed or off-hand weapons) with this local transform, in the bodies' bone frames and rig units:
    - Male: `localPosition` R `(-0.00008, 0.00113, 0.00048)`, L `(0.00008, 0.00113, 0.00048)`
    - Female: R `(-0.00007, 0.00093, 0.00043)`, L `(0.00007, 0.00093, 0.00043)`
    - `localRotation` R `(0.0922, -0.0582, 0.6678, 0.7363)`, L `(0.6678, 0.7363, 0.0922, -0.0582)` (x, y, z, w)
    - These include the user's hand-fitted club correction on the male rig (2026-11-30): the shaft is turned about 29° toward the thumb line and seated 3.5 cm deeper in the palm. It is now part of the standard for both rigs and both hands (`GRIP_FIX_*` in `combat_rig.py`).
  - The hands inherit the rig's ×100 scale. Pose the weapon in world space: `position = Prop.position`, `rotation = Prop.rotation * weaponPrefabRootRotation`, world scale 1.
  - `Prop.L` is the mirror of `Prop.R`, so its +Z points to the palm side instead of the back of the hand. This only matters for asymmetric off-hand items such as the bow.
- **Hands:** the clips key the peer-added `Fingers.*` / `Thumb.*` bones. Weapon hands use a 95° finger curl with the thumb folded 55°; the guard fist uses 115°/60°. Do not also drive the in-game `Fist` blend shape at full weight, because it folds the same vertices.
- **Joint limits:** every key is checked by `wrist_report`. Swing1H stays within flexion 25°, ulnar 25°, radial 25° and forearm rotation 90°. The forearm takes 60% of that rotation and the hand 40%.

## Body rig changes for deformation (2026-11-30)

All six bodies in `Cavemen_Loincloth_PS1.blend` were changed, re-exported to `Export_Nude/` and imported. Backups are in `Modeling/Backups/pre_elbowfix_2026-11-30/`.

- **Elbow topology:** two supporting rings per elbow, 24 vertices per body, appended so existing vertex indices are unchanged. Weights run 0.18 / 0.5 / 0.82 across the joint.
- **`LowerArmTwist.L/R`:** a new deform bone, child of `LowerArm` and sibling of `Hand`, so existing bone paths are unchanged. It takes the forearm pronation, so the elbow stays a pure hinge.
  - Weights: the mid-forearm ring is split 50/50 between `LowerArm` and the twist bone; the wrist ring is twist 0.4 / hand 0.6.
  - Clips that don't key the twist bone (all older animations) deform exactly as before.
- Script: `Modeling/Animations/joint_loops.py`. Knees still use the old single 50/50 ring. That's fine for the current stances, but fix them the same way before any deep crouch.

## Unity usage

- The clips are Legacy. Put the `Animation` component on the body's **`<Body>_Rig`** transform, because the curve paths start at `Hips`. Use the clip set from `Combat/<Body>/`.
- Each body clip carries rotations for every bone and the Hips translation scaled to that body's hip height. Bone lengths stay the body's own. Feet hold still: 0 mm drift on the Avg bodies and up to 1.6 cm on Lean, Stocky and Broad.
- Front is the bodies' own prefab facing (−Z in the prefab, the same as the existing Idle). Playback speed and weapon stats are left to gameplay.

## Swing1H_Attack_Horizontal timing (30 fps, 34 frames)

| Frame | Phase |
| --- | --- |
| 0 | Ready (= `Swing1H_Idle_Ready` frame 0): club cocked at the right shoulder, free hand low and relaxed in front of the left hip |
| 0–6 | Load: weight sinks onto the rear leg, hips and shoulders coil right, club cocked behind the head, free arm reaches across the chest |
| 6–11 | Drive: the rear knee drives, the hips open before the chest, the rear heel lifts and pivots, the elbow leads, the club lags on a level arc (breakdown at 10), then releases |
| **11–15** | **Active window.** Contact at **13**: weight on the front leg, chest square to the target, free arm pulled back by the hip. The club head is straight ahead at 0.9 m (male Avg) and head height (1.43 m). |
| 15–22 | Follow-through: the turn continues and carries the arm across to the left. The elbow stays open, the forearm rolls over, and the club stays outside the body. |
| 22–34 | Recovery: weight returns to the centre, and the club lifts back up in front of the body (clear of the face) to the ready pose. Cancels and chaining can start from about 22. |

The club head moves about 0.3–0.7 m per frame through the active window and slows after contact. Keys use auto-clamped Bézier interpolation with no overshoot.

## Validation (rules: `.claude/rules/animating_rules.md`)

`combat_rig.check_clip2(rig, action, weapons=[('R', 0.66, 0.2, 0.045)])` samples every half frame. It checks:

- elbow and knee limits, wrist flexion/extension/deviation, hand twist and spine twist
- ball-of-foot slide
- signed clearances on the deformed mesh: forearm/hand to torso, legs and the other arm; weapon to torso, legs and both arms

Swing1H idle and attack report **0 violations on both Avg rigs**. Unity, on all six bodies: bone lengths are kept, Avg feet show 0 mm slide, and Lean, Stocky and Broad show 1.6–2.9 cm at the pivoting rear foot. That is a known limit of rotation-only retargeting to different leg lengths. Per-body foot IK baking would remove it if needed.

## Authoring approach (for the remaining archetypes)

`solve_key` takes a small intent spec per key pose:

- stance: hips offset, pelvis/spine/chest yaw-pitch-roll, foot placements
- held weapons (IK): grip position, shaft direction, palm direction, elbow pole. A search keeps the wrist comfortable.
- swing arcs (FK): upper-arm and forearm directions, pronation, wrist flexion and deviation

The neck and head counter-rotate to keep the gaze on the target. The legs are re-solved every frame, so planted feet stay planted. Specs are authored at male Avg scale and scale by hip height for other rigs.

## Sleep clips (2026-12-02)

Script: `Modeling/Animations/clips_sleep.py`; results in `sleep_validation.json`. They're baked on both Avg rigs into `Combat_{Male,Female}.fbx` with the combat clips, so Unity builds them for all six bodies.

| Clip | Frames | Keys |
| --- | --- | --- |
| `Sleep_Bed_LieDown` | 54 | 0 stand, 16 seated on the edge, 21 feet lift, 30 lowering onto the right forearm, 35 roll breakdown, 41 on the back with knees up, 47 right arm comes in past the hip, 54 asleep on the back, arms beside the body, palms down |
| `Sleep_Bed_Idle` | 90, loop | breathing only |
| `Sleep_Bed_GetUp` | 48 | the same path back: 5 right arm clears the hip, 11 tuck, 16 roll, 21 lean, 28 lift, 33 seated, 48 stand |

- **Layout:**
  - The character stands at the bed's long side and faces away from it. The surface centre is 0.58 m behind the character (`SleepSpots.AuthoredBehind`), with the head toward the character's right.
  - Authored surface height: 0.37 m. At runtime the body is raised or lowered to the real surface as the hips drop.
- **References:**
  - Bed: getting into a low cot. Sit on the edge, the near hand plants, then the legs swing up as the torso lowers.
- **Timing and gameplay:**
  - Clips start and end on the relaxed stand. Input stays locked until the get-up finishes.
  - Cancelling while lying down starts the get-up from the matching point.
  - Incapacitation or death releases the pose at once, and the crawl or ragdoll takes over.
- **Validation:**
  - `check_clip2` reports 0 violations on all 6 baked takes (3 clips × 2 rigs), and floor depth is ≥ 0. Forearm pronation only runs 0 → +80° (2026-12-03: it used to flip to -75° while asleep, which spun the hands). The right arm is not keyed at the feet-lift and tuck poses; keys there rolled it over and back.
  - Bed footprint: the male fingertips rest up to 4 cm into the straw.
- **Space needed:** `SleepSpots.BedSweep` holds the volume the clips sweep: 7.5 cm slices measured from the posed male Avg mesh over every frame.
  - A bed is refused ("No room to lie down here") when another piece intersects that volume on both sides, after sliding up to ±20 cm along the bed.
  - **Re-measure the sweep whenever these clips change.**

## Shears clips (2026-12-05)

Script: `Modeling/Animations/clips_shears.py`. Baked on both Avg rigs into `Combat_{Male,Female}.fbx` (now 47 takes; the Unity importers' clip lists were extended by the three new takes), built for all six bodies (282 clips).

| Clip | Frames | Keys |
| --- | --- | --- |
| `Shears_Relaxed_To_Work` | 12 | 0 relaxed (= `Unarmed_Idle_Relaxed` 0, fist closed on the shears), 5 hips back and knees soften, 12 work pose |
| `Shears_Cut` | 21 | 0 work: bent 23° from the hips, seat 4 cm back, hips 7 cm down, shears level and forward at 0.8 m, free hand flat on the sheep's back 0.57 m ahead; 3 shoulder leads; **7 bite**: hand 9 cm forward along the fleece, fist squeezed shut; 11 held; 16 fist eases, hand draws back; 21 work |
| `Shears_Work_To_Relaxed` | 16 | the same path back up |

- Reference: hand shearing with blade (bow) shears, short forward bites with the free hand steadying the sheep.
- Gameplay: `CharacterPresentation.Punch` with shears in hand calls `Cut` instead of swinging (no fist hitbox; `PunchCount` still carries it over the network). The first stroke bends over, each stroke plays one `Shears_Cut` and holds its last frame, and 1.6 s without a stroke straightens up. LMB with shears never punches (`PlayerInteraction.HoldingShears`).
- Grip: the shears sit in the standard Prop grip (`HoldCombatWeapon`), their arms across the fist palm-to-fingers. Their mesh runs along −Z, so it gets a 90° turn about X before the grip.
- Validation: `check_clip2` reports 0 violations on all 6 takes (shears proxy `('R', .18, .04, .02, None, .08)`). Checked in Play mode on Male Avg (work and bite, side, front ¾, close-up). Not yet viewed on Lean/Stocky/Broad.
- Known: `PRIMAL / Animation / Check Combat Integration` already failed before this change (its exact-pose checks predate the runtime `StandUpright` lean and hip shift); with the lean zeroed, every authored-pose check passes.

## Eating and throwing clips (2026-12-08)

Scripts: `clips_eat.py`, `clips_throw.py` (references and key phrases are in the files). Baked on both Avg rigs into `Combat_{Male,Female}.fbx` (now 51 takes), built for all six bodies (306 clips). They replace the runtime arm IK (`PoseEating`, `PoseThrow`), which moved the wrist but never oriented the hand.

| Clip | Frames | Use |
| --- | --- | --- |
| `Eat_Food` | 48 | 12 chest, **18 bite**, 28 chew, 33 second bite, 38 chest, 48 relaxed |
| `Throw_Wind` / `Throw_Wind_Spear` | 27 | scrubbed by the throw charge; a cancelled throw runs back along it at 1.5 charge/s |
| `Throw_Release` | 26 | drive-through and recovery; the item launches at frame 0 |

- Gameplay: `HandClip` in `CharacterCombatAnimation.cs` picks the clip; the left hand mirrors it. In a crouch it skips the first .25 s and last .35 s, where the standing arm would hang through the folded hips.
- Validation: `check_clip2` reports 0 violations on all 8 takes (food to face is deliberate contact, limit 0). Play mode on six bodies, standing, crouched, walking, left-handed and cancelled: no hand or item entered the head or torso in the cases run.
- Known: some clearances are below the usual 3–4 cm (hand to face 2 mm on Male Broad at the bite, hand to torso about 1.5 cm on Female Stocky). Food stops about 3–13 cm short of the face, depending on body and cut, because the fist reaches it first.
