# Lynx (Eurasian, *Lynx lynx*), adult

## References
- Size: shoulder 60-65 cm, head and body 76-106 cm, tail 11-24.5 cm: https://en.wikipedia.org/wiki/Eurasian_lynx, https://animaldiversity.org/accounts/Lynx_lynx/
- Photographs on Wikimedia Commons: `File:Boreal_lynx_posing_and_looking_at_the_camera_(cropped).jpg` (standing side view, body proportions were read off this one), `File:Portrait_of_a_Carpathian_Lynx.jpg` (face, eye spacing, ruff bars, ears), `File:20230406_Tierpark_Aken_Lynx_117.jpg` (walk, tail), `File:Lynx_lynx2.jpg` (spot layout)

## Measurements used
Shoulder 0.65, croup about 0.70, nose to rump about 0.98 (round one: 0.69 and 1.05), bobtail 0.17. Chest depth 0.33, belly at 0.35. Skull 0.155 high, face 0.13 wide, 0.30 across the ruff. Eyes 0.077 apart. Ear 0.085 + tuft 0.05. Paw 0.12 wide.

## Anatomy decisions
- One shell for trunk, neck, head, jaw and four limbs. The mouth opens at a corner under the eye: skull and jaw share a throat vertex, lined, with four canines.
- Not a dog: short deep muzzle, brow over forward slanted eyes, high rump, long hind legs with a low hock, four big round toes on every foot, no visible claws (retracted).
- Ruff is modelled into flared cheek rings plus three pale tufts a side lying back on the neck (see Revision 4). Ears are cupped, black behind with a pale spot, black tufts.
- Spots are scattered with a fixed seed in `wip/lynx3.py` (`scatter`): rounds and a few ovals with their own size and strength, darkest on the legs, softer on the flank; those on the back are laid out in (y, x).

## Rig
Root; Pelvis, Spine, Chest, Neck1, Neck2, Head, Jaw, Ear.L/R, Tail1, Tail2; per side Shoulder, UpperArm, Forearm, Hand, Paw, Thigh, Shin, HindFoot, HindPaw. Flank and shoulder skin slides with Shoulder, UpperArm and Thigh. Sagittal bending is local X. Poses: `Walk`, `Crouch`, `MouthOpen`.

## Rebuild
`wip/lynx1.py` (mesh), `lynx2.py` (rig, skin, poses), `lynxuv.py`, `lynx3.py` (paint). `lynxwarp.py` holds the revision 1 proportions, which mesh, joints and paint all go through; `plant.py` puts the feet on the ground.

## Limits
Toes move with the paw as one. Spots are 2-3 texels, so they look square close up. In the crouch the elbow and stifle skin still creases.

## Revision 1
- Coat: the grid of equal rectangles is gone; irregular scattered spots with a mid-tone rim, calmer ground tone.
- Proportions: trunk 9 cm shorter, croup 2 cm higher, back nearly level with a gentle dip (checked against `File:Boreal_lynx_posing_and_looking_at_the_camera_(cropped).jpg`; a first pass had raised it too far), paws 35 % wider, head 10 % larger.
- Ruff: flared cheeks and two broad barred tufts a side that grow out of the cheek, 0.30 m across instead of 0.23 (the earlier hanging points under the chin are gone). Thicker two-stage ear tufts. Small nose pad.
- `Crouch` is a real stalking crouch, trunk 23 cm lower with all paws flat; `Walk` has its planted paws on the ground.
- Texture use: one density for the whole animal, so the sheet is not filled.

## Revision 2
- One pixel density: 96 texels/m on every part, 256 texture. Nothing on the head is denser than the body.
- Eyes are drawn in the texture with `wk.eye` (rows and colours in `lynxuv.py`): yellow iris 3 texels (3.1 cm) wide, one round pupil texel, lid in a darker coat tone that steps down towards the nose, soft inner corner. `drawn_eyes.py` gives the skin round the eye its own level UV island first, so no seam runs through the drawing.
- Markings: two cheek lines, ruff bar, four forehead lines, pale patch under the eye; smaller and denser spots.
- Nose pad and lip line are small modelled faces of one flat colour at the end of `lynx1.py`.
- Weaker than the denser head of revision 1: no whisker spots and no glint; the lid and the slant of the eye are only one texel step.

## Revision 3 (second review)
- Trunk about 5 % shorter, chest deeper, belly tucked up towards the hips, croup higher (`lynx1.py`, `lynxwarp.py`).
- Cheek ruff: two long pointed tufts a side in the mesh, dark, standing out from the cheek in front and side view.
- Mouth line thinner, ends at the mouth corner.
- Crouch: body lowered 12.5 cm instead of 23.5 cm, joints bent less, thigh and upper-arm weights fade over a wider area and towards the midline. No ring was added at hip or shoulder. It is a stalking half-crouch; a lower one would need that extra ring.

## Revision 4 (third inspection)
- Ruff: the dark blades are gone. Three pale tufts a side, each rooted along one whole edge of the cheek and lying back on the neck, one dark bar across the upper two. The spike under the chin was the far blade's tip.
- Eye: dark upper lid that steps down towards the nose; pupil under it, iris below and behind.
- Crouch: trunk lowered 10 cm instead of 12.5, so the belly hangs less. The pale chest still shows below the elbows.
- 1746 tris, 96 texels/m. Scripts from before this round are in `wip/pass3/`.

## Revision 5 (jaw)
- `MouthOpen`: the Jaw joint moved back and up towards the cheek (y -.462, z .684 before `warp`), opening 26 degrees instead of 34. The chin, throat and front of the ruff follow with a gradient (about .85 at the chin, .28 at the front of the ruff, 0 at the cheek edge), so the jaw runs into the throat. Rest shape unchanged.
