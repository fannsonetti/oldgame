using System;
using UnityEngine;

namespace Primal
{
    [Serializable]
    public struct CharacterAppearance
    {
        public int skin, face, hair, body;
        // Original-survivor shape, stored as offsets from the reference build so a default struct (and every older save) is the reference.
        // height/weight/muscle: -50..50 around 50. masc/fem: 0..100. age: -14..25 years around 34 (age 20..59).
        public int dHeight, dWeight, dMuscle, masc, fem, dAge;
        /// <summary>The 24 fine controls of the adult rig, -100..100 each (their -1..1). Null or short means zero.</summary>
        public int[] fine;
        /// <summary>Customization parts by stable id, "slot=id;slot=id" (see <see cref="SurvivorParts"/>). Empty: the original survivor of the chosen sex.</summary>
        public string parts;

        public const int FineCount = 24;
        public CharacterAppearance(int skin, int face, int hair, int body = 0)
        {
            this.skin = Mathf.Clamp(skin, 0, 4); this.face = Mathf.Clamp(face, 0, 2); this.hair = Mathf.Clamp(hair, 0, 3); this.body = Mathf.Clamp(body, 0, 2);
            dHeight = dWeight = dMuscle = masc = fem = dAge = 0; fine = null; parts = null;
        }

        public int Height => 50 + dHeight;
        public int Weight => 50 + dWeight;
        public int Muscle => 50 + dMuscle;
        public int Age => 34 + dAge;
        public float Fine(int i) => fine != null && i < fine.Length ? Mathf.Clamp(fine[i], -100, 100) / 100f : 0f;
        public CharacterAppearance WithFine(int i, int value)
        {
            var copy = Valid; var f = new int[FineCount]; if (fine != null) Array.Copy(fine, f, Mathf.Min(fine.Length, FineCount));
            f[i] = Mathf.Clamp(value, -100, 100); copy.fine = f; return copy;
        }
        public bool HasShape => dHeight != 0 || dWeight != 0 || dMuscle != 0 || masc != 0 || fem != 0 || dAge != 0 || FineSum != 0;
        int FineSum { get { int s = 0; if (fine != null) foreach (var v in fine) s += Mathf.Abs(v); return s; } }

        public CharacterAppearance Valid
        {
            get
            {
                var a = new CharacterAppearance(skin, face, hair, body)
                {
                    dHeight = Mathf.Clamp(dHeight, -50, 50), dWeight = Mathf.Clamp(dWeight, -50, 50), dMuscle = Mathf.Clamp(dMuscle, -50, 50),
                    masc = Mathf.Clamp(masc, 0, 100), fem = Mathf.Clamp(fem, 0, 100), dAge = Mathf.Clamp(dAge, -14, 25)
                };
                a.parts = CleanParts(parts);
                if (fine != null && FineSum != 0) { a.fine = new int[FineCount]; Array.Copy(fine, a.fine, Mathf.Min(fine.Length, FineCount)); for (int i = 0; i < FineCount; i++) a.fine[i] = Mathf.Clamp(a.fine[i], -100, 100); }
                return a;
            }
        }
        /// <summary>Same look, shape included? Used to decide when a body must be re-dressed.</summary>
        public bool SameAs(CharacterAppearance o)
        {
            var a = Valid; o = o.Valid;
            if (a.Code != o.Code || (a.parts ?? "") != (o.parts ?? "") || a.dHeight != o.dHeight || a.dWeight != o.dWeight || a.dMuscle != o.dMuscle || a.masc != o.masc || a.fem != o.fem || a.dAge != o.dAge) return false;
            for (int i = 0; i < FineCount; i++) if (a.Fine(i) != o.Fine(i)) return false;
            return true;
        }

        public const int PartsLength = 640;
        // Parts arrive from other players: only short kebab-case ids survive.
        static string CleanParts(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length > PartsLength) return null;
            foreach (char c in p) if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '=' || c == ';' || c == ',')) return null;
            return p;
        }

        /// <summary>The id chosen for a slot, or null when the slot is left to the survivor's original.</summary>
        public string Part(string slot)
        {
            if (string.IsNullOrEmpty(parts)) return null;
            foreach (var entry in parts.Split(';'))
                if (entry.Length > slot.Length && entry[slot.Length] == '=' && entry.StartsWith(slot, StringComparison.Ordinal)) return entry.Substring(slot.Length + 1);
            return null;
        }

        /// <summary>A copy with one slot set; null or empty clears it. Slots stay sorted so equal looks compare equal.</summary>
        public CharacterAppearance With(string slot, string id)
        {
            var copy = this;
            var entries = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(parts)) foreach (var e in parts.Split(';')) if (e.Length > 0 && !e.StartsWith(slot + "=", StringComparison.Ordinal)) entries.Add(e);
            if (!string.IsNullOrEmpty(id)) entries.Add(slot + "=" + id);
            entries.Sort(StringComparer.Ordinal);
            copy.parts = entries.Count > 0 ? string.Join(";", entries) : null;
            return copy;
        }

        /// <summary>The whole look as text for lobby data and rosters; <see cref="FromWire"/> also reads the older bare code.</summary>
        public string Wire => JsonUtility.ToJson(Valid);
        public static CharacterAppearance FromWire(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 4096) return default;
            if (int.TryParse(text, out int code)) return FromCode(code);
            try { return JsonUtility.FromJson<CharacterAppearance>(text).Valid; } catch (Exception) { return default; }
        }

        public int Code => Valid.skin + Valid.face * 5 + Valid.hair * 15 + Valid.body * 60;
        public static CharacterAppearance FromCode(int code)
        { code = Mathf.Clamp(code, 0, 179); return new CharacterAppearance(code % 5, code / 5 % 3, code / 15 % 4, code / 60); }

        // The chosen look is kept whole as JSON (shape included); the int code is still written so older readers keep working.
        const string PrefKey = "Primal.Appearance", JsonKey = "Primal.AppearanceFull";
        public static CharacterAppearance Preference
        {
            get
            {
                var json = PlayerPrefs.GetString(JsonKey, "");
                if (json.Length > 0) { try { return JsonUtility.FromJson<CharacterAppearance>(json).Valid; } catch (Exception) { } }
                return FromCode(PlayerPrefs.GetInt(PrefKey, 0));
            }
        }
        public void SavePreference() { PlayerPrefs.SetInt(PrefKey, Code); PlayerPrefs.SetString(JsonKey, JsonUtility.ToJson(Valid)); }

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
