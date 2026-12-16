# Creature Models

Rules for adding or replacing a creature model in `SWLOR_Haks/sw_cr_creature`. Each rule comes from a defect that shipped or reached the owner's review. The animation review is in `InEngineVisualVerification.md` (Creature animation batches) and the ground-contact check is in `SWLOR_Haks/README.md` (Creature ground contact); this guide covers what the model is and how it is built.

## Match the reference

- **Name the reference before generating anything.** A creature that exists in the source material (a Gizka, a Rancor) is judged against it: the model it had before in the haks git history, or the concept art the owner supplies. A replacement that does not read as that creature is a defect, however good it is as a model of something else. The Gizka, a two-legged creature with no arms, once shipped as a four-limbed frog.
- **Count every countable part against the reference,** before building and again before filming: legs, arms, digits on each hand and foot, eyes, horns and spikes, ears, tail, wings. Write the two counts side by side and fix every difference. The original skeleton's bone chains give the original's digit count (two toe chains per foot means two toes). Generated meshes add limbs and digits: a rebuilt Gizka was filmed and reviewed with three toes per foot before anyone counted the original's two.
- **Compare both in one picture.** Render the reference model and the new mesh from the same camera, at the same scale, from the front, the side and a three-quarter view. Compare the silhouette, the head shape, where each limb attaches, and the thickness and length of every limb and digit. Generated digits and limbs come out thin; bring them to the reference's size.
- **Colour and markings follow the reference,** and every part stays readable at the play camera on the terrain the creature lives on. Pale toes disappeared against sand until they were tinted like the original's.
- **Generate from pictures of the reference** (renders of the original from several sides, or the concept art), make more than one candidate, and choose by the counts and the silhouette, not by surface detail.

## The creature's motion

- **The skeleton is chosen per creature.** A replacement body often does not fit the old skeleton or the old animations, and it does not have to. When it does fit (the same build and proportions, and the replaced model has a real skeleton with authored clips), binding the new mesh to that skeleton keeps the walk, the attack and the death the creature already had; replacements that hobbled and slid on a generated rig were fixed this way. When it does not fit, the model gets a skeleton and clips of its own. Either way the motion is judged by filming it in the same scenes as the model it replaces, never by which skeleton it uses.
- **Whatever the skeleton, keep every clip the creature had, by name, and the `hit` event of every attack clip.** The engine asks for clips by name and times a strike by `hit`: a creature without a clip it had holds still when the engine asks for it, and an attack clip without `hit` strikes with no impact. Compare the clip list of the new model with the replaced model's before filming.
- **Reused clips are not automatically right.** Film the old and the new model in the same scenes and judge the gait and the attack. A swim cycle bound to a creature that walks on the ground was rejected.
- **Parts that move need geometry that can move.** When a clip opens a jaw, lashes a tongue or flaps an ear or wing, the new mesh needs that part cut and weighted: a mouth cut along the lip line with an interior behind it, a tongue as its own skin. A bind pose can hold a part open that every clip holds shut, so check the part at rest in a clip and at the peak of the strike, not in the bind pose.
- **Keep the original's size.** A model built at the original's scale keeps the `appearance.2da` personal space, attack distances and camera height valid. When the size does change, update `PERSPACE`, `CREPERSPACE`, `HITDIST` and `PREFATCKDIST` on every row that uses the model: rows left at an old, larger size made bites land in thin air.
- **Measure the stride again.** Set `WALKDIST` and `RUNDIST` on every row that uses the model to the distance the planted feet cover per clip cycle whenever the skeleton, the scale or the clips change. A mismatch makes the feet slide.

## Files and checks

- Replacement textures keep the format and size of the files they replace. Check the atlas orientation on the model in the client: a flipped row order paints the back's pattern on the belly.
- In the haks checkout, in this order: fit the pick bounds when the bind pose is far from how the creature stands (add the model to `tools/SkinPickBounds.json` first, since `tools/SkinPickBounds.py --apply` fits only listed models); list the model in `tools/CreatureGroundContact.json` and run `tools/CheckCreatureGroundContact.py --record` after the final compile and the pick-bounds pass, because both change the file the hash is taken from; then run `tools/CheckCreatureGroundContact.py`, `tools/SkinPickBounds.py --check`, `tools/ModelLodAssets.py --check`, `tools/CheckNwsyncResources.py` and `tools/TestCreatureShadowMeshes.py`.

## Review in the client

- **Look at the model before judging the motion.** Take still frames at full size from the front, both sides, the back and a three-quarter view, and compare each with the reference part by part, using the counts above. A model that animates cleanly can still be the wrong creature.
- **Keep the whole creature in the picture.** A camera closer than about 4 m to a small creature puts its feet behind the client's bottom bar. Film from 4 m or more and enlarge the crop.
- **Film the model being replaced in the same scenes** and hand off one sheet that shows the reference, the old model and the new one from matching angles.
- The pull request description gives the part counts (reference and new model) and says where the comparison sheet and recordings are.
