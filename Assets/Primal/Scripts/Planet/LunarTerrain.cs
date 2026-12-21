using System.Collections.Generic;
using UnityEngine;

namespace Primal.Planet
{
    // Body-fixed cube faces. Both resolutions sample the same directions, including across face edges.
    sealed class LunarTerrain
    {
        const int Side = 6, Coarse = 24, Fine = 72;
        sealed class Tile
        {
            public Vector3 corner, dx, dy, middle;
            public MeshFilter filter;
            public MeshCollider collider;
            public Mesh low, high;
        }

        readonly Transform root;
        readonly Material rock;
        readonly List<Tile> tiles = new List<Tile>();
        readonly Vector4[] impacts = new Vector4[96];
        readonly float seed;
        int layer = -1;

        LunarTerrain(int identity)
        {
            var random = new System.Random(identity);
            float Unit() => (float)random.NextDouble();
            seed = Unit()*60;
            for (int i=0; i<impacts.Length; i++)
            {
                float y = 2*Unit()-1, r = Mathf.Sqrt(1-y*y), a = Unit()*2*Mathf.PI;
                impacts[i] = new Vector4(r*Mathf.Cos(a),y,r*Mathf.Sin(a),.035f+.17f*Mathf.Pow(Unit(),4));
            }

        }

        internal static Mesh Satellite(Mesh sphere, int identity)
        {
            var terrain = new LunarTerrain(identity);
            var mesh = Object.Instantiate(sphere);
            var points = mesh.vertices;
            var colours = new Color32[points.Length];
            for (int i=0; i<points.Length; i++)
            {
                points[i] *= terrain.Sample(points[i],out var tint);
                colours[i] = tint;
            }
            mesh.vertices = points;
            mesh.colors32 = colours;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public LunarTerrain(Transform parent, int identity) : this(identity)
        {
            root = new GameObject("Lunar terrain").transform;
            rock = new Material(Resources.Load<Shader>("LunarRock"));
            root.SetParent(parent,false);
            foreach (var axis in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
            {
                var u = axis.y == 0 ? Vector3.up : Vector3.right;
                var v = Vector3.Cross(axis,u);
                for (int j=0; j<Side; j++)
                for (int i=0; i<Side; i++)
                {
                    var go = new GameObject("Regolith");
                    go.transform.SetParent(root,false);
                    var t = new Tile { corner=axis-u-v+(i*u+j*v)*(2f/Side), dx=u*(2f/Side), dy=v*(2f/Side),
                        filter=go.AddComponent<MeshFilter>() };
                    t.middle = (t.corner+(t.dx+t.dy)*.5f).normalized;
                    t.filter.sharedMesh = t.low = Build(t,Coarse);
                    go.AddComponent<MeshRenderer>().sharedMaterial = rock;
                    tiles.Add(t);
                }
            }
        }

        float Noise(Vector3 p)
        {
            p += Vector3.one*seed;
            return (Mathf.PerlinNoise(p.x,p.y)+Mathf.PerlinNoise(p.y,p.z)+Mathf.PerlinNoise(p.z,p.x)-1.5f)*.66667f;
        }

        float Sample(Vector3 d, out Color colour)
        {
            float hills = Noise(d*7), grit = Noise(d*25);
            float basalt = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.05f,.105f,Noise(d*2.4f)+hills*.44f+grit*.15f));
            float ridge = Mathf.Max(0,.21f-Mathf.Abs(hills));
            float height = (ridge*.09f + grit*.022f + Noise(d*65)*.006f)*(1-.78f*basalt)-.009f*basalt;
            float value = .39f-.24f*basalt+hills*.10f+grit*.14f;
            foreach (var c in impacts)
            {
                float sq = (d.x-c.x)*(d.x-c.x)+(d.y-c.y)*(d.y-c.y)+(d.z-c.z)*(d.z-c.z);
                if (sq > 2.56f*c.w*c.w) continue;
                float r = Mathf.Sqrt(sq)/c.w;
                float bowl = Mathf.SmoothStep(1,0,Mathf.InverseLerp(.32f,1,r));
                float rim = Mathf.Max(0,1-Mathf.Abs(r-1)*3.7f);
                float peak = Mathf.Max(0,1-r*4);
                height += c.w*(.087f*rim-.134f*bowl+.056f*peak);
                value += rim*.17f-bowl*.066f+peak*.16f+Mathf.Max(0,1.6f-r)*.035f;
            }
            colour = new Color(value*1.04f,value,value*(.95f+.12f*basalt));
            return 1+height;
        }

        public float RadiusAt(Vector3 d) => Sample(d,out _);

        Mesh Build(Tile tile, int n)
        {
            int stride = n+1;
            var points = new Vector3[stride*stride];
            var colours = new Color32[points.Length];
            var indices = new int[6*n*n];
            int k=0;
            for (int j=0;j<=n;j++)
            for (int i=0;i<=n;i++)
            {
                int a = j*stride+i;
                var d = (tile.corner+(tile.dx*i+tile.dy*j)/n).normalized;
                points[a] = d*Sample(d,out var tint);
                colours[a] = tint;
                if (i==n || j==n) continue;
                indices[k++]=a; indices[k++]=a+1; indices[k++]=a+stride;
                indices[k++]=a+1; indices[k++]=a+stride+1; indices[k++]=a+stride;
            }
            // Keep boundary vertices exactly on the coarse chords, even beside a tile still loading.
            void Edge(int a,int step)
            {
                int ratio=n/Coarse;
                for (int i=0;i<n;i+=ratio)
                for (int j=1;j<ratio;j++)
                    points[a+(i+j)*step]=Vector3.Lerp(points[a+i*step],points[a+(i+ratio)*step],(float)j/ratio);
            }
            Edge(0,1); Edge(n*stride,1); Edge(0,stride); Edge(n,stride);
            var mesh = new Mesh {name="Lunar patch",vertices=points,colors32=colours,triangles=indices};
            mesh.RecalculateNormals();
            // Boundary normals use body-space derivatives so both faces shade the same chord.
            var normals=mesh.normals;
            Vector3 Point(Vector3 p) { p.Normalize(); return p*RadiusAt(p); }
            void Smooth(int index)
            {
                var p=points[index].normalized;
                var u=Vector3.Cross(p,Mathf.Abs(p.y)<.9f ? Vector3.up : Vector3.right).normalized*.006f;
                var v=Vector3.Cross(p,u);
                normals[index]=Vector3.Cross(Point(p+u)-Point(p-u),Point(p+v)-Point(p-v)).normalized;
            }
            for (int i=0;i<=n;i++)
            {
                Smooth(i); Smooth(n*stride+i); Smooth(i*stride); Smooth(i*stride+n);
            }
            mesh.normals=normals;
            return mesh;
        }

        public void Draw(Vector3 centre, Quaternion spin, float radius, int renderLayer, Vector3 sun, float eclipse)
        {
            if (layer!=renderLayer)
            {
                layer=renderLayer;
                foreach (var t in tiles) t.filter.gameObject.layer=layer;
            }
            root.SetPositionAndRotation(centre,spin);
            root.localScale = Vector3.one*radius;
            rock.SetVector("_LightDir",sun);
            rock.SetFloat("_Illumination",eclipse);
        }

        public void Stream(Vector3 observer)
        {
            Tile nearest=null;
            float best=.55f*.55f;
            foreach (var t in tiles)
            {
                float sq=(observer-t.middle).sqrMagnitude;
                if (t.high && sq>.72f*.72f)
                {
                    t.filter.sharedMesh=t.low;
                    t.collider.sharedMesh=null;
                    Object.Destroy(t.high);
                    t.high=null;
                }
                if (!t.high && sq<best) { best=sq; nearest=t; }
            }
            if (nearest==null) return;
            nearest.filter.sharedMesh=nearest.high=Build(nearest,Fine);
            if (!nearest.collider) nearest.collider=nearest.filter.gameObject.AddComponent<MeshCollider>();
            nearest.collider.sharedMesh=nearest.high;
        }

        public void Close()
        {
            foreach (var t in tiles) { Object.Destroy(t.low); if (t.high) Object.Destroy(t.high); }
            Object.Destroy(rock);
            Object.Destroy(root.gameObject);
        }
    }
}
