using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>Original survivor palettes. Warm preserves the authored skin pixels.</summary>
    public static class SurvivorPalette
    {
        public static readonly string[] SkinNames = { "Light", "Sand", "Warm", "Brown", "Deep" };
        public static readonly Color32[] Skin = { new Color32(205, 166, 133, 255), new Color32(181, 137, 99, 255), new Color32(157, 108, 74, 255), new Color32(118, 77, 53, 255), new Color32(80, 52, 40, 255) };
        public static readonly string[] HairNames = { "Brown", "Black", "Chestnut", "Fair" };
        public static readonly Color32[] Hair = { new Color32(74, 49, 32, 255), new Color32(32, 25, 23, 255), new Color32(127, 66, 35, 255), new Color32(172, 140, 78, 255) };
    }

    /// <summary>
    /// Apply the adult viewer in bind space, leaving the suspended animation running.
    /// The live texture is the model's own 128x128 map with the customization head atlas (<see cref="SurvivorParts"/>) above it, twice:
    /// the second page has its strands in the beard's colour. Modelled hair and beards are skinned children of the body.
    /// A look without parts keeps the original head UVs and pixels; a look with parts (or open eyes in the menu) maps the head onto the atlas.
    /// </summary>
    public sealed class OriginalSurvivorLook : MonoBehaviour
    {
        SkinnedMeshRenderer smr;
        Texture2D source, live;
        CharacterKind kind;
        Mesh mesh;
        AdultShape shape;
        Vector3[] vertices;
        CharacterAppearance current;
        bool dressed, gameplay, open, chart;
        Color32[] basePixels;
        Texture2D regions;
        Vector2[] legacyUv, chartUv;
        int[] allTriangles, withoutShell;
        int head = -1, bodyRows, rows;
        readonly List<int> headVertices = new List<int>();

        internal static GameObject Model(CharacterKind kind) => Resources.Load<GameObject>(
            "Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male"));
        Transform[] joints;
        Matrix4x4[] rest, bind;
        Vector3[] offsets, oldVertices;
        Quaternion[] neutral;
        Vector3 hipsRest;
        Color[] motion;
        Texture2D wave;
        Color32[] pixels, start, target, mask;
        bool[] hair;
        Color32[] brown;
        float[] arrival;
        bool[] skin;
        static readonly Dictionary<CharacterKind,(float[] timing,bool[] skin,bool[] hair)> atlas = new Dictionary<CharacterKind,(float[],bool[],bool[])>();
        float colourTime = 1, changed = -100;
        // the lids: texels between the two eye states with their place between the lower (0) and upper lid (1), or -1
        const float BlinkSeconds = .6f;
        bool blinking;
        float[] lid;
        int[] headOnly;
        public float colourDuration = .25f;
        public bool Active => colourTime < 1 && !blinking || Time.unscaledTime-changed < colourDuration;
        public int Vertex(int i) => shape.Vertex(i);
        bool Female => kind == CharacterKind.Cavewoman;

        public void SetFields(Material mat)
        {
            mat.SetTexture("_Wave",wave);
            mat.SetFloat("_Motion",Mathf.Clamp01(1-(Time.unscaledTime-changed)/colourDuration));
        }

        public void Init(SkinnedMeshRenderer renderer, Material mat, Texture2D baseTexture, CharacterKind gender, bool gameplay = false)
        {
            smr = renderer; source = baseTexture; kind = gender;
            this.gameplay = gameplay; open = gameplay;
            shape = AdultShape.Load(kind == CharacterKind.Cavewoman, smr.sharedMesh);
            mesh = Instantiate(smr.sharedMesh);
            mesh.MarkDynamic();
            vertices = mesh.vertices;
            joints = smr.bones;
            head = System.Array.FindIndex(joints, b => b.name == "Head");
            hipsRest = joints[0].localPosition;
            rest = mesh.bindposes;
            bind = mesh.bindposes;
            offsets = new Vector3[joints.Length];
            neutral = new Quaternion[joints.Length];
            for (int i=0;i<joints.Length;i++) neutral[i]=joints[i].localRotation;
            oldVertices = new Vector3[vertices.Length];
            motion = new Color[vertices.Length];
            smr.sharedMesh = mesh;
            bodyRows = source.height;
            rows = source.width == SurvivorParts.Width ? bodyRows + 2 * SurvivorParts.Height : bodyRows;
            MapHead();
            live = new Texture2D(source.width, rows, TextureFormat.RGBA32, false)
                { filterMode = source.filterMode, wrapMode = TextureWrapMode.Clamp };
            mat.mainTexture = live;
            wave = new Texture2D(source.width,rows,TextureFormat.RGBA32,false,true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            brown = Extend(HairTexture(0).GetPixels32());
            var fair = Extend(HairTexture(3).GetPixels32());
            hair = new bool[brown.Length];
            mask = new Color32[brown.Length];
            for (int i=0;i<hair.Length;i++) hair[i]=!brown[i].Equals(fair[i]);
            wave.SetPixels32(mask); wave.Apply(false);
            if (!atlas.TryGetValue(kind,out var data))
            {
                skin=new bool[hair.Length];
                atlas[kind]=data=(WaveAddresses(brown),skin,hair);
            }
            arrival=data.timing; skin=data.skin; hair=data.hair;
            if (gameplay)
            {
                basePixels = Extend(ReadPixels(source));
                regions = Regions();
                mat.SetTexture("_RegionTex",regions);
            }
        }

        Color32[] Extend(Color32[] body)
        {
            var all = new Color32[source.width * rows];
            System.Array.Copy(body, all, body.Length);
            return all;
        }

        /// <summary>The original UVs squeezed into the body rows, and a second set with the head triangles on the atlas rows above.</summary>
        void MapHead()
        {
            var uv = mesh.uv;
            legacyUv = new Vector2[uv.Length];
            for (int i=0;i<uv.Length;i++) legacyUv[i] = new Vector2(uv[i].x, uv[i].y * bodyRows / rows);
            chartUv = legacyUv;
            allTriangles = mesh.triangles;
            var tris = new List<int>();
            for (int t=0;t<allTriangles.Length;t+=3)
            {
                bool shell = false;
                for (int k=0;k<3;k++) { int p = Vertex(allTriangles[t+k]); shell |= Female && p >= 145 && p < 172; } // the long hair modelled into the female body
                if (!shell) for (int k=0;k<3;k++) tris.Add(allTriangles[t+k]);
            }
            withoutShell = tris.ToArray();
            if (rows == bodyRows) return;
            var h = SurvivorParts.HeadOf(Female);
            var corners = new Dictionary<(int,int,int),int>();
            (int,int,int) Key(int a, int b, int c) { if (a>b) (a,b)=(b,a); if (b>c) (b,c)=(c,b); if (a>b) (a,b)=(b,a); return (a,b,c); }
            for (int t=0;t<h.points.Length;t+=3) corners[Key(h.points[t],h.points[t+1],h.points[t+2])] = t;
            chartUv = (Vector2[])legacyUv.Clone();
            var done = new Dictionary<int,Vector2>();
            for (int t=0;t<allTriangles.Length;t+=3)
            {
                int a=allTriangles[t], b=allTriangles[t+1], c=allTriangles[t+2];
                if (!corners.TryGetValue(Key(Vertex(a),Vertex(b),Vertex(c)), out int at)) continue;
                foreach (int v in new[]{a,b,c})
                {
                    int k = System.Array.IndexOf(h.points, Vertex(v), at, 3) - at;
                    var place = new Vector2(h.uv[(at+k)*2], (bodyRows + h.uv[(at+k)*2+1] * SurvivorParts.Height) / rows);
                    if (done.TryGetValue(v, out var was) && (was-place).sqrMagnitude > 1e-10f) Debug.LogWarning("[Primal] A survivor head vertex sits on two atlas charts; one side shows the wrong texels.");
                    done[v] = chartUv[v] = place;
                }
            }
            headVertices.AddRange(done.Keys);
            mesh.uv = legacyUv;
        }

        static Color32[] ReadPixels(Texture2D texture)
        {
            if (texture.isReadable) return texture.GetPixels32();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var readable = new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
            try
            {
                Graphics.Blit(texture,target);
                RenderTexture.active = target;
                readable.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                return readable.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (Application.isPlaying) Destroy(readable); else DestroyImmediate(readable);
            }
        }

        /// <summary>Visits each texel centre inside each triangle, for both UV sets: (texel, triangle start, weight of corner b, weight of corner c).</summary>
        void Raster(System.Action<int,int,float,float> texel, bool both = true)
        {
            int w=live.width, h=live.height;

            float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
            foreach (var uv in both && chartUv != legacyUv ? new[]{legacyUv,chartUv} : new[]{legacyUv})
            for (int t=0;t<allTriangles.Length;t+=3)
            {
                int a=allTriangles[t], b=allTriangles[t+1], c=allTriangles[t+2];
                if (uv == chartUv && !headVertices.Contains(a)) continue;
                var lo=Vector2.Min(uv[a],Vector2.Min(uv[b],uv[c]));
                var hi=Vector2.Max(uv[a],Vector2.Max(uv[b],uv[c]));
                var u=uv[b]-uv[a]; var v=uv[c]-uv[a];
                float area=Cross(u,v);
                if (Mathf.Abs(area)<1e-10f) continue;
                for (int y=Mathf.Max(0,(int)(lo.y*h)); y<h && y<=hi.y*h; y++)
                for (int x=Mathf.Max(0,(int)(lo.x*w)); x<w && x<=hi.x*w; x++)
                {
                    var d=new Vector2((x+.5f)/w,(y+.5f)/h)-uv[a];
                    float i=Cross(d,v)/area, j=Cross(u,d)/area;
                    if (i<0 || j<0 || i+j>1) continue;
                    texel(y*w+x, t, i, j);
                }
            }
        }

        // Spreads each filled texel's value into its empty neighbours, so gutters sample a sensible value.
        void Bleed(bool[] filled, System.Action<int,int> copy)
        {
            int w=live.width, h=live.height;
            var queue = new Queue<int>();
            for (int i=0;i<filled.Length;i++) if (filled[i]) queue.Enqueue(i);
            while (queue.Count>0)
            {
                int i=queue.Dequeue(), x=i%w, y=i/w;
                void Fill(int n) { if (filled[n]) return; filled[n]=true; copy(i,n); queue.Enqueue(n); }
                if (x>0) Fill(i-1); if (x+1<w) Fill(i+1);
                if (y>0) Fill(i-w); if (y+1<h) Fill(i+w);
            }
        }

        Texture2D Regions()
        {
            var rig = new Color32[joints.Length];
            for (int i=0; i<rig.Length; i++)
            {
                int region = 2, foot = 0;
                for (var b = joints[i]; b; b = b.parent)
                {
                    if (b.name == "Head") { region = 1; break; }
                    if (b.name.StartsWith("Foot.") || b.name.StartsWith("Toes.")) foot = 255;
                    if (b.name == "UpperArm.L") { region = 3; break; }
                    if (b.name == "UpperArm.R") { region = 4; break; }
                    if (b.name == "UpperLeg.L") { region = 5; break; }
                    if (b.name == "UpperLeg.R") { region = 6; break; }
                }
                rig[i] = new Color32((byte)(region*40),0,(byte)foot,255);
            }
            var pixels = new Color32[live.width*live.height];
            var filled = new bool[pixels.Length];
            var weights=mesh.boneWeights;
            Raster((k,t,j,l) =>
            {
                float i=1-j-l;
                int nearest=allTriangles[i>=j && i>=l ? t : j>=l ? t+1 : t+2];
                pixels[k]=rig[weights[nearest].boneIndex0]; filled[k]=true;
            });
            // the strands of modelled hair and beards belong to the head
            for (int y=bodyRows;y<rows;y++)
                for (int x=0;x<live.width;x++)
                {
                    int k=y*live.width+x;
                    if (!filled[k] && (y>=bodyRows+SurvivorParts.Height || x>=24 && y<bodyRows+SurvivorParts.Height-24)) { pixels[k]=rig[head]; filled[k]=true; }
                }
            Bleed(filled, (from,to) => pixels[to]=pixels[from]);
            var map = new Texture2D(live.width,live.height,TextureFormat.RGBA32,false,true)
                { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp };
            map.SetPixels32(pixels);
            map.Apply(false,true);
            return map;
        }

        // Bake propagation time in rest space so a wave crosses atlas seams and
        // remains attached to the same anatomical point as the skeleton moves.
        float[] WaveAddresses(Color32[] brown)
        {
            var times=new float[hair.Length];
            var scalp=new bool[hair.Length];
            var addressed=new bool[hair.Length];
            float height=mesh.bounds.max.z;
            int hem=kind==CharacterKind.Caveman ? 316 : 343;
            bool Skirt(int i) => i>=hem && i<hem+24;
            // Label entire UV islands on the limbs. Only the dress neckline
            // and belt share triangles with skin and need a palette decision.
            for (int i=0;i<brown.Length;i++)
            {
                Color.RGBToHSV(brown[i],out float hue,out _,out float value);
                skin[i]=hue<.081f && value>.19f;
            }
            Raster((k,t,i,j) =>
            {
                int a=allTriangles[t],b=allTriangles[t+1],c=allTriangles[t+2];
                int ia=Vertex(a),ib=Vertex(b),ic=Vertex(c);
                bool skirt=Skirt(ia)||Skirt(ib)||Skirt(ic);
                bool torso=ia<72 && ib<72 && ic<72;
                bool dress=kind==CharacterKind.Cavewoman && torso && Mathf.Max(ia,Mathf.Max(ib,ic))<60;
                bool neckline=kind==CharacterKind.Cavewoman && torso && !dress;
                var q=(vertices[a]*(1-i-j)+vertices[b]*i+vertices[c]*j)/height;
                scalp[k]=q.z>.775f && Mathf.Abs(q.x)<.095f && ia>=72 && ia<(kind==CharacterKind.Caveman ? 145 : 172);
                if (skirt || dress) skin[k]=false;
                else if (!neckline) skin[k]=true;
                float address=hair[k] ? (1-q.z)*3.7f : q.z;
                times[k]=Mathf.Clamp01(address+.09f*Mathf.Sin(8*q.x+5*q.y));
                addressed[k]=true;
            });
            // UV gutters and tiny triangles can sample texels whose centres did
            // not fall inside any triangle. Extend the nearest wave address.
            Bleed(addressed, (from,to) => times[to]=times[from]);
            for (int k=0;k<scalp.Length;k++) hair[k] &= scalp[k];
            return times;
        }

        /// <summary>Eyes open while the survivor is being customized; shut while it hangs in the lobby. Gameplay is always open.</summary>
        public void SetOpen(bool value)
        {
            if (gameplay || open == value) return;
            open = value;
            if (!dressed) return;
            var before = target; bool chartBefore = chart;
            Repaint(current); Grow(current, false);
            if (chart == chartBefore && !ReferenceEquals(before, target)) FindLids(before);
        }

        /// <summary>Only the eyes differ between the two paintings, so they move as lids instead of with the resonance wave.</summary>
        void FindLids(Color32[] before)
        {
            lid = new float[target.Length];
            int w = live.width, low = int.MaxValue, high = -1;
            int Row(int i) => (i/w - bodyRows) % SurvivorParts.Height; // the beard's page repeats the head's rows
            bool Moves(int i) => i/w >= bodyRows && (before[i].r!=target[i].r || before[i].g!=target[i].g || before[i].b!=target[i].b);
            for (int i=0;i<lid.Length;i++) if (Moves(i)) { low = Mathf.Min(low, Row(i)); high = Mathf.Max(high, Row(i)); }
            for (int i=0;i<lid.Length;i++) lid[i] = Moves(i) ? (Row(i)-low)/(float)Mathf.Max(1, high-low) : -1;
            blinking = true;
        }

        /// <summary>Ends a running colour change at once.</summary>
        public void Settle()
        {
            if (colourTime >= 1) return;
            colourTime = 1; blinking = false;
            System.Array.Copy(target, pixels, pixels.Length);
            Upload();
        }

        /// <summary>Leaves only the head and its hair to be drawn, for the creator's previews.</summary>
        public void ShowHeadOnly(bool on)
        {
            if (on && headOnly == null)
            {
                var weights = mesh.boneWeights; var tris = new List<int>();
                for (int t=0;t<withoutShell.Length;t+=3)
                    if (weights[withoutShell[t]].boneIndex0 == head && weights[withoutShell[t+1]].boneIndex0 == head && weights[withoutShell[t+2]].boneIndex0 == head)
                        for (int k=0;k<3;k++) tris.Add(withoutShell[t+k]);
                headOnly = tris.ToArray();
            }
            mesh.triangles = on ? headOnly : chart ? withoutShell : allTriangles;
        }

        // ------------------------------------------------------------------ modelled hair and beards
        sealed class Growth { public string name, category; public SurvivorParts.Shape shape; public SkinnedMeshRenderer renderer; }
        readonly Growth[] grown = { new Growth { name = "Hair", category = "hair" }, new Growth { name = "Beard", category = "beards" } };

        /// <summary>Puts the look's modelled hair and beard on the body, and moves them along when the body was <paramref name="reshaped"/>.</summary>
        void Grow(CharacterAppearance look, bool reshaped)
        {
            foreach (var g in grown)
            {
                var item = chart ? SurvivorParts.ItemOf(g.category, SurvivorParts.Resolve(look, Female, g.category)) : null;
                var part = SurvivorParts.ShapeOf(Female, item?.mesh);
                if (part == g.shape && !reshaped) continue;
                if (part != g.shape)
                {
                    Shave(g);
                    g.shape = part;
                    if (part != null) Build(g, g.category == "beards" ? bodyRows + SurvivorParts.Height : bodyRows);
                }
                if (part == null) continue;
                if (!reshaped) shape.Apply(look, vertices); // the shape is shared between survivors: put this one's back first
                var points = shape.Place(part);
                var placed = new Vector3[part.tris.Length*2];
                for (int i=0;i<placed.Length;i++) placed[i] = points[part.tris[Corner(i, part.tris.Length)]];
                var m = g.renderer.sharedMesh;
                m.vertices = placed;
                m.bindposes = bind;
                m.RecalculateNormals();
                m.RecalculateBounds();
            }
        }

        // Every face is there twice, the second time turned round: strands are seen from both sides. No corner is shared, so faces stay flat.
        static int Corner(int i, int count) { if (i < count) return i; i -= count; return i%3 == 0 ? i : i%3 == 1 ? i+1 : i-1; }

        void Build(Growth g, int page)
        {
            var part = g.shape;
            int n = part.tris.Length, first = 0;
            var influence = new BoneWeight[part.points.Length/3];
            for (int i=0;i<influence.Length;i++)
            {
                int count = (int)part.weights[first++];
                var w = new BoneWeight { boneIndex0 = (int)part.weights[first], weight0 = (float)part.weights[first+1] };
                if (count > 1) { w.boneIndex1 = (int)part.weights[first+2]; w.weight1 = (float)part.weights[first+3]; }
                if (count > 2) { w.boneIndex2 = (int)part.weights[first+4]; w.weight2 = (float)part.weights[first+5]; }
                if (count > 3) { w.boneIndex3 = (int)part.weights[first+6]; w.weight3 = (float)part.weights[first+7]; }
                influence[i] = w; first += 2*count;
            }
            var weights = new BoneWeight[2*n]; var uv = new Vector2[2*n]; var triangles = new int[2*n];
            for (int i=0;i<2*n;i++)
            {
                int c = Corner(i, n);
                weights[i] = influence[part.tris[c]]; triangles[i] = i;
                uv[i] = new Vector2(part.uv[2*c], (page + part.uv[2*c+1]*SurvivorParts.Height)/rows);
            }
            var m = new Mesh { name = part.id, vertices = new Vector3[2*n], uv = uv, boneWeights = weights, triangles = triangles };
            if (!gameplay) m.colors = new Color[2*n]; // no motion glow in the lobby; the world tints by vertex colour, where none means white
            var go = new GameObject(g.name) { layer = smr.gameObject.layer };
            go.transform.SetParent(smr.transform, false); // a child, so the body stays the character's first skinned renderer
            g.renderer = go.AddComponent<SkinnedMeshRenderer>();
            g.renderer.sharedMesh = m; g.renderer.bones = joints; g.renderer.rootBone = smr.rootBone;
            g.renderer.sharedMaterial = smr.sharedMaterial;
            g.renderer.shadowCastingMode = smr.shadowCastingMode; g.renderer.updateWhenOffscreen = true;
        }

        static void Shave(Growth g)
        {
            if (!g.renderer) return;
            var m = g.renderer.sharedMesh;
            g.renderer.gameObject.SetActive(false); // Destroy waits for the end of the frame
            if (Application.isPlaying) { Destroy(g.renderer.gameObject); Destroy(m); }
            else { DestroyImmediate(g.renderer.gameObject); DestroyImmediate(m); }
            g.renderer = null;
        }

        public void Dress(CharacterAppearance look)
        {
            look = look.Valid;
            Repaint(look);
            var prior = current;
            prior.skin = look.skin; prior.hair = look.hair; prior.parts = look.parts;
            bool reshaped = !dressed || !prior.SameAs(look);
            if (reshaped)
            {
                System.Array.Copy(vertices,oldVertices,vertices.Length);
                shape.Apply(look, vertices);
                for (int i=0;i<vertices.Length;i++)
                    motion[i].r = dressed ? Mathf.Clamp01((vertices[i]-oldVertices[i]).magnitude*85) : 0;
                if (!gameplay) mesh.colors=motion;
                if (dressed) changed = Time.unscaledTime;
                for (int i=0;i<joints.Length;i++)
                {
                    var joint = shape.Joint(i);
                    var delta = joint-rest[i].inverse.MultiplyPoint3x4(Vector3.zero);
                    if (i==0) offsets[0]=hipsRest+joints[0].parent.InverseTransformVector(smr.transform.TransformVector(delta));
                    bind[i]=rest[i]*Matrix4x4.Translate(-delta);
                    int parent=(int)shape.bones[i*14];
                    if (parent>=0) offsets[i]=rest[parent].MultiplyVector(joint-shape.Joint(parent));
                }
                mesh.bindposes=bind;
                PlaceJoints();
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            Grow(look, reshaped);
            current = look;
            dressed = true;
        }

        /// <summary>Recolours towards a look (the resonance wave carries the change) and picks the head UVs it needs.</summary>
        void Repaint(CharacterAppearance look)
        {
            var next = Paint(look);
            if (!dressed)
            {
                pixels = (Color32[])next.Clone();
                start = (Color32[])next.Clone();
                target = next;
                Upload();
            }
            else if (!Same(next, target))
            {
                System.Array.Copy(pixels, start, pixels.Length);
                target = next;
                colourTime = 0; blinking = false;
            }
            bool useChart = UsesChart(look);
            if (useChart != chart || !dressed) { chart = useChart; mesh.uv = chart ? chartUv : legacyUv; }
            var tris = chart ? withoutShell : allTriangles; // beside the atlas, long hair is a mesh of its own (Grow)
            if (mesh.GetIndexCount(0) != (uint)tris.Length) mesh.triangles = tris;
        }

        /// <summary>The head reads the customization atlas, and the body wears the same complexion.</summary>
        bool UsesChart(CharacterAppearance look) => chartUv != legacyUv && (!string.IsNullOrEmpty(look.parts) || open && !gameplay);

        static bool Same(Color32[] a, Color32[] b)
        {
            for (int i=0;i<a.Length;i++) if (a[i].r!=b[i].r || a[i].g!=b[i].g || a[i].b!=b[i].b) return false;
            return true;
        }

        Color32[] Paint(CharacterAppearance look)
        {
            var paint = new Color32[pixels?.Length ?? brown.Length];
            int w = source.width, body = w*bodyRows;
            if (string.IsNullOrEmpty(look.parts) && !UsesChart(look))
            {
                // the original survivor and its legacy pigments, pixel for pixel
                var styled = HairTexture(look.hair).GetPixels32();
                Color tint = SurvivorPalette.Skin[look.skin], original = SurvivorPalette.Skin[2];
                for (int i=0;i<body;i++)
                {
                    if (hair[i]) { paint[i]=styled[i]; continue; }
                    var c=paint[i]=gameplay ? basePixels[i] : brown[i];
                    if (!skin[i] || look.skin==2) continue;
                    paint[i]=new Color(c.r*tint.r/(255*original.r),c.g*tint.g/(255*original.g),c.b*tint.b/(255*original.b),c.a/255f);
                }
            }
            else
            {
                Color tone = SurvivorParts.AgeSkin(SurvivorParts.Pigment(look, "skin-tone"), look.Age), baseSkin = SurvivorParts.Base(0);
                Color pigment = SurvivorParts.Pigment(look, "hair-tone"), original = SurvivorParts.Base(8); // the base the atlas hair is relative to
                for (int i=0;i<body;i++)
                {
                    Color32 c = gameplay ? basePixels[i] : brown[i];
                    if (hair[i])
                        paint[i] = SurvivorParts.HairColour(pigment, new Vector3(c.r/(255f*original.r), c.g/(255f*original.g), c.b/(255f*original.b)), i%w, i/w, look.Age, 0);
                    else paint[i] = !skin[i] ? c : new Color(c.r/255f*tone.r/baseSkin.r, c.g/255f*tone.g/baseSkin.g, c.b/255f*tone.b/baseSkin.b, 1);
                }
            }
            if (UsesChart(look)) SurvivorParts.ComposeBody(paint, w, bodyRows, look, Female, skin);
            if (rows > bodyRows)
            {
                SurvivorParts.Compose(paint, w, bodyRows, look, Female, open);
                SurvivorParts.BeardPage(paint, w, bodyRows, bodyRows + SurvivorParts.Height, look, Female);
            }
            return paint;
        }

        /// <summary>The head in world space: centre, the way the face looks, the way its crown points, and its height. False before the survivor is dressed.</summary>
        public bool Head(out Vector3 centre, out Vector3 facing, out Vector3 up, out float height)
        {
            centre = facing = up = Vector3.zero; height = 0;
            if (!dressed || head < 0 || headVertices.Count == 0) return false;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (int v in headVertices) { centre += vertices[v]; lo = Mathf.Min(lo, vertices[v].z); hi = Mathf.Max(hi, vertices[v].z); }
            centre /= headVertices.Count;
            var m = joints[head].localToWorldMatrix * bind[head];
            facing = m.MultiplyVector(Vector3.down).normalized; // the rig faces -Y
            up = m.MultiplyVector(Vector3.forward);
            height = (hi - lo) * up.magnitude;
            centre = m.MultiplyPoint3x4(centre);
            return true;
        }

        void Upload()
        {
            live.SetPixels32(pixels);
            live.Apply(false, false);
        }

        void PlaceJoints()
        {
            if (!TryGetComponent<Animation>(out var clip) || !clip.isPlaying) joints[0].localPosition=offsets[0];
            for (int i=1;i<joints.Length;i++) joints[i].localPosition=offsets[i];
        }

        // The clip rotates the common Fingers carrier about armature X. Keep
        // the palm rigid and flex each phalanx about the transverse palm axis.
        void Relax(int group, float sign)
        {
            joints[group].localRotation=neutral[group];
            Vector3 across=(shapeAxis(group+10)-shapeAxis(group+1)).normalized;
            Vector3 axis=across*sign;
            for (int f=0;f<4;f++)
                for (int k=0;k<3;k++)
                {
                    int i=group+1+f*3+k;
                    float angle=(k==0 ? 9 : k==1 ? 13 : 6)*(1+.12f*f);
                    joints[i].localRotation=neutral[i]*Quaternion.AngleAxis(angle,rest[i].MultiplyVector(axis));
                }
            Vector3 shapeAxis(int i) => bind[i].inverse.MultiplyPoint3x4(Vector3.zero);
        }

        void LateUpdate()
        {
            if (!dressed) return;
            foreach (var g in grown) if (g.renderer && g.renderer.sharedMaterial != smr.sharedMaterial) g.renderer.sharedMaterial = smr.sharedMaterial;
            if (!gameplay)
            {
                PlaceJoints();
                if (TryGetComponent<Animation>(out var anim) && anim.isPlaying)
                {
                    Relax(9,-1); Relax(29,1);
                }
            }
            if (colourTime >= 1) return;
            if (gameplay) { colourTime = 1; System.Array.Copy(target, pixels, pixels.Length); Upload(); return; }
            AdvanceColour(Time.unscaledDeltaTime);
        }

        void AdvanceColour(float seconds)
        {
            colourTime=Mathf.Min(1,colourTime+seconds/(blinking ? BlinkSeconds : Mathf.Max(.01f,colourDuration)));
            for (int i=0;i<pixels.Length;i++)
            {
                if (start[i].r==target[i].r && start[i].g==target[i].g && start[i].b==target[i].b) { mask[i]=default; continue; }
                if (blinking && lid[i] >= 0)
                {
                    // the upper lid travels: opening starts at the lower one, closing at the upper
                    float late=.4f*(open ? lid[i] : 1-lid[i]);
                    pixels[i]=Color32.Lerp(start[i],target[i],Mathf.SmoothStep(0,1,Mathf.InverseLerp(late,late+.6f,colourTime)));
                    mask[i]=default;
                    continue;
                }
                float edge=colourTime*1.4f-.2f-arrival[i];
                pixels[i]=Color32.Lerp(start[i],target[i],Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.08f,.08f,edge)));
                mask[i]=new Color(Mathf.Clamp01(1-Mathf.Abs(edge)*8),0,0,1);
            }
            if (colourTime >= 1) blinking = false;
            wave.SetPixels32(mask); wave.Apply(false);
            Upload();
        }

        void OnDestroy()
        {
            foreach (var g in grown) Shave(g);
            if (!Application.isPlaying) { DestroyImmediate(mesh); DestroyImmediate(live); DestroyImmediate(wave); DestroyImmediate(regions); return; }
            if (regions) Destroy(regions);
            if (mesh) Destroy(mesh);
            if (live) Destroy(live);
            if (wave) Destroy(wave);
        }

        /// <summary>The model's own packed texture (eyes shut) with the hair and beard repainted; skin, face and clothing are the original pixels.</summary>
        Texture2D HairTexture(int hair)
        {
            var tex = Resources.Load<Texture2D>("Characters/Original/Hair/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male") + "_Hair" + (hair + 1));
            if (!tex) { Debug.LogError("[Primal] Missing survivor hair texture " + (hair + 1)); return source; }
            return tex;
        }
    }
}
