using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Low-poly item models. The world's loose sticks/flint and the HUD icons both come from here.</summary>
    public static class ItemModels
    {
        public static bool IsTool(ItemId id) => (id >= ItemId.StoneAxe && id <= ItemId.SpikedClub) || (id >= ItemId.JawboneClub && id <= ItemId.WoodHammer) || id == ItemId.FlintKnife || id == ItemId.Slingshot || id == ItemId.StoneHoe || id == ItemId.StoneSickle; // the modelled weapon packs
        static Texture2D weaponTex;
        static Texture2D WeaponTexture => weaponTex ? weaponTex : weaponTex = Resources.Load<Texture2D>("Weapons/weapons_tex");
        static Texture2D itemsTex;
        /// <summary>The shared items atlas (Modeling/Places/Camp/items_tex.png): the camp tiles on top, food and hide below.</summary>
        public static Texture2D ItemsTexture => itemsTex ? itemsTex : itemsTex = Resources.Load<Texture2D>("Items/items_tex");
        /// <summary>Items modelled in Modeling/Places/Camp/Camp_PS1.blend (Items collection), loaded from Resources/Items.</summary>
        public static bool Modelled(ItemId id) => id == ItemId.Wood || id == ItemId.Stick || id == ItemId.Log || id == ItemId.Stone || id == ItemId.Flint
            || id == ItemId.Cord || Berry(id) != null || id == ItemId.RawMeat || id == ItemId.Bandage || id == ItemId.MeasuringCord
            || id == ItemId.Feather || id == ItemId.Shears || id == ItemId.Wool || id == ItemId.Bone || id == ItemId.Antler || id == ItemId.AnimalFat || OnCampAtlas(id)
            || id == ItemId.Waterskin || id == ItemId.WoolBandage || id == ItemId.Splint || id == ItemId.HerbPoultice || id == ItemId.FungusSalve
            || ForageArt.Get(id) != null || OnCropAtlas(id) || id == ItemId.WateringVessel || Items.IsTorch(id);
        /// <summary>Produce and seeds share the crops' own atlas.</summary>
        static bool OnCropAtlas(ItemId id) => id >= ItemId.Wheat && id <= ItemId.OnionSeeds;
        /// <summary>The colour in a berry item's model name; null for anything else.</summary>
        static string Berry(ItemId id) => id == ItemId.Berries ? "Red" : id == ItemId.BerriesBlue ? "Blue" : id == ItemId.BerriesBlack ? "Black" : id == ItemId.BerriesWhite ? "White" : null;
        /// <summary>Loose resources that use the camp set's own atlas.</summary>
        static bool OnCampAtlas(ItemId id) => id == ItemId.Fiber || id == ItemId.Thatch;
        /// <summary>The ores have their models with the deposits, the cave stones with the other items. Each has its own texture.</summary>
        static string MinedPath(ItemId id, bool texture) => id >= ItemId.GreyStone ? "Items/" + id + (texture ? "" : "_PS1")
            : "NewWorldArt/Deposits/Items/" + (texture ? "item_" + id.ToString().ToLowerInvariant() : id + "_PS1");
        /// <summary>Food is built from its own data; a bare id shows a typical one.</summary>
        internal static bool IsFood(ItemId id) => id == ItemId.Carcass || id == ItemId.Pelt || id == ItemId.DriedMeat;
        public static ItemStack Typical(ItemId id) => new ItemStack { item = id, count = 1, food = Inventory.DefaultFood(id) };
        static readonly Dictionary<ItemId, Material> held = new Dictionary<ItemId, Material>();
        static readonly Dictionary<int, Material> mushroomMaterials = new Dictionary<int, Material>();

        public static Material HeldMaterial(ItemStack stack) => HeldMaterial(stack.item, stack.mushroom);

        internal static Material HeldMaterial(ItemId shape, MushroomStrain strain)
        {
            if (strain?.Valid != true || strain.shape != shape) return HeldMaterial(shape);
            if (mushroomMaterials.TryGetValue(strain.Palette, out var material) && material) return material;
            const string folder = ForageArt.MushroomFolder + "Textures/mush_";
            string color = strain.color.ToString().ToLowerInvariant(), pattern = strain.pattern.ToString().ToLowerInvariant();
            material = new Material(HeldMaterial(shape)) { name = "Mushroom " + color + " " + pattern, enableInstancing = true };
            material.mainTexture = Resources.Load<Texture2D>(folder + color + "_" + pattern);
            material.SetTexture("_EmissionMask", Resources.Load<Texture2D>(folder + "emit_" + pattern));
            material.SetFloat("_MaskedEmission", 1.2f);
            return mushroomMaterials[strain.Palette] = material;
        }

        /// <summary>Shared lit material for an item carried in a hand, textured like the loose world copy.</summary>
        public static Material HeldMaterial(ItemId id)
        {
            if (held.TryGetValue(id, out var m) && m) return m;
            var env = Object.FindObjectOfType<CampsiteEnvironment>();
            m = new Material(env && env.litShader ? env.litShader : Shader.Find("Primal/PS1 Lit")) { name = "Held " + id };
            m.SetFloat("_ActorDetail", 1); m.SetFloat("_Cull", 0); // steady like the character; thin fibre strands show both faces
            if (ClothingArt.IsClothing(id)) { m.mainTexture = ClothingArt.ItemTexture(id); return held[id] = m; }
            if (ArtifactModels.Is(id)) { m.mainTexture = ArtifactModels.Texture(id); return held[id] = m; }
            if (Items.IsMined(id)) { m.mainTexture = Resources.Load<Texture2D>(MinedPath(id, true)); return held[id] = m; }
            m.mainTexture = OnCampAtlas(id) ? Resources.Load<Texture2D>("Camp/camp_tex") : Modelled(id) ? ItemsTexture : IsTool(id) ? WeaponTexture : null;
            var forage = ForageArt.Get(id);
            if (forage != null)
            {
                m.mainTexture = Resources.Load<Texture2D>(forage.texture);
                if (forage.Cutout) m.SetFloat("_Cutoff", .5f);
                if (forage.mask != null)
                {
                    m.SetTexture("_EmissionMask", Resources.Load<Texture2D>(forage.mask));
                    m.SetFloat("_MaskedEmission", 1.2f);
                }
            }
            if (Berry(id) != null) m.mainTexture = Resources.Load<Texture2D>("Items/berry_items_tex");
            if (id == ItemId.Feather) m.mainTexture = Resources.Load<Texture2D>("Items/ChickenFeather");
            if (OnCropAtlas(id)) { m.mainTexture = Resources.Load<Texture2D>("Vegetation/Crops/crops_tex"); m.SetFloat("_Cutoff", .5f); }
            if (id == ItemId.WateringVessel) m.mainTexture = WeaponTexture;
            if (id == ItemId.Torch) m.mainTexture = Resources.Load<Texture2D>("Items/torch_tex");
            if (id == ItemId.LitTorch)
            {
                m.mainTexture = Resources.Load<Texture2D>("Items/torch_lit_tex"); // charred, with embers in the wraps
                m.SetTexture("_EmissionMask", Resources.Load<Texture2D>("Items/torch_emit")); m.SetFloat("_MaskedEmission", 1.2f);
            }
            if (id == ItemId.Antler) m.mainTexture = Resources.Load<Texture2D>("Items/DeerAntler");
            if (id == ItemId.Wool) m.mainTexture = Resources.Load<Texture2D>("Items/SheepWool");
            if (id == ItemId.DriedPelt)
            {
                var pelt = Typical(ItemId.Pelt).food.Config;
                m.mainTexture = pelt == null ? null : Resources.Load<Texture2D>(pelt.peltTexture);
                m.color = new Color(.84f, .76f, .6f);
            }
            if (IsFood(id)) m = FoodLook.ItemMesh(Typical(id), out var food) ? food : m;
            return held[id] = m;
        }

        public static Mesh Build(ItemId id, System.Random rng)
        {
            var forage = ForageArt.Get(id);
            if (forage != null)
            {
                var mesh = ForageArt.IsMushroom(id) ? LoadMushroom(forage.model + "_PS1") : Load(forage.model + "_PS1");
                if (forage.family == ItemId.Wildflower)
                {
                    // The exports are full-height growing flowers. The loose item is a cut sprig.
                    var vertices = mesh.vertices;
                    var size = mesh.bounds.size;
                    float scale = .24f / Mathf.Max(.24f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
                    for (int i = 0; i < vertices.Length; i++) vertices[i] *= scale;
                    mesh.vertices = vertices;
                    mesh.RecalculateBounds();
                }
                return mesh;
            }
            if (ArtifactModels.Is(id)) return ArtifactModels.Build(id);
            if (Items.IsMined(id)) return Load(MinedPath(id, false));
            if (IsTool(id)) return Load("Weapons/" + id + "_PS1");
            if (Berry(id) != null) return Load("Items/Berries" + Berry(id) + "_PS1");
            if (Items.IsTorch(id)) return Load("Items/Torch_PS1");
            if (Modelled(id)) return Load("Items/" + id + "_PS1");
            if (id == ItemId.DriedPelt) return FoodLook.ItemMesh(Typical(ItemId.Pelt), out _);
            if (IsFood(id)) return FoodLook.ItemMesh(Typical(id), out _);
            if (ClothingArt.IsClothing(id)) return ClothingArt.Model(id);
            var b = new MeshBuilder();
            switch (id)
            {
                case ItemId.SeveredLimb: // a bare id has no owner: a plain forearm shape
                    b.Frustum(Vector3.left * .12f, Quaternion.Euler(0, 0, -90), .045f, .028f, .26f, 6, 1, new Color(.72f, .5f, .38f));
                    break;
                case ItemId.Leather:
                case ItemId.HideOffcut:
                    float width = id == ItemId.Leather ? .23f : .1f;
                    b.Blob(Vector3.zero, new Vector3(width, .018f, width * 1.25f), rng, Items.Get(id).tint, .18f);
                    break;
                // clothing returned above: its models come from ClothingArt
            }
            return b.ToMesh(id.ToString());
        }

        static Mesh LoadMushroom(string path)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (!prefab) return Load(path);
            var parts = new List<CombineInstance>();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                for (int i = 0; i < mesh.subMeshCount; i++)
                    parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = filter.transform.localToWorldMatrix });
            }
            var combined = new Mesh { name = prefab.name };
            combined.CombineMeshes(parts.ToArray(), true, true);
            var colors = new Color[combined.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            combined.colors = colors;
            var vertices = combined.vertices; // in game they are twice the authored size
            for (int i = 0; i < vertices.Length; i++) vertices[i] *= 2;
            combined.vertices = vertices;
            combined.RecalculateBounds();
            return combined;
        }

        /// <summary>A fresh single-submesh copy of a modelled item (weapons: grip at the origin, working end along +y). Callers own (and destroy) it.</summary>
        internal static Mesh Load(string path, bool keepColours = false)
        {
            var prefab = Resources.Load<GameObject>(path);
            var filter = prefab ? prefab.GetComponentInChildren<MeshFilter>() : null;
            if (!filter) { Debug.LogError("[Primal] Missing item model " + path); return new Mesh(); }
            var mesh = Object.Instantiate(filter.sharedMesh); mesh.name = filter.name;
            if (mesh.subMeshCount > 1) { var all = mesh.triangles; mesh.subMeshCount = 1; mesh.SetTriangles(all, 0); } // meat's four cooking sides: one raw piece in the hand
            var toRoot = filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices; var normals = mesh.normals; var colors = keepColours && mesh.colors.Length == vertices.Length ? mesh.colors : null;
            keepColours = colors != null; colors ??= new Color[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]); normals[i] = toRoot.MultiplyVector(normals[i]).normalized;
                if (!keepColours) colors[i] = Color.white; // the PS1 shaders multiply by vertex colour
            }
            mesh.vertices = vertices; mesh.normals = normals; mesh.colors = colors; mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>Renders each item model once into a small transparent texture for the hotbar and inventory.</summary>
    public static class ItemIcons
    {
        const int Size = 128, Layer = 31;
        static readonly Dictionary<ItemId, Texture2D> cache = new Dictionary<ItemId, Texture2D>();

        public static Texture2D Get(ItemId id)
        {
            if (id == ItemId.None) return null;
            if (DummyItems.Is(id)) return DummyItems.Icon;
            if (cache.TryGetValue(id, out var t) && t) return t;
            return cache[id] = Render(id);
        }

        static readonly Color[] SkinTones = { new Color(.87f, .68f, .55f), new Color(.76f, .56f, .42f), new Color(.63f, .44f, .31f), new Color(.47f, .31f, .21f), new Color(.32f, .21f, .15f) };
        static readonly Dictionary<(ItemId, int), Texture2D> mushrooms = new Dictionary<(ItemId, int), Texture2D>();
        static readonly Dictionary<string, Texture2D> foods = new Dictionary<string, Texture2D>();

        /// <summary>The picture of a stack: food is shown as it is now, cooked, cut and skinned.</summary>
        public static Texture2D Get(ItemStack stack)
        {
            if (stack.mushroom?.Valid == true && stack.mushroom.shape == stack.item)
            {
                var appearance = (stack.item, stack.mushroom.Palette);
                if (mushrooms.TryGetValue(appearance, out var icon) && icon) return icon;
                var mushroomMaterial = ItemModels.HeldMaterial(stack);
                var mushroomMesh = ItemModels.Build(stack.item, new System.Random(7));
                icon = Snapshot(mushroomMesh, mushroomMaterial.mainTexture, Color.white, Quaternion.Euler(-24, 35, 0), Size,
                    emissionMask: mushroomMaterial.GetTexture("_EmissionMask"));
                icon.name = "Mushroom icon";
                return mushrooms[appearance] = icon;
            }
            if (stack.tint != 0 && !FoodData.Has(stack.food))
            {
                // wool keeps its sheep's (or dye's) colour: the plain icon, tinted
                string tinted = stack.item + "#" + stack.tint;
                if (foods.TryGetValue(tinted, out var coloured) && coloured) return coloured;
                var shape = ItemModels.Build(stack.item, new System.Random(7 + (int)stack.item));
                coloured = Snapshot(shape, ItemModels.HeldMaterial(stack.item).mainTexture, Items.Colour(stack.tint), Quaternion.Euler(-24, 35, 0), Size);
                coloured.name = tinted + " icon";
                return foods[tinted] = coloured;
            }
            if (!FoodData.Has(stack.food) || stack.food.Config == null) return Get(stack.item);
            var d = stack.food; var key = new System.Text.StringBuilder().Append(stack.item).Append(d.species).Append(d.cut).Append(d.skinned).Append(d.removed);
            key.Append(d.limb).Append(d.body).Append(d.look).Append(d.worn);
            foreach (var s in d.cooking) for (int i = 0; i < CookState.Sides; i++) key.Append((int)(s.brown[i] * 4)).Append((int)(s.burn[i] * 4));
            if (foods.TryGetValue(key.ToString(), out var t) && t) return t;
            if (d.IsLimb)
            {
                // the icon shader cannot read the indexed skin: the limb's own shape in its skin tone
                var shape = FoodLook.CutMesh(d); var all = shape.triangles; shape.subMeshCount = 1; shape.triangles = all;
                var tone = d.body == FoodData.BruiserBodyKind ? Items.Get(ItemId.SeveredLimb).tint : SkinTones[d.look % 5];
                t = Snapshot(shape, null, tone, Quaternion.Euler(0, 0, 40) * Quaternion.Euler(20, 0, 0), Size); t.name = d.Name + " icon";
                return foods[key.ToString()] = t;
            }
            var mesh = FoodLook.ItemMesh(stack, out var material);
            // the icon's plain shader cannot blend cooking stages: move each vertex to its nearest column
            var colours = mesh.colors;
            if (material.GetFloat("_Cooking") > .5f) { var uv = mesh.uv; for (int i = 0; i < uv.Length; i++) uv[i].x += Mathf.Round(colours[i].a * 3) * .25f; mesh.uv = uv; }
            var turn = stack.item == ItemId.Pelt ? Quaternion.Euler(0, 0, 35) * Quaternion.Euler(-75, 0, 0) : Quaternion.Euler(0, 0, 35) * Quaternion.Euler(15, 70, 0);
            t = Snapshot(mesh, material.mainTexture, Color.white, turn, Size); t.name = d.Name + " icon";
            return foods[key.ToString()] = t;
        }

        static Texture2D Render(ItemId id)
        {
            if (ItemModels.IsFood(id)) return Get(ItemModels.Typical(id));
            var icon = Resources.Load<Texture2D>("ItemIcons/" + (ForageArt.Get(id)?.icon ?? id.ToString()));
            if (icon) return icon;
            var mesh = ItemModels.Build(id, new System.Random(7 + (int)id));
            var visual = ItemModels.HeldMaterial(id);
            bool lengthwise = id == ItemId.Stick || id == ItemId.Wood; // lying along z: turn to a diagonal
            var turn = lengthwise ? Quaternion.Euler(0, 0, 40) * Quaternion.Euler(20, 90, 0) : id == ItemId.Slingshot ? Quaternion.Euler(0, 0, -25) * Quaternion.Euler(0, -65, 0) /* the fork spreads across its working face: turn it to show the Y */ : ItemModels.IsTool(id) || Items.IsTorch(id) ? Quaternion.Euler(0, 0, -40) : ClothingArt.IsClothing(id) ? Quaternion.Euler(-14, 28, 0) : Quaternion.Euler(-24, 35, 0);
            if (id == ItemId.DriedPelt) turn = Quaternion.Euler(0, 0, 35) * Quaternion.Euler(-75, 0, 0);
            if (ArtifactModels.Is(id)) turn = ArtifactModels.Of(id).icon;
            var tex = Snapshot(mesh, visual.mainTexture, id == ItemId.DriedPelt ? visual.color : Color.white, turn, Size,
                cutoff: ForageArt.Get(id)?.Cutout == true ? .5f : 0, emissionMask: id == ItemId.LitTorch ? visual.GetTexture("_EmissionMask") : null);
            tex.name = id + " icon";
            return tex;
        }

        /// <summary>Renders a mesh, softly lit, into a transparent square texture. Destroys the mesh. Also used for building previews.</summary>
        /// <param name="normalColours">Colour each vertex by its normal instead of lighting it: for tracing creases.</param>
        public static Texture2D Snapshot(Mesh mesh, Texture texture, Color tint, Quaternion turn, int size, bool readable = false, bool normalColours = false, float cutoff = 0, Texture emissionMask = null)
        {
            var env = Object.FindObjectOfType<CampsiteEnvironment>();
            var shader = env && env.unlitShader ? env.unlitShader : Shader.Find("Primal/PS1 Unlit");
            // Bake soft key + fill lighting into vertex colours: the unlit pass then draws clean, unsnapped geometry.
            var normals = mesh.normals; var colors = mesh.colors; var key = new Vector3(-.4f, .8f, -.5f).normalized;
            if (colors.Length != normals.Length) { colors = new Color[normals.Length]; for (int i = 0; i < colors.Length; i++) colors[i] = Color.white; }
            for (int i = 0; i < colors.Length; i++)
            {
                float l = .75f + .85f * Mathf.Max(0, Vector3.Dot(normals[i], key));
                colors[i] = normalColours ? new Color(normals[i].x * .5f + .5f, normals[i].y * .5f + .5f, normals[i].z * .5f + .5f, 1) : new Color(colors[i].r * l, colors[i].g * l, colors[i].b * l, 1);
            }
            mesh.colors = colors;

            var mat = new Material(shader);
            mat.SetFloat("_FogScale", 0); mat.SetFloat("_Cull", 0); mat.SetFloat("_ZWrite", 1);
            mat.SetFloat("_Cutoff", cutoff);
            mat.mainTexture = texture; mat.color = tint;
            if (emissionMask)
            {
                mat.SetTexture("_EmissionMask", emissionMask);
                mat.SetFloat("_MaskedEmission", 1.2f);
            }

            var go = new GameObject("Item icon model", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
            var root = new Vector3(0, -5000, 0);
            go.transform.SetPositionAndRotation(root, turn);
            go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var bounds = go.GetComponent<MeshRenderer>().bounds;

            var camGo = new GameObject("Item icon camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false;
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.12f;
            cam.transform.position = bounds.center - Vector3.forward * 10; cam.transform.rotation = Quaternion.identity;
            cam.nearClipPlane = .1f; cam.farClipPlane = 30; cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear;
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 24) { msaaSamples = 8, sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear });
            cam.targetTexture = rt;

            var active = RenderTexture.active;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            try
            {
                RenderClean(cam);
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, size, size), 0, 0); tex.Apply(true, !readable);
            }
            finally
            {
                RenderTexture.active = active;
                cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                // immediate: several icons render in one frame and a deferred Destroy would leave this model in the next shot
                Object.DestroyImmediate(camGo); Object.DestroyImmediate(go); Object.DestroyImmediate(mat); Object.DestroyImmediate(mesh);
            }
            return tex;
        }

        static readonly int SnapId = Shader.PropertyToID("_PS1_SnapRes"), DitherId = Shader.PropertyToID("_PS1_Dither"), DepthId = Shader.PropertyToID("_PS1_ColorDepth"),
            BrightId = Shader.PropertyToID("_PS1_Brightness"), FogId = Shader.PropertyToID("_PS1_FogDensity");

        /// <summary>Renders a camera with the global PS1 look (vertex snap, dither, colour depth, fog) switched off for this one render.</summary>
        public static void RenderClean(Camera cam)
        {
            var snap = Shader.GetGlobalVector(SnapId); float dither = Shader.GetGlobalFloat(DitherId), depth = Shader.GetGlobalFloat(DepthId), bright = Shader.GetGlobalFloat(BrightId), fog = Shader.GetGlobalFloat(FogId);
            Shader.SetGlobalVector(SnapId, Vector4.zero); Shader.SetGlobalFloat(DitherId, 0); Shader.SetGlobalFloat(DepthId, 256); Shader.SetGlobalFloat(BrightId, 1); Shader.SetGlobalFloat(FogId, 0);
            try { cam.Render(); }
            finally { Shader.SetGlobalVector(SnapId, snap); Shader.SetGlobalFloat(DitherId, dither); Shader.SetGlobalFloat(DepthId, depth); Shader.SetGlobalFloat(BrightId, bright); Shader.SetGlobalFloat(FogId, fog); }
        }
    }
}
