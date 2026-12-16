// TEMPORARY review helper: remove before finishing.
using System.Collections.Generic; using System.IO; using System.Linq; using Primal.Gameplay; using UnityEngine;
namespace Primal.EditorTools {
public static class TempSurvivorPreview {
  // spec: kind,bodyShape,clip,time,item,outfitFlags(comma names)|yaw   ; columns laid left to right
  public static string Sheet(string[] specs, int columns, float size, float lookY, int w, int h, string file, bool close = false) {
    var made = new List<Object>(); var rt = new RenderTexture(w, h, 24); made.Add(rt); var camGo = new GameObject("cam"); made.Add(camGo); var cam = camGo.AddComponent<Camera>(); cam.enabled = false;
    cam.orthographic = true; cam.orthographicSize = size; cam.aspect = w / (float)h; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.45f, .5f, .55f); cam.targetTexture = rt; cam.cullingMask = 1 << 31; cam.farClipPlane = 60; cam.nearClipPlane = .05f;
    int rows = (specs.Length + columns - 1) / columns; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); made.Add(tex); string log = "";
    try {
      float cell = 2 * size * cam.aspect / columns, tall = 2 * size / rows;
      for (int k = 0; k < specs.Length; k++) {
        var s = specs[k].Split(';'); var kind = (CharacterKind)int.Parse(s[0]); var look = new CharacterAppearance((k * 2) % 5, 0, k % 4, int.Parse(s[1]));
        var go = Object.Instantiate(Resources.Load<GameObject>("Characters/Bodies/" + look.BodyName(kind))); made.Add(go);
        var mat = new Material(Shader.Find("Primal/PS1 Lit")); made.Add(mat); look.Apply(mat, kind); mat.SetFloat("_ActorDetail", 1);
        var body = go.GetComponentInChildren<SkinnedMeshRenderer>(); body.sharedMaterial = mat;
        var worn = s[5] == "" ? Outfit.None : s[5].Split(',').Aggregate(Outfit.None, (a, n) => a | (Outfit)System.Enum.Parse(typeof(Outfit), n)); if (s[5] == "start") worn = CharacterOutfit.For(kind);
        CharacterOutfit.Show(body, mat, kind, look, worn);
        var bones = go.GetComponentsInChildren<Transform>(); System.Func<string, Transform> B = n => bones.First(t => t.name == n);
        var clip = Resources.Load<AnimationClip>("Animations/Combat/" + look.BodyName(kind) + "/" + s[2]); clip.SampleAnimation(B(look.BodyName(kind) + "_Rig").gameObject, float.Parse(s[3]));
        var item = (ItemId)System.Enum.Parse(typeof(ItemId), s[4]);
        if (item != ItemId.None) { int side = item == ItemId.Bow ? 0 : 1; var hand = B("Hand" + HandPose.Side(side));
          var held = new GameObject("held", typeof(MeshFilter), typeof(MeshRenderer)); held.GetComponent<MeshFilter>().sharedMesh = ItemModels.Build(item, new System.Random(1)); held.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(item);
          var turn = side == 1 ? new Quaternion(.0922f, -.0582f, .6678f, .7363f) : new Quaternion(.6678f, .7363f, .0922f, -.0582f);
          held.transform.SetPositionAndRotation(hand.TransformPoint(HandPose.Grip(B("Fingers" + HandPose.Side(side)).localPosition.y)), hand.rotation * turn.normalized); held.transform.SetParent(go.transform, true); }
        Vector3 pivot = close ? B(s[7]).position : Vector3.up * lookY;
        var stand = new GameObject("stand"); made.Add(stand); stand.transform.position = pivot; go.transform.SetParent(stand.transform, true);
        stand.transform.position = new Vector3(-size * cam.aspect + cell * (k % columns + .5f), -5000 + size - tall * (k / columns + .5f), 0); stand.transform.rotation = Quaternion.Euler(s.Length > 8 ? float.Parse(s[8]) : 0, float.Parse(s[6]), 0);
        foreach (var t in stand.GetComponentsInChildren<Transform>()) t.gameObject.layer = 31;
      }
      cam.transform.position = new Vector3(0, -5000, -20); cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); File.WriteAllBytes(file, tex.EncodeToPNG());
    } finally { RenderTexture.active = null; cam.targetTexture = null; foreach (var o in made) Object.DestroyImmediate(o); }
    return log + "ok";
  } } }
