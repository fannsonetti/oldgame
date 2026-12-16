using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed partial class CharacterPresentation
    {
        readonly List<GameObject> contactMarks = new List<GameObject>();
        Material bruiseMaterial, cutMaterial;
        public void MarkContact(BodyPart part, Vector3 worldPoint, ItemId weapon, float damage, bool piercing=false)
        {
            if (!body || !health.hasStateAuthority) return;
            var baked = Posed(intact); var vertices = baked.vertices; var triangles = intact.triangles;
            int best = -1; float distance = float.MaxValue; Vector3 bary = Vector3.one / 3;
            var point = body.transform.InverseTransformPoint(worldPoint);
            for (int t = 0; t < trianglePart.Length; t++)
            {
                if (trianglePart[t] != (int)part) continue;
                Vector3 a = vertices[triangles[t*3]], b = vertices[triangles[t*3+1]], c = vertices[triangles[t*3+2]];
                Vector3 weights = ContactBarycentric(point, a, b, c);
                float d = (a * weights.x + b * weights.y + c * weights.z - point).sqrMagnitude;
                if (d < distance) { distance = d; best = t; bary = weights; }
            }
            Destroy(baked);
            byte kind = piercing || weapon == ItemId.Spear || weapon == ItemId.Harpoon || weapon == ItemId.Arrow || weapon == ItemId.AntlerPick ? (byte)2 : weapon == ItemId.None || weapon == ItemId.Club || weapon == ItemId.StoneMaul ? (byte)0 : (byte)1;
            health.RecordContact(best, bary, kind, damage);
        }

        static Vector3 ContactBarycentric(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 v = b-a, w = c-a, r = p-a;
            float vv=Vector3.Dot(v,v), ww=Vector3.Dot(w,w), vw=Vector3.Dot(v,w), rv=Vector3.Dot(r,v), rw=Vector3.Dot(r,w);
            float denominator=vv*ww-vw*vw;
            if (Mathf.Abs(denominator)<1e-12f) return Vector3.one/3;
            float y=(ww*rv-vw*rw)/denominator, z=(vv*rw-vw*rv)/denominator;
            Vector3 result=new Vector3(Mathf.Max(0,1-y-z),Mathf.Max(0,y),Mathf.Max(0,z));
            return result/Mathf.Max(1e-6f,result.x+result.y+result.z);
        }

        void ClearContactMarks()
        {
            foreach(var mark in contactMarks) if(mark) { Destroy(mark.GetComponent<MeshFilter>().sharedMesh); Destroy(mark); }
            contactMarks.Clear();
        }
        void RebuildContactMarks()
        {
            ClearContactMarks();
            if (health.Marks.Count==0 || !body) return;
            if(!bruiseMaterial)
            {
                var shader=Shader.Find("Primal/PS1 Lit");
                bruiseMaterial=new Material(shader){color=new Color(.24f,.09f,.17f)};
                cutMaterial=new Material(shader){color=new Color(.36f,.015f,.02f)};
                bruiseMaterial.SetFloat("_ActorDetail",1);cutMaterial.SetFloat("_ActorDetail",1);
                bruiseMaterial.SetFloat("_Cull",0);cutMaterial.SetFloat("_Cull",0);
            }
            var baked=Posed(intact);var vertices=baked.vertices;var triangles=intact.triangles;var weights=intact.boneWeights;
            foreach(var mark in health.Marks)
            {
                int t=mark.triangle;if(t>=trianglePart.Length || health.Severed((BodyPart)trianglePart[t]) || health.Bandaged((BodyPart)trianglePart[t]))continue; // a bandage hides the wound until it comes off
                int a=triangles[t*3],b=triangles[t*3+1],c=triangles[t*3+2];
                Vector3 p=vertices[a]*mark.barycentric.x+vertices[b]*mark.barycentric.y+vertices[c]*mark.barycentric.z;
                Vector3 normal=body.transform.TransformDirection(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a])).normalized;
                var bone=body.bones[weights[a].boneIndex0];
                var go=new GameObject("Contact wound",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(bone,false);
                go.transform.position=body.transform.TransformPoint(p)+normal*.002f;go.transform.rotation=Quaternion.LookRotation(normal);
                float size=Mathf.Lerp(.018f,.055f,mark.strength/255f), width=mark.kind==1?.007f:size;
                var mesh=new Mesh {name="Localized wound"};
                var world=new[]{new Vector3(-size,0,0),new Vector3(0,-width,0),new Vector3(size,0,0),new Vector3(0,width,0)};
                for(int i=0;i<world.Length;i++)world[i]=go.transform.InverseTransformPoint(go.transform.position+go.transform.rotation*world[i]);
                mesh.vertices=world;mesh.triangles=new[]{0,1,2,0,2,3};mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};mesh.RecalculateNormals();
                go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=mark.kind==0?bruiseMaterial:cutMaterial;
                contactMarks.Add(go);
            }
            Destroy(baked);
        }
    }
}
