using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    [DefaultExecutionOrder(-100)]
    public sealed class GameplaySession : MonoBehaviour
    {
        public const int MaximumPlayers = 5;
        public CharacterShowcase.Entry[] characters;
        public Transform[] spawnPoints;
        public CampsiteEnvironment environment;
        public Shader characterShader;
        public GameObject playerPrefab, localCameraPrefab;
        public Shader worldSkyShader;
        public WorldClock clock = new WorldClock();
        [Min(0)] public float restedRecoveryPerMinute = .28f, restedLossPerMinute = .025f;
        [Header("World Scatter Distances (metres)")]
        [Min(1)] public float scatterInteractiveDistance = 85, scatterUnloadDistance = 115, scatterGrassDistance = 125;
        [Min(1)] public float scatterFarLow = 320, scatterFarMedium = 450, scatterFarHigh = 600;
        public AnimalField Animals { get; private set; }
        readonly Dictionary<int, PlayerMotor> players = new Dictionary<int, PlayerMotor>();
        readonly Dictionary<int, bool> localOwners = new Dictionary<int, bool>();
        readonly Dictionary<int, CharacterKind> selections = new Dictionary<int, CharacterKind>();
        readonly Dictionary<int, PlayerRest> rests = new Dictionary<int, PlayerRest>();
        public IReadOnlyDictionary<int, PlayerMotor> Players => players;
        public bool Ready { get; private set; }
        public ResourceField ResourceNodes { get; private set; }
        public WorldScatter Scatter { get; private set; }
        public BuildingWorld Buildings { get; private set; }
        public FoodWorld Food { get; private set; }
        public FarmWorld Farm { get; private set; }
        /// <summary>Earthworks; null in worlds whose ground cannot be worked.</summary>
        public Groundwork Groundwork { get; private set; }
        static Difficulty Rules => Difficulty.Of(SaveSystem.Current != null ? SaveSystem.Current.difficulty : 1);
        PlayerSurvival localSurvival; Camera localCamera; float previousShadowDistance = -1, nextThumbnail;
        WorldSky sky;
        public WeatherSystem Weather { get; private set; }
        SharedWorld shared;
        public bool HasWorldAuthority => SaveSystem.Current?.remote != true;
        IEnumerator Start()
        {
            yield return null;
            clock.Begin(SaveSystem.Current);
            if (environment && worldSkyShader)
            {
                sky = gameObject.AddComponent<WorldSky>();
                sky.Begin(this, environment, worldSkyShader);
            }
            Weather = gameObject.AddComponent<WeatherSystem>(); Weather.Begin(this);
            var weatherEffects = gameObject.AddComponent<WeatherEffects>(); weatherEffects.Begin(Weather);
            if (sky) sky.effects = weatherEffects;
            if (environment)
                foreach (var filter in environment.GetComponentsInChildren<MeshFilter>())
                {
                    if(filter.name=="Pine Foliage"||filter.name=="Leaves"||filter.name=="Grass"||filter.name=="Bush")
                    { var foliage=filter.GetComponent<Renderer>();if(foliage)foliage.sharedMaterial.SetFloat("_CameraOccluder",1); }
                    if (filter.name == "Terrain" || filter.name == "Bark" || filter.name == "Rocks" || filter.name == "Wood" || filter.name == "Hide")
                    { var collider = filter.gameObject.GetComponent<MeshCollider>(); if (!collider) collider = filter.gameObject.AddComponent<MeshCollider>(); collider.sharedMesh = filter.sharedMesh; }
                }
            Physics.SyncTransforms();
            CreateTestWorldBoundary();
            if (environment) { ResourceNodes = new GameObject("Resource Field").AddComponent<ResourceField>(); ResourceNodes.transform.SetParent(transform, false); ResourceNodes.clock = clock; ResourceNodes.yieldScale = Rules.yield; ResourceNodes.regrowSeconds *= Rules.regrow; ResourceNodes.Build(environment); }
            if (ResourceNodes && environment.harvestable && World.Current.Single)
            {
                var arrival = spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] ? spawnPoints[0].position : environment.transform.position;
                Scatter = new GameObject("World Scatter").AddComponent<WorldScatter>(); Scatter.transform.SetParent(transform, false);
                Scatter.Begin(this, environment, ResourceNodes, World.Current.Single, arrival);
                Physics.SyncTransforms();
            }
            else if (ResourceNodes && environment.harvestable && World.Current is Planet.PlanetaryWorld round)
            {
                // a planet grows the same plants per canonical chunk, round whichever copy of the ground is near
                var arrival = spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] ? spawnPoints[0].position : environment.transform.position;
                Scatter = new GameObject("World Scatter").AddComponent<WorldScatter>(); Scatter.transform.SetParent(transform, false);
                Scatter.BeginPlanet(this, environment, ResourceNodes, round.Planet, arrival);
                Physics.SyncTransforms();
            }
            if (ResourceNodes) { Animals = new GameObject("Animal Field").AddComponent<AnimalField>(); Animals.transform.SetParent(transform, false); Animals.Begin(this, ResourceNodes); }
            Buildings = new GameObject("Buildings").AddComponent<BuildingWorld>(); Buildings.transform.SetParent(transform, false); Buildings.Begin(this);
            Food = new GameObject("Food").AddComponent<FoodWorld>(); Food.transform.SetParent(transform, false);
            // a guest only mirrors: until the shared world wires its requests, nothing here may cook or decide
            var party = NetworkLobbyService.Instance;
            bool mirrors = party && party.Party != null && party.Party.Length > 1 && !party.IsLeader;
            if (mirrors) Food.Request = op => { };
            Food.Begin(this);
            Farm = new GameObject("Farm").AddComponent<FarmWorld>(); Farm.transform.SetParent(transform, false);
            if (mirrors) Farm.Request = op => { };
            Farm.Begin(this, World.Current.Single);
            if (World.Current is Planet.PlanetaryWorld ground)
            {
                Groundwork = new GameObject("Groundwork").AddComponent<Groundwork>(); Groundwork.transform.SetParent(transform, false);
                if (mirrors) Groundwork.Request = op => { };
                Groundwork.Begin(this, ground.Planet);
            }
            SaveSystem.Current?.Dress(); // however this world was entered, nobody arrives without their starting clothes
            Ready = true;
            // TEMP: bruiser spawn disabled. Re-enable by restoring this call.
            // SpawnBruiser();
            // hard sun shadows need a short range to stay crisp
            previousShadowDistance = QualitySettings.shadowDistance; QualitySettings.shadowDistance = 110;
            var net = NetworkLobbyService.Instance;
            if (net && net.Party != null && SaveSystem.Current != null) { shared = gameObject.AddComponent<SharedWorld>(); shared.Begin(this, net); }
            else SpawnPlayer(0, SaveSystem.Current != null ? SaveSystem.Current.character : CharacterKind.Caveman, true, true);
        }
        void SpawnBruiser()
        {
            var asset = Resources.Load<GameObject>("Bruiser/Bruiser");
            if (!asset || !playerPrefab) { Debug.LogError("[Primal] Bruiser model or player prefab missing."); return; }
            var actor = Instantiate(playerPrefab); actor.name = "Bruiser";
            var origin = spawnPoints != null && spawnPoints.Length > 0 && spawnPoints[0] ? spawnPoints[0].position : Vector3.zero;
            var position = origin + new Vector3(0, 0, 5);
            if (Physics.Raycast(position + Vector3.up * 20, Vector3.down, out var ground, 100, 1, QueryTriggerInteraction.Ignore)) position.y = ground.point.y + .04f;
            var motor = actor.GetComponent<PlayerMotor>(); motor.Teleport(position, Quaternion.Euler(0, 180, 0)); motor.controlsReady = true;
            actor.AddComponent<BruiserBody>().session = this;
            actor.GetComponent<AnatomicalHealth>().damageScale = .5f; // twice as tough as a person
            var model = Instantiate(asset, actor.transform); model.name = "Bruiser Model";
            Material skin = null;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string name = materials[i] ? materials[i].name : "";
                    string texture = name.Contains("Skin") ? "bruiser_tex" : name.Contains("ShoulderFur") ? "bruiser_shoulderfur_tex" : name.Contains("ClubBone") ? "bruiser_clubbone_tex" : name.Contains("NecklaceBone") ? "bruiser_necklacebone_tex" : "bruiser_gear_tex";
                    var material = new Material(characterShader); material.mainTexture = Resources.Load<Texture2D>("Bruiser/" + texture); material.SetFloat("_ActorDetail", 1);
                    materials[i] = material;
                    if (renderer.name == "Bruiser_Body") skin = material;
                }
                renderer.sharedMaterials = materials;
                if (renderer is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            }
            var presentation = model.AddComponent<CharacterPresentation>(); presentation.ownedMaterial = skin; presentation.Initialize(motor);
        }
        /// <summary>Another player's progress changed the world file.</summary>
        public void MarkDirty() => dirty = true;
        public void RemovePlayer(int slot)
        {
            if (!players.TryGetValue(slot, out var player)) return;
            if (HasWorldAuthority && shared) shared.SaveRest(slot, rests[slot].Restedness);
            if (player) Destroy(player.gameObject);
            players.Remove(slot); localOwners.Remove(slot); selections.Remove(slot); rests.Remove(slot);
        }
        public PlayerMotor SpawnPlayer(int slot, CharacterKind kind, bool isLocal, bool stateAuthority, CharacterAppearance? appearance = null)
        {
            if (!Ready || slot < 0 || slot >= MaximumPlayers || players.ContainsKey(slot) || characters == null || (int)kind < 0 || (int)kind >= characters.Length) return null;
            if (isLocal && localOwners.ContainsValue(true)) return null;
            var entry = characters[(int)kind]; if (!entry.model) return null;
            if (!playerPrefab || (isLocal && !localCameraPrefab)) { Debug.LogError("[Primal] Assign the player and local camera prefabs on Gameplay Session."); return null; }
            var go = Instantiate(playerPrefab); go.name = "Player " + (slot + 1) + " " + entry.displayName;
            var health = go.GetComponent<AnatomicalHealth>(); health.hasStateAuthority = stateAuthority;
            var motor = go.GetComponent<PlayerMotor>();
            var input = go.GetComponent<LocalPlayerInput>(); input.isLocalPlayer = isLocal;
            var rest = go.AddComponent<PlayerRest>();
            rest.Bind(this, input, isLocal ? SaveSystem.Current?.restedness ?? 0 : 0);
            rests.Add(slot, rest);
            var inventory = go.AddComponent<Inventory>();
            go.AddComponent<PlayerCarry>().Bind(this);
            Vector3 position = spawnPoints != null && slot < spawnPoints.Length && spawnPoints[slot] ? spawnPoints[slot].position : new Vector3((slot - 2) * 1.7f, 5, -4);
            if (Physics.Raycast(position + Vector3.up * 20, Vector3.down, out var ground, 100, 1, QueryTriggerInteraction.Ignore)) position.y = ground.point.y + .04f;
            motor.Teleport(position, Quaternion.identity);
            var look = appearance ?? (isLocal && SaveSystem.Current != null ? SaveSystem.Current.appearance : default);
            var authored = look.Model(kind,entry.model);
            var original = World.Current is Planet.PlanetaryWorld ? OriginalSurvivorLook.Model(kind) : null;
            var model = Instantiate(original ? original : authored,go.transform);
            model.name = "Character Model";
            if (original) model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0,entry.yawOffset,0);
            var material = new Material(characterShader);
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (original)
            {
                // The suspended animation belongs to the menu. Gameplay samples its authored clips through the gameplay rig.
                foreach (var clip in model.GetComponentsInChildren<Animation>()) { clip.Stop(); clip.enabled = false; }
                var texture = (Texture2D)skin.sharedMaterial.mainTexture;
                var originalLook = model.AddComponent<OriginalSurvivorLook>();
                originalLook.Init(skin,material,texture,kind,true);
                originalLook.Dress(look);
            }
            else look.Apply(material,kind);
            material.SetFloat("_ActorDetail",1);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) { var mats = renderer.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = material; renderer.sharedMaterials = mats; if (renderer is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true; }
            var anim = model.GetComponentInChildren<Animation>();
            if (anim && anim.enabled) { AnimationState idle = null; foreach (AnimationState state in anim) if (state.name.Contains("Idle") && (idle == null || state.name.Length < idle.name.Length)) idle = state; if (idle != null) { anim.Play(idle.name); anim.Sample(); } }
            AlignSurvivor(model,go.transform.forward);
            var presentation = model.AddComponent<CharacterPresentation>();
            presentation.kind = kind;
            presentation.look = look;
            presentation.ownedMaterial = material;
            if (original)
            {
                // The source FBXs are offset side by side. Center the surviving rig over its motor.
                model.transform.position -= Vector3.ProjectOnPlane(skin.bones[0].position-go.transform.position,Vector3.up);
                presentation.BindOriginalRig(skin,authored);
            }
            if (skin)
            {
                var posed = new Mesh(); skin.BakeMesh(posed, true);
                float bottom = float.PositiveInfinity;
                foreach (var vertex in posed.vertices) bottom = Mathf.Min(bottom, skin.transform.TransformPoint(vertex).y);
                Destroy(posed);
                if (!float.IsInfinity(bottom)) model.transform.position += Vector3.up * (go.transform.position.y - bottom);
            }
            presentation.Initialize(motor);
            go.AddComponent<MushroomEffects>();
            presentation.Worn = CharacterOutfit.For(kind);
            players.Add(slot, motor); localOwners.Add(slot, isLocal); selections.Add(slot, kind);
            if (isLocal)
            {
                var cameraGo = Instantiate(localCameraPrefab); cameraGo.name = "Local Third Person Camera";
                var view = cameraGo.GetComponent<ThirdPersonCamera>(); view.target = motor; view.input = input; input.view = view;
                if (cameraGo.GetComponent<AudioListener>()) cameraGo.AddComponent<WaterSound>().swimmer = motor;
                if (sky) sky.Bind(cameraGo.GetComponent<PS1Renderer>());
                var climate = go.AddComponent<PlayerTemperature>(); // before survival, which reads it
                var survival = go.AddComponent<PlayerSurvival>(); survival.Apply(Rules); // before the HUD, which reads it
                var saved = SaveSystem.Current;
                if (saved != null) { survival.hunger = Mathf.Clamp01(saved.hunger); survival.thirst = Mathf.Clamp01(saved.thirst); }
                var hud = new GameObject("Local Gameplay HUD").AddComponent<GameplayHud>(); hud.Bind(health, go.GetComponent<PlayerStamina>());
                var world = SaveSystem.Current;
                if (world != null)
                {
                    inventory.Load(world.inventory, world.carryingLog, world.carriedTimber); inventory.LoadCarcass(world.carriedCarcass);
                    survival.sickness = Mathf.Clamp(world.sickness, 0, PlayerSurvival.MaxSickness);
                    climate.wetness = Mathf.Clamp01(world.wetness); climate.exposure = Mathf.Clamp01(world.exposure);
                    health.Restore(world.body); // wounds, arrows and lost limbs as they were left
                    survival.MushroomDoses.Load(world.mushroomDoses, Time.timeAsDouble); // effects resume with the time they had left
                    void Mirror() { world.carryingLog = inventory.CarryingLog; world.carriedTimber = inventory.CarriedTimber; world.carriedCarcass = inventory.Carcass; world.inventory = (ItemStack[])inventory.slots.Clone(); }
                    Mirror(); inventory.Changed += () => { Mirror(); dirty = true; };
                }
                else { ItemStack[] starting = null; int given = 0; CharacterOutfit.Grant(ref starting, ref given, kind); inventory.Load(starting); }
                // subscribed before the HUD, which redraws its figure from what is showing
                inventory.Changed += () => { var now = CharacterOutfit.Of(inventory.slots); if (presentation.Worn != now) presentation.Worn = now; };
                presentation.Worn = CharacterOutfit.Of(inventory.slots);
                localSurvival = survival; localCamera = cameraGo.GetComponent<Camera>(); nextThumbnail = Time.unscaledTime + 4;
                var knowledge = go.AddComponent<PlayerKnowledge>(); knowledge.Bind(world?.knowledge); knowledge.Changed += () => dirty = true;
                survival.MushroomConsumed += knowledge.Eaten; // every firsthand dose becomes research evidence
                go.AddComponent<PlayerCrafting>();
                go.AddComponent<PlayerResearch>();
                var gatherer = go.AddComponent<PlayerInteraction>(); gatherer.field = ResourceNodes; gatherer.animals = Animals; hud.BindInventory(inventory, gatherer, input);
                go.AddComponent<PlayerBuilder>().Bind(hud.transform, gatherer, input);
                go.AddComponent<PlayerButcher>().Bind(hud, gatherer, input);
                go.AddComponent<PlayerFarmer>().Bind(hud, gatherer, input);
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            StartCoroutine(EnableAfterSpawn(motor, isLocal)); return motor;
        }
        internal static void AlignSurvivor(GameObject model, Vector3 forward)
        {
            Vector3 facing=Vector3.zero;Transform leftFoot=null,rightFoot=null,leftToe=null,rightToe=null;
            foreach(var bone in model.GetComponentsInChildren<Transform>())
            { if(bone.name=="Foot.L")leftFoot=bone;else if(bone.name=="Foot.R")rightFoot=bone;else if(bone.name=="Toes.L")leftToe=bone;else if(bone.name=="Toes.R")rightToe=bone; }
            if(leftFoot&&leftToe)facing+=leftToe.position-leftFoot.position;
            if(rightFoot&&rightToe)facing+=rightToe.position-rightFoot.position;
            facing=Vector3.ProjectOnPlane(facing,Vector3.up);
            // Antiparallel FromToRotation can choose a horizontal axis and invert the entire female rig.
            if(facing.sqrMagnitude>.0001f)model.transform.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(facing,forward,Vector3.up),Vector3.up)*model.transform.rotation;
        }

        bool dirty;
        float nextAutosave;
        static readonly float[] AutosaveMinutes = { 0, 5, 10, 15 };
        /// <summary>Writes the current world file if the local player's progress changed. No-op without a loaded world.</summary>
        public void SaveWorld()
        {
            var save = SaveSystem.Current;
            if (save == null || !dirty && !(localSurvival && (localSurvival.MushroomDoses.Any(Time.timeAsDouble) || save.mushroomDoses?.Count > 0))) return;
            dirty = false; save.lastPlayedTicks = System.DateTime.UtcNow.Ticks;
            if (localSurvival) { save.hunger = localSurvival.hunger; save.thirst = localSurvival.thirst; save.sickness = localSurvival.sickness; }
            if (localSurvival && localSurvival.TryGetComponent(out PlayerTemperature climate)) { save.wetness = climate.wetness; save.exposure = climate.exposure; }
            if (localSurvival && localSurvival.TryGetComponent(out AnatomicalHealth body)) save.body = body.Capture(0);
            if (localSurvival) save.mushroomDoses = localSurvival.MushroomDoses.Save(Time.timeAsDouble);
            // landmarks: the file gets the live state, while the copy in memory keeps the session's start, which a guest joining
            // later receives and replays this session's blows onto
            var landmarksAtStart = save.landmarks; var looseAtStart = save.loose; var timberAtStart = save.timber; int nextTimberAtStart = save.nextTimber; var spentAtStart = save.spent;
            if (ResourceNodes && HasWorldAuthority && World.Current.Generated)
            { save.timber = ResourceNodes.Timber.Capture(); save.nextTimber = ResourceNodes.Timber.NextId; if (Scatter) save.spent = Scatter.CaptureSpent(); }
            if (ResourceNodes && HasWorldAuthority) save.loose = ResourceNodes.CaptureLoose(); // the same for loose stacks
            if (ResourceNodes && ResourceNodes.Landmarks && HasWorldAuthority) save.landmarks = ResourceNodes.Landmarks.Capture();
            if (Animals && HasWorldAuthority) save.animals = Animals.Capture();
            World.Current.Stamp(save); // a planet's records carry canonical places in the file
            try { SaveSystem.Write(save); } catch (System.Exception e) { Debug.LogError("[Primal] Could not save world: " + e.Message); }
            finally { save.landmarks = landmarksAtStart; save.loose = looseAtStart; save.timber = timberAtStart; save.nextTimber = nextTimberAtStart; save.spent = spentAtStart; }
        }
        /// <summary>
        /// Planets: the origin moved by this much and the scene with it (see OriginShift). Each world system moves the positions it keeps
        /// and its indexes, and whatever has come round the planet goes to the copy of its place nearest the players, the camp and its
        /// spawn points with it. Runs after every component has heard of the move, so animals and timber have already moved theirs.
        /// </summary>
        public void RecordsMoved(Vector3 by)
        {
            if (Buildings) Buildings.OriginMoved(by);
            if (ResourceNodes && ResourceNodes.OriginMoved(by, out var camp) && spawnPoints != null)
                foreach (var p in spawnPoints) if (p) p.SetPositionAndRotation(camp.Point(p.position), camp.Rotation(p.rotation));
            if (Food) Food.OriginMoved(by);
            if (Farm) Farm.OriginMoved(by);
            if (Animals) Animals.Recopy();
            Physics.SyncTransforms();
        }

        internal PlayerRest Rest(int slot) => rests.TryGetValue(slot, out var rest) ? rest : null;

        internal void RequestRest(PlayerRest player, uint bed)
        {
            if (!HasWorldAuthority) { if (shared) shared.SendRestRequest(bed); return; }
            SetRest(player, bed, player.transform.position);
        }

        internal bool SetRest(PlayerRest player, uint bed, Vector3 at)
        {
            if (!player) return false;
            if (bed == 0) { player.Mirror(0, player.Restedness, true); return true; }
            if (player.health.IsIncapacitated || player.TryGetComponent(out PlayerCarry hold) && (hold.Carrying || hold.CarriedBy) || !SleepSpot(bed, at, out _))
            { player.Mirror(player.Bed, player.Restedness, true); return false; }
            player.sleepDay = clock.Day;
            foreach (var other in rests.Values)
                if (other != player && other.Bed == bed && !other.health.IsIncapacitated)
                { player.Mirror(player.Bed, player.Restedness, true); return false; }
            player.Mirror(bed, player.Restedness, true);
            return true;
        }

        /// <summary>Quality, wetness and overhead cover of every bed; the authority's numbers decide.</summary>
        public readonly SleepSpots SleepSpots = new SleepSpots();

        bool SleepSpot(uint id, Vector3 at, out float quality)
        {
            quality = 0;
            if (!Buildings || !Buildings.pieces.TryGetValue(id, out var piece) || !piece || !piece.Complete
                || (at - piece.transform.position).sqrMagnitude > PlayerBuilder.InteractReach * PlayerBuilder.InteractReach) return false;
            // rain starting over an exposed bed, or a soaked one, wakes its sleeper through the TickClock re-check
            if (SleepSpots.Refusal(piece) != null) return false;
            quality = Mathf.Clamp01(piece.def.sleepQuality);
            return quality > 0;
        }

        internal void SetHour(float hour)
        {
            if (!HasWorldAuthority) return;
            clock.SetLocalHour(hour);
            TickClock(0);
        }

        void TickClock(float dt)
        {
            if (!HasWorldAuthority) { clock.Predict(dt); if (Weather) Weather.Tick(dt * clock.Speed); return; }
            if (shared) shared.DropDeparted();
            int living = 0, sleeping = 0;
            foreach (var rest in rests.Values)
            {
                if (!rest.health.IsDead) living++;
                if (rest.Bed == 0) continue;
                // A tired sleeper wakes at the next dawn; a fully rested one may stay as long as they like.
                bool tired = rest.Restedness < 1;
                if (tired && clock.Day != rest.sleepDay || rest.health.IsIncapacitated || !SleepSpot(rest.Bed, rest.transform.position, out _))
                    rest.Mirror(0, rest.Restedness, true);
                else if (rest.Lying) sleeping++;
            }
            float slept = clock.Tick(dt, sleeping, living);
            if (Weather) Weather.Tick(clock.Delta);
            SleepSpots.Tick(Buildings, clock.Delta);
            var save = SaveSystem.Current;
            foreach (var pair in rests)
            {
                var rest = pair.Value;
                if (rest.Bed != 0 && SleepSpot(rest.Bed, rest.transform.position, out float quality))
                {
                    rest.Restedness = Mathf.Clamp01(rest.Restedness + slept * quality * restedRecoveryPerMinute / 60);
                }
                else if (!rest.health.IsDead)
                    rest.Restedness = Mathf.Max(0, rest.Restedness - dt * restedLossPerMinute / 60);
                if (save == null) continue;
                if (localOwners[pair.Key]) save.restedness = rest.Restedness;
                else if (shared) shared.SaveRest(pair.Key, rest.Restedness);
            }
            if (save == null) return;
            save.daysSurvived = clock.Day; save.dayProgress = Mathf.Min(.99999994f, (float)clock.Phase);
            save.solarRotation = clock.Rotation;
            save.lunarRotation = clock.LunarRotation;
            if (save.world != null) save.world.tide = clock.Tide;
            save.hasWorldClock = true; save.extraGrowthTicks = clock.ExtraGrowthTicks;
            dirty = true;
        }

        void Update()
        {
            if (Ready) TickClock(Time.deltaTime);
            var save = SaveSystem.Current;
            if (save != null && localSurvival)
            {
                if (Time.unscaledTime >= nextThumbnail) { nextThumbnail = Time.unscaledTime + 60; CaptureThumbnail(save); }
            }
            float minutes = AutosaveMinutes[Mathf.Clamp(GameSettings.Data.autosave, 0, AutosaveMinutes.Length - 1)];
            if (minutes <= 0 || !Ready) { nextAutosave = 0; return; }
            if (nextAutosave <= 0) nextAutosave = Time.unscaledTime + minutes * 60;
            else if (Time.unscaledTime >= nextAutosave) { nextAutosave = 0; SaveWorld(); }
        }
        /// <summary>Small HUD-free picture of the world for the Load World list, cropped to 16:9.</summary>
        void CaptureThumbnail(SaveData save)
        {
            var source = localCamera ? localCamera.targetTexture : null; if (!source || save.remote) return;
            var small = RenderTexture.GetTemporary(320, 180, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            float aspect = source.width / (float)source.height / (16f / 9f);
            var scale = aspect > 1 ? new Vector2(1 / aspect, 1) : new Vector2(1, aspect);
            Graphics.Blit(source, small, scale, (Vector2.one - scale) * .5f);
            var previous = RenderTexture.active; RenderTexture.active = small;
            var picture = new Texture2D(320, 180, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 320, 180), 0, 0); picture.Apply();
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(small);
            try { System.IO.File.WriteAllBytes(SaveSystem.ThumbnailPath(save), picture.EncodeToPNG()); }
            catch (System.Exception e) { Debug.LogWarning("[Primal] Could not write world thumbnail: " + e.Message); }
            Destroy(picture);
        }
        // leaving the scene or quitting saves; slots are mirrored into the save on change, so destruction order doesn't matter
        void OnApplicationQuit() => SaveWorld();
        void OnDestroy() { SaveWorld(); if (previousShadowDistance >= 0) QualitySettings.shadowDistance = previousShadowDistance; }
        IEnumerator EnableAfterSpawn(PlayerMotor player, bool local)
        {
            yield return null; Physics.SyncTransforms();
            if (!player) yield break;
            player.controlsReady = true; player.Simulate(default, 1f/60);
        }
void CreateTestWorldBoundary()
        {
            // Walls at the open-world terrain's edges; without one, the old test square around the campsite.
            if (World.Current.Endless) return;
            Vector3 centre, size;
            if (World.Current.Extent(out var b)) { centre = b.center; size = b.size; }
            else if (environment) { centre = environment.transform.position + Vector3.up * 20; size = new Vector3(164, 80, 164); }
            else return;
            for(int i=0;i<4;i++)
            {
                var wall=new GameObject("World boundary "+i);wall.transform.SetParent(transform,false);
                bool alongX=i<2;float side=(i%2==0?-1:1)*((alongX?size.x:size.z)/2+1);
                wall.transform.position=centre+(alongX?new Vector3(side,0,0):new Vector3(0,0,side));
                var collider=wall.AddComponent<BoxCollider>();float height=size.y+200;
                collider.size=alongX?new Vector3(2,height,size.z+4):new Vector3(size.x+4,height,2);
            }
        }
        public void ResetPlayer(int slot)
        {
            if (!players.TryGetValue(slot, out var player)) return;
            var health = player.GetComponent<AnatomicalHealth>(); if (!health.hasStateAuthority) return;
            if (rests[slot].Bed != 0) rests[slot].Request(0);
            health.ResetHealth(); player.GetComponent<PlayerStamina>().SetValue(10000);
            var survival = player.GetComponent<PlayerSurvival>(); if (survival) { survival.hunger = Mathf.Max(.6f, survival.hunger); survival.thirst = Mathf.Max(.6f, survival.thirst); survival.MushroomDoses.Clear(); survival.air = 1; }
            if (player.TryGetComponent(out PlayerTemperature climate)) { climate.wetness = climate.exposure = 0; }
            var point = spawnPoints[slot].position;
            if (Physics.Raycast(point + Vector3.up * 20, Vector3.down, out var hit, 100, 1, QueryTriggerInteraction.Ignore)) point.y = hit.point.y + .04f;
            player.Teleport(point, Quaternion.identity);
        }
    }
}
