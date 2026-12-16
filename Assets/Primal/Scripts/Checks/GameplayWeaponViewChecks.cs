#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Checks the production camera, including its collision mask and per-owner weapon fading.</summary>
    public sealed class GameplayWeaponViewChecks : MonoBehaviour
    {
        const string Folder="Temp/PrimalValidation/GameplayGrip";
        readonly List<string> results=new List<string>();
        public bool Done {get;private set;}
        void Check(bool value,string description){results.Add((value?"PASS ":"FAIL ")+description);File.WriteAllLines(Folder+"/results.txt",results);}
        static FieldInfo Field(System.Type type,string name)=>type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            var picture=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(Folder+"/"+name+".png",picture.EncodeToPNG());Destroy(picture);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var player=FindObjectOfType<GameplaySession>().Players[0];var body=player.GetComponentInChildren<CharacterPresentation>();
            var pack=player.GetComponent<Inventory>();var hud=FindObjectOfType<GameplayHud>();var view=FindObjectOfType<ThirdPersonCamera>();
            var input=player.GetComponent<LocalPlayerInput>();var hands=player.GetComponent<PlayerInteraction>();
            var saved=(ItemStack[])pack.slots.Clone();var home=player.transform.position;var rotation=player.transform.rotation;
            bool inputOn=input.enabled,handsOn=hands.enabled,debug=input.DebugOpen;
            float yaw=view.Yaw,pitch=view.Pitch;var camera= view.GetComponent<Camera>();
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(0,29.9f,0);floor.transform.localScale=new Vector3(20,.2f,20);
            GameObject obstruction=null;
            try
            {
                input.enabled=false;hands.enabled=false;input.DebugOpen=true;
                player.Teleport(new Vector3(0,30,0),Quaternion.identity);
                Field(typeof(ThirdPersonCamera),"<Yaw>k__BackingField").SetValue(view,0f);Field(typeof(ThirdPersonCamera),"pitch").SetValue(view,15f);
                pack.slots[hud.SelectedSlot]=new ItemStack{item=ItemId.Bow,count=1};body.BowDraw=-1;
                yield return new WaitForSeconds(.9f);yield return new WaitForEndOfFrame();
                Check(body.WristJointAngle(0)<60,"Bow carry constrains actual wrist rotation: "+body.WristJointAngle(0).ToString("F1")+" degrees");
                Check(body.WeaponGripError(0)<.02f,"Bow stays in the palm");
                var torso=System.Array.Find(body.GetComponentsInChildren<BodyPartHitbox>(),b=>b.part==BodyPart.Torso).GetComponent<Collider>();
                Check(!torso.bounds.Contains(body.HeldModel.transform.position),"Bow grip stays outside the torso");
                yield return Capture("bow-rear");
                Field(typeof(ThirdPersonCamera),"<Yaw>k__BackingField").SetValue(view,180f);yield return new WaitForSeconds(.5f);
                yield return Capture("bow-front");
                Field(typeof(ThirdPersonCamera),"<Yaw>k__BackingField").SetValue(view,0f);yield return new WaitForSeconds(.5f);
                float unobstructed=(float)Field(typeof(ThirdPersonCamera),"actualDistance").GetValue(view);
                Vector3 pivot=player.transform.position+Vector3.up*player.CameraHeight+Vector3.right*GameSettings.Data.cameraShoulderOffset;
                obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);obstruction.name="Camera probe";
                obstruction.transform.position=pivot-camera.transform.forward*.6f;obstruction.transform.localScale=Vector3.one*.3f;
                yield return new WaitForSeconds(.3f);
                Check(unobstructed>1.7f&&(float)Field(typeof(ThirdPersonCamera),"actualDistance").GetValue(view)<.65f,"Solid scenery still blocks the camera");
                var properties=new MaterialPropertyBlock();body.HeldModel.GetComponent<Renderer>().GetPropertyBlock(properties);
                Check(properties.GetFloat("_CameraVisibility")<.2f,"Close camera fades the owner's weapon with the body");
                Field(typeof(PlayerInteraction),"<Aiming>k__BackingField").SetValue(hands,true);body.BowDraw=1;
                yield return new WaitForSeconds(.4f);yield return new WaitForEndOfFrame();
                var nock=body.transform.Find("Nocked arrow");
                if(nock)nock.GetComponent<Renderer>().GetPropertyBlock(properties);
                Check(nock&&properties.GetFloat("_CameraVisibility")<.2f,"Nocked arrow also fades when the camera is compressed");
                Field(typeof(PlayerInteraction),"<Aiming>k__BackingField").SetValue(hands,false);body.BowDraw=-1;
                Destroy(obstruction);obstruction=null;yield return new WaitForSeconds(.8f);
                Field(typeof(PlayerInteraction),"<Aiming>k__BackingField").SetValue(hands,true);body.BowDraw=1;body.AimPitch=15;
                yield return new WaitForSeconds(.8f);yield return Capture("bow-drawn");
                Check(body.WristJointAngle(0)<60,"Raised bow wrist remains constrained");
                Field(typeof(PlayerInteraction),"<Aiming>k__BackingField").SetValue(hands,false);body.BowDraw=-1;
                pack.slots[hud.SelectedSlot]=new ItemStack{item=ItemId.StoneAxe,count=1};yield return new WaitForSeconds(.8f);
                yield return Capture("axe-rear");
                Check(body.WristJointAngle(body.LeadHand)<60,"Axe carry constrains actual wrist rotation");
                var hand=System.Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="Hand.R");
                var elbow=System.Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="LowerArm.R");
                Check(hand.position.y<elbow.position.y-.08f,"Carried axe hangs below the elbow");
                Field(typeof(ThirdPersonCamera),"<Yaw>k__BackingField").SetValue(view,180f);yield return new WaitForSeconds(.5f);yield return Capture("axe-front");
            }
            finally
            {
                if(obstruction)Destroy(obstruction);Destroy(floor);body.BowDraw=-1;
                Field(typeof(PlayerInteraction),"<Aiming>k__BackingField").SetValue(hands,false);
                pack.Load(saved);player.Teleport(home,rotation);
                Field(typeof(ThirdPersonCamera),"<Yaw>k__BackingField").SetValue(view,yaw);Field(typeof(ThirdPersonCamera),"pitch").SetValue(view,pitch);
                input.DebugOpen=debug;input.enabled=inputOn;hands.enabled=handsOn;
            }
            results.Add("DONE");File.WriteAllLines(Folder+"/results.txt",results);Done=true;
        }
    }
}
#endif
