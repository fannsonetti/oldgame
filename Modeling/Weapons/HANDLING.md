# Procedural weapon handling

The models use one coordinate convention: grip at the origin, length along +Y, working face along +X. There are no per-item rotation corrections. The character's measured palm and finger axes map that frame into either hand. The rigs have mitten geometry and fist blend shapes, rather than individual finger bones.

## Reference observations

These photographs guide grip, stance and movement intent. The masses below are gameplay estimates, not historical measurements. Exact replicas of the game's fictional weapons are unavailable; equivalent implements supply the movement references.

| Weapon | Equivalent reference | Grip and procedural intent | Mass (kg) |
| --- | --- | --- | ---: |
| StoneAxe | [Greenstone axe experiments, Austrian Archaeological Institute](https://www.oeaw.ac.at/en/news/archaeologische-experimente-mit-gruensteinbeilen-an-baum-schwein-und-stein-1) | Wrapped haft in a power grip; bent elbow at rest; diagonal chop with the blade leading. | 1.8 |
| Spear | [Spear training photograph](https://projectbroadaxe.weebly.com/viking-age-nordic-history/april-20th-2020) | Rear driving hand and forward guiding hand; shaft across the body at rest; thrust along aim. | 1.4 |
| Club | [Māori weapon handling demonstration, Polynesian Cultural Center](https://www.polynesia.com/blog/the-village-approach-maori-child-rearing) | Lower haft grip; loaded shoulder and cross-body strike. The reference supplies coordination, not a claim of identical weapon technique. | 2.2 |
| BoneKnife | [Hands cutting meat with stone blades, Emory](https://news.emory.edu/features/2019/03/tiny-tools/article.html) | Compact closed grip, short travel, edge-forward cut; smaller inertia and shorter recovery. | .25 |
| StoneMaul | [Two-handed sledgehammer swing photograph](https://tarzanweb.jp/post-230968) | Spaced hands on the haft; overhead effort; high head inertia, limited muscle torque and slower recovery. | 5.5 |
| SpikedClub | [Mace held above the shoulder](https://www.municak.sk/cold-steel-maa-polish-mace-90mpm) | Power grip; diagonal strike with the toothed working face leading. | 2.8 |
| JawboneClub | [Carved club held in the hand, National Library of New Zealand](https://natlib.govt.nz/records/22838643) | Short asymmetric head; one-handed power grip and cross-body cut. | 1.5 |
| AntlerPick | [Experimental antler-pick excavation, EXARC](https://exarc.net/issue-2019-2/ea/going-underground) | Grip below the tines; the curved working tip and its tangent are measured from the mesh. The point lies below the top of the haft, so contacts use its own capsule and sweep sample. | .85 |
| HandAxe | [Hand-held stone tool grip photograph](https://www.globes.co.il/news/article.aspx?did=1001470766) | Broad palm grip; short cutting stroke. Its measured 16 cm working length determines the speed threshold. | .65 |
| Harpoon | [Harpoon hunter photograph, Canada's History](https://www.canadashistory.ca/explore/first-nations-inuit-metis/life-on-the-land) | Rear grip and forward support; directed thrust; barbs increase extraction resistance. | 1.7 |
| Bow | [Full-draw photographs and technique, Online Archery Academy](https://www.onlinearcheryacademy.com/archery-draw-technique/) | Bow in the left hand; relaxed gripping fingers; draw hand approaches the face; shoulders coordinate the pull. | .8 |
| Slingshot | Same cheek-anchored draw as the bow; no separate photograph used | Fork upright in the left fist, pouch pinched by the right hand and drawn to the cheek (reuses the `Bow_*` clips). UV layer `Draw` (u: 0 fork .. 1 pouch) lets `StretchBands` pull the bands; keep it when editing `Slingshot_PS1.blend`. Fires Stone. | .065 (the pebble) |
| Arrow | Same archery reference | Shaft follows the release direction; continuous collision query, energy-based penetration, body-relative attachment. | .065 |

## Runtime

- `WeaponMove` describes effort phases. Actual mesh length, estimated balance and mass scale the travel, timing and inertia. No combat animation clips are sampled.
- `WeaponPhysics` integrates a rigidbody with force and torque limits. Implicit damped springs avoid the light-weapon instability of a fixed damping force. Shoulder constraints limit reach; two-handed weapons have a second shoulder constraint at their support grip.
- `CharacterWeaponHandling` solves the arms against the resulting weapon pose. Elbows have an 8–145 degree flexion range; full wrist rotation is clamped to 55 degrees from a neutral frame calibrated to the hand mesh, and forearm pronation carries most of the roll. Palm contact is solved after this clamp. Grip closure uses the existing fist shapes and handle radius. Palm surface polarity comes from thumb/finger handedness, avoiding reversed palms on the female rig. The weapon targets and physics drive enforce the inner as well as outer reachable radius.
- Body capsules are aligned to bone segments with **world scale one**. Import scale must never multiply their metre-sized radii. Weapon solids use layer 10, explicitly excluded from ground and camera collision query masks. Camera compression fades the owner’s body, weapon and nocked arrow together through per-renderer property blocks.
- Weapons ignore the locomotion capsule and collide with the anatomical body instead. Solid collisions stop and deflect weapons. Sweeps supplement contact callbacks for fast movement and fists. A victim can receive at most one impact per swing. Speed, mass, angle, contact location and tissue resistance govern the result.
- Point/edge entry can create a fixed joint to the struck part. A new attack press applies extraction effort. Walking away can release the hand grip, but does not silently extract the lodged weapon. Returning within reach permits pulling it free. Attachments transfer to detached limb rigidbodies.
- Contact wounds store triangle indices and barycentric locations. Localized cuts/bruises follow the skeleton; punctures subdivide the actual mesh at the contact location and retain the existing bleeding, bandaging and severing behavior.
- Multiplayer retains victim-owned damage authority and the existing five-player session limit. Snapshots include actual weapon poses and bounded contact-wound records; remote weapon colliders are disabled. Bow-release messages produce identified visual arrows on the other peers, without duplicate damage or pickup rewards; extraction messages remove the matching copy.

## Checks

In the Game scene in Play mode:

1. Add `WeaponPhysicsChecks` to an empty object. It checks every weapon on five characters, including both character rigs, injured arms, grip contact, wrist limits, aimed thrusts, wound snapshots, extraction and a driven weapon blocked by a wall. Results and the pose sheet are in `Temp/PrimalValidation/WeaponPhysics/`.
2. Run **PRIMAL / Check Weapons (Play Mode)** for model/icon/recipe checks, real contacts across fighting distances, bow draw, arm loss and ragdoll recovery. Results are in `Temp/PrimalValidation/Weapons/`.
3. Add `GameplayWeaponViewChecks` to an empty object for captures through the production gameplay camera, front/rear carry, bow draw, a weapon-layer collision probe, scenery occlusion and close-camera weapon/arrow fading. Results are in `Temp/PrimalValidation/GameplayGrip/`.
4. Run **PRIMAL / Verify Shared World (in-process)** for loopback transport checks, including actual weapon poses, localized wounds, piercing classification, arrow creation and extraction. Results are in `Temp/PrimalValidation/Networking/`.

Use a disposable play session: these checks temporarily move actors and change inventories/health. The physics check restores controls and removes its temporary actors and collision fixtures on normal completion. The pose-sheet camera deliberately disables player-camera fading.
