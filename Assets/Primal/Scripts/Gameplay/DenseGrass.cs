using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>Instanced 8 m grass tiles. Three nested meshes share the same world-anchored cards at every LOD.</summary>
    public sealed class DenseGrass : MonoBehaviour
    {
        public const float TileSize = 8, Reach = 180;
        public const float MinimumHeight = .089f, MaximumHeight = .093f;
        const int Grid = 120, BatchSize = 1023;
        struct Tile { public Matrix4x4 matrix; public Bounds bounds; public Vector2 centre; }
        readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        readonly List<Vector2Int> stale = new List<Vector2Int>();
        readonly Mesh[] meshes = new Mesh[3];
        readonly Matrix4x4[][] batches = { new Matrix4x4[BatchSize], new Matrix4x4[BatchSize], new Matrix4x4[BatchSize] };
        readonly int[] counts = new int[3];
        readonly Plane[] planes = new Plane[6];
        Terrain terrain; Material material; Vector2Int planned = new Vector2Int(int.MinValue,int.MinValue);
        public int VisibleTiles { get; private set; }
        public int DrawCalls { get; private set; }
        public int SubmittedTufts { get; private set; }
        public Mesh MeshForLod(int lod) => meshes[lod];
        public Material GrassMaterial => material;

        public void Begin(Terrain world, CampsiteEnvironment env)
        {
            terrain = world;
            material = new Material(env.GrassMaterial) { name = "Instanced short pixel grass", enableInstancing = true };
            BindTerrain(env.GrassMaterial, world, env.grassTex);
            BindTerrain(material, world, env.grassTex);
            material.SetFloat("_TerrainConform",1);
            material.SetFloat("_Seed",env.seed);
            for(int lod=0;lod<3;lod++) meshes[lod]=BuildMesh(lod);
        }

        static void BindTerrain(Material grass, Terrain world, Texture texture)
        {
            var data=world.terrainData; var ground=world.materialTemplate; var origin=world.transform.position;
            grass.SetTexture("_MainTex",texture);
            grass.SetTexture("_Detail",ground.GetTexture("_Detail"));
            foreach(var property in new[] { "_DetailTile","_DetailMean","_DetailStrength","_Variation","_CellSize" })
                grass.SetFloat(property,ground.GetFloat(property));
            grass.SetTexture("_Heightmap",data.heightmapTexture);
            grass.SetTexture("_TerrainHolesTexture",data.holesTexture);
            grass.SetVector("_TerrainOrigin",origin);
            grass.SetVector("_TerrainSize",data.size);
            grass.SetFloat("_HeightResolution",data.heightmapResolution);
            grass.SetFloat("_SeaLevel",MapPanel.SeaLevel);
            for(int i=0;i<data.alphamapTextureCount;i++) grass.SetTexture("_Splat"+i,data.GetAlphamapTexture(i));
            for(int i=0;i<Biomes.Count;i++) grass.SetColor("_Color"+i,ground.GetColor("_Color"+i));
            Biomes.BindGrassCover(grass);
        }

        internal static Mesh BuildMesh(int lod)
        {
            var b=new MeshBuilder(); var rng=new System.Random(1997);
            for(int z=0;z<Grid;z++) for(int x=0;x<Grid;x++)
            {
                float px=(x+.1f+.8f*(float)rng.NextDouble())*TileSize/Grid;
                float pz=(z+.1f+.8f*(float)rng.NextDouble())*TileSize/Grid;
                float height=Mathf.Lerp(MinimumHeight,MaximumHeight,(float)rng.NextDouble());
                float yaw=(float)rng.NextDouble()*360, width=height*(.66f+(float)rng.NextDouble()*.03f);
                float shade=.99f+(float)rng.NextDouble()*.02f;
                int selection=rng.Next(36);
                int rank=selection==0 ? 0 : selection%9==0 ? 1 : 2;
                if(lod==1 && rank==2 || lod==2 && rank!=0) continue;
                for(int card=0;card<2;card++)
                {
                    var d=Quaternion.Euler(0,yaw+card*90,0)*Vector3.right*width;
                    var p=new Vector3(px,0,pz);
                    var anchor=new Vector3(px,rank,pz);
                    int a=b.Vert(p-d,anchor,Vector2.zero,new Color(shade,shade,shade,0));
                    int c=b.Vert(p-d+Vector3.up*height,anchor,Vector2.up,new Color(shade,shade,shade,1));
                    int e=b.Vert(p+d+Vector3.up*height,anchor,Vector2.one,new Color(shade,shade,shade,1));
                    int f=b.Vert(p+d,anchor,Vector2.right,new Color(shade,shade,shade,0));
                    b.Index(a,c,e); b.Index(a,e,f);
                }
            }
            var mesh=b.ToMesh("Short pixel grass LOD "+lod);
            // GPU heightmap conformity can move a card above/below its tile centre on slopes.
            mesh.bounds=new Bounds(new Vector3(4,0,4),new Vector3(10,64,10));
            return mesh;
        }

        void Plan(Vector3 view)
        {
            var key=new Vector2Int(Mathf.FloorToInt(view.x/TileSize),Mathf.FloorToInt(view.z/TileSize));
            if(key==planned) return;
            planned=key;
            int radius=Mathf.CeilToInt(Reach/TileSize)+1;
            stale.Clear();
            foreach(var pair in tiles) if(Mathf.Abs(pair.Key.x-key.x)>radius || Mathf.Abs(pair.Key.y-key.y)>radius) stale.Add(pair.Key);
            foreach(var old in stale) tiles.Remove(old);
            var origin=terrain.transform.position; var size=terrain.terrainData.size;
            for(int z=key.y-radius;z<=key.y+radius;z++) for(int x=key.x-radius;x<=key.x+radius;x++)
            {
                var cell=new Vector2Int(x,z); if(tiles.ContainsKey(cell)) continue;
                float wx=x*TileSize,wz=z*TileSize;
                if(wx+TileSize<origin.x || wz+TileSize<origin.z || wx>origin.x+size.x || wz>origin.z+size.z) continue;
                float centre=terrain.SampleHeight(new Vector3(wx+4,0,wz+4))+origin.y;
                float low=centre,high=centre;
                for(int i=0;i<4;i++)
                {
                    float y=terrain.SampleHeight(new Vector3(wx+(i%2)*8,0,wz+(i/2)*8))+origin.y;
                    low=Mathf.Min(low,y); high=Mathf.Max(high,y);
                }
                tiles.Add(cell,new Tile { centre=new Vector2(wx+4,wz+4),matrix=Matrix4x4.Translate(new Vector3(wx,centre,wz)),bounds=new Bounds(new Vector3(wx+4,(low+high)*.5f,wz+4),new Vector3(10,high-low+8,10)) });
            }
        }

        void LateUpdate()
        {
            if(!terrain || !material) return;
            var camera=Camera.main; if(!camera) return;
            Plan(camera.transform.position);
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            for(int i=0;i<3;i++) counts[i]=0;
            VisibleTiles=DrawCalls=SubmittedTufts=0;
            var eye=new Vector2(camera.transform.position.x,camera.transform.position.z);
            foreach(var pair in tiles)
            {
                var tile=pair.Value;
                var d=tile.centre-eye;
                float dx=Mathf.Max(0,Mathf.Abs(d.x)-4),dz=Mathf.Max(0,Mathf.Abs(d.y)-4);
                float distance=Mathf.Sqrt(dx*dx+dz*dz);
                if(distance>=Reach || !GeometryUtility.TestPlanesAABB(planes,tile.bounds)) continue;
                int lod=distance>=80 ? 2 : distance>=35 ? 1 : 0;
                batches[lod][counts[lod]++]=tile.matrix; VisibleTiles++;
                if(counts[lod]==BatchSize) Submit(lod,camera);
            }
            for(int lod=0;lod<3;lod++) Submit(lod,camera);
        }

        void Submit(int lod,Camera camera)
        {
            int count=counts[lod]; if(count==0) return;
            Graphics.DrawMeshInstanced(meshes[lod],0,material,batches[lod],count,null,ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);
            SubmittedTufts+=count*meshes[lod].vertexCount/8; DrawCalls++; counts[lod]=0;
        }

        void OnDestroy()
        {
            foreach(var mesh in meshes) if(mesh) Destroy(mesh);
            if(material) Destroy(material);
        }
    }
}
