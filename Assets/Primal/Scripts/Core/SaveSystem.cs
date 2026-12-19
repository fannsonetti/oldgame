using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal
{
    public enum CharacterKind { Caveman = 0, Cavewoman = 1 }

    /// <summary>Someone who played a world's last session; the lobby seats them again, greyed out until they return.</summary>
    [Serializable]
    public class Survivor
    {
        public string id, name;
        public CharacterKind character;
        public CharacterAppearance appearance;
        /// <summary>A guest's state in a shared world. The file owner's own state stays in SaveData's fields.</summary>
        public Gameplay.ItemStack[] inventory;
        public bool carryingLog;
        public Gameplay.TimberData carriedTimber;
        public Gameplay.FoodData carriedCarcass;
        public float hunger = 1, thirst = 1, sickness;
        public float restedness;
        /// <summary>Water on the skin and clothes, and how far extreme cold or heat has worn the body (PlayerTemperature).</summary>
        public float wetness, exposure;
        public int granted;                 // Outfit pieces this survivor has already been given
        /// <summary>The guest's body as it was left: wounds, lodged arrows, bandages, lost limbs. Default (no bleed array): whole.</summary>
        public Gameplay.AnatomicalHealth.Snapshot body;
        public Gameplay.KnowledgeState knowledge = new Gameplay.KnowledgeState();
        /// <summary>Mushroom doses still working on the guest, with the seconds each has left.</summary>
        public List<Gameplay.MushroomDoseState> mushroomDoses = new List<Gameplay.MushroomDoseState>();
    }

    [Serializable]
    public class SaveData
    {
        public string id;
        public string worldName;
        public string seed;
        /// <summary>How this world's land is made. Saves from before procedural worlds have none and open as the preset map.</summary>
        public WorldGen.WorldSettings world = new WorldGen.WorldSettings();
        /// <summary>True for a world generated from its seed and sliders.</summary>
        public bool IsProcedural => world != null && world.mode == WorldGen.WorldMode.Procedural;
        /// <summary>Checksum of the generated land. A computer that makes anything else from the same seed may not play in this world.</summary>
        public string land;
        /// <summary>Why this world cannot be opened by this version of the game; null when it can.</summary>
        public string Unplayable => world != null && !world.Makeable ? "This world was made with a different version of the game and cannot be opened." : null;
        /// <summary>True for a world that is a whole planet: the looping planet prototype, and Procedural worlds of the planetary generator.</summary>
        public bool IsPlanet => world != null && world.Round;
        /// <summary>What players changed on a planet, and where they were. Empty on the handcrafted map.</summary>
        public Planet.PlanetState planet = new Planet.PlanetState();
        public CharacterKind character;
        public CharacterAppearance appearance;
        public int difficulty;
        public int daysSurvived;
        public long createdTicks, lastPlayedTicks;
        /// <summary>Local player's slots. ItemId is stored as its number, so only append to that enum.</summary>
        public Gameplay.ItemStack[] inventory;
        public bool carryingLog;
        public Gameplay.TimberData carriedTimber;
        // Clothing and equipment remain independent of survivor appearance.
        public int granted;                 // Outfit pieces the file owner has already been given
        /// <summary>The file owner's technologies and discoveries; guests keep theirs in their Survivor.</summary>
        public Gameplay.KnowledgeState knowledge = new Gameplay.KnowledgeState();
        public List<Survivor> survivors = new List<Survivor>();
        public float hunger = 1, thirst = 1;
        public float dayProgress;
        /// <summary>The file owner's body as it was left; see <see cref="Survivor.body"/>.</summary>
        public Gameplay.AnatomicalHealth.Snapshot body;
        public bool hasWorldClock;
        public double solarTime;
        public float solarRotation, lunarRotation;
        [NonSerialized] internal SolarOrbits.SkyData sky;
        public long extraGrowthTicks;
        public float restedness;
        /// <summary>Every blueprint and structure in the world, and the next id to hand out.</summary>
        public List<Gameplay.BuildingRecord> buildings = new List<Gameplay.BuildingRecord>();
        public uint nextBuilding = 1;
        /// <summary>Storage rack stocks (see StorageRackStock) this world has already placed.</summary>
        public List<string> seededStocks = new List<string>();
        /// <summary>Older worlds named the drying rack "storage_rack"; set once they have been renamed.</summary>
        public bool racksSplit;
        /// <summary>Every carcass and cut out in the world, and the next id to hand out.</summary>
        public List<Gameplay.FoodRecord> food = new List<Gameplay.FoodRecord>();
        public uint nextFood = 1;
        /// <summary>Cultivated soil, crops, and wild crops that are growing back.</summary>
        public Gameplay.FarmSave farm = new Gameplay.FarmSave();
        /// <summary>Living animals, written at save time by the authority.</summary>
        public List<Gameplay.AnimalRecord> animals = new List<Gameplay.AnimalRecord>();
        public List<Gameplay.BushState> bushes = new List<Gameplay.BushState>();
        public List<Gameplay.MushroomStrain> mushroomStrains = new List<Gameplay.MushroomStrain>();
        public List<Gameplay.GatheredPlant> gatheredPlants = new List<Gameplay.GatheredPlant>();
        /// <summary>Damaged, destroyed and regrown landmarks (untouched ones are not listed). In memory this stays as the session
        /// began; the live state is written at save time (see GameplaySession.SaveWorld).</summary>
        public List<Gameplay.LandmarkState> landmarks = new List<Gameplay.LandmarkState>();
        /// <summary>Stacks lying loose in the world. In memory this stays as the session began, like <see cref="landmarks"/>.</summary>
        public List<Gameplay.LooseStack> loose = new List<Gameplay.LooseStack>();
        /// <summary>Generated worlds only: timber and stumps, the next timber id, and what was taken from the land. In memory these stay as
        /// the session began, like <see cref="landmarks"/>.</summary>
        public List<Gameplay.TimberRecord> timber = new List<Gameplay.TimberRecord>();
        public int nextTimber;
        public List<Gameplay.SpentSource> spent = new List<Gameplay.SpentSource>();
        public Gameplay.FoodData carriedCarcass;
        public float sickness;
        /// <summary>The file owner's wetness and exposure; see <see cref="Survivor.wetness"/>.</summary>
        public float wetness, exposure;
        /// <summary>The file owner's mushroom doses still working; see <see cref="Survivor.mushroomDoses"/>.</summary>
        public List<Gameplay.MushroomDoseState> mushroomDoses = new List<Gameplay.MushroomDoseState>();
        /// <summary>The weather as it was left: condition, transition, cloud drift (WeatherSystem). Null in older worlds.</summary>
        public Gameplay.WeatherState weather;
        public const int CurrentVersion = 6;
        public int version;                 // 0 = before survivors were recorded, 1 = before clothing was an item, 2 = before research, 3 = before engrams, 4 = before techniques, 5 = before flint knives (and with flint flakes)

        /// <summary>A host's copy received by a guest. It is never written to this machine.</summary>
        [NonSerialized] public bool remote;

        public Survivor Find(string playerId) => survivors?.Find(s => s.id == playerId);

        public void Remember(string playerId, string playerName, CharacterKind kind, CharacterAppearance? appearance = null)
        {
            survivors ??= new List<Survivor>();
            var s = Find(playerId);
            if (s == null) survivors.Add(s = new Survivor { id = playerId });
            s.name = playerName; s.character = kind;
            if (appearance.HasValue) s.appearance = appearance.Value.Valid;
        }

        /// <summary>Worlds played without Steam call their owner "local"; give that survivor the owner's platform id.</summary>
        public void Claim(string playerId, string playerName)
        {
            var local = Find("local");
            if (local == null || playerId == "local") return;
            if (Find(playerId) != null) survivors.Remove(local);
            else { local.id = playerId; local.name = playerName; }
        }

        /// <summary>Old files only stored the local player's character, and their survivors' clothes were part of the body.</summary>
        public void Upgrade()
        {
            if (version < 1 && (survivors == null || survivors.Count == 0)) Remember("local", "You", character);
            if (version < 2) Dress();
            if (version < 3) KeepOldKnowledge();
            else if (version < 5) CarryKnowledgeOver();
            if (version == 5) ReviseKnowledge();
            if (version < 6) { TradeFlakes(); RearrangeStations(); }
            version = CurrentVersion;
        }

        /// <summary>Worlds begun before research keep everything their survivors could already make.</summary>
        void KeepOldKnowledge()
        {
            knowledge = Gameplay.KnowledgeState.Through(1);
            if (survivors != null) foreach (var s in survivors) s.knowledge = Gameplay.KnowledgeState.Through(1);
        }

        /// <summary>Version 4 replaced the technology tree with engrams; version 5 split techniques from concepts and gave every
        /// building an engram. Survivors keep all they had learned, and know how to build whatever their world already has standing.</summary>
        void CarryKnowledgeOver()
        {
            var built = new HashSet<string>();
            foreach (var b in buildings ?? new List<Gameplay.BuildingRecord>()) if (Gameplay.BuildingDefinition.Find(b.def) is var d && d && !string.IsNullOrEmpty(d.research)) built.Add(d.research);
            void Carry(Gameplay.KnowledgeState k) { k.Upgrade(version); foreach (var g in built) k.Grant(Gameplay.KnowledgeCatalog.Engram(g)); }
            Carry(knowledge ??= new Gameplay.KnowledgeState());
            if (survivors != null) foreach (var s in survivors) Carry(s.knowledge ??= new Gameplay.KnowledgeState());
        }

        /// <summary>Version 6 renamed and removed a few findings and engrams; all that was learned stays, with what it now rests on.</summary>
        void ReviseKnowledge()
        {
            (knowledge ??= new Gameplay.KnowledgeState()).Upgrade(version);
            if (survivors != null) foreach (var s in survivors) (s.knowledge ??= new Gameplay.KnowledgeState()).Upgrade(version);
        }

        /// <summary>Version 6: flint flakes are gone. Each one, wherever it lies, becomes a whole flint (they stack as high).</summary>
        void TradeFlakes()
        {
            void Trade(Gameplay.ItemStack[] slots)
            {
                for (int i = 0; slots != null && i < slots.Length; i++)
                    if (slots[i].item == Gameplay.ItemId.FlintFlake) slots[i].item = Gameplay.ItemId.Flint;
            }
            Trade(inventory);
            if (survivors != null) foreach (var s in survivors) Trade(s.inventory);
            if (buildings != null) foreach (var b in buildings) Trade(b.workbench);
            if (loose != null) foreach (var l in loose) if (l.stack.item == Gameplay.ItemId.FlintFlake) l.stack.item = Gameplay.ItemId.Flint;
        }

        /// <summary>Versions 5 and 6 changed the research table's slots, and 6 the workbench's tool rack. What no longer fits lies beside them.</summary>
        void RearrangeStations()
        {
            loose ??= new List<Gameplay.LooseStack>();
            foreach (var b in buildings ?? new List<Gameplay.BuildingRecord>())
            {
                var station = Gameplay.KnowledgeCatalog.StationFor(b.def);
                var left = station != null ? Gameplay.ResearchTable.Rearrange(b.workbench, station)
                    : b.def == "crafting_station" ? Gameplay.Workbench.Rearrange(b.workbench) : new List<Gameplay.ItemStack>();
                for (int i = 0; i < left.Count; i++)
                    loose.Add(new Gameplay.LooseStack { id = -500000000 - loose.Count, stack = left[i], yaw = i * 67, at = b.position + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * 1.3f });
            }
        }

        /// <summary>Hands everyone the starting clothes they have never had. Safe to repeat.</summary>
        public void Dress()
        {
            CharacterOutfit.Grant(ref inventory, ref granted, character);
            if (survivors != null) foreach (var s in survivors) CharacterOutfit.Grant(ref s.inventory, ref s.granted, s.character);
        }

        /// <summary>What a player of this world will be seen wearing. The file owner's state is in the fields here.</summary>
        public Outfit WornBy(string playerId, bool owner, CharacterKind kind)
        {
            var record = owner ? null : Find(playerId);
            var slots = owner ? inventory : record?.inventory; int given = owner ? granted : record?.granted ?? 0;
            CharacterOutfit.Grant(ref slots, ref given, kind); // on copies: looking never changes the world
            return CharacterOutfit.Of(slots);
        }

        public DateTime LastPlayed => new DateTime(lastPlayedTicks, DateTimeKind.Utc).ToLocalTime();
    }

    /// <summary>One JSON file per world under persistentDataPath/Saves. Gameplay code fills in the rest of the data.</summary>
    public static class SaveSystem
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");

        /// <summary>The world the next scene should load. Set by New Game / Continue / Load Game.</summary>
        public static SaveData Current { get; set; }

        public static List<SaveData> ListSaves()
        {
            var list = new List<SaveData>();
            if (!Directory.Exists(Folder)) return list;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
            {
                try
                {
                    var s = JsonUtility.FromJson<SaveData>(File.ReadAllText(file));
                    if (s != null && Guid.TryParseExact(s.id, "N", out _) && Path.GetFileNameWithoutExtension(file) == s.id && s.lastPlayedTicks >= 0 && s.lastPlayedTicks <= DateTime.MaxValue.Ticks) { s.Upgrade(); list.Add(s); }
                }
                catch (Exception e) { Debug.LogWarning($"[Primal] Skipping unreadable save {file}: {e.Message}"); }
            }
            return list.OrderByDescending(s => s.lastPlayedTicks).ToList();
        }

        public static bool HasAnySave() => ListSaves().Count > 0;
        public static SaveData MostRecent() => ListSaves().FirstOrDefault();

        public static SaveData Create(string worldName, string seed, int difficulty, WorldGen.WorldSettings world = null)
        {
            var now = DateTime.UtcNow.Ticks;
            var save = new SaveData
            {
                id = Guid.NewGuid().ToString("N"),
                worldName = string.IsNullOrWhiteSpace(worldName) ? "Untamed Valley" : worldName.Trim(),
                seed = seed?.Trim(),
                world = world ?? new WorldGen.WorldSettings(),
                difficulty = difficulty,
                version = SaveData.CurrentVersion,
                createdTicks = now,
                lastPlayedTicks = now,
            };
            Write(save);
            return save;
        }

        public static void Write(SaveData save)
        {
            if (save.remote) return; // the host owns this world
            Directory.CreateDirectory(Folder);
            var path = PathFor(save.id);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(save, true)); // write-then-swap so a crash never truncates a save
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        public static void Delete(SaveData save)
        {
            var path = PathFor(save.id);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(ThumbnailPath(save))) File.Delete(ThumbnailPath(save));
            if (Directory.Exists(Folder)) foreach (var map in Directory.GetFiles(Folder, save.id + ".explored-*.bin")) File.Delete(map);
        }

        public static string ThumbnailPath(SaveData save) => Path.ChangeExtension(PathFor(save.id), ".png");

        /// <summary>Seed text → stable int. Numeric text is used as-is so players can share seeds.</summary>
        public static int SeedToInt(string seed)
        {
            // a secret prefix ("tiny 12345") only sets the area; the geography comes from the rest
            if (WorldGen.SecretSeeds.TryParse(seed, out _, out var rest)) seed = rest;
            if (int.TryParse(seed, out var n)) return n;
            unchecked
            {
                int h = 23;
                foreach (var c in seed ?? "") h = h * 31 + c;
                return h;
            }
        }

        static string PathFor(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("Invalid world identifier.");
            return Path.Combine(Folder, id + ".json");
        }
    }
}
