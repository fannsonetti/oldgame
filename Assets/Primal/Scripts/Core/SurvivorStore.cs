using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal
{
    /// <summary>A survivor a player made. It belongs to the player, not to any world.</summary>
    [Serializable]
    public class SurvivorProfile
    {
        public string id, name;
        public CharacterKind character;
        public CharacterAppearance appearance;
        public SurvivorIdentity identity = new SurvivorIdentity();
        public Gameplay.KnowledgeState knowledge = new Gameplay.KnowledgeState();
    }

    /// <summary>
    /// This machine's player's survivors: one JSON file next to the world saves, independent of every world. Each connected
    /// player runs their own copy, so each browses and creates their own. Written whole, via a temp file, on every change.
    /// </summary>
    public static class SurvivorStore
    {
        [Serializable] class Book { public List<SurvivorProfile> survivors = new List<SurvivorProfile>(); public string last; }

        public const int Capacity = 8;
        static Book book;

        // Gameplay binds this object by reference. Keep the profile authoritative between planets.
        public static bool Bind(SurvivorProfile profile, SaveData world, string player)
        {
            if (world.remote) return false;
            // Existing saves predate profile IDs. Preserve unattributed knowledge before the first handoff.
            if (Guid.TryParseExact(world.id, "N", out var id) && world.survivors != null && world.survivors.Count > 0)
            {
                try
                {
                    var folder = Path.Combine(Application.persistentDataPath, "LegacyKnowledge");
                    var path = Path.Combine(folder, id.ToString("N") + ".json");
                    if (!File.Exists(path))
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(path + ".tmp", JsonUtility.ToJson(world.knowledge, true));
                        File.Move(path + ".tmp", path);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("Could not preserve previous knowledge: " + e.Message);
                    return false;
                }
            }
            AttachKnowledge(profile, world, player);
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= Flush;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += Flush;
            Application.quitting -= Write;
            Application.quitting += Write;
            return true;
        }

        static void AttachKnowledge(SurvivorProfile profile, SaveData world, string player)
        {
            world.knowledge = profile.knowledge ??= new Gameplay.KnowledgeState();
            world.Remember(player, profile.name, profile.character, profile.appearance);
            var entry = world.Find(player);
            entry.knowledge = world.knowledge;
        }

        static void Flush(UnityEngine.SceneManagement.Scene scene) => Write();
        static string FilePath => Path.Combine(Application.persistentDataPath, "Survivors.json");

        static Book Data
        {
            get
            {
                if (book != null) return book;
                try { book = File.Exists(FilePath) ? JsonUtility.FromJson<Book>(File.ReadAllText(FilePath)) : null; }
                catch (Exception e) { Debug.LogWarning("[Primal] Could not read Survivors.json: " + e.Message); }
                book ??= new Book();
                book.survivors ??= new List<SurvivorProfile>();
                book.survivors.RemoveAll(s => s == null || string.IsNullOrEmpty(s.id));
                return book;
            }
        }

        public static IReadOnlyList<SurvivorProfile> All => Data.survivors;
        public static int IndexOf(SurvivorProfile s) => Data.survivors.IndexOf(s);

        /// <summary>The survivor chosen last, or the newest one if that one is gone; null when there are none.</summary>
        public static SurvivorProfile Last => Data.survivors.Find(s => s.id == Data.last) ?? (Data.survivors.Count > 0 ? Data.survivors[Data.survivors.Count - 1] : null);

        /// <summary>Saves a new survivor and makes it the last chosen. <paramref name="id"/> lets a draft keep the id it was shown under.</summary>
        public static SurvivorProfile Add(CharacterKind kind, CharacterAppearance look, string id = null, string name = null, SurvivorIdentity identity = null)
        {
            if (All.Count >= Capacity) return null;
            int n = Data.survivors.Count + 1;
            while (Data.survivors.Exists(s => s.name == "Survivor " + n)) n++;
            name = string.IsNullOrWhiteSpace(name) ? "Survivor " + n : name.Trim();
            var profile = new SurvivorProfile { id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id, name = name, character = kind, appearance = look.Valid, identity = (identity ?? new SurvivorIdentity()).Copy() };
            Data.survivors.Add(profile); Data.last = profile.id; Write();
            return profile;
        }

        /// <summary>Replaces a saved survivor's name, gender, appearance and (when given) identity; its id (and so its place in any world) is kept.</summary>
        public static SurvivorProfile Update(string id, string name, CharacterKind kind, CharacterAppearance look, SurvivorIdentity identity = null)
        {
            var s = Data.survivors.Find(x => x.id == id); if (s == null) return null;
            if (!string.IsNullOrWhiteSpace(name)) s.name = name.Trim();
            s.character = kind; s.appearance = look.Valid; if (identity != null) s.identity = identity.Copy(); Write();
            return s;
        }

        public static void Delete(string id)
        {
            if (Data.survivors.RemoveAll(s => s.id == id) == 0) return;
            if (Data.last == id) Data.last = null;
            Write();
        }

        public static void Select(string id) { if (Data.last == id) return; Data.last = id; Write(); }

        /// <summary>Forgets what is in memory so the next read comes from disk (what a restart does).</summary>
        public static void Reload() => book = null;

        static void Write()
        {
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(Data, true)); // write-then-swap so a crash never truncates the file
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception e) { Debug.LogError("[Primal] Could not save survivors: " + e.Message); }
        }
    }
}
