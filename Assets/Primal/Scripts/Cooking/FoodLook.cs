using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// How food looks: the carcass and pelt meshes (from Modeling/Places/Camp, Resources/Items) in one model frame (+z toward
    /// the head, +y out of the back), and the per-vertex cooking colours. Rgb tints (singeing, drying, scorching); alpha
    /// is the meat atlas column (raw .. burnt, thirds), which Primal/PS1 Lit blends between when _Cooking is set.
    /// </summary>
    public static class FoodLook
    {
        public sealed class PartModel { public string name; public Mesh mesh; public Vector3 centre; }
        static readonly Dictionary<string, List<PartModel>> models = new Dictionary<string, List<PartModel>>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<string, Vector3> hangs = new Dictionary<string, Vector3>();

        /// <summary>Every mesh of a model as copies in the model frame, one submesh each. Cached: never modify them.</summary>
        public static List<PartModel> Model(string path)
        {
            if (models.TryGetValue(path, out var list) && list.Count > 0 && list[0].mesh) return list;
            list = new List<PartModel>(); models[path] = list;
            var root = Resources.Load<GameObject>(path);
            if (!root) { Debug.LogError("[Primal] Missing food model " + path); return list; }
            foreach (var f in root.GetComponentsInChildren<MeshFilter>())
            {
                var source = f.sharedMesh; var m = f.transform.localToWorldMatrix;
                var v = source.vertices; var n = source.normals;
                for (int i = 0; i < v.Length; i++) { v[i] = m.MultiplyPoint3x4(v[i]); n[i] = m.MultiplyVector(n[i]).normalized; }
                var mesh = new Mesh { name = f.name, vertices = v, normals = n, uv = source.uv, triangles = source.triangles };
                var white = new Color[v.Length]; for (int i = 0; i < white.Length; i++) white[i] = new Color(1, 1, 1, 0);
                mesh.colors = white; mesh.RecalculateBounds();
                list.Add(new PartModel { name = f.name, mesh = mesh, centre = mesh.bounds.center });
            }
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("_Hang")) hangs[path] = t.position;
            return list;
        }

        /// <summary>Where the hocks are tied, in the model frame.</summary>
        public static Vector3 Hang(string path) { Model(path); return hangs.TryGetValue(path, out var p) ? p : Vector3.zero; }

        public static PartModel Part(CarcassConfig c, string part)
        {
            var list = Model(c.skinnedModel);
            return list.Find(m => m.name.EndsWith("Skinned_" + part));
        }

        static Material Make(string key, string texture, bool cooking)
        {
            if (materials.TryGetValue(key, out var m) && m) return m;
            var env = Object.FindObjectOfType<CampsiteEnvironment>();
            m = new Material(env && env.litShader ? env.litShader : Shader.Find("Primal/PS1 Lit")) { name = key };
            m.SetFloat("_ActorDetail", 1); m.SetFloat("_Cooking", cooking ? 1 : 0);
            m.mainTexture = Resources.Load<Texture2D>(texture);
            return materials[key] = m;
        }
        const string ItemsAtlas = "Items/items_tex";
        // the animal's own flesh; chunks and organs are the shared chunk model, mapped for the shared atlas
        static string Atlas(FoodData d) => d.cut == FoodData.Chunk || d.cut == FoodData.Organs || string.IsNullOrEmpty(d.Config.meatTexture) ? ItemsAtlas : d.Config.meatTexture;
        public static Material Meat(FoodData d) { var path = Atlas(d); return Make("Food meat " + path, path, true); }
        /// <summary>Fur and pelts, double sided: a half-peeled hide shows its inside.</summary>
        public static Material Fur(string texture) { var m = Make("Food fur " + texture, texture, false); m.SetFloat("_Cull", 0); return m; }

        /// <summary>
        /// Writes one region's cooking into the vertices [from, from+count) of a colour array. Each vertex takes the sides
        /// its normal faces, so a browned side fades into a raw one.
        /// </summary>
        public static void Paint(Color[] colours, Vector3[] normals, int i, CookState s, bool fur, bool crosswise = false)
        {
            var n = normals[i];
            float angle = Mathf.Atan2(crosswise ? n.z : -n.x, n.y) * Mathf.Rad2Deg;   // 0 back, 90 the model's -x side, 180 belly
            float brown = 0, burn = 0, total = 0;
            for (int side = 0; side < CookState.Sides; side++)
            {
                float w = Mathf.Max(0, 1 - Mathf.Abs(Mathf.DeltaAngle(angle, side * 90)) / 90); w *= w;
                brown += s.brown[side] * w; burn += s.burn[side] * w; total += w;
            }
            if (total > 0) { brown /= total; burn /= total; }
            // a little blotch per vertex so the front of cooking is uneven, as on a real roast
            float mottle = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.55f, 1) * .3f - .15f;
            brown = Mathf.Max(0, brown * (1 + mottle)); burn = Mathf.Max(0, burn * (1 + mottle));
            Color c;
            if (fur)
            {
                c = Color.Lerp(Color.white, new Color(.55f, .4f, .28f), Mathf.Clamp01(brown));
                c = Color.Lerp(c, new Color(.16f, .12f, .1f), Mathf.Clamp01(burn + Mathf.Max(0, brown - 1) * .5f)); c.a = 0;
            }
            else
            {
                c = Color.Lerp(Color.white, new Color(.78f, .66f, .56f), Mathf.Clamp01(brown - 1));     // overdone: dark
                c = Color.Lerp(c, c * new Color(.82f, .74f, .68f), Mathf.Clamp01((1 - s.moisture) * 1.4f)); // dried: dull
                c = Color.Lerp(c, new Color(.7f, .66f, .64f), Mathf.Clamp01(burn - .8f));                 // charred black
                c.a = Cooking.Look(brown, burn) / 3;
            }
            colours[i] = c;
        }

        /// <summary>
        /// A cut as one mesh centred on its middle, sized for its portion, coloured for its cooking. For the hand, icons and
        /// the world. The caller owns it. Chunks and organs share the meat chunk model.
        /// </summary>
        static PartModel CutModel(FoodData d) =>
            d.cut == FoodData.Chunk || d.cut == FoodData.Organs ? Model(d.Config.chunkModel)[0] : Part(d.Config, d.cut) ?? Joined(d.Config, d.cut);

        // a piece of several parts: their meshes together, as they sat on the carcass
        static PartModel Joined(CarcassConfig c, string piece)
        {
            string key = c.skinnedModel + "+" + piece;
            if (models.TryGetValue(key, out var list) && list[0].mesh) return list[0];
            var parts = c.Piece(piece).parts;
            var combine = new CombineInstance[parts.Length];
            for (int i = 0; i < parts.Length; i++) combine[i] = new CombineInstance { mesh = Part(c, parts[i]).mesh, transform = Matrix4x4.identity };
            var mesh = new Mesh { name = piece }; mesh.CombineMeshes(combine, true, true); mesh.RecalculateBounds();
            var made = new PartModel { name = piece, mesh = mesh, centre = mesh.bounds.center };
            models[key] = new List<PartModel> { made };
            return made;
        }

        static Vector3 CutScale(FoodData d)
        {
            float size = Mathf.Pow(d.fraction, 1 / 3f) * (d.cut == FoodData.Organs ? .55f : d.cut == FoodData.Chunk && d.Config.hauled ? .8f : d.cut == FoodData.Chunk ? .6f : 1);
            return size * (d.cut == FoodData.Organs ? new Vector3(1.5f, .8f, .8f) : Vector3.one);
        }

        static bool SpitLengthwise(FoodData d) => d.Whole || d.cut is "Loin" or "Ribs" or "Torso" or "Head" or "Breast" or "Carcass" or "HeadNeck" or "Frame";
        static readonly Quaternion AlongSpit = Quaternion.Euler(0, 90, 0);

        public static Bounds SpitBounds(FoodData d)
        {
            if (d.IsLimb) return new Bounds(Vector3.zero, CharacterPresentation.Limb(d).mesh.bounds.size);
            if (!d.Whole) return new Bounds(Vector3.zero, Vector3.Scale(CutModel(d).mesh.bounds.size, CutScale(d)));

            var c = d.Config;
            Bounds bounds = default;
            bool hasBounds = !d.skinned;
            if (hasBounds) bounds = Model(d.HideModel)[0].mesh.bounds;
            if (d.skinned || d.skin > 0)
            {
                for (int i = 0; i < c.parts.Length; i++)
                {
                    if (d.Removed(i)) continue;
                    var part = Part(c, c.parts[i].name).mesh.bounds;
                    if (hasBounds) bounds.Encapsulate(part);
                    else { bounds = part; hasBounds = true; }
                }
            }
            return bounds;
        }

        /// <summary>Pose in rotor space, relative to the start of the occupied interval on its +X axis.</summary>
        internal static float SpitMount(FoodData d, out Vector3 offset, out Quaternion rotation)
        {
            var bounds = SpitBounds(d);
            if (d.IsLimb)
            {
                float width = bounds.size.x;
                offset = Vector3.right * (width * .5f);
                rotation = Quaternion.identity;
                return width;
            }

            bool lengthwise = SpitLengthwise(d);
            rotation = lengthwise ? AlongSpit : Quaternion.identity;
            Vector3 anchor;
            if (d.Whole)
            {
                float trunkHeight = d.species == "Wolf" ? -.02f : .01f;
                anchor = new Vector3(0, trunkHeight, 0);
            }
            else
            {
                var model = CutModel(d);
                // Points measured on the imported meshes before recentering and portion scaling.
                // Mirrored legs share the same height and distance along the body.
                var through = (d.species, d.cut) switch
                {
                    ("Wolf", "Loin") => new Vector2(-.06f, 0),
                    ("Wolf", "Ribs") => new Vector2(-.09f, 0),
                    ("Wolf", "Head") => new Vector2(.07f, 0),
                    ("Rabbit", "Torso") => new Vector2(.005f, 0),
                    ("Rabbit", "Head") => new Vector2(.04f, 0),
                    ("Wolf", "HindLeg_L" or "HindLeg_R") => new Vector2(-.169f, -.37f),
                    ("Wolf", "Foreleg_L" or "Foreleg_R") => new Vector2(-.253f, .465f),
                    ("Rabbit", "HindLeg_L" or "HindLeg_R") => new Vector2(-.036f, -.13f),
                    ("Rabbit", "Foreleg_L" or "Foreleg_R") => new Vector2(-.057f, .156f),
                    (_, FoodData.Chunk or FoodData.Organs) => new Vector2(-.036f, -.13f),
                    _ => new Vector2(model.centre.y, model.centre.z)
                };
                anchor = Vector3.Scale(new Vector3(0, through.x, through.y) - model.centre, CutScale(d));
            }

            // The mounts use cardinal axes, so the mesh bounds give the exact projected endpoints.
            offset = lengthwise
                ? new Vector3(-bounds.min.z, -anchor.y, anchor.x)
                : new Vector3(-bounds.min.x, -anchor.y, -anchor.z);
            return lengthwise ? bounds.size.z : bounds.size.x;
        }

        /// <summary>Cooking on skin: singed and charred like a hide, kept opaque for the character shader.</summary>
        public static void PaintSkin(Mesh mesh, CookState state)
        {
            var colours = mesh.colors; var normals = mesh.normals;
            for (int i = 0; i < colours.Length; i++) { Paint(colours, normals, i, state, true, true); colours[i].a = 1; }
            mesh.colors = colours;
        }

        public static Mesh CutMesh(FoodData d)
        {
            if (d.IsLimb)
            {
                var whole = Object.Instantiate(CharacterPresentation.Limb(d).mesh); whole.name = d.Name;
                PaintSkin(whole, d.cooking[0]);
                return whole;
            }
            var model = CutModel(d);
            var scale = CutScale(d);
            var mesh = Object.Instantiate(model.mesh); mesh.name = d.Name;
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i] - model.centre, scale);
            mesh.vertices = v;
            PaintCut(d, mesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static void PaintCut(FoodData d, Mesh mesh)
        {
            var colours = mesh.colors; var normals = mesh.normals;
            bool crosswise = !SpitLengthwise(d);
            for (int i = 0; i < colours.Length; i++)
            {
                Paint(colours, normals, i, d.cooking[0], false, crosswise);
                if (d.cut == FoodData.Organs) colours[i] *= new Color(.8f, .55f, .62f, 1);
            }
            mesh.colors = colours;
        }

        /// <summary>One mesh for a carcass (limbs together, in the model's pose), a cut or a pelt, with its material.</summary>
        public static Mesh ItemMesh(ItemStack stack, out Material material)
        {
            var d = stack.food; var c = d.Config;
            if (stack.item == ItemId.Pelt)
            {
                material = Fur(c.peltTexture);
                var pelt = Object.Instantiate(Model(c.peltModel)[0].mesh); return pelt;
            }
            if (stack.item == ItemId.DriedMeat)
            {
                material = Fur(Atlas(d));
                var dried = CutMesh(d);
                var uv = dried.uv;
                for (int i = 0; i < uv.Length; i++) uv[i].x += .5f;
                dried.uv = uv;
                var colours = dried.colors;
                for (int i = 0; i < colours.Length; i++) colours[i] *= new Color(.76f, .6f, .49f, 0);
                dried.colors = colours;
                return dried;
            }
            if (!d.Whole) { material = Meat(d); return CutMesh(d); }
            // an uncut plucked bird still wears its plucked skin
            bool hide = !d.skinned || c.Pluckable && d.removed == 0;
            material = hide ? Fur(d.HideTexture) : Meat(d);
            var combine = new List<CombineInstance>();
            var temp = new List<Mesh>();
            for (int p = 0; p < c.parts.Length; p++)
            {
                if (d.Removed(p) || hide && combine.Count > 0) continue;
                var source = !hide ? Part(c, c.parts[p].name).mesh : Model(d.HideModel)[0].mesh;
                var copy = Object.Instantiate(source); temp.Add(copy);
                var colours = copy.colors; var normals = copy.normals;
                for (int i = 0; i < colours.Length; i++) Paint(colours, normals, i, d.cooking[p], hide);
                copy.colors = colours; combine.Add(new CombineInstance { mesh = copy, transform = Matrix4x4.identity });
            }
            var mesh = new Mesh { name = d.Name }; mesh.CombineMeshes(combine.ToArray(), true, true); mesh.RecalculateBounds();
            foreach (var m in temp) Object.Destroy(m);
            return mesh;
        }
    }

    /// <summary>The sound and smoke of meat over a fire: sizzling rises with the heat on its surface, smoke darkens as it chars.</summary>
    public sealed class CookingFx : MonoBehaviour
    {
        AudioSource sizzle; ParticleSystem smoke; static AudioClip clip; static Material puff;
        float level, dark, steam;

        public static CookingFx Add(Transform parent)
        {
            var go = new GameObject("Cooking effects"); go.transform.SetParent(parent, false);
            return go.AddComponent<CookingFx>();
        }

        /// <summary>hot: 0..1 how hard it sizzles; charring: 0..1; moist: 0..1 steam coming off.</summary>
        public void Set(float hot, float charring, float moist) { level = hot; dark = charring; steam = moist; }

        void Awake()
        {
            sizzle = gameObject.AddComponent<AudioSource>(); sizzle.clip = clip ? clip : clip = Crackle(); sizzle.loop = true; sizzle.spatialBlend = 1;
            sizzle.minDistance = 1; sizzle.maxDistance = 18; sizzle.volume = 0; sizzle.time = Random.value * sizzle.clip.length; sizzle.Play();
            var go = new GameObject("Smoke", typeof(ParticleSystem)); go.transform.SetParent(transform, false); go.transform.rotation = Quaternion.Euler(-90, 0, 0);
            smoke = go.GetComponent<ParticleSystem>(); smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = smoke.main; main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f); main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .55f);
            main.startSize = new ParticleSystem.MinMaxCurve(.08f, .22f); main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 60;
            var shape = smoke.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 12; shape.radius = .16f;
            var fade = smoke.colorOverLifetime; fade.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .2f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            var grow = smoke.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .6f, 1, 2.2f));
            var env = Object.FindObjectOfType<CampsiteEnvironment>();
            if (!puff && env && env.unlitShader)
            {
                puff = new Material(env.unlitShader) { name = "Cooking smoke", mainTexture = Resources.Load<Texture2D>("Camp/smoke"), renderQueue = 3000 };
                puff.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); puff.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                puff.SetFloat("_ZWrite", 0); puff.SetFloat("_Cull", 0);
            }
            var r = smoke.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = puff; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smoke.Play();
        }

        void Update()
        {
            float volume = level * .7f * ChannelVolume.Get(AudioChannel.Effects);
            sizzle.volume = Mathf.MoveTowards(sizzle.volume, volume, Time.deltaTime);
            sizzle.pitch = Mathf.Lerp(.85f, 1.35f, Mathf.Max(level * .6f, dark));
            var e = smoke.emission; e.rateOverTime = Mathf.Max(steam * 5, dark * 14);
            var main = smoke.main;
            main.startColor = dark > .02f ? Color.Lerp(new Color(.4f, .38f, .36f, .3f), new Color(.06f, .05f, .05f, .6f), dark) : new Color(.85f, .85f, .85f, .14f);
        }

        // Fat spitting over a steady hiss, synthesised: there is no recorded one.
        static AudioClip Crackle()
        {
            const int rate = 22050; var data = new float[rate * 3]; var rng = new System.Random(17); float pop = 0, last = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float white = (float)rng.NextDouble() * 2 - 1, hiss = white - last; last = white;
                if (rng.NextDouble() < .0016) pop = .35f + (float)rng.NextDouble() * .65f;
                pop *= .988f;
                data[i] = Mathf.Clamp(hiss * (.09f + .05f * Mathf.Sin(i * .0021f) * Mathf.Sin(i * .00057f)) + white * pop * .6f, -1, 1);
            }
            var c = AudioClip.Create("Sizzle", data.Length, 1, rate, false); c.SetData(data, 0); return c;
        }
    }
}
