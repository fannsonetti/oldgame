#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace Primal.Gameplay
{
    public sealed class ContactLocomotionChecks : MonoBehaviour
    {
        readonly List<string> results=new List<string>();
        float previousCaptureDelta;
        void OnDestroy(){Time.captureDeltaTime=previousCaptureDelta;}
        void Check(bool condition,string description){if(!condition)throw new InvalidOperationException("[Contact Check] "+description);results.Add(description);}
        IEnumerator Start()
        {
            previousCaptureDelta=Time.captureDeltaTime;Time.captureDeltaTime=1f/60;
            Directory.CreateDirectory("Temp/PrimalValidation/Contacts");File.WriteAllText("Temp/PrimalValidation/contact-results.txt","RUNNING "+DateTime.UtcNow.ToString("O"));
            var session=FindObjectOfType<GameplaySession>();var view=FindObjectOfType<ThirdPersonCamera>();var local=session.Players[0];
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Contact validation floor";floor.transform.position=new Vector3(0,15,0);floor.transform.localScale=new Vector3(30,.3f,30);
            var material=new Material(session.characterShader);material.color=new Color(.35f,.31f,.24f);floor.GetComponent<Renderer>().sharedMaterial=material;
            var checker=new Texture2D(8,8){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Repeat};
            for(int y=0;y<8;y++)for(int x=0;x<8;x++)checker.SetPixel(x,y,(x+y)%2==0?new Color(.75f,.68f,.54f):new Color(.45f,.41f,.32f));checker.Apply();material.mainTexture=checker;material.mainTextureScale=new Vector2(6,6);
            view.enabled=false;var originalHud=FindObjectOfType<GameplayHud>();originalHud.GetComponent<Canvas>().enabled=false;
            for(int skin=0;skin<2;skin++)
            {
                var p=skin==0?local:session.Players.ContainsKey(1)?session.Players[1]:session.SpawnPlayer(1,CharacterKind.Cavewoman,false,true);
                yield return null;p.GetComponent<LocalPlayerInput>().enabled=false;var h=p.GetComponent<AnatomicalHealth>();h.hasStateAuthority=true;
                foreach(var entry in session.Players)entry.Value.gameObject.SetActive(entry.Value==p);
                var previewHud=new GameObject("Contact validation HUD").AddComponent<GameplayHud>();previewHud.Bind(h,p.GetComponent<PlayerStamina>());
                for(int mode=0;mode<5;mode++)
                {
                    h.ResetHealth();p.GetComponent<PlayerStamina>().SetValue(100);p.Teleport(new Vector3(0,15.2f,-3),Quaternion.identity);
                    if(mode==1)h.ApplyDamage(BodyPart.LeftLeg,70);
                    if(mode>=2)h.ApplyDamage(BodyPart.LeftLeg,100);
                    if(mode>=3)h.ApplyDamage(BodyPart.RightLeg,100);
                    if(mode==4)h.ApplyDamage(BodyPart.LeftArm,100);
                    float maxAir=0,minHand=100,maxHand=-100,dragHeight=0,minLegBack=0,hipShift=0,plantedDrift=0,footError=0,handError=0;
                    int plantedSamples=0;bool previousPlant=false;Vector3 previousHand=Vector3.zero;
                    string footErrorInfo="";
                    Vector3 start=p.transform.position;bool airborne=false;
                    var presentation=p.GetComponentInChildren<CharacterPresentation>();
                    Transform hips=null,leftFoot=null,leftThigh=null,rightHand=null;
                    foreach(var t in p.GetComponentsInChildren<Transform>()){if(t.name=="Hips")hips=t;if(t.name=="Foot.L")leftFoot=t;if(t.name=="UpperLeg.L")leftThigh=t;if(t.name=="Hand.R")rightHand=t;}
                    string name=(skin==0?"male":"female")+"-"+new[]{"healthy","limp","hop-drag","crawl","one-arm-crawl"}[mode];
                    for(int frame=0;frame<240;frame++)
                    {
                        float dt=Mathf.Clamp(Time.deltaTime,.001f,1f/30);
                        p.Simulate(new PlayerCommand{move=frame>25?Vector2.up:Vector2.zero},dt);
                        float height=mode>=3?.45f:1f;
                        view.transform.position=p.transform.position+new Vector3(1.7f,mode>=3?.9f:1.1f,2.5f);view.transform.LookAt(p.transform.position+Vector3.up*height);
                        yield return new WaitForEndOfFrame();
                        if(frame<50)continue;
                        maxAir=Mathf.Max(maxAir,p.GroundDistance);airborne|=!p.Grounded;
                        float relative=Vector3.Dot(presentation.HandGoal(1)-p.transform.position,p.transform.forward);minHand=Mathf.Min(minHand,relative);maxHand=Mathf.Max(maxHand,relative);
                        dragHeight=Mathf.Max(dragHeight,leftFoot.position.y-15.15f);
                        minLegBack=Mathf.Min(minLegBack,Vector3.Dot(leftFoot.position-leftThigh.position,p.transform.forward));
                        hipShift=Mathf.Max(hipShift,Mathf.Abs(Vector3.Dot(hips.position-p.transform.position,p.transform.right)));
                        float error=Vector3.Distance(leftFoot.position,presentation.FootGoal(0));
                        if(error>footError)
                        {
                            footError=error;footErrorInfo=" frame="+frame+" target="+p.transform.InverseTransformPoint(presentation.FootGoal(0)).ToString("F3")+" thigh="+p.transform.InverseTransformPoint(leftThigh.position).ToString("F3")+" planted="+presentation.FootPlanted(0);
                        }
                        bool plant=presentation.HandPlanted(1);if(plant){handError=Mathf.Max(handError,Vector3.Distance(rightHand.position,presentation.HandGoal(1)));}
                        if(plant&&previousPlant){plantedDrift=Mathf.Max(plantedDrift,Vector3.Distance(previousHand,rightHand.position));plantedSamples++;}previousPlant=plant;previousHand=rightHand.position;
                        if(frame==200)ScreenCapture.CaptureScreenshot("Temp/PrimalValidation/Contacts/"+name+".png");
                    }
                    Check(p.transform.position.z>start.z+.1f,name+" advances");
                    if(mode==0)
                    {
                        Check(footError<.08f,name+" planted/swinging feet remain reachable (error="+footError.ToString("F3")+footErrorInfo+")");
                        Check(Vector3.Dot(presentation.PalmNormal(0),p.transform.right)>.65f&&Vector3.Dot(presentation.PalmNormal(1),-p.transform.right)>.65f,name+" palms face inward");
                        Check(!view.GetComponent<PS1Renderer>().pixelationEnabled,name+" added pixelation disabled");
                    }
                    if(mode==1)Check(hipShift>.04f,name+" asymmetric weight shift");
                    if(mode==2){Check(airborne&&maxAir>.025f,name+" actual hop flight");Check(dragHeight<.32f,name+" destroyed leg drags near floor");}
                    if(mode>=3)
                    {
                        Check(minLegBack<-.45f,name+" legs extend behind pelvis");
                        Check(maxHand-minHand>.16f,name+" hands make substantial reaches");
                        Check(plantedSamples>10&&plantedDrift<.05f,name+" pulling hand stays planted");
                    }
                    results.Add(name+" measurements: hop="+maxAir.ToString("F3")+", handReach="+(maxHand-minHand).ToString("F3")+", legBack="+minLegBack.ToString("F3")+", dragHeight="+dragHeight.ToString("F3")+", hipShift="+hipShift.ToString("F3")+", handDrift="+plantedDrift.ToString("F3")+", footGoalError="+footError.ToString("F3")+", handGoalError="+handError.ToString("F3"));
                    File.WriteAllText("Temp/PrimalValidation/contact-results.txt","RUNNING\n"+string.Join("\n",results));
                }
                floor.transform.rotation=Quaternion.Euler(-12,0,6);Physics.SyncTransforms();
                for(int terrainMode=0;terrainMode<2;terrainMode++)
                {
                    h.ResetHealth();if(terrainMode==1){h.ApplyDamage(BodyPart.LeftLeg,100);h.ApplyDamage(BodyPart.RightLeg,100);}
                    Physics.Raycast(new Vector3(0,22,-3),Vector3.down,out var spawn,12,1,QueryTriggerInteraction.Ignore);p.Teleport(spawn.point+Vector3.up*.03f,Quaternion.identity);
                    float initialHeight=p.transform.position.y;
                    for(int frame=0;frame<180;frame++)
                    {
                        p.Simulate(new PlayerCommand{move=frame>20?Vector2.up:Vector2.zero},1f/60);
                        view.transform.position=p.transform.position+new Vector3(1.7f,terrainMode==1?.9f:1.1f,2.5f);view.transform.LookAt(p.transform.position+Vector3.up*(terrainMode==1?.45f:1));
                        yield return new WaitForEndOfFrame();
                        if(frame==160)ScreenCapture.CaptureScreenshot("Temp/PrimalValidation/Contacts/"+(skin==0?"male":"female")+"-slope-"+(terrainMode==1?"crawl":"walk")+".png");
                    }
                    string label=(skin==0?"male":"female")+(terrainMode==1?" slope crawl":" slope walk");
                    Check(p.Grounded&&Vector3.Dot(p.GroundNormal,floor.transform.up)>.98f,label+" ground normal adapts to compound slope");
                    Check(p.transform.position.y>initialHeight+.04f,label+" gains height uphill");
                }
                floor.transform.rotation=Quaternion.identity;Physics.SyncTransforms();
                Destroy(previewHud.gameObject);yield return null;
            }
            foreach(var entry in session.Players)entry.Value.gameObject.SetActive(true);
            Destroy(floor);Destroy(material);Destroy(checker);originalHud.GetComponent<Canvas>().enabled=true;view.enabled=true;view.target=local;
            session.ResetPlayer(0);local.GetComponent<LocalPlayerInput>().enabled=true;
            File.WriteAllText("Temp/PrimalValidation/contact-results.txt","PASS "+DateTime.UtcNow.ToString("O")+"\n"+string.Join("\n",results));Debug.Log("[Primal] Contact locomotion checks PASSED");Destroy(gameObject);
        }
    }
}
#endif
