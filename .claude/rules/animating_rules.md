# Animating Rules

These rules apply to every animation in Primal, for people, animals and props, in combat and outside it. They sit alongside `Modeling/MODELING_RULES.md` and `development.md`. Each rule exists because an earlier animation broke it.

## 0. Method

- Use conventional baked keyframes built from intentional key poses. IK may place limbs and keep contacts (grips, planted feet), but the result is baked to keys. Spring-driven limbs, active ragdolls and procedural attacks are not allowed, including as fixes for a bad animation.
- Before keying, write a phrase for each key pose that says what the whole body does. For example: "rear knee drives, hips open, chest lags, off arm pulls back".
- Block the motion first with the main poses (ready, anticipation, strike/contact, follow-through, recovery). Add breakdowns only where the arc or the spacing needs them.
- Base every motion on a real-world reference: footage of the movement or the existing reference photographs in `Modeling/Gear/Weapons/HANDLING.md`. Note the reference in the clip's spec.

## 1. Joints: anatomically believable rotation

Stay inside these limits on every frame, not just the keys. Prefer the middle of each range.

| Joint | Limits (deg) |
| --- | --- |
| Elbow | 0–145 flexion. Never hyperextend; keep about 5–10° of bend even at full reach. |
| Forearm | ±85 pronation/supination from thumb-up. `LowerArmTwist` carries about 60% of the twist and the hand about 40%. `LowerArm` itself never twists. |
| Wrist | flexion ≤ 65, extension ≤ 50, ulnar deviation ≤ 30, radial deviation ≤ 20. No twist at the wrist beyond the 40% share. |
| Shoulder | Arm elevation comes mostly from the arm, with the clavicle adding ≤ 15° raise and ≤ 15° protraction. No arm passes behind the back plane at shoulder height by more than about 30°. |
| Spine (pelvis → chest) | Total twist ≤ 60. Split it: pelvis about 45%, spine about 30%, chest about 25%. Total side bend ≤ 20. Forward lean ≤ 25. |
| Neck/head | Counter-rotate so the eyes stay on the target. Neck twist ≤ 50 relative to the chest. |
| Knee | 0–140, never hyperextended. Knees track over the toes and do not collapse inward. |
| Hip/ankle | Feet stay flat while planted. Lift the heel before the ankle would exceed about 25° dorsiflexion. |

Elbows and knees are hinges: bend them only in their hinge plane and point them where anatomy allows (elbows down/out, knees over toes). Joints must not reverse their bend direction between keys.

### Natural joint deformation

The skin must bend like flesh, not fold like paper. A sharp crease, a spike, a pinched ring, or a joint that collapses toward the bone fails, even when the bone angles are legal.

- **Topology:** a joint that bends past about 45° needs supporting edge rings on both sides of the joint ring, not one lone ring between long rigid spans. The elbows got this fix (`Modeling/Pipeline/Animations/joint_loops.py` → `add_elbow_loops`). Apply the same pattern to any joint that starts bending that far, such as the knees in a crouch.
- **Weights:** use a gradient across the joint (for example 0.18 / 0.5 / 0.82) rather than a single 50/50 ring next to 100% rings.
- **Twist placement:** forearm pronation belongs to `LowerArmTwist.<s>` and the hand. `LowerArm` is a pure hinge, so no twist reaches the elbow ring. A twisted 50/50 ring collapses (candy wrapper). Apply the same principle to any future twist: put it on the bone whose skin should twist.
- **Check:** `check_clip2` reports `elbow_volume.<s>`, the smallest deformed/rest distance from an elbow-blend vertex to the arm bones. Keep it at 0.25 or above. Inspect a close-up of every joint bent past 90° on its inner side.
- Fix deformation at its cause (topology, weights, bone rotations), never with procedural or corrective runtime code. Every body shares the change: apply it to all six source bodies and re-export.

## 2. No self-intersection, weapon clipping or limb deformation

- Check clearance on every frame, using intermediate frames as well as keys. The minimum clearances are:
  - weapon (shaft and head) to the body: ≥ 4 cm, except at the grip hands
  - forearm/hand to the torso and head: ≥ 3 cm, except deliberate contact such as a hand on a haft
  - upper arm to forearm: the elbow stays below 145°. A folded arm is a failure, not a pose.
  - limbs to each other (arm through arm, leg through leg): no overlap
- Run the automated checks (`Modeling/Pipeline/Animations/combat_rig.py` → `check_clip2`, or an equivalent for non-humanoid rigs) and fix every violation. Do not accept a failure because it lasts only a frame or two.
- Watch for deformation: candy-wrapper twisting at the forearm or wrist, collapsing elbows and knees, and shoulders that pinch into the chest. When the mesh deforms badly, change the pose. Do not hide it.

## 3. Weapon grips and wrist alignment

- Every held item attaches to the standard grip bones `Prop.R` / `Prop.L` (children of the hands). The weapon's grip is at the origin, length along +Y and working face +X in Unity (+Z length in Blender). Do not apply per-item rotation corrections inside a clip.
- The grip frame includes the user's hand-fitted correction on the male rig (`GRIP_FIX_*` in `Modeling/Pipeline/Animations/combat_rig.py`). Preserve user corrections exactly and fold them into the shared standard. Never overwrite them.
- Hands close around the handle with the `Fingers` / `Thumb` bones. Do not stack that curl with the full `Fist` blend shape. The handle must not poke through the palm or float outside the fist on any frame.
- For two-handed grips, both hands stay on the haft at constant spacing. Solve the support hand by IK to its grip point on every frame, so the weapon never stretches or slides through the hands.
- Lead strikes with the forearm, wrist and weapon in line with the direction of travel: the palm or edge faces where the weapon is going. Do not break the wrist to steer the weapon.

### Intentional weapon orientation

- Decide on every key where the weapon's working end points and why, write it in the key's phrase, and measure it (shaft direction and height) rather than trusting the view.
- Carried weapons point where a person would point them for that context. For a casually carried club, the head points forward and diagonally up at hip height, like a bat carried in one hand. It never hangs straight down, points backward, crosses the body, or rests against a limb unless the pose calls for it.
- Get the orientation from the arm (shoulder, elbow, pronation) with a neutral wrist. Never get it by bending the wrist or by a per-clip prop rotation.
- A weapon never points at the character's own head or body while moving between poses. Check the path between keys, not just the keys.

## 4. Full-body coordination, weight transfer and balance

- Movement starts from the ground: legs → hips → torso → shoulder → arm → weapon. Each segment starts a little after the one below it and settles a little after it.
- Show the weight transfer. Load the rear leg in anticipation, drive through it on the strike, and carry the weight to the front leg through contact. The hips shift and rotate rather than spinning in place.
- Keep the centre of mass over the support base (between or over the planted feet), unless the clip deliberately steps. A heavy weapon's follow-through drags the body after it, and the recovery pulls the body back.
- Allow the rear heel to lift and pivot on the ball of the foot as the hips open. Planted feet must not slide: re-solve the legs every frame.
- The chest and shoulders carry the arm. The attacking shoulder comes forward with the strike, and the torso continues to rotate through follow-through.

## 5. Non-attacking limbs

- The free arm always has a job that suits the action:
  - one-handed swing: counterbalance. It moves opposite the swing (pulls back and out as the strike goes forward) and stays relaxed, at most a loose fist, away from the body.
  - two-handed weapon: support grip on the haft
  - unarmed: guard on the non-punching side, then return
  - tool use: brace, steady or rest the hand naturally
- Do not leave a raised boxing guard while holding a weapon. Do not let a limb freeze in place while the rest of the body moves.

## 6. Deliberate and stable

- Every movement has a purpose. Remove wobble, jitter, wiggles, floaty drift and exaggerated secondary motion.
- Use clamped interpolation (auto-clamped Bézier) or explicit easing, without overshoot curves. Idle breathing stays subtle: about ±1° on the chest and ±1 cm on the hips.
- Hold contact poses briefly and decelerate after impact. Do not snap through more than about 90° of joint rotation in one frame. If a pose needs that, add a breakdown.
- Quaternions stay hemisphere-continuous, so no bone flips between keys.

## 6b. Resting and combat-ready poses suit the context

- Every held-weapon archetype has two idles:
  - `<Archetype>_Idle_Relaxed`: the default when not fighting. Upright, weight even, arms resting naturally by the sides, elbows slightly bent, wrists neutral, hands soft, weapon carried in its natural resting orientation.
  - `<Archetype>_Idle_Ready`: the stance entered for and after attacks. Fighting stance, weapon raised in anticipation, free limb doing its job (section 5).
- They connect with `<Archetype>_Relaxed_To_Ready` (quick, about 0.4–0.5 s) and `<Archetype>_Ready_To_Relaxed` (unhurried, about 0.6–0.7 s). Each starts and ends exactly on its idles' frame 0.
- A change of stance is a real step: the weight moves onto the planted foot first, the stepping foot lifts, travels and lands. Feet never slide between stances.
- Attacks start and end on the ready idle. Gameplay plays ready → attack → ready, and returns to relaxed only after a pause.
- A relaxed pose must never look like a guard, and a ready pose must never look slack. Judge both from the side and the front at normal speed.

## 7. Transitions: idle → wind-up → strike → recovery → idle

- Attack clips start and end exactly on their archetype's idle pose, so they chain without pops. Idles loop seamlessly: the last frame equals the first.
- The anticipation must be readable but short. The recovery passes back through a natural path, not a straight-line blend through the body.
- Document the timing for gameplay: active window, contact frame, and the earliest cancel or chain frame.

## 8. Every body

- Author once and bake on both the male and the female Avg rigs. Scale specs by body height. Unity builds per-body clips for all six bodies (`PRIMAL / Animation / Build Combat Clips`) that keep each body's own bone lengths.
- Validate at least one Lean or Stocky and one Broad body in Unity for feet, reach and clearances. Contact points must still hit the target region.

## 9. Review before calling anything finished

- Inspect the real character with the real weapon, at least front ¾, side, top and back ¾, at normal speed and in slow motion (≥ 4×).
- Inspect intermediate frames (at least every frame through anticipation, strike and follow-through), not only key poses. Most failures happen between keys.
- Check that the weapon strikes the intended target in front of the character, at the intended height.
- Pass the automated checks (joint limits, clearances, foot slide, quaternion continuity) before visual sign-off, and fix every reported problem.
- Check in Unity on the game bodies, and confirm their feet, bone lengths and facing.
- Present for approval only after all of this. State any known limitation instead of hiding it.

## 10. Additional safeguards

- Never modify the user's manual corrections to rigs, grips or poses. Preserve them, generalize them to the other rig if appropriate, and say so.
- Another session may be editing the same Blender file or rig. Check file modification times and bone lists before baking, and re-bake after rig changes.
- Keep authoring scripts small and data-driven, with key poses as data. Do not hide hand-tuned offsets in code.
- Keep clip names, root motion policy (none: clips stay in place) and frame rate (30 fps) consistent across the library.
