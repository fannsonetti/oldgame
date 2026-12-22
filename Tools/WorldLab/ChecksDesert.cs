using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;
static class ChecksDesert
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int land=0, dry=0; var own=new int[20]; var form=new int[13]; var rock=new int[5]; var next=new int[13]; var lost=new int[13]; double t=0,m=0; int n=0,mild=0,patch=0; var steep=new int[4];
        for(int i=0;i<p.Cells;i++){ if(p.IsSea(i))continue; land++; int b=BiomeProfiles.Of(p.region[i]); double T=p.temperature[i]/255.0,M=p.moisture[i]/255.0;
            if(T>.5&&M<.28){dry++; lost[b]++;}
            if(b!=BiomeProfiles.Desert)continue; n++; own[p.region[i]]++; form[p.landform[i]]++; rock[p.rock[i]]++; t+=T;m+=M; if(T<.54)mild++; double s=p.Slope(i); steep[s<6?0:s<15?1:s<30?2:3]++;
            for(int k=0;k<9;k++){int j=p.Step(i,k%3-1,k/3-1); if(!p.IsSea(j)){int c=BiomeProfiles.Of(p.region[j]); if(c!=b)next[c]++;}} }
        string Pc(int[] a,Func<int,string> name,double of)=>string.Join(", ",a.Select((v,k)=>(v,k)).Where(q=>q.v>0).OrderByDescending(q=>q.v).Select(q=>$"{name(q.k)} {100.0*q.v/of:0}"));
        Console.WriteLine($"  desert {100.0*n/land:0.0}% of land, dry land {100.0*dry/land:0.0}%: "+Pc(lost,k=>BiomeProfiles.All[k].name,dry));
        Console.WriteLine($"  paints {Pc(own,k=>Biomes.All[k].name,n)} | mean T {t/n:0.00} M {m/n:0.00} mild {100*mild/n}% | {Pc(form,k=>((Landform)k).ToString(),n)} | {Pc(rock,k=>((Rock)k).ToString(),n)} | slope <6 <15 <30 more {Pc(steep,k=>"s"+k,n)}");
        Console.WriteLine("  borders "+Pc(next,k=>BiomeProfiles.All[k].name,next.Sum()));
        var home=p.Centre(p.start); var picker=new PlantPicker(g,home.x,home.z,65); int birch=0,all=0; var kinds=new Dictionary<string,int>(); var seen=new HashSet<int>();
        for(int i=0;i<p.Cells;i++){ if(p.IsSea(i)||p.region[i]!=Biomes.Desert)continue; var c=p.Centre(i); int cx=(int)(c.x/64),cz=(int)(c.z/64); if(!seen.Add(cz*100000+cx))continue; var rocks=new List<OutcropRock>(); picker.Outcrops(cx,cz,rocks); var f=new List<Picked>(); var L=picker.Land(cx,cz); picker.Chunk(cx,cz,L,default,rocks,f);
            foreach(var q in f){ if(q.kind!=PlantKind.Broadleaf||q.variant>=8)continue; var s=L[Math.Min(15,(int)(q.v*16))*16+Math.Min(15,(int)(q.u*16))]; string k=$"{BiomeProfiles.All[s.biome].name}/{Biomes.All[s.second].name} M{s.moisture:0.0}"; kinds[k]=kinds.TryGetValue(k,out int z)?z+1:1; birch++; } }
        Console.WriteLine($"  {seen.Count} sand chunks, {birch} oaks/birches/willows: "+string.Join(", ",kinds.OrderByDescending(k=>k.Value).Take(8).Select(k=>k.Key+" "+k.Value)));
    }
}
