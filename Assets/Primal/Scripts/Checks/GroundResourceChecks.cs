#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Run in a disposable Game play session; consumes one streamed flint.</summary>
    public sealed class GroundResourceChecks : MonoBehaviour
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly List<string> results = new List<string>();
        void Check(bool ok, string label)
        {
            results.Add((ok ? "PASS " : "FAIL ") + label);
            Directory.CreateDirectory("Temp/PrimalValidation/Ground");
            File.WriteAllLines("Temp/PrimalValidation/Ground/results.txt", results);
            if (!ok) throw new InvalidOperationException(label);
        }
        IEnumerator MeasureAndTravel(DenseGrass dense)
        {
            var cam=Camera.main; var follow=cam.GetComponent<ThirdPersonCamera>();
            bool following=follow && follow.enabled; if(follow) follow.enabled=false;
            var position=cam.transform.position; var rotation=cam.transform.rotation;
            var frameTimes=new List<float>(); var timings=new List<string>();
            for(int pass=0;pass<2;pass++)
            {
                dense.enabled=pass==1;
                for(int i=0;i<30;i++) yield return null;
                frameTimes.Clear();
                for(int i=0;i<120;i++) { yield return null; frameTimes.Add(Time.unscaledDeltaTime*1000); }
                frameTimes.Sort();
                timings.Add((pass==0 ? "Short grass disabled" : "Short grass enabled")+": editor median "+frameTimes[60].ToString("F2")+" ms, p95 "+frameTimes[114].ToString("F2")+" ms");
            }
            File.WriteAllLines("Temp/PrimalValidation/Ground/performance.txt",timings);
            // Cross tile edges and both LOD bands; card anchors remain world-fixed through replanning.
            foreach(float x in new[] { 7.9f,8.1f,34.9f,35.1f,79.9f,80.1f,124.9f,125.1f,179.9f,180.1f })
            {
                var at=new Vector3(x,0,0); var terrain=Terrain.activeTerrain;
                at.y=terrain.SampleHeight(at)+terrain.transform.position.y+1.6f;
                cam.transform.position=at; cam.transform.rotation=Quaternion.Euler(12,0,0);
                yield return null; yield return null;
                Check(dense.VisibleTiles>0 && dense.DrawCalls<=6,"Grass continues across tile/LOD boundary at "+x+" m");
            }
            cam.transform.SetPositionAndRotation(position,rotation);
            if(follow) follow.enabled=following;
        }

        IEnumerator Start()
        {
            var session = FindObjectOfType<GameplaySession>();
            while (session && !session.Ready) yield return null;
            Check(session && session.Scatter, "World ready with streamed scatter");
            var field = session.ResourceNodes;
            Check(field.sources.Select(x => x.id).Distinct().Count() == field.sources.Count, "Resource IDs are unique");
            Check(field.sources.Count(x => x.item == ItemId.Stick) >= 20, "Arrival has plentiful loose sticks");
            Check(field.sources.Count(x => x.item == ItemId.Flint) >= 15, "Arrival has plentiful flint");
            Check(field.sources.Any(x => x.IsStone && x.IsPickup && x.visual), "Small rocks are pickup sources");
            foreach (var rock in field.sources.Where(x => x.item == ItemId.Stone && x.regrows))
                Check(field.sources.Any(x => x.item == ItemId.Flint && Vector3.Distance(x.position,rock.position) < rock.radius*2+2), "Flint lies beside boulder " + rock.id);
            var scatter = session.Scatter;
            var cells = (IDictionary)typeof(WorldScatter).GetField("cells",Private).GetValue(scatter);
            object pickedCell = null; ResourceField.Source pebble = null;
            foreach (DictionaryEntry entry in cells)
            {
                var cell = entry.Value;
                var sources = (List<ResourceField.Source>)cell.GetType().GetField("sources").GetValue(cell);
                pebble = sources.FirstOrDefault(x => x.item == ItemId.Flint && x.IsPickup && x.visual);
                if (pebble != null) { pickedCell = cell; break; }
            }
            Check(pebble != null, "Streamed flint available for pickup check");
            int id = pebble.id;
            ItemStack[] reward;
            Check(field.Use(pebble,pebble.position,out reward) && reward.Length == 1 && reward[0].item == ItemId.Flint && reward[0].count == 1, "Picking up flint awards one flint");
            Check(!field.sources.Contains(pebble), "Picked flint leaves interaction list");
            typeof(WorldScatter).GetMethod("Lower",Private).Invoke(scatter,new[] { pickedCell });
            typeof(WorldScatter).GetMethod("Raise",Private).Invoke(scatter,new[] { pickedCell });
            Check(field.Get(id) == null, "Picked flint stays gone after chunk unload/reload");
            var grow = typeof(WorldScatter).GetMethod("Grow",Private);
            var first = (Array)grow.Invoke(scatter,new[] { pickedCell });
            var second = (Array)grow.Invoke(scatter,new[] { pickedCell });
            Check(first.Length < 1024 && first.Length == second.Length, "Chunk resources fit reserved ID range");
            Check(first.Cast<object>().SequenceEqual(second.Cast<object>()), "Chunk generation is deterministic");
            var grass = session.environment.GrassMaterial;
            Check(grass.shader.name == "Primal/Pixel Grass" && grass.shader.isSupported, "Original pixel grass shader supported");
            Check(grass.mainTexture == session.environment.grassTex && grass.mainTexture.filterMode == FilterMode.Point, "Original point-filtered grass silhouette texture retained");
            var dense = session.Scatter.GetComponent<DenseGrass>();
            Check(dense && dense.GrassMaterial.enableInstancing, "Short grass uses GPU instancing");
            var terrainMaterial=Terrain.activeTerrain.materialTemplate;
            Check(dense.GrassMaterial.GetTexture("_Detail") == terrainMaterial.GetTexture("_Detail"), "Grass directly shares terrain pixel-detail texture");
            foreach(var property in new[] { "_DetailTile","_DetailMean","_DetailStrength","_Variation","_CellSize" })
                Check(dense.GrassMaterial.GetFloat(property) == terrainMaterial.GetFloat(property) && grass.GetFloat(property) == terrainMaterial.GetFloat(property), "Short and tall grass share terrain color parameter " + property);
            var near = dense.MeshForLod(0); var medium = dense.MeshForLod(1); var far = dense.MeshForLod(2);
            Check(near.vertexCount > medium.vertexCount && medium.vertexCount > far.vertexCount, "Three nested meshes reduce distant density");
            Check(near.vertices.All(v => v.y == 0 || v.y >= DenseGrass.MinimumHeight && v.y <= DenseGrass.MaximumHeight), "Short grass cards are 8.9 to 9.3 cm tall (40 percent larger average)");
            Check(near.vertexCount / 8 / 64f >= 200, "Near layer has at least 200 tufts per square metre");
            Check(near.vertexCount==115200, "Short-grass geometry and density remain unchanged");
            var roots = new HashSet<Vector3>(near.normals);
            Check(medium.normals.All(roots.Contains) && far.normals.All(roots.Contains), "LOD roots keep identical world anchors");
            var middleRoots = new HashSet<Vector3>(medium.normals);
            Check(far.normals.All(middleRoots.Contains), "Far LOD is a subset of medium LOD");
            for(int layer=0;layer<12;layer++) Check(dense.GrassMaterial.GetColor("_Color"+layer) == Terrain.activeTerrain.materialTemplate.GetColor("_Color"+layer), "Grass inherits terrain biome palette " + layer);
            yield return null;
            Check(dense.DrawCalls > 0 && dense.DrawCalls <= 6 && dense.VisibleTiles > 20, "Dense grass submits bounded instanced batches");
            int intermediateCards=0,tallCards=0;
            foreach(var filter in FindObjectsOfType<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();
                if(!renderer || renderer.sharedMaterial!=grass || !filter.sharedMesh) continue;
                var vertices=filter.sharedMesh.vertices;
                for(int i=0;i+5<vertices.Length;i+=6)
                {
                    float height=vertices[i+1].y-vertices[i].y;
                    if(height>=.17f*session.environment.tuftHeight && height<=.31f*session.environment.tuftHeight) intermediateCards++;
                    else if(height>=.35f*session.environment.tuftHeight) tallCards++;
                }
            }
            Check(intermediateCards>0 && tallCards>0,"Intermediate-height cards naturally mix with original tall clusters");
            Check(intermediateCards<.45f*(intermediateCards+tallCards),"Intermediate grass remains a minority of existing cluster instances");
            Check(!UnityEditor.ShaderUtil.ShaderHasError(grass.shader) && !UnityEditor.ShaderUtil.ShaderHasError(Terrain.activeTerrain.materialTemplate.shader), "Ground and grass shaders compile");
            yield return MeasureAndTravel(dense);
            Debug.Log("[Ground/resource checks] " + results.Count + " passed");
            Destroy(gameObject);
        }
    }
}
#endif
