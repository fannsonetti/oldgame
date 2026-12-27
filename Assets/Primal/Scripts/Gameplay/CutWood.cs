using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The wood inside the modelled species (TreeModelBuilder): its end grain on cut ends and its split grain on notches, split faces
    /// and deep cuts (Resources/Vegetation/Wood, from Modeling/World/Vegetation/Wood), and its own bark on felled timber.
    /// Other trees keep the generic cut wood and felled bark.
    /// </summary>
    public static class CutWood
    {
        public static readonly string[] Kinds = { "birch", "beech", "oak", "spruce", "pine" };
        /// <summary>Metres of wood one repeat of the split grain covers, across and along.</summary>
        public const float Tile = .5f;

        /// <summary>Cut faces carry the sap tint as vertex colour (TrunkShape), made for the generic wood; this undoes it so the species' pictures show as painted.</summary>
        static readonly Color Unsapped = new Color(1 / 1.25f, 1 / 1.12f, 1 / .95f, 1);
        /// <summary>A modelled trunk's own vertex shading (TreeModelBuilder, about .86), undone the same way for its notches.</summary>
        static readonly Color Unshaded = new Color(1 / .86f, 1 / .86f, 1 / .86f, 1);

        public static bool Known(string kind) => kind != null && System.Array.IndexOf(Kinds, kind) >= 0;

        /// <summary>The species whose bark this is (a modelled tree's bark is named bark_kind_01), or null.</summary>
        public static string Of(Material bark)
        {
            if (!bark) return null;
            var name = bark.name.Replace(" (Instance)", "").Replace(" notched", ""); // a notched tree draws its own copy (ResourceField.CarveShaded)
            foreach (var k in Kinds) if (name == "bark_" + k + "_01") return k;
            return null;
        }

        /// <summary>Pieces up to this thick (metres) show the 32 px end picture (kind_end_small); thicker ones the 64 px one (kind_end).
        /// The picture always covers the end (see Rings), so this keeps its pixels about the same size on thin and thick logs alike; it is
        /// the most a person can carry (TimberRules.MaxCarryThickness), so every carried log has the small one.</summary>
        public const float SmallEnd = .7f;

        /// <summary>How much tighter the rings are drawn than the end picture's own trunk: a cut end shows the middle 1 / Rings of
        /// the wide picture (<see cref="WideEnd"/>), whose rings run on past the trunk's, so the whole end is still covered.</summary>
        public const float Rings = 1.5f;
        /// <summary>How many trunk widths a wide picture covers when drawn with <see cref="Rings"/>.</summary>
        public const float WideSpan = 2 / Rings;

        static readonly Dictionary<string, Material[]> sets = new Dictionary<string, Material[]>();
        /// <summary>Split grain and end grain for a felled piece of this species <paramref name="across"/> metres thick, in the generic
        /// cut wood's shader settings; null for any other.</summary>
        public static Material[] Felled(string kind, Material like, float across)
        {
            if (!Known(kind)) return null;
            bool small = across <= SmallEnd; string key = kind + (small ? " small" : "");
            if (sets.TryGetValue(key, out var set) && set[0] && set[1]) return set;
            var side = Resources.Load<Texture2D>("Vegetation/Wood/" + kind + "_side"); var wide = WideEnd(kind, across); var end = wide ? wide : Resources.Load<Texture2D>("Vegetation/Wood/" + kind + (small ? "_end_small" : "_end"));
            if (!side || !end) return null;
            float k = wide ? 1 / WideSpan : 1; // the end's 0..1 across the trunk, onto the middle of the wide picture
            // felled surfaces run one unit of v a metre, and one unit of u per 2*pi*BarkTileRadius of girth (TrunkShape.BarkTiles)
            set = new[]
            {
                new Material(like) { name = kind + " split grain", mainTexture = side, mainTextureScale = new Vector2(2 * Mathf.PI * TrunkShape.BarkTileRadius / Tile, 1 / Tile), color = Unsapped },
                new Material(like) { name = kind + (small ? " end grain 32" : " end grain 64"), mainTexture = end, mainTextureScale = Vector2.one * k, mainTextureOffset = Vector2.one * (.5f - k / 2), color = Unsapped },
            };
            return sets[key] = set;
        }

        static readonly Dictionary<string, Material> barks = new Dictionary<string, Material>();
        /// <summary>
        /// The species' own bark for felled timber and stumps, laid as on the standing tree: the model wraps its bark once round the
        /// trunk near the ground and stretches it a set distance up, so the felled pieces repeat it every so many metres the same way.
        /// Birch and pine keep two barks on one sheet; their trunk half is cut out as Vegetation/Wood/kind_bark. Null for any other.
        /// </summary>
        public static Material FelledBark(string kind)
        {
            if (!Known(kind)) return null;
            if (barks.TryGetValue(kind, out var made) && made) return made;
            var prefab = Resources.Load<GameObject>("Vegetation/Environment/Prefabs/" + char.ToUpperInvariant(kind[0]) + kind.Substring(1) + "_01");
            var bark = prefab ? prefab.transform.Find("Tree Bark") : null; var shape = prefab ? prefab.GetComponent<TrunkShape>() : null;
            if (!bark || !shape) return null;
            var own = bark.GetComponent<Renderer>().sharedMaterial; var mesh = bark.GetComponent<MeshFilter>().sharedMesh;
            if (!Layout(shape, mesh.vertices, mesh.uv, out float across, out float perMetre)) return null;
            var half = Resources.Load<Texture2D>("Vegetation/Wood/" + kind + "_bark"); if (half) across *= 2; // the cut-out half is a whole repeat
            // felled bark runs one unit of u per 2*pi*BarkTileRadius of girth (TrunkShape.BarkTiles) and one unit of v a metre
            float metresRound = 2 * Mathf.PI * shape.Radius(1.2f) / Mathf.Max(.05f, across);
            made = new Material(own) { name = "bark_" + kind + " felled", mainTexture = half ? half : own.mainTexture,
                mainTextureScale = new Vector2(2 * Mathf.PI * TrunkShape.BarkTileRadius / metresRound, perMetre), enableInstancing = false };
            made.SetFloat("_Wind", 0);
            return barks[kind] = made;
        }

        /// <summary>How much of the bark picture goes once round a modelled trunk in its notch band, and how much goes a metre up it.</summary>
        static bool Layout(TrunkShape shape, Vector3[] verts, Vector2[] uv, out float across, out float perMetre)
        {
            var inverse = Quaternion.Inverse(shape.rot); float uLow = float.MaxValue, uHigh = float.MinValue, sy = 0, sv = 0, syy = 0, syv = 0; int n = 0;
            for (int i = 0; i < shape.trunkVerts && i < verts.Length && i < uv.Length; i++)
            {
                float y = (inverse * (verts[i] - shape.basePos)).y; if (y < TrunkShape.NotchLow || y > TrunkShape.NotchHigh) continue;
                uLow = Mathf.Min(uLow, uv[i].x); uHigh = Mathf.Max(uHigh, uv[i].x); sy += y; sv += uv[i].y; syy += y * y; syv += y * uv[i].y; n++;
            }
            across = uHigh - uLow; perMetre = n < 3 ? 0 : Mathf.Abs((n * syv - sy * sv) / Mathf.Max(1e-6f, n * syy - sy * sy));
            return n >= 3 && across > .01f && perMetre > .001f;
        }

        static readonly Dictionary<(Material, bool), Material> notches = new Dictionary<(Material, bool), Material>();
        /// <summary>
        /// What a notch in a standing tree of this species shows: the same end picture as a cut top, 32 or 64 px by how thick the trunk
        /// is (<see cref="SmallEnd"/>). ResourceField.Carve lays it on the notch straight down the trunk (TrunkShape.EndUv), so the cut
        /// faces show the rings as the top does and nothing is stretched across them.
        /// </summary>
        public static Material Notch(Material bark, Material like, float across)
        {
            string kind = Of(bark); if (kind == null) return null;
            bool small = across <= SmallEnd;
            if (notches.TryGetValue((bark, small), out var made) && made) return made;
            var end = Resources.Load<Texture2D>("Vegetation/Wood/" + kind + (small ? "_end_small" : "_end")); if (!end) return null;
            made = new Material(like) { name = kind + " notch", mainTexture = end, color = Unshaded, mainTextureScale = Vector2.one, mainTextureOffset = Vector2.zero };
            return notches[(bark, small)] = made;
        }

        /// <summary>
        /// The end picture carried on past the trunk's edge, for a notch that cuts through the root flare too: twice as wide, its middle
        /// half exactly the picture a top shows (kind_end_wide, 128 px, round the 64 px kind_end; kind_end_small_wide, 64 px, round the
        /// 32 px one), so the rings stay where they are on the trunk and run on over the roots. Laid WideSpan trunk widths across;
        /// null for any other species.
        /// </summary>
        public static Texture2D WideEnd(string kind, float across)
        {
            if (!Known(kind)) return null;
            return Resources.Load<Texture2D>("Vegetation/Wood/" + kind + (across <= SmallEnd ? "_end_small_wide" : "_end_wide"));
        }
    }
}
