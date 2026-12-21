using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    public static class CharacterAppearanceChecks
    {
        [MenuItem("PRIMAL/Verify Character Variants")]
        public static void Run()
        {
            int count = 0;
            for (int gender = 0; gender < 2; gender++)
            for (int body = 0; body < 3; body++)
            for (int skin = 0; skin < 5; skin++)
            for (int face = 0; face < 3; face++)
            for (int hair = 0; hair < 4; hair++)
            {
                var look = new CharacterAppearance(skin, face, hair, body);
                var model = look.Model((CharacterKind)gender, null);
                Require(model && model.name.StartsWith(gender == 0 ? "Male_" : "Female_"), "Body model matches gender");
                var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
                Require(renderer && renderer.sharedMesh.isReadable && renderer.sharedMesh.blendShapeCount >= 2, "Body supports gameplay skinning and hands");
                var texture = look.FaceMap((CharacterKind)gender);
                var palette = look.Palette((CharacterKind)gender);
                Require(palette && palette.filterMode == FilterMode.Point, "Missing character palette");
                Require(texture && texture.filterMode == FilterMode.Point && texture.mipmapCount == 1, "Missing or incorrectly imported variant");
                Require(CharacterAppearance.FromCode(look.Code).Code == look.Code, "Appearance code roundtrip");
                count++;
            }
            var world = new SaveData { appearance = new CharacterAppearance(3, 1, 2) };
            world.Remember("check", "Check", CharacterKind.Cavewoman, new CharacterAppearance(4, 2, 3, 2));
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(world));
            Require(copy.appearance.Code == world.appearance.Code && copy.Find("check").appearance.Code == 179, "Saved body and appearance roundtrip");
            Require(new CharacterAppearance(-1, 99, 99).Code == 55, "Invalid selections clamp");
            var legacy = JsonUtility.FromJson<SaveData>("{\"character\":1}");
            Require(legacy.appearance.Code == 0, "Old saves have a valid default appearance");
            for (int gender = 0; gender < 2; gender++)
            for (int body = 0; body < 3; body++) CheckSeated((CharacterKind)gender, body);
            CheckParts();
            CheckCreatorPages();
            CheckHeadAtlas();
            CheckNames();
            CheckIdentity();
            CheckEyelids();
            CheckPreviews();
            CheckClothes();
            Debug.Log("[Character variants] PASS: " + count + " appearance selections, customization parts, creator pages, head atlas, names, identity, eyelids, previews, import settings, appearance codes, save roundtrip, bounds and legacy saves.");
        }
        static void CheckParts()
        {
            var look = new CharacterAppearance(3, 1, 2, 1) { dAge = 9 }.With("noses", "b").With("brows", "a").With("noses", "c");
            Require(look.parts == "brows=a;noses=c" && look.Part("noses") == "c" && look.Part("nose") == null, "Parts keep one sorted entry per slot");
            Require(look.With("noses", null).With("brows", "").parts == null, "Clearing every slot leaves the original survivor");
            Require(CharacterAppearance.FromWire(look.Wire).SameAs(look), "A whole look crosses the network");
            Require(CharacterAppearance.FromWire("179").SameAs(new CharacterAppearance(4, 2, 3, 2)), "Older lobby codes are still read");
            Require(CharacterAppearance.FromWire("{broken").SameAs(default) && CharacterAppearance.FromWire(null).SameAs(default), "Unreadable lobby data is the default look");
            look.parts = "noses=<b>x</b>";
            Require(look.Valid.parts == null, "Parts from other players hold plain ids only");
            var old = JsonUtility.FromJson<SurvivorProfile>("{\"id\":\"a\",\"name\":\"Old\",\"character\":1,\"appearance\":{\"skin\":3,\"hair\":2,\"dWeight\":20}}").appearance;
            Require(old.Valid.parts == null && old.skin == 3 && old.hair == 2 && old.Weight == 70, "Survivors saved before parts keep their look");
            var saved = new SurvivorProfile { id = "b", appearance = old.With("eyes", "x") };
            Require(JsonUtility.FromJson<SurvivorProfile>(JsonUtility.ToJson(saved)).appearance.SameAs(saved.appearance), "Parts are saved with the survivor");
        }

        static void CheckCreatorPages()
        {
            var pages = SurvivorCreator.Pages;
            var full = default(CharacterAppearance);
            Require(pages.pages.Select(p => p.id).Distinct().Count() == pages.pages.Length, "Page ids are unique");
            Require(pages.pages.Select(p => p.title).SequenceEqual(new[] { "Body", "Skin", "Hair", "Facial Hair", "Eyes & Eyebrows", "Nose & Mouth", "Facial Details", "Identity" }), "The creator's categories");
            Require(pages.pages.SelectMany(p => p.tabs).Count(t => t.sections.Any(s => s.kind == "name")) == 1, "One tab holds the name");
            foreach (var category in SurvivorParts.Data.categories) Require(pages.pages.SelectMany(p => p.tabs).SelectMany(t => t.sections).Count(s => s.category == category.id) == 1, "Every category has one place: " + category.id);
            foreach (var palette in SurvivorParts.Data.palettes) Require(pages.pages.SelectMany(p => p.tabs).SelectMany(t => t.sections).Any(s => s.palette == palette.id), "Every palette is offered: " + palette.id);
            var tones = SurvivorCreator.SwatchesOf("skin");
            Require(tones.Length == SurvivorParts.PaletteOf("skin").colours.Length && tones[0].id == "porcelain" && tones.Last().id == "ebony", "Skin runs from the lightest to the darkest");
            foreach (var page in pages.pages)
            {
                var icon = Resources.Load<Texture2D>("Findings/Creator/" + page.icon);
                Require(icon && icon.filterMode == FilterMode.Point, "Page icon: " + page.id);
                foreach (var tab in page.tabs) Require(SoulStage.Frames(tab.focus) && (page.tabs.Length == 1 || !string.IsNullOrEmpty(tab.title)), "Tab: " + page.id + " " + tab.title);
                foreach (var s in page.tabs.SelectMany(t => t.sections))
                {
                    if (s.kind == "swatches")
                    {
                        var palette = SurvivorParts.PaletteOf(s.palette);
                        Require(palette != null && palette.colours.Length > 0 && palette.colours.Select(c => c.id).Distinct().Count() == palette.colours.Length, "Palette: " + s.palette);
                        foreach (var c in palette.colours) Require(SurvivorParts.Pigment(default(CharacterAppearance).With(s.slot, c.id), s.slot) == new Color(c.rgb[0] / 255f, c.rgb[1] / 255f, c.rgb[2] / 255f), "Swatch " + c.id + " colours " + s.slot);
                        full = full.With(s.slot, palette.colours.OrderBy(c => c.id.Length).Last().id);
                    }
                    if (s.kind != "tiles") continue;
                    var category = SurvivorParts.CategoryOf(s.category);
                    Require(category != null && category.items.Select(i => i.id).Distinct().Count() == category.items.Length, "Category: " + s.category);
                    foreach (bool female in new[] { false, true })
                    {
                        Require(category.items.Any(i => SurvivorParts.Offered(i, female)), "Both sexes have choices: " + s.category);
                        string original = SurvivorParts.Original(female, s.category);
                        Require(original != null || s.many || !string.IsNullOrEmpty(s.none), "A category without an empty choice has an original: " + s.category);
                        Require(original == null || SurvivorParts.Offered(SurvivorParts.ItemOf(s.category, original), female), "The original exists for its own sex: " + s.category);
                        foreach (var item in category.items)
                        {
                            if (!SurvivorParts.Offered(item, female)) continue;
                            Require(SurvivorParts.Find(female, s.category, item.id) != null, "Layer: " + s.category + "/" + item.id);
                        }
                    }
                    full = full.With(s.category, s.many ? string.Join(",", category.items.Select(i => i.id)) : category.items.OrderBy(i => i.id.Length).Last().id);
                }
            }
            Require(full.Valid.parts == full.parts, "Every choice at once still fits in a saved look (" + full.parts.Length + " of " + CharacterAppearance.PartsLength + ")");
            foreach (var p in pages.presets) Require(p.height >= 0 && p.height <= 100 && p.weight >= 0 && p.weight <= 100 && p.muscle >= 0 && p.muscle <= 100, "Preset: " + p.name);
        }

        // The survivor mesh must take every face of the head atlas, and a survivor without parts must keep its original pixels and UVs.
        static void CheckHeadAtlas()
        {
            foreach (var kind in new[] { CharacterKind.Caveman, CharacterKind.Cavewoman })
            {
                bool female = kind == CharacterKind.Cavewoman;
                var body = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Original/Original_" + (female ? "Female" : "Male")));
                var renderer = body.GetComponentInChildren<SkinnedMeshRenderer>();
                var material = new Material(renderer.sharedMaterial);
                try
                {
                    var source = renderer.sharedMesh;
                    var look = body.AddComponent<OriginalSurvivorLook>();
                    look.Init(renderer, material, (Texture2D)material.mainTexture, kind);
                    look.Dress(new CharacterAppearance(2, 0, 0));
                    var faces = new HashSet<string>();
                    var triangles = source.triangles;
                    string Key(params int[] v) => string.Join(",", v.OrderBy(i => i));
                    for (int t = 0; t < triangles.Length; t += 3) faces.Add(Key(look.Vertex(triangles[t]), look.Vertex(triangles[t + 1]), look.Vertex(triangles[t + 2])));
                    var head = SurvivorParts.HeadOf(female).points;
                    for (int t = 0; t < head.Length; t += 3) Require(faces.Contains(Key(head[t], head[t + 1], head[t + 2])), "Head atlas face " + t / 3 + " is on the mesh: " + kind);

                    var live = (Texture2D)material.mainTexture;
                    var original = Resources.Load<Texture2D>("Characters/Original/Hair/Original_" + (female ? "Female" : "Male") + "_Hair1").GetPixels32();
                    Require(live.GetPixels32().Take(original.Length).SequenceEqual(original), "A survivor without parts keeps its pixels: " + kind);
                    var uv = renderer.sharedMesh.uv; var was = source.uv; float rows = live.height / (float)(original.Length / live.width);
                    for (int i = 0; i < uv.Length; i++) Require((new Vector2(uv[i].x, uv[i].y * rows) - was[i]).sqrMagnitude < 1e-8f, "A survivor without parts keeps its UVs: " + kind);
                    look.Dress(new CharacterAppearance(2, 0, 0).With("skin-tone", SurvivorParts.PaletteOf("skin").colours[0].id));
                    Require(!renderer.sharedMesh.uv.SequenceEqual(uv), "A survivor with parts uses the head atlas: " + kind);

                    // every modelled style sits on the head, and goes again with the next one
                    var weights = source.boneWeights; int headBone = Array.FindIndex(renderer.bones, b => b.name == "Head");
                    foreach (var (category, name) in new[] { ("hair", "Hair"), ("beards", "Beard") })
                    {
                        Transform Worn() => renderer.transform.Cast<Transform>().FirstOrDefault(t => t.name == name && t.gameObject.activeSelf);
                        foreach (var item in SurvivorParts.CategoryOf(category).items)
                        {
                            var chosen = new CharacterAppearance(2, 0, 0).With("hair", SurvivorParts.None).With("beards", SurvivorParts.None).With(category, item.id);
                            look.Dress(chosen);
                            Require(Worn() == (item.mesh != ""), "Modelled styles have their shape: " + item.id + " " + kind);
                            if (item.mesh == "") continue;
                            Require(item.group == "Modelled", "Modelled styles are grouped as such: " + item.id);
                            var shape = Worn().GetComponent<SkinnedMeshRenderer>().sharedMesh;
                            var skull = renderer.sharedMesh.vertices.Where((v, i) => weights[i].weight0 > .9f && weights[i].boneIndex0 == headBone).Distinct().ToArray();
                            Require(shape.vertices.Min(v => skull.Min(p => (p - v).magnitude)) < .03f, "The style touches the head: " + item.id + " " + kind);
                            chosen.dHeight = 40; look.Dress(chosen);
                            Require(shape == Worn().GetComponent<SkinnedMeshRenderer>().sharedMesh && shape.bounds.max.z > .8f * renderer.sharedMesh.bounds.max.z, "The style follows the body's shape: " + item.id + " " + kind);
                        }
                    }

                    var inWorld = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Original/Original_" + (female ? "Female" : "Male"))); var worldPaint = new Material(renderer.sharedMaterial);
                    try
                    {
                        var skinned = inWorld.AddComponent<OriginalSurvivorLook>(); var its = inWorld.GetComponentInChildren<SkinnedMeshRenderer>();
                        skinned.Init(its, worldPaint, Resources.Load<Texture2D>("Characters/Original/Original_" + (female ? "Female" : "Male") + "_ClosedEyes"), kind, true);
                        skinned.Dress(new CharacterAppearance(2, 0, 0).With("hair", "locs"));
                        Require(its.transform.Find("Hair").GetComponent<SkinnedMeshRenderer>().sharedMesh.colors.All(c => c == Color.white), "The world shader tints by vertex colour: modelled hair must not be black: " + kind);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(inWorld); UnityEngine.Object.DestroyImmediate(worldPaint); }

                    // every complexion reaches the body, not only the head
                    Color32[] previous = null;
                    foreach (var item in SurvivorParts.CategoryOf("skins").items)
                    {
                        Require(SurvivorParts.Find(female, "body", item.id)?.index.Length > 3000, "Complexion covers the body: " + item.id + " " + kind);
                        var fresh = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Original/Original_" + (female ? "Female" : "Male")));
                        var paint = new Material(renderer.sharedMaterial) { mainTexture = Resources.Load<Texture2D>("Characters/Original/Original_" + (female ? "Female" : "Male") + "_ClosedEyes") };
                        try
                        {
                            var skinned = fresh.AddComponent<OriginalSurvivorLook>();
                            skinned.Init(fresh.GetComponentInChildren<SkinnedMeshRenderer>(), paint, (Texture2D)paint.mainTexture, kind);
                            skinned.Dress(new CharacterAppearance(2, 0, 0).With("skins", item.id));
                            var now = ((Texture2D)paint.mainTexture).GetPixels32().Take(original.Length).ToArray();
                            Require(previous == null || now.Where((c, i) => !c.Equals(previous[i])).Count() > 1000, "Complexions differ on the body: " + item.id + " " + kind);
                            previous = now;
                        }
                        finally { UnityEngine.Object.DestroyImmediate(fresh); UnityEngine.Object.DestroyImmediate(paint); }
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(body); UnityEngine.Object.DestroyImmediate(material); }
            }
        }

        static void CheckNames()
        {
            var survivors = new[] { new SurvivorProfile { id = "a", name = "Ash" }, new SurvivorProfile { id = "b", name = "" } };
            Require(SurvivorCreator.NameProblem(" ", "new", survivors) != null && SurvivorCreator.NameProblem(null, "new", survivors) != null, "A new survivor needs a name");
            Require(SurvivorCreator.NameProblem("ash ", "new", survivors) != null && SurvivorCreator.NameProblem("Ash", "b", survivors) != null, "Names are not shared");
            Require(SurvivorCreator.NameProblem("Ash", "a", survivors) == null && SurvivorCreator.NameProblem("", "b", survivors) == null, "A survivor may keep its own name");
            Require(SurvivorCreator.NameProblem("Fern", "new", survivors) == null, "A free name is accepted");
        }

        static void CheckIdentity()
        {
            var old = JsonUtility.FromJson<SurvivorProfile>("{\"id\":\"a\",\"name\":\"Old\"}").identity;
            Require(old != null && old.temperament == "neutral" && old.biography == "" && old.traits.Count == 0 && old.voice == "" && old.pitch == 100, "Survivors saved before identities get a plain one");
            var mine = new SurvivorIdentity { temperament = "stoic", biography = "Line one\nLine \"two\"", voice = "later-voice", pitch = 91 }; mine.traits.Add("later-trait");
            var back = JsonUtility.FromJson<SurvivorProfile>(JsonUtility.ToJson(new SurvivorProfile { identity = mine })).identity;
            Require(JsonUtility.ToJson(back) == JsonUtility.ToJson(mine), "Identities are saved whole, with ids this build does not know");
            var copy = mine.Copy(); copy.traits.Clear();
            Require(mine.traits.Count == 1, "A draft does not touch the saved identity");
            Require(new SurvivorIdentity { pitch = 900, biography = new string('x', 5000) }.Copy() is SurvivorIdentity c && c.pitch == SurvivorIdentity.HighestPitch && c.biography.Length == SurvivorIdentity.BiographyLength, "Edited files stay within limits");
            var choices = SurvivorIdentity.Choices;
            Require(choices.temperaments.Select(t => t.name).SequenceEqual(new[] { "Neutral", "Confident", "Aggressive", "Cautious", "Relaxed", "Stoic", "Energetic" }), "Temperaments");
            Require(choices.traits.Select(t => t.id).Distinct().Count() == choices.traits.Length && choices.traits.All(t => choices.traitKinds.Any(k => k.id == t.kind)), "Traits have unique ids and a known kind");
            foreach (var v in choices.voices) foreach (var r in v.recordings) Require(choices.sounds.Any(s => s.id == r.sound) && Resources.Load<AudioClip>(r.clip), "Recording: " + v.id + "/" + r.sound);
            Require(SurvivorIdentity.Clip("", "grunt") == null && SurvivorIdentity.Clip("nobody", "grunt") == null, "No voice, no sound");
            var all = new[] { new SurvivorIdentity.Trait { id = "a", conflicts = new[] { "b" } }, new SurvivorIdentity.Trait { id = "b" }, new SurvivorIdentity.Trait { id = "c" } };
            var chosen = new List<string>();
            SurvivorIdentity.Toggle(chosen, "a", all); SurvivorIdentity.Toggle(chosen, "c", all); SurvivorIdentity.Toggle(chosen, "b", all);
            Require(chosen.SequenceEqual(new[] { "c", "b" }), "A trait replaces what conflicts with it");
            SurvivorIdentity.Toggle(chosen, "b", all); SurvivorIdentity.Toggle(chosen, "a", all); SurvivorIdentity.Toggle(chosen, "a", all);
            Require(chosen.SequenceEqual(new[] { "c" }), "Choosing a trait again gives it up");
        }

        // Opening the eyes changes lid texels only, and closing them brings the same face back.
        static void CheckEyelids()
        {
            foreach (var kind in new[] { CharacterKind.Caveman, CharacterKind.Cavewoman })
            {
                var body = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male"))); var renderer = body.GetComponentInChildren<SkinnedMeshRenderer>(); var paint = new Material(renderer.sharedMaterial);
                try
                {
                    var look = body.AddComponent<OriginalSurvivorLook>();
                    look.Init(renderer, paint, Resources.Load<Texture2D>("Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male") + "_ClosedEyes"), kind);
                    foreach (var eye in SurvivorParts.CategoryOf("eyes").items)
                    {
                        Color32[] Now() => ((Texture2D)paint.mainTexture).GetPixels32();
                        look.Dress(new CharacterAppearance(2, 0, 0).With("eyes", eye.id)); look.Settle();
                        var shut = Now();
                        look.SetOpen(true);
                        Require(!look.Active, "Blinking has no resonance glow: " + eye.id);
                        look.Settle(); var opened = Now();
                        int moved = shut.Where((c, i) => !c.Equals(opened[i])).Count();
                        Require(moved > 0 && moved <= 40, "Only the eyes open: " + eye.id + " " + kind + " " + moved);
                        look.SetOpen(false); look.Settle();
                        Require(Now().SequenceEqual(shut), "The eyes close again: " + eye.id + " " + kind);
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(body); UnityEngine.Object.DestroyImmediate(paint); }
            }
        }

        // Every choice has a picture of its own on a transparent background.
        static void CheckPreviews()
        {
            var go = new GameObject("Preview check"); var previews = go.AddComponent<SurvivorPreviews>();
            var picture = SurvivorPreviews.Picture(); var read = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, false);
            try
            {
                foreach (var kind in new[] { CharacterKind.Caveman, CharacterKind.Cavewoman })
                foreach (var category in SurvivorParts.Data.categories)
                {
                    var seen = new HashSet<string>();
                    foreach (var item in category.items)
                    {
                        previews.Render(picture, category.id, item.id, new CharacterAppearance(2, 0, 0), kind);
                        RenderTexture.active = picture; read.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0); RenderTexture.active = null;
                        var pixels = read.GetPixels32();
                        Require(pixels.Count(p => p.a > 200) > pixels.Length / 10, "Preview shows something: " + category.id + "/" + item.id + " " + kind);
                        Require(seen.Add(Hash128.Compute(read.GetRawTextureData()).ToString()), "Preview differs from its neighbours: " + category.id + "/" + item.id + " " + kind);
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(picture); UnityEngine.Object.DestroyImmediate(read); }
        }

        static void CheckClothes()
        {
            const Outfit both = Outfit.Loincloth | Outfit.HideDress;
            Require((int)Primal.Gameplay.ItemId.Bandage == 15 && (int)Primal.Gameplay.ItemId.Loincloth == 16 && (int)Primal.Gameplay.ItemId.HideDress == 17, "Item numbers are append-only");
            var old = JsonUtility.FromJson<SaveData>("{\"character\":1,\"version\":1,\"inventory\":[{\"item\":1,\"count\":3}],\"survivors\":[{\"id\":\"guest\",\"character\":0,\"inventory\":[]}]}");
            old.Upgrade();
            Require(old.version == SaveData.CurrentVersion && CharacterOutfit.Of(old.inventory) == both && old.inventory[0].count == 3, "Old saves keep their items and are dressed");
            Require(CharacterOutfit.Of(old.Find("guest").inventory) == Outfit.Loincloth, "Old guests are dressed for their own character");
            int dress = Primal.Gameplay.Inventory.Carry + (int)Primal.Gameplay.Wear.Torso - 1;
            old.inventory[dress] = default;
            var again = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(old)); again.Upgrade(); again.Dress();
            Require(CharacterOutfit.Of(again.inventory) == Outfit.Loincloth && again.WornBy("local", true, CharacterKind.Cavewoman) == Outfit.Loincloth, "Clothes taken off stay off");
            var man = new SaveData { version = 2 }; man.Dress();
            Require(CharacterOutfit.Of(man.inventory) == Outfit.Loincloth, "A new man starts in a loincloth");
            man.inventory[Primal.Gameplay.Inventory.Carry + (int)Primal.Gameplay.Wear.Legs - 1] = default;
            man.character = CharacterKind.Cavewoman; man.Dress();
            Require(CharacterOutfit.Of(man.inventory) == Outfit.HideDress, "A changed character gets only what was never granted");
            var stranger = new SaveData { version = 2 };
            Require(stranger.WornBy("new", false, CharacterKind.Cavewoman) == both && stranger.inventory == null, "Previewing grants nothing");
            foreach (Primal.Gameplay.ItemId id in Enum.GetValues(typeof(Primal.Gameplay.ItemId)))
            {
                if (!Primal.Gameplay.ClothingArt.IsClothing(id)) continue;
                var piece = CharacterOutfit.PieceOf(id);
                Require(piece != Outfit.None, "Clothing shows when worn: " + id);
                var mesh = Primal.Gameplay.ClothingArt.Model(id);
                Require(mesh.vertexCount > 0, "Clothing has a model: " + id);
                UnityEngine.Object.DestroyImmediate(mesh);
                Require(Array.Exists(Primal.Gameplay.Recipe.All, r => r.outputs[0].Item == id), "Clothing is craftable: " + id);
                if (id == Primal.Gameplay.ItemId.Loincloth) continue; // its own modelled mesh, not tailored
                foreach (var gender in new[] { CharacterKind.Caveman, CharacterKind.Cavewoman })
                for (int body = 0; body < 3; body++)
                {
                    var garment = Primal.Gameplay.ClothingArt.Garment(new CharacterAppearance(0, 0, 0, body).BodyName(gender), piece);
                    Require(garment && garment.vertexCount > 0 && garment.boneWeights.Length == garment.vertexCount, "Clothing fits every body: " + id);
                }
            }
        }

        static void CheckSeated(CharacterKind gender, int body)
        {
            var seat = new GameObject("Seating check");
            try
            {
                var model = UnityEngine.Object.Instantiate(new CharacterAppearance(0, 0, 0, body).Model(gender, null), seat.transform);
                model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
                var bind = renderer.sharedMesh.bindposes;
                var pose = model.AddComponent<SeatedPreviewPose>(); pose.Initialize(seat.transform, true);
                foreach (string side in new[] { ".L", ".R" })
                {
                    int hand = Array.FindIndex(renderer.bones, b => b.name == "Hand" + side);
                    int forearm = Array.FindIndex(renderer.bones, b => b.name == "LowerArm" + side);
                    var wrist = Quaternion.Inverse(bind[forearm].inverse.rotation) * bind[hand].inverse.rotation;
                    Require(Quaternion.Angle(renderer.bones[hand].localRotation, wrist) < .1f, "Seated wrist retains its bind rotation: " + model.name);
                    float length = Vector3.Distance(bind[forearm].inverse.GetColumn(3), bind[hand].inverse.GetColumn(3)) * renderer.transform.lossyScale.x;
                    Require(Mathf.Abs(Vector3.Distance(renderer.bones[forearm].position, renderer.bones[hand].position) - length) < .001f, "Seating preserves forearm length");
                }
                pose.SetEditing(false);
            }
            finally { UnityEngine.Object.DestroyImmediate(seat); }
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
