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

    /// <summary>Apply the adult viewer in bind space, leaving the suspended animation running.</summary>
    public sealed class OriginalSurvivorLook : MonoBehaviour
    {
        SkinnedMeshRenderer smr;
        Texture2D source, live;
        CharacterKind kind;
        Mesh mesh;
        AdultShape shape;
        Vector3[] vertices;
        CharacterAppearance current;
        bool dressed, gameplay;
        Color32[] basePixels;
        Texture2D regions;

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
        float skinTime = 1, hairTime = 1, changed = -100;
        public float colourDuration = .25f;
        public bool Active => skinTime < 1 || hairTime < 1 || Time.unscaledTime-changed < colourDuration;
        public int Vertex(int i) => shape.Vertex(i);

        public void SetFields(Material mat)
        {
            mat.SetTexture("_Wave",wave);
            mat.SetFloat("_Motion",Mathf.Clamp01(1-(Time.unscaledTime-changed)/colourDuration));
        }

        public void Init(SkinnedMeshRenderer renderer, Material mat, Texture2D baseTexture, CharacterKind gender, bool gameplay = false)
        {
            smr = renderer; source = baseTexture; kind = gender;
            this.gameplay = gameplay;
            shape = AdultShape.Load(kind == CharacterKind.Cavewoman, smr.sharedMesh);
            mesh = Instantiate(smr.sharedMesh);
            mesh.MarkDynamic();
            vertices = mesh.vertices;
            joints = smr.bones;
            hipsRest = joints[0].localPosition;
            rest = mesh.bindposes;
            bind = mesh.bindposes;
            offsets = new Vector3[joints.Length];
            neutral = new Quaternion[joints.Length];
            for (int i=0;i<joints.Length;i++) neutral[i]=joints[i].localRotation;
            oldVertices = new Vector3[vertices.Length];
            motion = new Color[vertices.Length];
            smr.sharedMesh = mesh;
            live = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false)
                { filterMode = source.filterMode, wrapMode = TextureWrapMode.Clamp };
            mat.mainTexture = live;
            wave = new Texture2D(source.width,source.height,TextureFormat.RGBA32,false,true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            brown = HairTexture(0).GetPixels32();
            var fair = HairTexture(3).GetPixels32();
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
                basePixels = ReadPixels(source);
                regions = Regions();
                mat.SetTexture("_RegionTex",regions);
            }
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
                Destroy(readable);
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
            int w=source.width, h=source.height;
            var pixels = new Color32[w*h];
            var uv=mesh.uv;
            var weights=mesh.boneWeights;
            var triangles=mesh.triangles;
            float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
            for (int t=0; t<triangles.Length; t+=3)
            {
                int a=triangles[t], b=triangles[t+1], c=triangles[t+2];
                var lo=Vector2.Min(uv[a],Vector2.Min(uv[b],uv[c]));
                var hi=Vector2.Max(uv[a],Vector2.Max(uv[b],uv[c]));
                var u=uv[b]-uv[a]; var v=uv[c]-uv[a];
                float area=Cross(u,v);
                if (Mathf.Abs(area)<1e-10f) continue;
                for (int y=Mathf.Max(0,(int)(lo.y*h)); y<h && y<=hi.y*h; y++)
                for (int x=Mathf.Max(0,(int)(lo.x*w)); x<w && x<=hi.x*w; x++)
                {
                    var d=new Vector2((x+.5f)/w,(y+.5f)/h)-uv[a];
                    float j=Cross(d,v)/area,k=Cross(u,d)/area,i=1-j-k;
                    if (i<0 || j<0 || k<0) continue;
                    int nearest=i>=j && i>=k ? a : j>=k ? b : c;
                    pixels[y*w+x]=rig[weights[nearest].boneIndex0];
                }
            }
            var queue = new Queue<int>();
            for (int i=0;i<pixels.Length;i++) if (pixels[i].a!=0) queue.Enqueue(i);
            while (queue.Count>0)
            {
                int i=queue.Dequeue(), x=i%w, y=i/w;
                void Fill(int n)
                {
                    if (pixels[n].a!=0) return;
                    pixels[n]=pixels[i]; queue.Enqueue(n);
                }
                if (x>0) Fill(i-1);
                if (x+1<w) Fill(i+1);
                if (y>0) Fill(i-w);
                if (y+1<h) Fill(i+w);
            }
            var map = new Texture2D(w,h,TextureFormat.RGBA32,false,true)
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
            var uv=mesh.uv;
            var triangles=mesh.triangles;
            int w=live.width, h=live.height;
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
            float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
            for (int t=0;t<triangles.Length;t+=3)
            {
                int a=triangles[t],b=triangles[t+1],c=triangles[t+2];
                int ia=Vertex(a),ib=Vertex(b),ic=Vertex(c);
                bool skirt=Skirt(ia)||Skirt(ib)||Skirt(ic);
                bool torso=ia<72 && ib<72 && ic<72;
                bool dress=kind==CharacterKind.Cavewoman && torso && Mathf.Max(ia,Mathf.Max(ib,ic))<60;
                bool neckline=kind==CharacterKind.Cavewoman && torso && !dress;
                Vector2 lo=Vector2.Min(uv[a],Vector2.Min(uv[b],uv[c]));
                Vector2 hi=Vector2.Max(uv[a],Vector2.Max(uv[b],uv[c]));
                var u=uv[b]-uv[a]; var v=uv[c]-uv[a];
                float area=Cross(u,v);
                if (Mathf.Abs(area)<1e-10f) continue;
                for (int y=Mathf.Max(0,(int)(lo.y*h));y<h && y<=hi.y*h;y++)
                for (int x=Mathf.Max(0,(int)(lo.x*w));x<w && x<=hi.x*w;x++)
                {
                    var d=new Vector2((x+.5f)/w,(y+.5f)/h)-uv[a];
                    float i=Cross(d,v)/area,j=Cross(u,d)/area;
                    if (i<0 || j<0 || i+j>1) continue;
                    var q=(vertices[a]*(1-i-j)+vertices[b]*i+vertices[c]*j)/height;
                    int k=y*w+x;
                    scalp[k]=q.z>.775f && Mathf.Abs(q.x)<.095f && ia>=72 && ia<(kind==CharacterKind.Caveman ? 145 : 172);
                    if (skirt || dress) skin[k]=false;
                    else if (!neckline) skin[k]=true;
                    float address=hair[k] ? (1-q.z)*3.7f : q.z;
                    times[k]=Mathf.Clamp01(address+.09f*Mathf.Sin(8*q.x+5*q.y));
                    addressed[k]=true;
                }
            }
            // UV gutters and tiny triangles can sample texels whose centres did
            // not fall inside any triangle. Extend the nearest wave address.
            var queue = new Queue<int>();
            for (int k=0;k<addressed.Length;k++) if (addressed[k]) queue.Enqueue(k);
            while (queue.Count>0)
            {
                int k=queue.Dequeue(), x=k%w, y=k/w;
                void Fill(int n)
                {
                    if (addressed[n]) return;
                    addressed[n]=true; times[n]=times[k]; queue.Enqueue(n);
                }
                if (x>0) Fill(k-1); if (x+1<w) Fill(k+1);
                if (y>0) Fill(k-w); if (y+1<h) Fill(k+w);
            }
            for (int k=0;k<scalp.Length;k++) hair[k] &= scalp[k];
            return times;
        }

        public void Dress(CharacterAppearance look)
        {
            look = look.Valid;
            if (!dressed || look.hair != current.hair || look.skin != current.skin)
            {
                target = HairTexture(look.hair).GetPixels32();
                Color tint = SurvivorPalette.Skin[look.skin], original = SurvivorPalette.Skin[2];
                for (int i=0;i<target.Length;i++)
                {
                    if (hair[i]) continue;
                    var c=target[i]=gameplay ? basePixels[i] : brown[i];
                    if (!skin[i] || look.skin==2) continue;
                    target[i]=new Color(c.r*tint.r/(255*original.r),c.g*tint.g/(255*original.g),c.b*tint.b/(255*original.b),c.a/255f);
                }
                if (!dressed)
                {
                    pixels = (Color32[])target.Clone();
                    start = (Color32[])target.Clone();
                    Upload();
                }
                else
                {
                    bool pigment = look.skin!=current.skin, style = look.hair!=current.hair;
                    if (pigment) skinTime=0;
                    if (style) hairTime=0;
                    for (int i=0;i<pixels.Length;i++)
                        if (hair[i] ? style : pigment) start[i]=pixels[i];
                }
            }
            var prior = current;
            prior.skin = look.skin; prior.hair = look.hair;
            if (!dressed || !prior.SameAs(look))
            {
                System.Array.Copy(vertices,oldVertices,vertices.Length);
                shape.Apply(look, vertices);
                for (int i=0;i<vertices.Length;i++)
                    motion[i].r = dressed ? Mathf.Clamp01((vertices[i]-oldVertices[i]).magnitude*85) : 0;
                if (!gameplay) mesh.colors=motion;
                if (dressed) changed = Time.unscaledTime;
                for (int i=0;i<joints.Length;i++)
                {
                    var head = shape.Joint(i);
                    var delta = head-rest[i].inverse.MultiplyPoint3x4(Vector3.zero);
                    if (i==0) offsets[0]=hipsRest+joints[0].parent.InverseTransformVector(smr.transform.TransformVector(delta));
                    bind[i]=rest[i]*Matrix4x4.Translate(-delta);
                    int parent=(int)shape.bones[i*14];
                    if (parent>=0) offsets[i]=rest[parent].MultiplyVector(head-shape.Joint(parent));
                }
                mesh.bindposes=bind;
                PlaceJoints();
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
            current = look;
            dressed = true;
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
            if (!dressed || gameplay) return;
            PlaceJoints();
            if (TryGetComponent<Animation>(out var anim) && anim.isPlaying)
            {
                Relax(9,-1); Relax(29,1);
            }
            if (hairTime >= 1 && skinTime >= 1) return;
            AdvanceColour(Time.unscaledDeltaTime);
        }

        void AdvanceColour(float seconds)
        {
            float dt=seconds/Mathf.Max(.01f,colourDuration);
            hairTime=Mathf.Min(1,hairTime+dt); skinTime=Mathf.Min(1,skinTime+dt);
            for (int i=0;i<pixels.Length;i++)
            {
                if (start[i].r==target[i].r && start[i].g==target[i].g && start[i].b==target[i].b) { mask[i]=default; continue; }
                float address=arrival[i];
                float edge=(hair[i]?hairTime:skinTime)*1.4f-.2f-address;
                pixels[i]=Color32.Lerp(start[i],target[i],Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.08f,.08f,edge)));
                mask[i]=new Color(Mathf.Clamp01(1-Mathf.Abs(edge)*8),0,0,1);
            }
            wave.SetPixels32(mask); wave.Apply(false);
            Upload();
        }

        void OnDestroy()
        {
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


