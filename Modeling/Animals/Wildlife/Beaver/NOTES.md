# Beaver (*Castor canadensis*, adult)

**References** (Wikimedia Commons, viewed only): `Beaver_bombay_hook_nwr_5.26.25_DSC_2470 / 2471 / 2474` (side view on land: back arc, short legs), `European_beaver_walking_in_grass_-_DPLA` (profile with tail), `Castor_fiber_vistulanus.jpg` (head profile, ear and eye position), `Castor_dents-haye.jpg` (incisors, nose), `American_Beaver.jpg` (front view, hands, webbed feet, paddle), `Beaver_2.jpg`, `Beaver_(48876665228).jpg`.
Measurements: Wikipedia "North American beaver" (head-body 74-90 cm, tail 20-35 cm); Mammals of Texas (hind foot 178 mm); Smithsonian specimen 7363517 (tail 275, foot 176, ear 36 mm); UW Stevens Point (tail 10-13 cm wide, 1.3-2.5 cm thick, 25-45 cm long).

**Used (m)**: head and body 0.88, tail 0.31 x 0.182 x 0.038, back 0.418 at the arch, body half width 0.18 at the hips (pear shape), head 0.21 wide, hind foot 0.18, ear 0.036. The paddle is wider and thicker than the average so that it reads at game distance.

**Anatomy**: no visible neck, highest point behind mid-back, belly 3 cm off the ground, blunt deep muzzle with a real mouth, orange upper and lower incisors, broad nose pad, small eye set high, small round ears; five-fingered clawed hands; long hind feet with five toes over a closed web; scaly paddle in staggered rows, furred root.

**Rig** (28 bones, 27 deform): Root, Pelvis, Spine, Chest, Neck1, Head, Jaw, Ear.L/R, Tail1-3, Shoulder / UpperArm / Forearm / Hand, Thigh / Shin / HindFoot / HindToes. Sagittal bend = local X; + raises the tail and opens the jaw.
**Poses**: Walk, Gnaw (mouth open), TailSlap.

2194 tris, 256 px texture, 96 texels/m on every part; the eyes are drawn in the texture (`wk.eye`); nostrils, philtrum, incisors and claws are modelled faces of one flat colour.
**Source**: `build_beaver.py` with `../Camel/helpers_camel.py` and `../Camel/run.py`.
**Limits**: fingers move as one with the hand, toes as one with the web. From the front three-quarter the body hides most of the tail.

## Revision 1
- Trunk and limbs: two more hip rings, a crease ring in front of the thigh and one behind the shoulder; `masses()` pushes haunch and shoulder out of the barrel. The thigh lofts out of a hole spanning two ring gaps, its first rings face outwards, so no single triangle spans the root. Darker tone in the creases and under the haunch.
- Incisors shortened, the lower pair shows under the upper. Paddle 15 % wider, thicker, smoother root. Thicker ankle.
- Coat: back, cheek and belly further apart in value, less patch noise.
- Walk: feet placed with `planted()`; lowest_z -0.001.
- Repainted with the corrected `wk.paint` (faces thinner than a texel).

## Revision 2
- One pixel density, 64 texels/m, on the whole model (user rule); head, feet and tail had 128, the eyes 448. The sheet now fits on 128 x 128.
- Eye rebuilt with `B.eye`; the philtrum is a modelled slit; incisors and claws are flat colours. Whisker dots removed, less coat noise.
- Weaker: the tail scales are plates of two texels instead of fine rows.

## Revision 3
- Eyes are drawn, not modelled (user rule): 3 x 2 texels, dark coat lid, brown front corner, dark pupil, no glint. The skin is the plain head surface.
- The head face under each eye (region `temple`, painted as head) has its own UV island so that the drawing stands upright (`cut_unwrap` in `helpers_camel.py`); the mesh itself is not cut.
- Density 96 texels/m on the whole model (measured 91-102). Tail scales are finer again.
- Weaker: at this density the eye is one dark texel with a lid, small from the side.

## Revision 4
- Eye redrawn, 3 x 3 texels: round and dark, one glint texel at the top, no lid, a lighter ring of fur around it. Replaces the eye of Revision 3.
- Haunch and shoulder pushed out about half as far (haunch) and a quarter less (shoulder), shallower creases, weaker crease paint, and the haunch top takes the tone of the flank.
- The inside of the mouth is one flat colour, which removed the dark marks at the lip and chin.
- Weaker: the lower edge of the haunch still shows as a soft fold from the side.

## Revision 5
- Eye: the 3 x 3 texels are one round near-black shape, corners slightly browner, and the glint is a faint texel in the middle. A brighter glint there looked like a pale pupil. This replaces the eye of Revision 4; nothing else changed.

## Revision 6
- Eye: one solid near-black shape, a single pale glint texel at the top, a lighter ring of rust fur around it. Replaces the eye of Revision 5; mesh unchanged.
- Weaker: with 3 x 3 texels an off-centre glint has to touch the rim of the eye. Coat borders are still stepped.
