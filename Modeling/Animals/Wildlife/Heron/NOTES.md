# Heron (grey heron, Ardea cinerea)

2854 tris, 1501 verts, 512 px at 192 texels/m everywhere, 55 bones.

## References
Photos viewed:
- Commons File:2017-09-17_(131)-f_(37329952625).jpg (flight: grey coverts, blue-black flight feathers, white patch at the wrist, black shoulder, blunt fingers)
- Photo of A. c. cinerea at Jamnagar in the Wikipedia article "Grey heron" (standing: grey folded wing, black shoulder patch, plumes)
- Thumbnails in Commons Category:Ardea_cinerea_in_flight and gallery Ardea_cinerea (bowed wings from below, stance)

Measurements read: height to 100 cm, length 84-102 cm, span 155-195 cm (Wikipedia); male bill over 125 mm, female under 109 mm (Blasco-Zumeta sheet, search extract only).
Not sourced, working estimates: tarsus, tail, wing bone and feather lengths, neck bone spacing.

## Size
Bind pose: span 1.840, height .946, .654 front to back.

## Anatomy decisions
- Body pitched 40 deg in a body frame (hip y .04, z .475). Neck is an S of six bones with the kink in its middle. The torso is closed; the wing shells start inside it.
- Two nape plumes, five breast plumes, four scapular plumes a side that move with the tertials. Nostril and lip line are flat faces. Black eye stripe and foreneck dashes are drawn in the texture.

## Rig
Root, Pelvis, Spine, Chest, Neck1-6, Head, Jaw, Tail with TailA/TailB per side; per side Thigh, Shin, Tarsus, Toe, Wing, Forearm, Hand, Scap, Tert (tertials), Sec1-3 (secondaries), PriA, PriB, Pri6-Pri10. Wing, Forearm, Hand and Tail carry no skin of their own; they only carry the feather bones.
Poses: `Folded` (standing S neck), `Extended` (glide, bowed wings, neck tucked, legs trailing), `MouthOpen` (Jaw 16 deg).

## Revision 2 (new wings after Eagle/helpers_eagle.py, drawn eyes)
- Each wing is three closed shells: grey tertials over secondaries over hand. P1-P5 are part of the hand; P6-P10 are five short rounded fingers. Tail is one closed fan of 8 drawn feathers.
- Construction is shared with the Vulture (`../Vulture/helpers_vulture.py`, entry `WING['Heron']`); fold in `wip/pose.py`, feather rows `WC` in `wip/paint.py`.
- Folded: the tertials reach far down the flank, so the wing reads as one grey shell with a dark lower edge; both sides meet on the midline; the wing tips lie on both sides of the tail and hide it from the side.
- Eye drawn with wk.eye.
- One in-between blend of the poses (45 %) was rendered: no tearing.

## Revision 3 (texture only)
- Whole model at 192 texels/m (one texel is 5.2 mm), texture 512. Feather edges and tips keep their width in metres (`PX` in `feathers()`), so the wing pattern is the same size with finer edges.
- Eye 4 x 4 texels (21 mm, a little larger than life): yellow, softened corners, centred 2 x 2 pupil.
- Black stripe from behind the eye into the nape plumes; two offset rows of broken dashes down the foreneck, one texel wide at the top.
- Mesh, wings, folds and rig unchanged.

## Revision 4 (glide neck)
- `Extended`: the neck lies as one arc round the front of the breast (joint list `P` in `wip/pose.py`) and the head sits back between the shoulders. Neck bones also shift, so the neck is shorter than at rest.
- Two more edge rings on each neck bone from Neck2 to Neck6, weights .85 / .15 next to every joint ring. They lie on the old surface, so the standing neck keeps its shape. Breast plumes partly follow Neck1.
- Foreneck dashes staggered in length and spacing, shading there in steps so despeckle does not smear them.
- Blends Folded to Extended at 33 % and 66 % rendered: neck stays smooth.

## Known limits
- Folded, the front edge of the tertials still has a lip at the shoulder, and small notches stay open between wing tips and tail from behind. Pressing the front edge in swings the feather ends outwards, and a wider tail cuts through the wing tips, so both were left.
- In the glide the first neck joints fold about 120 and 130 deg inside the breast, where it does not show; a flat facet stays at the bottom of the keel and a narrow gap between nape and back.
- `Folded` moves feather bones as well as turning them (location keys). Folded, the secondaries are squeezed to about half their open width, so their pixels look narrower there.
- Small step between tertials and secondaries at the elbow in flight.
- Toes share one bone. Not tested in Unity; the FBX was not re-imported.
- Rebuild: `go('Heron', ['body','wing','marks','rig','pose','uv','paint'])` from `wip/run.py`, then set `MouthOpen`.
