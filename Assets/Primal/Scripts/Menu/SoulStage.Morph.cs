using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    public sealed partial class SoulStage
    {
        // Correspondence in viewer order, before FBX splits UV seams. The extra
        // 27 vertices are hair. Toe rings move between two blocks in the export.
        static int FemaleIndex(int v)
        {
            if (v < 145) return v;
            if (v < 356) return v+27;
            if (v < 372)
            {
                int k=(v-356)%8, side=(v-356)/8;
                if (k<4) return 958-k+side*98;
                return 379+k+side*4;
            }
            if (v<936) return v+19;
            if (v<1030) return v+23;
            return v+27;
        }

        sealed class Surface
        {
            readonly Mesh mesh;
            readonly MeshRenderer renderer;
            readonly List<Vector3> points = new List<Vector3>();
            readonly Vector3[] positions;
            readonly Color[] energy;
            readonly int[] index;
            readonly Vector3[] canonical = new Vector3[1175];
            readonly Soul body;

            public Surface(Soul s)
            {
                body=s;
                var go=new GameObject("Reshaping surface") { layer=s.root.gameObject.layer };
                go.transform.SetParent(s.root, false);
                mesh=new Mesh {name="Posed correspondence"};
                mesh.MarkDynamic();
                var original=s.skin.sharedMesh;
                positions=new Vector3[original.vertexCount];
                energy=new Color[positions.Length];
                index=new int[positions.Length];
                for (int i=0;i<index.Length;i++)
                {
                    int v=s.look.Vertex(i);
                    index[i]=s.shown==CharacterKind.Caveman ? FemaleIndex(v) : v;
                }
                mesh.vertices=positions;
                mesh.triangles=original.triangles;
                mesh.uv=original.uv;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.sharedMaterial=s.forming;
                s.skin.forceRenderingOff=true;
            }

            public void Sample()
            {
                body.skin.BakeMesh(body.pose);
                body.pose.GetVertices(points);
                var toRoot=body.root.worldToLocalMatrix*body.skin.localToWorldMatrix;
                for (int i=0;i<points.Count;i++) canonical[index[i]]=toRoot.MultiplyPoint3x4(points[i]);
                if (body.shown==CharacterKind.Caveman)
                {
                    // The long hair grows out of the back of the scalp.
                    for (int i=145;i<172;i++) canonical[i]=canonical[124+(i-145)%5];
                }
            }

            public void Draw(Surface other, float t, bool incoming)
            {
                for (int i=0;i<positions.Length;i++)
                {
                    Vector3 a=canonical[index[i]], b=other.canonical[index[i]];
                    positions[i]=Vector3.Lerp(a,b,incoming ? 1-t : t);
                    energy[i].g=Mathf.Clamp01((a-b).magnitude*6);
                }
                mesh.vertices=positions;
                mesh.colors=energy;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                body.forming.SetFloat("_Side",incoming ? 1 : -1);
                body.forming.SetFloat("_Travel",t);
            }

            public void Dispose()
            {
                renderer.enabled=false;
                body.skin.forceRenderingOff=false;
                body.forming.SetFloat("_Side",0);
                DisposeOwned(renderer.gameObject);
                DisposeOwned(mesh);
            }
        }

        void BeginChange(Soul s)
        {
            var target=new Soul { root=s.root, effect=s.effect, phase=s.phase, wantedId=s.wantedId,
                wantedLook=s.wantedLook, wanted=s.wanted };
            Spawn(target,s.wanted.Value);
            if (!target.skin) return;
            if (target.idle!=null && s.idle!=null)
            {
                target.idle.normalizedTime=s.idle.normalizedTime;
                target.skin.GetComponentInParent<Animation>().Sample();
            }
            s.next=target;
            s.surface=new Surface(s);
            target.surface=new Surface(target);
        }

        static void FinishChange(Soul s,bool commit)
        {
            var target=s.next;
            s.surface.Dispose();
            target.surface.Dispose();
            s.next=null;
            s.surface=null;
            s.reshape=0;
            if (!commit) { DropBody(target); return; }
            DropBody(s);
            s.skin=target.skin; s.pivot=target.pivot; s.pose=target.pose; s.region=target.region;
            s.bodyMat=target.bodyMat; s.forming=target.forming; s.look=target.look;
            s.idle=target.idle; s.shown=target.shown; s.shownId=target.shownId;
            s.shownLook=target.shownLook; s.yaw=target.yaw;
        }
    }
}
