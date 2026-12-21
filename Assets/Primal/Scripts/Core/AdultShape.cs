using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    // Adult tables from Survivor_Viewer.html. Each bone stores parent, inheritance,
    // head and a row-major basis. Sparse key and weight lists start with pair counts.
    [Serializable]
    internal sealed partial class AdultShape
    {
        public double[] points, bones, weights, deltas;
        [NonSerialized] double[] controls, keys, work, inputs;
        [NonSerialized] Matrix4x4[] matrices;
        [NonSerialized] Vector3[] result;
        [NonSerialized] int[] map;
        [NonSerialized] bool female;
        [NonSerialized] float stature = 1;   // height grows the whole body, so a tall survivor keeps its proportions
        static readonly AdultShape[] cache = new AdultShape[2];

        public static AdultShape Load(bool female, Mesh source)
        {
            int index = female ? 1 : 0;
            if (cache[index] != null) return cache[index];
            var data = Resources.Load<TextAsset>(female ? "AdultFemale" : "AdultMale");
            var d = JsonUtility.FromJson<AdultShape>(data.text);
            d.female = female;
            d.matrices = new Matrix4x4[d.bones.Length / 14];
            d.controls = new double[6 * (1 + d.matrices.Length)];
            d.keys = new double[25];
            d.inputs = new double[30];
            d.work = new double[d.points.Length];
            d.result = new Vector3[d.points.Length / 3];
            // FBX splits vertices at UV and flat-normal seams and mirrors local X.
            var ids = new Dictionary<Vector3Int,int>();
            Vector3Int Id(Vector3 p) => Vector3Int.RoundToInt(p * 10000);
            for (int i = 0; i < d.result.Length; i++)
                ids.Add(Id(new Vector3(-(float)d.points[3*i], (float)d.points[3*i+1], (float)d.points[3*i+2])), i);
            var vertices = source.vertices;
            d.map = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                if (ids.TryGetValue(Id(vertices[i]), out int j)) d.map[i] = j;
                else
                {
                    // A float conversion can cross the quantization boundary.
                    int match = -1;
                    for (int k = 0; k < d.result.Length; k++)
                    {
                        var p = new Vector3(-(float)d.points[3*k], (float)d.points[3*k+1], (float)d.points[3*k+2]);
                        if ((p-vertices[i]).sqrMagnitude < 1e-10f) { match = k; break; }
                    }
                    if (match < 0) throw new InvalidOperationException("Adult viewer and survivor mesh differ");
                    d.map[i] = match;
                }
            }
            return cache[index] = d;
        }

        public int Vertex(int i) => map[i];

        // The viewer moves joint heads before it applies the final world transform.
        // These pivots must also move when Unity applies its subsequent idle pose.
        public Vector3 Joint(int i)
        {
            int b = 14*i;
            Vector3 h = matrices[i].MultiplyPoint3x4(new Vector3((float)bones[b+2],(float)bones[b+3],(float)bones[b+4]));
            return new Vector3(-h.x*stature,h.y*stature,(float)(h.z*controls[2]+controls[5]));
        }

        public void Apply(CharacterAppearance look, Vector3[] vertices)
        {
            var v = inputs;
            v[0] = look.Height; v[1] = look.Weight; v[2] = look.Muscle;
            v[3] = look.masc; v[4] = look.fem; v[5] = look.Age;
            for (int i=0; i<24; i++) v[i+6] = Math.Round(look.Fine(i), 2);
            Evaluate(v);
            for (int i=0; i<vertices.Length; i++) vertices[i] = result[map[i]];
        }

        // Same order as shape(f,v): sparse deltas, parent-aware rest transforms,
        // weighted skinning, then vertical world scale and ground compensation. Unlike the viewer, height also scales width and depth.
        public Vector3[] Evaluate(double[] v)
        {
            for (int i=0; i<controls.Length; i++) controls[i] = i%6 < 3 ? 1 : 0;
            if (female) Female(v); else Male(v);
            stature = (float)(1+(v[0]-50)*.0046); // the height term the drivers put in controls[2] and [5]
            for (int i=0; i<matrices.Length; i++)
            {
                int b=i*14, c=(i+1)*6, parent=(int)bones[b];
                var h = new Vector3((float)bones[b+2],(float)bones[b+3],(float)bones[b+4]);
                var r = Matrix4x4.identity;
                for (int j=0; j<9; j++) r[j/3,j%3]=(float)bones[b+5+j];
                var scale = new Vector3((float)controls[c],(float)controls[c+1],(float)controls[c+2]);
                var shift = new Vector3((float)controls[c+3],(float)controls[c+4],(float)controls[c+5]);
                var p = parent < 0 ? Matrix4x4.identity : matrices[parent];
                var a = r * Matrix4x4.Scale(scale) * r.transpose;
                if (bones[b+1]!=0) a=p*a;
                var t=p.MultiplyPoint3x4(h)+r.MultiplyVector(shift)-a.MultiplyVector(h);
                a.SetColumn(3,new Vector4(t.x,t.y,t.z,1));
                matrices[i]=a;
            }
            Deform(points, deltas, weights, work, result);
            return result;
        }

        /// <summary>Hair or a beard on the body as it was last evaluated: its own points with the same keys and bones.</summary>
        public Vector3[] Place(SurvivorParts.Shape part)
        {
            var placed = new Vector3[part.points.Length / 3];
            Deform(part.points, part.deltas, part.weights, new double[part.points.Length], placed);
            return placed;
        }

        void Deform(double[] points, double[] deltas, double[] weights, double[] work, Vector3[] result)
        {
            Array.Copy(points, work, points.Length);
            for (int k=0, j=0; j<deltas.Length; k++)
            {
                int count = (int)deltas[j++];
                for (int n=0; n<count; n++, j+=2) work[(int)deltas[j]] += keys[k]*deltas[j+1];
            }
            for (int i=0,j=0; i<result.Length; i++)
            {
                var p=new Vector3((float)work[3*i],(float)work[3*i+1],(float)work[3*i+2]);
                var q=Vector3.zero;
                int count=(int)weights[j++];
                for (int n=0; n<count; n++,j+=2)
                    q+=matrices[(int)weights[j]].MultiplyPoint3x4(p)*(float)weights[j+1];
                result[i]=new Vector3(-q.x*stature,q.y*stature,(float)(q.z*controls[2]+controls[5]));
            }
        }
    }
}

