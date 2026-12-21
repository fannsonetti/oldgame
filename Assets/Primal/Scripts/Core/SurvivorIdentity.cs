using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Who a survivor is, apart from how it looks. Saved with <see cref="SurvivorProfile"/>. Choices are stable ids from
    /// Resources/Survivor/Identity.json; an id this build does not know is kept, never dropped. Nothing in gameplay reads it yet.
    /// The resonance colour does not belong here: it is the player's, not the survivor's.
    /// </summary>
    [Serializable]
    public sealed class SurvivorIdentity
    {
        public const int BiographyLength = 1000, LowestPitch = 80, HighestPitch = 120;

        public string temperament = "neutral", biography = "";
        public List<string> traits = new List<string>();
        /// <summary>The non-verbal voice (grunts, breathing, pain) and its pitch in percent. Unrelated to voice chat.</summary>
        public string voice = "";
        public int pitch = 100;

        public SurvivorIdentity Copy()
        {
            var c = JsonUtility.FromJson<SurvivorIdentity>(JsonUtility.ToJson(this));
            c.biography ??= ""; c.traits ??= new List<string>();
            if (c.biography.Length > BiographyLength) c.biography = c.biography.Substring(0, BiographyLength);
            c.pitch = Mathf.Clamp(c.pitch, LowestPitch, HighestPitch);
            return c;
        }

        // ------------------------------------------------------------------ what can be chosen
        [Serializable] public class Library { public Choice[] temperaments, sounds; public TraitKind[] traitKinds; public Trait[] traits; public Voice[] voices; }
        [Serializable] public class Choice { public string id, name; }
        [Serializable] public class TraitKind { public string id, title; }
        /// <summary>An advantage, disadvantage or condition. Conflicts need naming on one side only.</summary>
        [Serializable] public class Trait { public string id, name, kind, description; public string[] conflicts; }
        [Serializable] public class Voice { public string id, name; public Recording[] recordings; }
        /// <summary>One sound (an id from <see cref="Library.sounds"/>) and its clip's path under Resources.</summary>
        [Serializable] public class Recording { public string sound, clip; }

        static Library library;
        public static Library Choices => library ??= JsonUtility.FromJson<Library>(Resources.Load<TextAsset>("Survivor/Identity").text);

        /// <summary>Takes a trait or gives it up; taking one gives up whatever conflicts with it.</summary>
        public static void Toggle(List<string> chosen, string id, Trait[] all)
        {
            if (chosen.Remove(id)) return;
            bool Names(string a, string b) => Array.Find(all, t => t.id == a)?.conflicts is string[] c && Array.IndexOf(c, b) >= 0;
            chosen.RemoveAll(other => Names(id, other) || Names(other, id));
            chosen.Add(id);
        }

        /// <summary>A voice's recording of a sound, or null while there is none.</summary>
        public static AudioClip Clip(string voice, string sound)
        {
            var v = Array.Find(Choices.voices, x => x.id == voice);
            var r = v?.recordings == null ? null : Array.Find(v.recordings, x => x.sound == sound);
            return r == null ? null : Resources.Load<AudioClip>(r.clip);
        }
    }
}
