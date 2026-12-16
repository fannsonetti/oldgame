#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace Primal.Gameplay
{
    public sealed class InjuryPlayModeChecks : MonoBehaviour
    {
        readonly List<string> passed=new List<string>();
        void Check(bool condition,string name) { if(!condition)throw new InvalidOperationException("[Injury Check] "+name);passed.Add(name); }
        IEnumerator Start()
        {
            Directory.CreateDirectory("Temp/PrimalValidation");
            File.WriteAllText("Temp/PrimalValidation/injury-results.txt","RUNNING "+DateTime.UtcNow.ToString("O"));
            var session=FindObjectOfType<GameplaySession>();Check(session&&session.Ready,"Gameplay session ready");
            for(int skin=0;skin<2;skin++)
            {
                PlayerMotor p=skin==0?session.Players[0]:session.Players.ContainsKey(1)?session.Players[1]:session.SpawnPlayer(1,CharacterKind.Cavewoman,false,true);
                yield return null;
                Check(p,"Character spawned "+skin);Check(p.gameObject.activeInHierarchy,"Character "+skin+" is active (an aborted check earlier in this Play session hid it: restart Play)");var input=p.GetComponent<LocalPlayerInput>();bool enabled=input.enabled;input.enabled=false;
                var presentation=p.GetComponentInChildren<CharacterPresentation>();Check(Vector3.Dot(presentation.transform.up,Vector3.up)>.99f,"Character rig remains upright "+skin);
                var h=p.GetComponent<AnatomicalHealth>();h.hasStateAuthority=true;var stamina=p.GetComponent<PlayerStamina>();h.ResetHealth();stamina.SetValue(100);
                string prefix=p.name+": ";
                foreach(BodyPart part in Enum.GetValues(typeof(BodyPart)))
                {
                    foreach(float value in new[]{90f,75,50,25})
                    {
                        h.ResetHealth();h.ApplyDamage(part,100-value);Check(Mathf.Abs(h.GetHealth(part)-value)<.001f,prefix+part+" health "+value);
                        foreach(BodyPart other in Enum.GetValues(typeof(BodyPart)))if(other!=part)Check(h.GetHealth(other)==100,prefix+"Isolated "+part+" / "+other);
                    }
                }
                h.ResetHealth();Check(h.Mode==LocomotionMode.Standing,prefix+"Healthy standing");
                h.ApplyDamage(BodyPart.LeftLeg,100);Check(h.Mode==LocomotionMode.Hopping&&!h.CanSprint,prefix+"Left-leg destruction hops");
                for(int i=0;i<20;i++)p.Simulate(default,1f/60);
                p.Simulate(new PlayerCommand{jump=true,sprint=true},1f/60);
                Check(!p.Sprinting&&p.VerticalSpeed<=0,prefix+"Hop blocks conventional jump and sprint");
                h.ApplyDamage(BodyPart.RightLeg,80);Check(h.Mode==LocomotionMode.Crawling,prefix+"Weak remaining leg crawls");
                h.ResetHealth();h.ApplyDamage(BodyPart.RightLeg,100);Check(h.Mode==LocomotionMode.Hopping,prefix+"Right-leg destruction hops");
                h.ApplyDamage(BodyPart.LeftLeg,100);Check(h.Mode==LocomotionMode.Crawling&&!h.IsDead,prefix+"Both legs destroyed remain alive");
                for(int i=0;i<30;i++)p.Simulate(new PlayerCommand{move=Vector2.up},1f/60);
                Check(p.GetComponent<CharacterController>().height<.7f&&p.CameraHeight<.6f,prefix+"Crawl collider and camera");
                h.ApplyDamage(BodyPart.LeftArm,100);Check(h.Mode==LocomotionMode.Crawling&&h.PhysicalEffectiveness==.5f,prefix+"One-arm crawl");
                Check(!stamina.TryPhysicalAction(BodyPart.LeftArm,1),prefix+"Destroyed arm cannot act");
                h.ApplyDamage(BodyPart.RightArm,100);Check(h.Mode==LocomotionMode.Immobilized&&!h.IsDead,prefix+"No functional limbs immobilizes alive");
                Vector3 stopped=p.transform.position;for(int i=0;i<20;i++)p.Simulate(new PlayerCommand{move=Vector2.up},1f/60);
                Check(Vector3.ProjectOnPlane(p.transform.position-stopped,Vector3.up).magnitude<.03f,prefix+"Immobilization stops movement");
                h.Heal(BodyPart.RightArm,50);Check(h.Mode==LocomotionMode.Crawling,prefix+"Arm treatment restores crawl");
                h.Heal(BodyPart.LeftLeg,50);Check(h.Mode==LocomotionMode.Hopping,prefix+"Leg treatment restores hop");
                h.Heal(BodyPart.RightLeg,50);Check(h.Mode==LocomotionMode.Standing,prefix+"Two treated legs restore standing");
                h.ResetHealth();h.ApplyDamage(BodyPart.Head,50);float mild=h.HeadImpairment;h.ApplyDamage(BodyPart.Head,25);Check(mild<.02f&&h.HeadImpairment>.25f&&h.ActionDelay>0,prefix+"Nonlinear head impairment");
                h.ResetHealth();h.ApplyDamage(BodyPart.Torso,75);Check(h.StaminaCostMultiplier>2&&h.StaminaRecoveryMultiplier<.4f,prefix+"Torso exertion and recovery penalties");
                h.ResetHealth();h.ApplyDamage(BodyPart.LeftArm,10);h.SimulateRecovery(h.recoveryRestTime+1);Check(h.GetHealth(BodyPart.LeftArm)>90,prefix+"Minor injury passively heals");
                h.ResetHealth();h.ApplyDamage(BodyPart.LeftArm,25);h.SimulateRecovery(60);Check(h.GetHealth(BodyPart.LeftArm)>75,prefix+"Serious injuries recover with rest");
                h.ResetHealth();h.ApplyDamage(BodyPart.LeftArm,10);h.Stress(BodyPart.LeftArm,1,.1f);h.SimulateRecovery(1);Check(h.GetHealth(BodyPart.LeftArm)==90,prefix+"Continued exertion interrupts recovery");
                h.ResetHealth();for(int i=0;i<300;i++){h.SimulateRecovery(.1f);h.Stress(BodyPart.LeftLeg,5,.1f);}Check(h.GetHealth(BodyPart.LeftLeg)==100,prefix+"Healthy exertion harmless");
                h.ApplyDamage(BodyPart.LeftLeg,50);h.Stress(BodyPart.LeftLeg,3,.1f);Check(h.GetHealth(BodyPart.LeftLeg)==50,prefix+"Single use does not aggravate immediately");
                for(int i=0;i<300;i++){h.SimulateRecovery(.1f);h.Stress(BodyPart.LeftLeg,3,.1f);}Check(h.GetHealth(BodyPart.LeftLeg)<50&&h.GetHealth(BodyPart.RightLeg)==100,prefix+"Sustained exertion aggravates locally");
                float stress=h.Exertion(BodyPart.LeftLeg);h.SimulateRecovery(10);Check(h.Exertion(BodyPart.LeftLeg)<stress||stress==0,prefix+"Rest dissipates exertion");
                h.ResetHealth();h.ApplyDamage(BodyPart.Head,100);Check(h.IsDead&&h.Mode==LocomotionMode.Dead,prefix+"Head death");
                h.ResetHealth();h.ApplyDamage(BodyPart.Torso,100);Check(h.IsDead,prefix+"Torso death");h.ResetHealth();
                // wounds: bleeding, bandage, severing, reset
                yield return null;
                var intact=presentation.Body.sharedMesh;int shapes=intact.blendShapeCount,whole=intact.triangles.Length;
                presentation.StabRandom(BodyPart.Torso);
                Check(h.Bleeding(BodyPart.Torso)>0&&h.GetHealth(BodyPart.Torso)==100&&!h.IsDead&&h.Stabs.Count==1,prefix+"Torso stab only bleeds");
                h.SimulateRecovery(10);float drained=h.BloodLevel;Check(drained<1&&h.GetHealth(BodyPart.Torso)==100,prefix+"Bleeding drains blood, not health");
                h.Bandage(BodyPart.Torso);h.SimulateRecovery(1);Check(h.Bleeding(BodyPart.Torso)<.001f&&h.BloodLevel>=drained&&h.BloodLevel<drained+.002f&&h.GetHealth(BodyPart.Torso)==100,prefix+"Bandage stops the drain without healing");
                yield return null;
                Check(presentation.Body.sharedMesh!=intact&&presentation.Body.sharedMesh.subMeshCount==2&&presentation.Body.sharedMesh.GetTriangles(1).Length==9,prefix+"Stab opens a flesh hole");
                var flesh=presentation.Body.sharedMesh;var normals=flesh.normals;Check(flesh.GetTriangles(1).All(i=>normals[i].sqrMagnitude>.9f),prefix+"Flesh faces are lit (mesh-scale normals)");
                // bandages: drawn from rest coordinates, soak and dirty, replicate, come off to show the wound
                Check(flesh.uv3.Length==flesh.vertexCount&&h.Bandaged(BodyPart.Torso)&&!h.CanBandage(BodyPart.Torso),prefix+"Bandaged body carries rest coordinates; old bandage must come off first");
                {var rest=new List<Vector4>();presentation.Body.sharedMesh.GetUVs(2,rest);var skinTri=presentation.Body.sharedMesh.GetTriangles(0);
                bool marked=rest.Count>0&&rest[skinTri[0]].w==2;foreach(var r in presentation.Body.GetComponentsInChildren<SkinnedMeshRenderer>())if(r!=presentation.Body&&r.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2))marked=false;
                Check(marked,prefix+"Only the body is marked for bandages (skin w=2); clothes carry no rest channel");}
                for(int i=0;i<60;i++)h.SimulateRecovery(1);float dirt=h.BandageDirt(BodyPart.Torso);
                Check(h.WoundBleeding(BodyPart.Torso)==0&&h.BandageBlood(BodyPart.Torso)>.1f&&!h.Soaked(BodyPart.Torso),prefix+"Wound clots under the bandage, which soaks up its blood");
                h.SimulateRecovery(30);Check(h.BandageDirt(BodyPart.Torso)>dirt,prefix+"Bandage keeps gathering dirt after bleeding stops");
                var wrapped=new GameObject("Bandage snapshot").AddComponent<AnatomicalHealth>();wrapped.hasStateAuthority=false;
                Check(wrapped.ApplySnapshot(h.Capture(1))&&wrapped.Bandaged(BodyPart.Torso)&&wrapped.BandageDirt(BodyPart.Torso)>0,prefix+"Bandages replicate");Destroy(wrapped.gameObject);
                int version=h.WoundVersion;h.RemoveBandage(BodyPart.Torso);Check(!h.Bandaged(BodyPart.Torso)&&h.Bleeding(BodyPart.Torso)==0&&h.WoundVersion!=version&&h.Stabs.Count==1,prefix+"Removing a bandage bares the closed wound");
                float soak=h.soakRate;h.soakRate=10;h.Cut(BodyPart.LeftArm);float stain=h.Blood(BodyPart.LeftArm);h.Bandage(BodyPart.LeftArm);Check(h.Bleeding(BodyPart.LeftArm)==0&&h.Blood(BodyPart.LeftArm)==stain,prefix+"Fresh bandage holds an open wound and leaves the wound under it as it was");
                h.SimulateRecovery(.02f);Check(h.Bleeding(BodyPart.LeftArm)>0&&h.Bleeding(BodyPart.LeftArm)<h.WoundBleeding(BodyPart.LeftArm),prefix+"A wet bandage holds less");
                h.SimulateRecovery(1);Check(h.Soaked(BodyPart.LeftArm)&&h.Bleeding(BodyPart.LeftArm)>0,prefix+"A soaked bandage stops holding");h.soakRate=soak;
                h.RemoveBandage(BodyPart.LeftArm);Check(h.Bleeding(BodyPart.LeftArm)>0&&h.Blood(BodyPart.LeftArm)>.4f,prefix+"Removing a bandage from an open wound lets it bleed again");
                h.ResetHealth();presentation.StabRandom(BodyPart.LeftLeg);for(int i=0;i<12;i++){h.Cut(BodyPart.LeftLeg,50);h.Stab(BodyPart.RightArm,-1,500);}
                Check(h.GetHealth(BodyPart.LeftLeg)>0&&h.GetHealth(BodyPart.RightArm)>0,prefix+"Cut or stabbed attached limbs are never disabled");
                h.ResetHealth();h.Sever(BodyPart.LeftArm);h.Sever(BodyPart.RightLeg);h.Heal(BodyPart.LeftArm,50);
                Check(h.GetHealth(BodyPart.LeftArm)==0&&h.GetHealth(BodyPart.RightLeg)==0&&h.Severed(BodyPart.LeftArm)&&!h.IsDead,prefix+"Severed limb reads 0 and stays 0");
                yield return null;yield return null;
                var cut=presentation.Body.sharedMesh;
                Check(presentation.SeveredPieces==2&&cut.GetTriangles(0).Length<whole&&cut.GetTriangles(1).Length>0&&cut.blendShapeCount<=shapes,prefix+"Severed limbs leave the mesh with capped stumps, carrying only the morphs in use");
                var mirrored=new GameObject("Wound snapshot").AddComponent<AnatomicalHealth>();mirrored.hasStateAuthority=false;
                Check(mirrored.ApplySnapshot(h.Capture(1))&&mirrored.Severed(BodyPart.RightLeg)&&mirrored.Bleeding(BodyPart.LeftArm)>.9f&&mirrored.WoundVersion>0,prefix+"Wounds replicate");Destroy(mirrored.gameObject);
                h.ResetHealth();presentation.StabRandom(BodyPart.Head);Check(!h.IsDead,prefix+"A stab alone does not kill: the depth reached decides");
                h.ResetHealth();h.Stab(BodyPart.Head,-1,30);h.Vital(BodyPart.Head,Zone.Face,.05f,30);Check(!h.IsDead&&h.Pierced(Zone.Face),prefix+"An arrow in the jaw breaks it without killing");
                h.ResetHealth();h.Vital(BodyPart.Head,Zone.Cranium,.05f,30);Check(h.IsDead,prefix+"A point through the skull into the brain is fatal");
                h.ResetHealth();h.Vital(BodyPart.Torso,Zone.Heart,.02f,30);Check(!h.IsDead,prefix+"A shallow chest wound stops short of the heart");
                h.Vital(BodyPart.Torso,Zone.Heart,.06f,30);Check(h.IsDead,prefix+"A point into the heart is fatal");
                h.ResetHealth();h.Stab(BodyPart.LeftLeg,-1,10);float open=h.Bleeding(BodyPart.LeftLeg);h.Embed(BodyPart.LeftLeg);
                Check(h.Embedded(BodyPart.LeftLeg)==1&&h.Bleeding(BodyPart.LeftLeg)<open*.5f,prefix+"An embedded arrow stems the bleeding");
                float before=h.GetHealth(BodyPart.LeftLeg);for(int i=0;i<20;i++)h.Stress(BodyPart.LeftLeg,4,1);
                Check(h.GetHealth(BodyPart.LeftLeg)<before,prefix+"Moving on a lodged arrow worsens the wound");
                var snapshot=new GameObject("Arrow snapshot").AddComponent<AnatomicalHealth>();snapshot.hasStateAuthority=false;
                Check(snapshot.ApplySnapshot(h.Capture(2))&&snapshot.Embedded(BodyPart.LeftLeg)==1,prefix+"Lodged arrows replicate");Destroy(snapshot.gameObject);
                var file=JsonUtility.FromJson<Survivor>(JsonUtility.ToJson(new Survivor{body=h.Capture(0)}));
                var reloaded=new GameObject("Saved body").AddComponent<AnatomicalHealth>();
                Check(reloaded.Restore(file.body)&&reloaded.Embedded(BodyPart.LeftLeg)==1&&Mathf.Abs(reloaded.GetHealth(BodyPart.LeftLeg)-h.GetHealth(BodyPart.LeftLeg))<.01f&&reloaded.WoundBleeding(BodyPart.LeftLeg)>0,prefix+"Wounds and lodged arrows survive a save and load");
                Check(!reloaded.Restore(new Survivor().body),prefix+"A save from before wounds were kept loads whole");Destroy(reloaded.gameObject);
                LastingInjuries(h,prefix);h.ResetHealth();h.Stab(BodyPart.LeftLeg,-1,10);h.Embed(BodyPart.LeftLeg);
                h.Extract(BodyPart.LeftLeg);Check(h.Embedded(BodyPart.LeftLeg)==0&&h.Bleeding(BodyPart.LeftLeg)>=open,prefix+"Drawing the arrow lets the wound bleed again");
                var pack=p.GetComponent<Inventory>();
                if(pack)
                {
                    int vest=Inventory.Carry+(int)Wear.Torso-1;var saved=pack.slots[vest];
                    pack.slots[vest]=new ItemStack{item=ItemId.HideVest,count=1};
                    var kind=BlowKind.Cut;float damage=40,depth=.03f;Anatomy.Absorb(pack,Zone.Lung,ref kind,ref damage,ref depth);
                    Check(damage<40*.7f&&depth<.03f&&pack.slots[vest].craftWear>0,prefix+"Leather takes an edge's share and wears for it");
                    kind=BlowKind.Blunt;damage=40;depth=0;Anatomy.Absorb(pack,Zone.Lung,ref kind,ref damage,ref depth);
                    Check(damage>40*.8f,prefix+"Leather does little against a club");
                    pack.slots[vest]=saved;
                    int axe=Inventory.HotbarSize;var held=pack.slots[axe];
                    pack.slots[axe]=new ItemStack{item=ItemId.HandAxe,count=1};for(int i=0;i<4;i++)Anatomy.Wear(pack,axe,StruckMaterial.Wood);int wood=pack.slots[axe].craftWear;
                    pack.slots[axe]=new ItemStack{item=ItemId.HandAxe,count=1};for(int i=0;i<4;i++)Anatomy.Wear(pack,axe,StruckMaterial.Stone);
                    Check(pack.slots[axe].Empty||pack.slots[axe].craftWear>wood*3,prefix+"Stone wears a flint axe far faster than wood");
                    pack.slots[axe]=new ItemStack{item=ItemId.HandAxe,count=1};int blows=0;while(!pack.slots[axe].Empty&&blows<500){Anatomy.Wear(pack,axe,StruckMaterial.Wood);blows++;}
                    Check(blows>30&&blows<80,prefix+"A flint hand axe lasts a limited, useful number of chops ("+blows+")");
                    Check(TimberRules.Power(ItemId.StoneAxe)>=TimberRules.Power(ItemId.StoneAxe,0)*2&&TimberRules.Power(ItemId.HandAxe,0)>TimberRules.Power(ItemId.None)&&TimberRules.Power(ItemId.StoneAxe,0)>TimberRules.Power(ItemId.None),prefix+"A keen axe cuts over twice as fast as a blunt one, which still beats fists");
                    pack.slots[axe]=new ItemStack{item=ItemId.StoneAxe,count=1};Anatomy.Wear(pack,axe,StruckMaterial.Stone);
                    Check(pack.slots[axe].craftWear==10&&pack.slots[axe].dull==12,prefix+"One blow on rock costs a stone axe ten blows on wood");
                    pack.slots[axe]=new ItemStack{item=ItemId.BoneKnife,count=1};Anatomy.Wear(pack,axe,StruckMaterial.Wood);
                    Check(pack.slots[axe].craftWear>=4,prefix+"A blade not made for felling suffers on wood");
                    pack.slots[axe]=held;pack.Touch();
                }
                h.ResetHealth();yield return null;yield return null;
                Check(presentation.Body.sharedMesh==intact&&presentation.Body.sharedMaterials.Length==1&&presentation.SeveredPieces==0&&intact.triangles.Length==whole&&h.Bleeding(BodyPart.LeftArm)==0,prefix+"Reset restores the mesh");
                var silhouette=new GameObject("Silhouette Check",typeof(RectTransform)).AddComponent<AnatomyGraphic>();silhouette.DeriveSilhouette(p.transform);Check(silhouette.OccupiedPixels>1000,prefix+"Model-derived silhouette populated");Destroy(silhouette.gameObject);
                input.enabled=enabled;
                yield return null;
            }
            var proxy=new GameObject("Snapshot Check").AddComponent<AnatomicalHealth>();proxy.hasStateAuthority=false;
            var sample=new AnatomicalHealth.Snapshot{head=80,torso=40,leftArm=0,rightArm=50,leftLeg=0,rightLeg=0,sequence=1};
            Check(proxy.ApplySnapshot(sample)&&proxy.Mode==LocomotionMode.Crawling,"Remote snapshot reconstructs locomotion");
            Check(!proxy.ApplySnapshot(sample),"Stale snapshot rejected");sample.sequence=2;sample.head=float.NaN;Check(!proxy.ApplySnapshot(sample),"Invalid snapshot rejected atomically");Check(proxy.GetHealth(BodyPart.Head)==80,"Invalid snapshot preserves health");
            proxy.ApplyDamage(BodyPart.Head,100);Check(!proxy.IsDead,"Remote damage authority guard");Destroy(proxy.gameObject);
            var camera=FindObjectOfType<ThirdPersonCamera>();var ps1=camera.GetComponent<PS1Renderer>();
            int wanted=PS1Renderer.Heights[GameSettings.Data.internalResolution];
            Check(ps1.depthDependent&&camera.GetComponent<Camera>().targetTexture.height==(wanted>0?Mathf.Min(wanted,Screen.height):Screen.height),"World renders at the Internal Resolution setting");
            Check(ps1.depthPixelationShader&&ps1.depthPixelationShader.isSupported,"Depth shader supported");
            CheckDepthPixels(ps1.depthPixelationShader);
            var anatomy=FindObjectOfType<AnatomyGraphic>();var bars=FindObjectsOfType<SurvivalGraphic>();
            Check(bars.Length==4&&bars.All(b=>b.rectTransform.sizeDelta==bars[0].rectTransform.sizeDelta),"Survival dials (food, water, warmth, wetness) identical dimensions");
            Check(bars.All(b=>Mathf.Abs(b.rectTransform.anchoredPosition.y+b.rectTransform.sizeDelta.y*.5f-anatomy.rectTransform.anchoredPosition.y-anatomy.rectTransform.sizeDelta.y*.5f)<.001f&&b.rectTransform.anchoredPosition.x>anatomy.rectTransform.anchoredPosition.x+anatomy.rectTransform.sizeDelta.x),"Dials sit beside the silhouette, vertically centred");
            session.ResetPlayer(0);
            File.WriteAllText("Temp/PrimalValidation/injury-results.txt","PASS "+passed.Count+" assertions "+DateTime.UtcNow.ToString("O")+"\n"+string.Join("\n",passed));
            Debug.Log("[Primal] Injury checks PASSED: "+passed.Count);Destroy(gameObject);
        }
        // fractures, open wounds, dirt, infection, fever, washing, replication and saving
        void LastingInjuries(AnatomicalHealth h,string prefix)
        {
            h.ResetHealth();h.recovery=h.healingScale=1;
            h.ApplyImpactDamage(BodyPart.RightArm,20);Check(h.Fracture(BodyPart.RightArm)==0,prefix+"A fist never breaks bone");
            h.ResetHealth();float speed=h.MovementMultiplier;h.ApplyImpactDamage(BodyPart.LeftLeg,45);
            Check(h.Fracture(BodyPart.LeftLeg)>.4f&&!h.Crushed(BodyPart.LeftLeg)&&!h.CanSprint&&h.MovementMultiplier<speed*.85f,prefix+"A maul breaks the leg: slower, no sprint");
            Check(h.PhysicalEffectiveness>.99f,prefix+"A broken leg leaves the arms alone");
            h.ResetHealth();h.BreakBone(BodyPart.RightArm,1);Check(h.Crushed(BodyPart.RightArm)&&h.ArmEffectiveness(BodyPart.RightArm)<.4f&&h.MovementMultiplier>.99f,prefix+"A crushed arm weakens blows and work, not walking");
            float before=h.Fracture(BodyPart.RightArm);for(int i=0;i<60;i++)h.SimulateRecovery(1);float rested=before-h.Fracture(BodyPart.RightArm);
            Check(rested>0,prefix+"Bone knits with rest");
            h.ResetHealth();h.BreakBone(BodyPart.RightArm,1);h.recovery=.2f;for(int i=0;i<60;i++)h.SimulateRecovery(1);
            Check(before-h.Fracture(BodyPart.RightArm)<rested*.5f,prefix+"Hunger, thirst or cold slow recovery");h.recovery=1;
            h.ResetHealth();h.Cut(BodyPart.LeftArm,5);Check(h.Wound(BodyPart.LeftArm)>0&&h.Wound(BodyPart.LeftArm)<.5f,prefix+"A slash is a cut");
            h.Cut(BodyPart.LeftArm,5);Check(h.Wound(BodyPart.LeftArm)>=.5f,prefix+"Cut again it is a deep wound");
            float wound=h.Wound(BodyPart.LeftArm);for(int i=0;i<30;i++)h.SimulateRecovery(1);
            Check(h.Wound(BodyPart.LeftArm)==wound&&float.IsInfinity(h.RecoveryEstimate(BodyPart.LeftArm)),prefix+"A bleeding wound does not close");
            Check(h.Contamination(BodyPart.LeftArm)>0,prefix+"An open wound gathers dirt");
            h.Bandage(BodyPart.LeftArm);for(int i=0;i<120;i++)h.SimulateRecovery(1);
            Check(h.Wound(BodyPart.LeftArm)<wound&&!float.IsInfinity(h.RecoveryEstimate(BodyPart.LeftArm)),prefix+"Bandaged, the wound clots and starts to close");
            h.RemoveBandage(BodyPart.LeftArm);h.recovery=.2f;for(int i=0;i<900;i++)h.SimulateRecovery(1);h.recovery=1; // neglected and starving: it stays open
            Check(h.Contamination(BodyPart.LeftArm)>AnatomicalHealth.InfectionStart&&h.Infection(BodyPart.LeftArm)>0,prefix+"An untreated wound festers into infection");
            float infection=h.Infection(BodyPart.LeftArm);h.Wash(BodyPart.LeftArm,.3f,1);
            Check(h.Contamination(BodyPart.LeftArm)>.4f,prefix+"Still water cannot wash a wound clean");
            h.Wash(BodyPart.LeftArm,1,1);Check(h.Contamination(BodyPart.LeftArm)==0&&h.Infection(BodyPart.LeftArm)==infection,prefix+"Running water washes it clean without curing the infection");
            h.Mend(BodyPart.LeftArm);h.Cut(BodyPart.LeftArm,5);h.Wash(BodyPart.LeftArm,.3f,1);Check(h.Contamination(BodyPart.LeftArm)>0,prefix+"Stagnant water dirties a clean wound");
            h.ResetHealth();h.BreakBone(BodyPart.LeftArm,.5f);h.Infect(BodyPart.LeftArm,.4f);
            float slowed=h.RecoveryEstimate(BodyPart.LeftArm);h.Infect(BodyPart.LeftArm,0);Check(slowed>h.RecoveryEstimate(BodyPart.LeftArm),prefix+"Infection slows healing");
            h.Infect(BodyPart.LeftArm,.95f);Check(h.Fever>.9f,prefix+"A neglected infection brings a fever");
            var survival=h.GetComponent<PlayerSurvival>();
            if(survival){float torso=h.GetHealth(BodyPart.Torso),hunger=survival.hunger,thirst=survival.thirst;var e=h.GetComponent<PlayerStamina>();survival.Simulate(1);
                Check(e.regenScale<1&&(h.damageScale<1||h.GetHealth(BodyPart.Torso)<torso),prefix+"Fever tires and wears the body down");survival.hunger=hunger;survival.thirst=thirst;}
            h.BreakBone(BodyPart.LeftLeg,.5f);
            var proxy=new GameObject("Lasting snapshot").AddComponent<AnatomicalHealth>();proxy.hasStateAuthority=false;
            Check(proxy.ApplySnapshot(h.Capture(3))&&Mathf.Abs(proxy.Infection(BodyPart.LeftArm)-h.Infection(BodyPart.LeftArm))<.01f&&Mathf.Abs(proxy.Fracture(BodyPart.LeftLeg)-.5f)<.01f,prefix+"Lasting injuries replicate");Destroy(proxy.gameObject);
            var file=JsonUtility.FromJson<Survivor>(JsonUtility.ToJson(new Survivor{body=h.Capture(0)}));var reloaded=new GameObject("Saved lasting").AddComponent<AnatomicalHealth>();
            Check(reloaded.Restore(file.body)&&reloaded.Infection(BodyPart.LeftArm)>.9f&&Mathf.Abs(reloaded.Fracture(BodyPart.LeftLeg)-.5f)<.01f,prefix+"Lasting injuries survive a save and load");Destroy(reloaded.gameObject);
            h.ResetHealth();Check(h.Fracture(BodyPart.LeftLeg)==0&&h.Infection(BodyPart.LeftArm)==0&&h.Fever==0,prefix+"Reset clears lasting injuries");
        }
        void CheckDepthPixels(Shader shader)
        {
            var source=new Texture2D(128,64,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};
            var depth=new Texture2D(128,64,TextureFormat.RGBAFloat,false,true){filterMode=FilterMode.Point};
            var result=new Texture2D(128,64,TextureFormat.RGBA32,false,true);
            var target=new RenderTexture(128,64,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var material=new Material(shader);Vector4 previous=Shader.GetGlobalVector("_ZBufferParams");var active=RenderTexture.active;
            try
            {
                for(int y=0;y<64;y++)for(int x=0;x<128;x++){source.SetPixel(x,y,x%2==0?Color.white:Color.black);depth.SetPixel(x,y,new Color(x<64?.5f:.02f,0,0,1));}
                source.Apply();depth.Apply();material.SetTexture("_CameraDepthTexture",depth);material.SetVector("_PixelSettings",new Vector4(1,8,3,20));material.SetFloat("_PixelationBlend",1);material.SetFloat("_Falloff",1);material.SetFloat("_DepthTolerance",.035f);material.SetFloat("_InjuryBlur",0);
                Shader.SetGlobalVector("_ZBufferParams",new Vector4(0,0,1,0));Graphics.Blit(source,target,material);RenderTexture.active=target;result.ReadPixels(new Rect(0,0,128,64),0,0);result.Apply();
                int nearChanges=0,farChanges=0;
                for(int x=9;x<55;x++)if(Mathf.Abs(result.GetPixel(x,32).r-result.GetPixel(x-1,32).r)>.3f)nearChanges++;
                for(int x=73;x<119;x++)if(Mathf.Abs(result.GetPixel(x,32).r-result.GetPixel(x-1,32).r)>.3f)farChanges++;
                Check(nearChanges<farChanges*.5f&&farChanges>30,"Rendered depth test: nearby pixels coarser than distant pixels ("+nearChanges+" vs "+farChanges+")");
            }
            finally {Shader.SetGlobalVector("_ZBufferParams",previous);RenderTexture.active=active;target.Release();Destroy(target);Destroy(material);Destroy(source);Destroy(depth);Destroy(result);}
        }
    }
}
#endif
