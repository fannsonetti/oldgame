using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// The survivor customization library, baked by Tools/export-survivor-parts.js from the modeling library into
    /// Resources/Survivor. Every part is sparse head-atlas texels: a pigment role, multipliers on that role's colour and an alpha.
    /// This class only tints and stacks them in the compositor's order; nothing here knows a part by name or count.
    /// </summary>
    public static class SurvivorParts
    {
        [Serializable] public class Catalogue { public int atlasWidth, atlasHeight, thumb; public int[] front; public string[] roles; public int[] @base; public Head[] heads; public Category[] categories; public Palette[] palettes; public Mark[] aging; }
        [Serializable] public class Head { public string sex; public int eyeRow; public int[] points; public float[] uv; public Default[] defaults; }
        [Serializable] public class Default { public string id, item; }
        [Serializable] public class Category { public string id; public Item[] items; }
        [Serializable] public class Item { public string id, name, group, sexes, mesh; public bool over, nape; }
        [Serializable] public class Palette { public string id; public Swatch[] colours; }
        [Serializable] public class Swatch { public string id, name; public int[] rgb; }
        [Serializable] public class Mark { public string id; public int from, to; public float strength; }

        /// <summary>A modelled hair style or beard on one sex, in <see cref="AdultShape"/>'s terms; three corners and their atlas UVs per face.</summary>
        [Serializable] public class Shape { public string id; public double[] points, weights, deltas; public int[] tris; public float[] uv; }
        [Serializable] class Shapes { public Shape[] shapes; }

        public sealed class Layer { public ushort[] index; public byte[] role; public float[] alpha; public Vector3[] factor; }

        public const string None = "none";
        const int Skin = 0, Lip = 4, Hair = 8;
        static Catalogue data;
        static Dictionary<string, Layer> layers;
        static Shape[] shapes;

        public static Catalogue Data { get { Load(); return data; } }
        public static int Width => Data.atlasWidth;
        public static int Height => Data.atlasHeight;

        static void Load()
        {
            if (data != null) return;
            data = JsonUtility.FromJson<Catalogue>(Resources.Load<TextAsset>("Survivor/Catalogue").text);
            layers = new Dictionary<string, Layer>();
            using var reader = new BinaryReader(new GZipStream(new MemoryStream(Resources.Load<TextAsset>("Survivor/Layers").bytes), CompressionMode.Decompress));
            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                string key = System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                int count = reader.ReadInt32();
                var l = new Layer { index = new ushort[count], role = new byte[count], alpha = new float[count], factor = new Vector3[count] };
                for (int i = 0; i < count; i++)
                {
                    l.index[i] = reader.ReadUInt16(); l.role[i] = reader.ReadByte(); l.alpha[i] = reader.ReadByte() / 255f;
                    l.factor[i] = new Vector3(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16()) / 16384f;
                }
                layers[key] = l;
            }
        }

        static string Sex(bool female) => female ? "F" : "M";
        public static Layer Find(bool female, string category, string item, string variant = "")
        { Load(); return item != null && layers.TryGetValue($"{Sex(female)}/{category}/{item}{variant}", out var l) ? l : null; }
        /// <summary>The geometry of a style, or null when it is only painted.</summary>
        public static Shape ShapeOf(bool female, string mesh)
        {
            if (string.IsNullOrEmpty(mesh)) return null;
            shapes ??= JsonUtility.FromJson<Shapes>(Resources.Load<TextAsset>("Survivor/Shapes").text).shapes;
            return Array.Find(shapes, s => s.id == Sex(female) + "/" + mesh);
        }
        public static Category CategoryOf(string id) => Array.Find(Data.categories, c => c.id == id);
        public static Palette PaletteOf(string id) => Array.Find(Data.palettes, p => p.id == id);
        public static Head HeadOf(bool female) => Array.Find(Data.heads, h => h.sex == Sex(female));
        public static bool Offered(Item item, bool female) => item.sexes.Contains(Sex(female));

        /// <summary>The item a look shows for a category: its own choice when this sex has it, otherwise the sex's original (or nothing).</summary>
        public static string Resolve(CharacterAppearance look, bool female, string category)
        {
            string chosen = look.Part(category);
            if (chosen == None) return null;
            var item = Array.Find(CategoryOf(category)?.items ?? new Item[0], i => i.id == chosen);
            if (item != null && Offered(item, female)) return chosen;
            return Original(female, category);
        }
        public static string Original(bool female, string category) => Array.Find(HeadOf(female).defaults, d => d.id == category)?.item;
        public static Item ItemOf(string category, string id) => id == null ? null : Array.Find(CategoryOf(category)?.items ?? new Item[0], i => i.id == id);

        // ------------------------------------------------------------------ pigments
        public static Color Base(int role) => new Color(Data.@base[role * 3], Data.@base[role * 3 + 1], Data.@base[role * 3 + 2], 255) / 255f;
        static Color Rgb(int[] c) => new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f, 1);
        public static Swatch SwatchOf(string palette, string id) => id == null ? null : Array.Find(PaletteOf(palette)?.colours ?? new Swatch[0], s => s.id == id);

        /// <summary>A pigment slot's colour: the chosen swatch, else what <paramref name="follows"/> resolves to, else the legacy palettes.</summary>
        public static Color Pigment(CharacterAppearance look, string slot)
        {
            var a = look.Valid;
            string palette = slot == "beard-tone" || slot == "brow-tone" ? "hair" : slot.Replace("-tone", "");
            var s = SwatchOf(palette, a.Part(slot));
            if (s != null) return Rgb(s.rgb);
            switch (slot)
            {
                case "skin-tone":
                    Color tint = SurvivorPalette.Skin[a.skin], original = SurvivorPalette.Skin[2];
                    return Scale(Base(Skin), tint, original);
                case "hair-tone":
                    return Scale(Base(Hair), SurvivorPalette.Hair[a.hair], SurvivorPalette.Hair[0]);
                case "beard-tone": case "brow-tone": return Pigment(look, "hair-tone");
                case "lip-tone": var k = Pigment(look, "skin-tone"); return new Color(k.r * .70f, k.g * .61f, k.b * .74f, 1);
            }
            int role = Array.IndexOf(Data.roles, palette);
            return role >= 0 ? Base(role) : Color.magenta;
        }
        static Color Scale(Color c, Color by, Color of) => new Color(c.r * by.r / of.r, c.g * by.g / of.g, c.b * by.b / of.b, 1);

        static float Smooth(float a, float b, float v) { v = Mathf.Clamp01((v - a) / (b - a)); return v * v * (3 - 2 * v); }
        /// <summary>The compositor's skin ageing (palette() in compositor.js).</summary>
        public static Color AgeSkin(Color c, int age)
        {
            float t = Smooth(48, 90, age) * .75f, l = (c.r + c.g + c.b) / 3;
            return new Color(Mathf.Lerp(c.r, Mathf.Lerp(l, c.r, .82f) * 1.02f, t), Mathf.Lerp(c.g, Mathf.Lerp(l, c.g, .82f) * .99f, t), Mathf.Lerp(c.b, Mathf.Lerp(l, c.b, .82f), t), 1);
        }
        static float Hash(int x, int y, int s)
        {
            uint n = unchecked((uint)(x + 1) * 374761393u ^ (uint)(y + 1) * 668265263u ^ (uint)(s + 1) * 2147483647u);
            n = unchecked((n ^ (n >> 13)) * 1274126177u);
            return (n ^ (n >> 16)) / 4294967296f;
        }
        static readonly Color Grey = new Color(138 / 255f, 132 / 255f, 124 / 255f), White = new Color(206 / 255f, 201 / 255f, 191 / 255f);
        /// <summary>Hair pigment with the compositor's greying (hairColour in compositor.js); <paramref name="lag"/> is GREY: hair 0, brows 8, beard -5 years.</summary>
        public static Color HairColour(Color pigment, Vector3 f, int x, int y, int age, int lag)
        {
            float g = Smooth(40, 86, age - lag), w = Mathf.Clamp01((g * 1.45f - Hash(x, y, 7) * .95f) / .42f);
            var c = new Color(pigment.r * f.x, pigment.g * f.y, pigment.b * f.z, 1);
            if (w <= 0) return c;
            float v = Mathf.Lerp(1, (f.x + f.y + f.z) / 3, .42f);
            return Color.Lerp(c, Color.Lerp(Grey, White, Smooth(62, 92, age - lag)) * v, w);
        }

        // ------------------------------------------------------------------ the head atlas
        /// <summary>
        /// Paints the head atlas of <paramref name="look"/> into <paramref name="into"/> (a Unity bottom-up texture <paramref name="width"/> wide,
        /// atlas row 0 at texture row <paramref name="top"/>), in compose()'s order.
        /// </summary>
        public static void Compose(Color32[] into, int width, int top, CharacterAppearance look, bool female, bool open)
        {
            look = look.Valid;
            int W = Width, H = Height, age = look.Age;
            var colour = new Color[W * H];
            var roles = new Color[Data.roles.Length];
            for (int r = 0; r < roles.Length; r++) roles[r] = Pigment(look, Data.roles[r] + "-tone");
            roles[Skin] = AgeSkin(roles[Skin], age);
            Color hair = roles[Hair];
            for (int i = 0; i < colour.Length; i++) colour[i] = roles[Skin];

            void Put(Layer l, float strength, Color pigment, int lag)
            {
                if (l == null || strength <= 0) return;
                roles[Hair] = pigment;
                for (int n = 0; n < l.index.Length; n++)
                {
                    int i = l.index[n], role = l.role[n];
                    var f = l.factor[n];
                    var c = role == Hair ? HairColour(pigment, f, i % W, i / W, age, lag) : new Color(roles[role].r * f.x, roles[role].g * f.y, roles[role].b * f.z, 1);
                    colour[i] = Color.LerpUnclamped(colour[i], c, l.alpha[n] * strength);
                }
            }
            string Item(string c) => Resolve(look, female, c);
            Complexion(Find(female, "skins", Item("skins")), look, (i, c) => colour[i] = c);
            foreach (var m in Data.aging) Put(Find(female, "aging", m.id), Smooth(m.from, m.to, age) * m.strength, hair, 8);
            var marks = Marks(look);
            foreach (var over in new[] { false, true })
            {
                if (!over)
                {
                    foreach (var id in marks) if (ItemOf("details", id) is Item d && !d.over) Put(Find(female, "details", id), 1, hair, 0);
                    Color brow = Pigment(look, "brow-tone");
                    Put(Find(female, "beards", Item("beards")), 1, Pigment(look, "beard-tone"), -5);
                    Put(Find(female, "mouths", Item("mouths")), 1, Pigment(look, "beard-tone"), -5);
                    Put(Find(female, "noses", Item("noses")), 1, brow, 8);
                    Put(Find(female, "brows", Item("brows"), "/under"), 1, brow, 8);
                    string eyes = Item("eyes");
                    Put((open ? null : Find(female, "eyes", eyes, "/closed")) ?? Find(female, "eyes", eyes), 1, brow, 8);
                    Put(Find(female, "brows", Item("brows")), 1, brow, 8);
                }
                else foreach (var id in marks) if (ItemOf("details", id) is Item d && d.over) Put(Find(female, "details", id), 1, hair, 0);
            }
            Put(Find(female, "hair", Item("hair")), 1, hair, 0);
            Put(Find(female, "strands", "all"), 1, hair, 0);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    into[(top + H - 1 - y) * width + x] = colour[y * W + x];
        }

        /// <summary>The atlas once more at row <paramref name="to"/>, its strands in the beard's own colour: what a modelled beard is drawn from.</summary>
        public static void BeardPage(Color32[] into, int width, int from, int to, CharacterAppearance look, bool female)
        {
            Array.Copy(into, from * width, into, to * width, Height * width);
            var pigment = Pigment(look, "beard-tone");
            var l = Find(female, "strands", "all");
            for (int n = 0; n < l.index.Length; n++)
            {
                int x = l.index[n] % Width, y = l.index[n] / Width;
                into[(to + Height - 1 - y) * width + x] = HairColour(pigment, l.factor[n], x, y, look.Age, 0);
            }
        }

        /// <summary>A complexion's texels in the look's aged skin tone. The pigment decides how far the shading shows: less on pale skin, more on dark (depth() in compositor.js).</summary>
        static void Complexion(Layer l, CharacterAppearance look, Action<int, Color> put)
        {
            if (l == null) return;
            Color tone = Pigment(look, "skin-tone"), aged = AgeSkin(tone, look.Age);
            float light = (tone.r + tone.g + tone.b) / 3 * 255;
            float deep = light < 97.4f ? Mathf.Lerp(1.3f, 1, Mathf.InverseLerp(34, 97.4f, light)) : Mathf.Lerp(1, .8f, Mathf.InverseLerp(97.4f, 180, light));
            for (int n = 0; n < l.index.Length; n++)
            {
                var f = l.factor[n];
                put(l.index[n], new Color(aged.r * Mathf.Pow(f.x, deep), aged.g * Mathf.Pow(f.y, deep), aged.b * Mathf.Pow(f.z, deep), 1));
            }
        }

        /// <summary>
        /// Paints the look's complexion over the body's own rows (tintBody in compositor.js), leaving cloth alone. Hair painted
        /// on the neck turns to skin unless the chosen style continues there.
        /// </summary>
        public static void ComposeBody(Color32[] into, int width, int rows, CharacterAppearance look, bool female, bool[] skin)
        {
            look = look.Valid;
            int At(int i) => (rows - 1 - i / width) * width + i % width; // layers count from the top
            var neck = new HashSet<int>();
            foreach (var kind in new[] { "hair", "beard" })
                if (Find(female, "nape", kind) is Layer l) foreach (var i in l.index) neck.Add(At(i));
            Complexion(Find(female, "body", Resolve(look, female, "skins")), look, (i, c) => { i = At(i); if (neck.Contains(i) || skin[i]) into[i] = c; });
            foreach (var (kind, category, lag) in new[] { ("hair", "hair", 0), ("beard", "beards", -5) })
            {
                if (!(ItemOf(category, Resolve(look, female, category))?.nape ?? false) || !(Find(female, "nape", kind) is Layer l)) continue;
                var pigment = Pigment(look, kind + "-tone");
                for (int n = 0; n < l.index.Length; n++) into[At(l.index[n])] = HairColour(pigment, l.factor[n], l.index[n] % width, l.index[n] / width, look.Age, lag);
            }
        }

        public static string[] Marks(CharacterAppearance look)
        {
            string v = look.Part("details");
            return string.IsNullOrEmpty(v) || v == None ? new string[0] : v.Split(',');
        }
    }
}
