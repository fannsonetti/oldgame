using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace Primal.Gameplay
{
    /// <summary>
    /// The HUD injury figure: a white, pixelated line drawing of the player's own body, seen front-on. Limbs are separated
    /// by dark lines, face and body features are drawn in grey (no skin texture), and each body part is tinted by health.
    /// Laid out like a mirror: the left arm is on the left.
    /// </summary>
    public sealed class AnatomyGraphic : HudGraphic
    {
        public Color[] colors = { Color.white, Color.white, Color.white, Color.white, Color.white, Color.white };
        const int Width = 92, Height = 184, Layer = 31; // the HUD size: one figure pixel per UI pixel
        const float ArmDrop = 30; // degrees the arms are lowered from the model's spread rest pose
        const float Seam = .22f, Ink = .15f, Line = .45f, Soft = .68f, Hair = .55f, Stubble = .78f, Cloth = .82f; // greys, 1 = bare skin
        const int AnyLeg = -2;
        public int OccupiedPixels { get; private set; }
        public override Texture mainTexture => picture ? (Texture)picture : s_WhiteTexture;

        Texture2D picture; Mesh figure; Material flat;
        readonly List<int> parts = new List<int>();
        readonly int[] owner = new int[Width * Height];     // body part under each pixel, -1 = empty
        readonly float[] tone = new float[Width * Height];  // the drawing, before health tinting
        readonly Color32[] pixels = new Color32[Width * Height];
        int shownState;
        // maps the model sheet's coordinates (metres, as authored for the Avg body) onto the figure
        float floor, scaleX, scaleY, viewSize; Vector3 viewCentre;
        static readonly Vector3 Stage = new Vector3(0, -5200, 0);

        public void DeriveSilhouette(Transform character)
        {
            var body = character.GetComponentInChildren<SkinnedMeshRenderer>(); if (!body) return;
            var presentation = character.GetComponentInChildren<CharacterPresentation>();
            // always the whole, unposed body: wounds cut the live mesh, and the figure keeps a (darkened) severed limb
            var mesh = presentation && presentation.IntactBody ? presentation.IntactBody : body.sharedMesh;
            // the face map's name ("F_face2_index") says who this is
            var map = body.sharedMaterial ? body.sharedMaterial.mainTexture : null;
            string look = map ? map.name : "";
            bool female = look.StartsWith("F_") || mesh.name.StartsWith("Female");
            int face = look.Contains("face3") ? 3 : look.Contains("face2") ? 2 : 1;
            Build(character, body, mesh, female);
            ReadParts();
            AbsorbSpecks();
            Draw(female, face, presentation ? presentation.Worn : Outfit.None);
            Paint();
            SetMaterialDirty(); SetVerticesDirty();
        }

        // front-facing copy in character space with the arms lowered
        void Build(Transform character, SkinnedMeshRenderer body, Mesh mesh, bool female)
        {
            var toCharacter = character.worldToLocalMatrix * body.transform.localToWorldMatrix;
            var baseV = mesh.vertices; var weights = mesh.boneWeights; var rig = body.bones;
            var p = new List<Vector3>(baseV.Length);
            parts.Clear();
            foreach (var v in baseV) p.Add(toCharacter.MultiplyPoint3x4(v));

            int head = System.Array.FindIndex(rig, b => b.name == "Head"), hips = System.Array.FindIndex(rig, b => b.name == "Hips");
            float top = 0, halfHead = 0; floor = float.MaxValue;
            for (int i = 0; i < p.Count; i++)
            {
                floor = Mathf.Min(floor, p[i].y);
                if (Weight(weights[i], head) > .9f) { top = Mathf.Max(top, p[i].y); halfHead = Mathf.Max(halfHead, Mathf.Abs(p[i].x)); }
            }
            scaleX = halfHead / (female ? .1165f : .1416f); scaleY = (top - floor) / (female ? 1.851f : 1.862f);

            // lower each arm about the middle of its shoulder seam, found from the skin weights
            for (int side = 0; side < 2; side++)
            {
                string suffix = side == 0 ? ".L" : ".R";
                int upper = System.Array.FindIndex(rig, b => b.name == "UpperArm" + suffix), shoulder = System.Array.FindIndex(rig, b => b.name == "Shoulder" + suffix);
                if (upper < 0) continue;
                var chain = new bool[rig.Length]; for (int i = 0; i < rig.Length; i++) chain[i] = rig[i].IsChildOf(rig[upper]);
                Vector3 pivot = Vector3.zero; int seam = 0;
                for (int i = 0; i < weights.Length; i++) if (Weight(weights[i], upper) > .2f && shoulder >= 0 && Weight(weights[i], shoulder) > .2f) { pivot += p[i]; seam++; }
                if (seam == 0) continue;
                pivot /= seam;
                for (int i = 0; i < weights.Length; i++)
                {
                    var w = weights[i];
                    float amount = (chain[w.boneIndex0] ? w.weight0 : 0) + (chain[w.boneIndex1] ? w.weight1 : 0) + (chain[w.boneIndex2] ? w.weight2 : 0) + (chain[w.boneIndex3] ? w.weight3 : 0);
                    if (amount > 0) p[i] = pivot + Quaternion.AngleAxis(-Mathf.Sign(pivot.x) * ArmDrop * amount, Vector3.forward) * (p[i] - pivot);
                }
            }
            // anything half-carried by the hips (the hide garment) is torso, so its hem becomes the line above the legs
            for (int i = 0; i < weights.Length; i++) parts.Add(Weight(weights[i], hips) >= .49f ? 1 : Classify(rig[weights[i].boneIndex0]));

            // torso and loincloth win where skin pokes through them; the camera is orthographic, so depth never changes the shape
            for (int i = 0; i < p.Count; i++) if (parts[i] == 1) p[i] += Vector3.forward * .06f;
            if (figure) Destroy(figure);
            figure = new Mesh { name = "Injury figure" };
            // every triangle gets its own corners and a single body part, coded as a pure colour (one bit per channel)
            var triangles = mesh.triangles; var corners = new List<Vector3>(triangles.Length); var codes = new List<Color>(triangles.Length);
            var order = new int[triangles.Length];
            for (int i = 0; i < triangles.Length; i++)
            {
                int first = i - i % 3, a = parts[triangles[first]], b = parts[triangles[first + 1]], c = parts[triangles[first + 2]];
                int code = (b == c ? b : a) + 1;
                corners.Add(p[triangles[i]]); codes.Add(new Color(code & 1, code >> 1 & 1, code >> 2 & 1)); order[i] = i;
            }
            figure.SetVertices(corners); figure.SetColors(codes); figure.SetTriangles(order, 0); figure.RecalculateBounds();
        }

        static float Weight(BoneWeight w, int bone) => (w.boneIndex0 == bone ? w.weight0 : 0) + (w.boneIndex1 == bone ? w.weight1 : 0) + (w.boneIndex2 == bone ? w.weight2 : 0) + (w.boneIndex3 == bone ? w.weight3 : 0);

        // renders the coded figure once and reads back which body part covers each pixel
        void ReadParts()
        {
            if (!flat) { flat = new Material(Shader.Find("Primal/PS1 Unlit")); flat.SetFloat("_Cull", 0); }
            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
            var go = new GameObject("Injury figure model", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
            go.transform.position = Stage;
            go.GetComponent<MeshFilter>().sharedMesh = figure; go.GetComponent<MeshRenderer>().sharedMaterial = flat;
            var bounds = figure.bounds;
            var eye = new GameObject("Injury figure camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = eye.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = target; cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear; cam.orthographic = true;
            cam.allowMSAA = false; // hard pixel edges
            viewCentre = bounds.center; viewSize = cam.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x * Height / Width) * 1.02f;
            cam.nearClipPlane = .1f; cam.farClipPlane = 10;
            cam.transform.SetPositionAndRotation(Stage + bounds.center + Vector3.forward * 4, Quaternion.Euler(0, 180, 0));

            var previous = RenderTexture.active;
            var copy = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            try
            {
                ItemIcons.RenderClean(cam);
                RenderTexture.active = target; copy.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                var read = copy.GetPixels32(); OccupiedPixels = 0;
                for (int i = 0; i < read.Length; i++)
                {
                    var c = read[i];
                    owner[i] = c.a > 127 ? (c.r > 127 ? 1 : 0) + (c.g > 127 ? 2 : 0) + (c.b > 127 ? 4 : 0) - 1 : -1;
                    if (owner[i] >= 0) OccupiedPixels++;
                }
            }
            finally
            {
                RenderTexture.active = previous; cam.targetTexture = null; RenderTexture.ReleaseTemporary(target);
                DestroyImmediate(eye); DestroyImmediate(go); Destroy(copy);
            }
        }

        // skin weights leave crumbs of one part inside another, which would each get their own outline
        void AbsorbSpecks()
        {
            const int Speck = 30;
            var seen = new bool[owner.Length]; var patch = new List<int>();
            for (int start = 0; start < owner.Length; start++)
            {
                int part = owner[start], neighbour = -1;
                if (part < 0 || seen[start]) continue;
                patch.Clear(); patch.Add(start); seen[start] = true;
                for (int k = 0; k < patch.Count; k++)
                {
                    int n = patch[k], i = n % Width;
                    foreach (int m in new[] { i > 0 ? n - 1 : -1, i < Width - 1 ? n + 1 : -1, n - Width, n + Width })
                    {
                        if (m < 0 || m >= owner.Length || owner[m] < 0) continue;
                        if (owner[m] != part) neighbour = owner[m];
                        else if (!seen[m]) { seen[m] = true; patch.Add(m); }
                    }
                }
                if (patch.Count < Speck && neighbour >= 0) foreach (int n in patch) owner[n] = neighbour;
            }
        }

        // The drawing itself. Coordinates are those of Modeling/Pipeline/scripts/build(_f).py and paint(_f).py.
        void Draw(bool female, int face, Outfit worn)
        {
            const float nose = 1.67f, belt = .94f;
            bool loincloth = (worn & Outfit.Loincloth) != 0, dress = (worn & Outfit.HideDress) != 0;
            float brow = female ? 1.746f : 1.754f, eyes = female ? 1.714f : 1.719f, mouth = female ? 1.638f : 1.636f;
            float beard = female || face == 3 ? 1 : face == 1 ? Hair : Stubble;

            // fills: hair, beard, hide garment
            for (int j = 0; j < Height; j++)
                for (int i = 0; i < Width; i++)
                {
                    int n = j * Width + i; tone[n] = 1;
                    float x = (.5f - (i + .5f) / Width) * 2 * viewSize * Width / Height + viewCentre.x; // the camera looks back along z
                    float z = (viewCentre.y + ((j + .5f) / Height - .5f) * 2 * viewSize - floor) / scaleY;
                    x /= scaleX; float ax = Mathf.Abs(x);
                    if (owner[n] == 0)
                    {
                        if (z > brow + .03f - .9f * ax * ax || (female ? ax > .082f && z > 1.5f : ax > .095f && z > eyes - .005f)) tone[n] = Hair;
                        else if (z > 1.55f && (z < nose - .004f || ax > .09f && z < eyes)) tone[n] = beard;
                    }
                    else if (owner[n] == 1 && (loincloth && z < belt || dress && z < 1.355f + (x + .2f) * .43f)) tone[n] = Cloth;
                }

            // face
            if (female) Stroke(0, .030f, eyes, .050f, eyes, Ink);
            else Stroke(0, .038f, eyes, .058f, eyes, Ink);
            Stroke(0, .022f, brow - .012f, female ? .060f : .078f, brow - .010f, Line);
            if (!female && face == 1) Stroke(0, .022f, brow - .002f, .070f, brow, Line); // heavy brows
            Stroke(0, .014f, eyes - .018f, .016f, nose + .012f, Soft);
            Stroke(0, .004f, nose + .002f, .014f, nose + .002f, Line);
            Stroke(0, 0, mouth, female ? .022f : .032f, mouth, Ink);
            if (face == 2) Stroke(0, .040f, eyes - .016f, .072f, nose + .004f, Line); // cheek scar
            if (face == 3) // freckles
            {
                Dot(0, .030f, nose + .024f, Line); Dot(0, .052f, nose + .015f, Line); Dot(0, .070f, nose + .028f, Line);
            }

            // body
            if (female)
            {
                if (dress) Stroke(1, -.20f, 1.355f, .19f, 1.523f, Line, false); // one-shoulder neckline
                Stroke(1, .030f, 1.262f, .060f, 1.240f, Line); Stroke(1, .060f, 1.240f, .120f, 1.258f, Line);
            }
            else
            {
                Stroke(1, .025f, 1.475f, .110f, 1.495f, Soft); // collarbones
                Stroke(1, .010f, 1.262f, .075f, 1.245f, Line); Stroke(1, .075f, 1.245f, .160f, 1.285f, Line); // pecs
                Dot(1, .105f, 1.305f, Line); // nipples
                Stroke(1, 0, 1.100f, 0, 1.225f, Soft, false);
                Stroke(1, .018f, 1.180f, .060f, 1.185f, Soft); Stroke(1, .018f, 1.125f, .058f, 1.128f, Soft);
                Dot(1, 0, 1.050f, Ink); // navel
            }
            if (loincloth) Stroke(1, 0, belt, .30f, belt, Line); // belt cord
            Stroke(AnyLeg, .105f, .475f, .165f, .465f, Soft); // knees
        }

        void Dot(int part, float x, float z, float value) => Stroke(part, x, z, x, z, value);

        // a one-pixel line, drawn only over its own body part and mirrored onto the other side unless told otherwise
        void Stroke(int part, float x0, float z0, float x1, float z1, float value, bool mirror = true)
        {
            Vector2 a = Pixel(x0, z0), b = Pixel(x1, z1);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))));
            for (int s = 0; s <= steps; s++)
            {
                var point = Vector2.Lerp(a, b, s / (float)steps);
                int i = Mathf.FloorToInt(point.x), j = Mathf.FloorToInt(point.y);
                Set(part, i, j, value);
                if (mirror) Set(part, Width - 1 - i, j, value);
            }
        }

        Vector2 Pixel(float x, float z) => new Vector2(
            (.5f - (x * scaleX - viewCentre.x) / (2 * viewSize * Width / Height)) * Width,
            ((z * scaleY + floor - viewCentre.y) / (2 * viewSize) + .5f) * Height);

        void Set(int part, int i, int j, float value)
        {
            if (i < 0 || j < 0 || i >= Width || j >= Height) return;
            int n = j * Width + i;
            if (part == AnyLeg ? owner[n] >= 4 : owner[n] == part) tone[n] = value;
        }

        // the figure is only repainted when a health colour visibly changes
        int State()
        {
            int state = 17;
            foreach (var c in colors) state = state * 31 + ((Color32)c).GetHashCode();
            return state == 0 ? 1 : state;
        }

        void LateUpdate() { if (picture && IsActive() && shownState != State()) Paint(); }

        void Paint()
        {
            shownState = State();
            for (int j = 0; j < Height; j++)
                for (int i = 0; i < Width; i++)
                {
                    int n = j * Width + i, part = owner[n];
                    if (part < 0) { pixels[n] = default; continue; }
                    // a seam wherever the pixel to the right or above belongs to another body part
                    bool seam = i + 1 < Width && owner[n + 1] >= 0 && owner[n + 1] != part || j + 1 < Height && owner[n + Width] >= 0 && owner[n + Width] != part;
                    var c = colors[part] * (seam ? Seam : tone[n]); c.a = 1;
                    pixels[n] = c;
                }
            if (!picture) picture = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { name = "Injury figure", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            picture.SetPixels32(pixels); picture.Apply(false);
        }

        internal static int Classify(Transform bone)
        {
            for(var t=bone;t;t=t.parent)
            {
                string n=t.name;
                if(n.Contains("Head")||n.Contains("Neck"))return 0;
                if(n.Contains("Arm")||n.Contains("Hand")||n.Contains("Finger")||n.Contains("Thumb"))return n.Contains(".L")?2:3;
                if(n.Contains("Leg")||n.Contains("Foot")||n.Contains("Toes"))return n.Contains(".L")?4:5;
            }
            return 1;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!picture) return;
            // the camera faces the character, so flip the picture to read as a mirror
            var r = rectTransform.rect;
            vh.AddVert(new Vector3(r.xMin, r.yMin), Color.white, new Vector2(1, 0));
            vh.AddVert(new Vector3(r.xMin, r.yMax), Color.white, new Vector2(1, 1));
            vh.AddVert(new Vector3(r.xMax, r.yMax), Color.white, new Vector2(0, 1));
            vh.AddVert(new Vector3(r.xMax, r.yMin), Color.white, new Vector2(0, 0));
            vh.AddTriangle(0, 1, 2); vh.AddTriangle(2, 3, 0);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (picture) Destroy(picture);
            if (figure) Destroy(figure);
            if (flat) Destroy(flat);
        }
    }
}
