#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace Primal.Gameplay
{
    // Side-view frame strips of each locomotion move, written to Temp/PrimalValidation/Moves for eyeballing.
    public sealed class MovementCaptureChecks : MonoBehaviour
    {
        const string Folder="Temp/PrimalValidation/Moves";
        readonly List<string> log=new List<string>();
        PlayerMotor p;CharacterPresentation pres;Transform cam;float previousCapture;
        void OnDestroy(){Time.captureDeltaTime=previousCapture;}
        IEnumerator Start()
        {
            previousCapture=Time.captureDeltaTime;Time.captureDeltaTime=1f/60;Directory.CreateDirectory(Folder);
            GameplaySession session;while(!(session=FindObjectOfType<GameplaySession>())||!session.Ready||!session.Players.ContainsKey(0))yield return null;var view=FindObjectOfType<ThirdPersonCamera>();view.enabled=false;cam=view.transform;
            p=session.Players[0];var h=p.GetComponent<AnatomicalHealth>();h.hasStateAuthority=true;p.GetComponent<LocalPlayerInput>().enabled=false;pres=p.GetComponentInChildren<CharacterPresentation>();
            var hud=FindObjectOfType<GameplayHud>();if(hud)hud.GetComponent<Canvas>().enabled=false;
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(0,15,40);floor.transform.localScale=new Vector3(10,.3f,120);
            floor.GetComponent<Renderer>().material.color=new Color(.45f,.4f,.32f);
            var clips=new (string name,int warm,int frames,int every,Func<int,PlayerCommand> cmd)[]
            {
                ("walk",90,8,3,f=>new PlayerCommand{move=Vector2.up}),
                ("sprint",90,10,3,f=>new PlayerCommand{move=Vector2.up,sprint=true}),
                ("jump",28,13,3,f=>new PlayerCommand{jump=f==30}),
                ("runjump",90,12,4,f=>new PlayerCommand{move=Vector2.up,sprint=true,jump=f==92}),
                ("crouch-idle",40,1,1,f=>new PlayerCommand{crouch=true}),
                ("crouch-walk",70,8,4,f=>new PlayerCommand{move=Vector2.up,crouch=true}),
                ("legbreak",64,12,2,f=>{if(f==70)h.ApplyDamage(BodyPart.LeftLeg,100);return new PlayerCommand{move=Vector2.up};}),
                ("hop",90,12,3,f=>{if(f==0)h.ApplyDamage(BodyPart.LeftLeg,100);return new PlayerCommand{move=Vector2.up};}),
                ("crawl",120,10,4,f=>{if(f==0){h.ApplyDamage(BodyPart.LeftLeg,100);h.ApplyDamage(BodyPart.RightLeg,100);}return new PlayerCommand{move=Vector2.up};}),
                ("crawl-stop",200,10,3,f=>{if(f==0){h.ApplyDamage(BodyPart.LeftLeg,100);h.ApplyDamage(BodyPart.RightLeg,100);}return new PlayerCommand{move=f<205?Vector2.up:Vector2.zero};}),
            };
            foreach(var clip in clips)
            {
                p.GetComponent<AnatomicalHealth>().ResetHealth();p.GetComponent<PlayerStamina>().SetValue(100);
                p.Teleport(new Vector3(0,15.2f,-15),Quaternion.identity);
                pres.MaxHandTwist=0;var strip=new List<Texture2D>();int flight=0,samples=0;float armFoot=0;var leads=new List<float>();bool[] wasPlanted={true,true};
                for(int f=0;f<clip.warm+clip.frames*clip.every;f++)
                {
                    p.Simulate(clip.cmd(f),1f/60);
                    cam.position=p.transform.position+new Vector3(2.8f,.9f,0);cam.LookAt(p.transform.position+Vector3.up*.85f);
                    yield return null;
                    if(f>=60&&p.Grounded)
                    {
                        samples++;if(!pres.FootPlanted(0)&&!pres.FootPlanted(1))flight++;
                        armFoot+=Vector3.Dot(pres.HandGoal(0)-p.transform.position,p.transform.forward)*Vector3.Dot(pres.FootGoal(0)-p.transform.position,p.transform.forward);
                        for(int i=0;i<2;i++){bool pl=pres.FootPlanted(i);if(pl&&!wasPlanted[i])leads.Add(Vector3.Dot(pres.FootGoal(i)-p.transform.position,p.transform.forward));wasPlanted[i]=pl;}
                    }
                    if(f>=clip.warm&&(f-clip.warm)%clip.every==0)strip.Add(Crop(Shoot(cam.GetComponent<Camera>())));
                }
                WriteStrip(clip.name,strip);
                float avgLead=0;foreach(var l in leads)avgLead+=l;if(leads.Count>0)avgLead/=leads.Count;
                log.Add(clip.name+": flight="+(samples>0?(float)flight/samples:0).ToString("P0")+" touchdownLead="+avgLead.ToString("F2")+"m steps="+leads.Count+" armFootCorrelation(+ = same-side arm/leg)="+armFoot.ToString("F2")+" maxHandTwist="+pres.MaxHandTwist.ToString("F0"));
            }
            Destroy(floor);if(hud)hud.GetComponent<Canvas>().enabled=true;view.enabled=true;session.ResetPlayer(0);p.GetComponent<LocalPlayerInput>().enabled=true;
            File.WriteAllText(Folder+"/results.txt","DONE\n"+string.Join("\n",log));Debug.Log("[Primal] Movement capture done");Destroy(gameObject);
        }
        static Texture2D Shoot(Camera c)
        {
            var rt=RenderTexture.GetTemporary(960,960,24);var old=c.targetTexture;c.targetTexture=rt;c.Render();c.targetTexture=old;
            var prev=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(960,960,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,960,960),0,0);tex.Apply();RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);return tex;
        }
        static Texture2D Crop(Texture2D shot)
        {
            int size=Mathf.Min(shot.width,shot.height)*6/10,out_=220;var tex=new Texture2D(out_,out_,TextureFormat.RGB24,false);
            int x0=(shot.width-size)/2,y0=(shot.height-size)/2;
            for(int y=0;y<out_;y++)for(int x=0;x<out_;x++)tex.SetPixel(x,y,shot.GetPixel(x0+x*size/out_,y0+y*size/out_));
            Destroy(shot);return tex;
        }
        static void WriteStrip(string name,List<Texture2D> frames)
        {
            int s=220;var sheet=new Texture2D(s*frames.Count,s,TextureFormat.RGB24,false);
            for(int i=0;i<frames.Count;i++){sheet.SetPixels(i*s,0,s,s,frames[i].GetPixels());Destroy(frames[i]);}
            File.WriteAllBytes(Folder+"/"+name+".png",sheet.EncodeToPNG());Destroy(sheet);
        }
    }
}
#endif
