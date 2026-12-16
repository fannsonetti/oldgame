using System;
using UnityEngine;

namespace Primal
{
    [Serializable]
    public struct CharacterAppearance
    {
        public int skin, face, hair, body;
        public CharacterAppearance(int skin, int face, int hair, int body = 0)
        { this.skin = Mathf.Clamp(skin, 0, 4); this.face = Mathf.Clamp(face, 0, 2); this.hair = Mathf.Clamp(hair, 0, 3); this.body = Mathf.Clamp(body, 0, 2); }
        public CharacterAppearance Valid => new CharacterAppearance(skin, face, hair, body);
        public int Code => Valid.skin + Valid.face * 5 + Valid.hair * 15 + Valid.body * 60;
        public static CharacterAppearance FromCode(int code)
        { code = Mathf.Clamp(code, 0, 179); return new CharacterAppearance(code % 5, code / 5 % 3, code / 15 % 4, code / 60); }
        public static CharacterAppearance Preference => FromCode(PlayerPrefs.GetInt("Primal.Appearance", 0));
        public void SavePreference() => PlayerPrefs.SetInt("Primal.Appearance", Code);
        public string BodyName(CharacterKind gender)
        {
            bool female = gender == CharacterKind.Cavewoman;
            string shape = Valid.body == 1 ? "Lean" : Valid.body == 2 ? (female ? "Broad" : "Stocky") : "Avg";
            return $"{(female ? "Female" : "Male")}_Body_{shape}";
        }
        public GameObject Model(CharacterKind gender, GameObject fallback) => Resources.Load<GameObject>("Characters/Bodies/" + BodyName(gender)) ?? fallback;
        public Texture2D FaceMap(CharacterKind gender)
        {
            var a = Valid;
            return Resources.Load<Texture2D>($"Characters/Layers/{(gender == CharacterKind.Cavewoman ? "F" : "M")}_face{a.face + 1}_index");
        }
        public Texture2D Palette(CharacterKind gender) => Resources.Load<Texture2D>($"Characters/Layers/{(gender == CharacterKind.Cavewoman ? "F" : "M")}_palette");
        public void Apply(Material material, CharacterKind gender)
        {
            // injury overlays share the body UVs; CharacterPresentation drives their per-part severities (zero until hurt)
            string g = gender == CharacterKind.Cavewoman ? "F" : "M";
            material.SetTexture("_BruiseTex", Resources.Load<Texture2D>($"Characters/Layers/{g}_bruise"));
            material.SetTexture("_BloodTex", Resources.Load<Texture2D>($"Characters/Layers/{g}_blood"));
            material.SetTexture("_RegionTex", Resources.Load<Texture2D>($"Characters/Layers/{g}_regions_index"));
            var map = FaceMap(gender); var palette = Palette(gender); var a = Valid;
            // no fallback art: the old clothed textures use another UV layout and must never reach these bodies
            material.mainTexture = map && palette ? map : null;
            material.SetFloat("_IndexedAppearance", map && palette ? 1 : 0);
            if (!map || !palette) { Debug.LogError($"[Primal] Missing {g} appearance layers."); return; }
            material.SetTexture("_AppearancePalette", palette);
            material.SetFloat("_PaletteChoice", a.skin + a.hair * 5);
        }
    }
}
