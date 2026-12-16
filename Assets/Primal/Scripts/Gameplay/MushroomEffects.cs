using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Applies the survivor reaction locally and replicates what other players can see or hear.</summary>
    [DefaultExecutionOrder(200)] // after CharacterPresentation has posed the bones
    public sealed class MushroomEffects : MonoBehaviour
    {
        const float BurstIntensity = 1f, BalloonGravityReduction = .43f, ToxicDamagePerSecond = 2.4f;
        const byte BurstStateBit = 128;
        static readonly int PropertyCount = MushroomProperties.Count;
        readonly float[] levels = new float[PropertyCount];
        public float Level(MushroomProperty p) => MushroomProperties.IsActive(p) ? levels[(int)p] : 0;

        PlayerSurvival survival; AnatomicalHealth health; CharacterPresentation body; PlayerMotor motor;
        bool owner, local;
        MushroomMirages mirages;
        readonly float[] snapshots = new float[PropertyCount];
        byte farts, hiccups, pops;
        bool heard, popped, stoneBreak;
        float fartDelay, hiccupDelay, jolt, cracks, crackTarget;

        public float Size => Mathf.Clamp(Mathf.Exp(.66f * (Level(MushroomProperty.Gigantism) - Level(MushroomProperty.Dwarfism))), .31f, 2.7f);
        public float Strength => 1 + .55f * Level(MushroomProperty.Roided);
        internal float GravityScale => 1 - BalloonGravityReduction * Mathf.Clamp01(Level(MushroomProperty.Balloonhead) / BurstIntensity);
        public float Weight => 1 + .55f * Mathf.Max(0, Size - 1) + .48f * Level(MushroomProperty.Inflated);
        public float VoicePitch => Mathf.Clamp(Mathf.Pow(2, Level(MushroomProperty.Helium) - Level(MushroomProperty.Xenon)), .27f, 3f);
        public bool Petrified => health && health.dozing;
        public bool LockedPose { get; private set; }
        void Awake()
        {
            survival = GetComponent<PlayerSurvival>(); health = GetComponent<AnatomicalHealth>(); motor = GetComponent<PlayerMotor>();
        }

        void Update()
        {
            if (!health) return;
            if (!survival) survival = GetComponent<PlayerSurvival>(); // added after this, on the local survivor
            owner = survival && health.hasStateAuthority;
            local = owner && GetComponent<PlayerKnowledge>();
            if (owner) OwnerTick(Time.deltaTime);
            else
            {
                for (int i = 1; i < PropertyCount; i++)
                    levels[i] = Mathf.MoveTowards(levels[i], snapshots[i], Time.deltaTime * 2.5f);
                cracks = Mathf.MoveTowards(cracks, crackTarget, Time.deltaTime * 3);
            }
            mirages?.RestorePose();
        }

        // ------------------------------------------------------------------ owner: levels and consequences
        void OwnerTick(float dt)
        {
            double now = Time.timeAsDouble;
            var doses = survival.MushroomDoses;
            for (int i = 1; i < PropertyCount; i++) levels[i] = doses.Level((MushroomProperty)i, now);
            health.styptic = Level(MushroomProperty.Styptic);
            health.antiseptic = Level(MushroomProperty.Antiseptic);
            health.restorative = Level(MushroomProperty.Restorative);
            float stone = Level(MushroomProperty.Stoned);
            float head = Level(MushroomProperty.Balloonhead);
            health.dozing = !health.IsDead && stone >= 1;
            health.effectSpeed = Mathf.Clamp(Mathf.Pow(Size, .20f), .73f, 1.15f)
                / (1 + .28f * (Weight - 1)) * (1 - .80f * Mathf.Clamp01(stone))
                / (1 + .65f * head * head + .2f * Level(MushroomProperty.Bigfoot));
            cracks = health.dozing ? doses.Struggle : 0;
            if (health.IsDead)
            {
                if (doses.Any(now)) doses.Clear();
                fartDelay = hiccupDelay = 0;
                return;
            }

            if (head >= BurstIntensity && !health.creative && health.damageScale > 0)
            {
                health.ApplyDamage(BodyPart.Head, (health.GetHealth(BodyPart.Head) + 1) / health.damageScale);
                pops = (byte)((pops + 1) & (BurstStateBit - 1));
                Pop();
                return;
            }
            float fire = Level(MushroomProperty.Hothead);
            float systemicDamage = ToxicDamagePerSecond * Level(MushroomProperty.Toxic) + .8f * Mathf.Max(0, fire - 1.2f);
            if (systemicDamage > 0) health.ApplySystemicDamage(systemicDamage * dt);
            if (NoiseDue(ref fartDelay, Level(MushroomProperty.Gassy), dt, 4, 11)) { farts++; Fart(); }
            if (NoiseDue(ref hiccupDelay, Level(MushroomProperty.Hiccuping), dt, 1.4f, 4.5f)) { hiccups++; Hiccup(); }
        }

        static bool NoiseDue(ref float delay, float intensity, float dt, float minimum, float maximum)
        {
            if (intensity <= .04f) { delay = 0; return false; }
            if (delay <= 0) delay = Random.Range(minimum, maximum);
            delay -= dt * (.50f + intensity);
            if (delay > 0) return false;
            delay = Random.Range(minimum, maximum);
            return true;
        }

        internal void TryStruggle(float dt)
        {
            if (!owner || !Petrified || survival == null) return;
            var exposure = survival.MushroomDoses;
            if (!exposure.StruggleAgainstStone(dt, Time.timeAsDouble)) return;
            health.dozing = false;
            cracks = 0;
            stoneBreak = !stoneBreak;
            BreakStone();
        }

        void BreakStone()
        {
            if (Level(MushroomProperty.Vanishing) >= 1) return;
            var at = transform.position + Vector3.up * Size;
            MushroomSounds.Puff(at, Vector3.up, new Color(.54f, .51f, .46f), 45, Size);
            if (!session) session = FindObjectOfType<GameplaySession>();
            if (session && session.environment) session.StartCoroutine(StoneDamage.PlayerDebris(at, Size, session.environment, session.transform));
        }
        // ------------------------------------------------------------------ network
        /// <summary>The levels that show, and the event counters, for the survivor's state message.</summary>
        internal void Write(BinaryWriter w)
        {
            byte n = 0;
            for (int i = 1; i < PropertyCount; i++) if (Replicated(i) && levels[i] > .005f) n++;
            w.Write(n);
            for (int i = 1; i < PropertyCount; i++)
                if (Replicated(i) && levels[i] > .005f) { w.Write((byte)i); w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(levels[i] * 100), 1, 255)); }
            w.Write((byte)((stoneBreak ? 128 : 0) | Mathf.RoundToInt(Mathf.Clamp01(cracks) * 127))); w.Write(farts); w.Write(hiccups);
            w.Write((byte)(pops | (popped && health && health.IsDead ? BurstStateBit : 0)));
            w.Write(health && health.dozing);
        }

        static bool Replicated(int index) => index != (int)MushroomProperty.Schizophrenic && MushroomProperties.IsActive((MushroomProperty)index);

        internal static void Skip(BinaryReader r) { int n = r.ReadByte(); r.ReadBytes(n * 2 + 4); r.ReadBoolean(); }

        /// <summary>A remote survivor's levels and events, as their owner sent them.</summary>
        internal void Read(BinaryReader r)
        {
            System.Array.Clear(snapshots, 0, snapshots.Length);
            int n = r.ReadByte();
            for (int k = 0; k < n; k++) { int i = r.ReadByte(); float level = r.ReadByte() / 100f; if (i > 0 && i < PropertyCount && Replicated(i)) snapshots[i] = level; }
            byte stone = r.ReadByte();
            crackTarget = (stone & 127) / 127f;
            bool broke = (stone & 128) != 0;
            byte f = r.ReadByte(), h = r.ReadByte(), head = r.ReadByte(); bool dozing = r.ReadBoolean();
            byte p = (byte)(head & (BurstStateBit - 1));
            popped = (head & BurstStateBit) != 0;
            if (heard)
            {
                if (f != farts) Fart();
                if (h != hiccups) Hiccup();
                if (popped && p != pops) Pop();
                if (broke != stoneBreak) BreakStone();
            }
            stoneBreak = broke;
            farts = f; hiccups = h; pops = p; heard = true;
            if (health && !health.hasStateAuthority) health.dozing = dozing && snapshots[(int)MushroomProperty.Stoned] >= .98f;
        }

        // ------------------------------------------------------------------ events
        void Fart()
        {
            var at = Bone("Hips") ? Bone("Hips").position - transform.forward * .15f : transform.position + Vector3.up * .9f;
            MushroomSounds.Play(MushroomSounds.Fart, at, Random.Range(.85f, 1.15f) * VoicePitch * .5f + .5f, .34f + .34f * Level(MushroomProperty.Gassy));
            if (Level(MushroomProperty.Vanishing) < 1) MushroomSounds.Puff(at, -transform.forward, new Color(.45f, .5f, .3f), 10);
        }

        void Hiccup()
        {
            jolt = 1;
            var head = Bone("Head"); var at = head ? head.position : transform.position + Vector3.up * 1.6f;
            MushroomSounds.Play(MushroomSounds.Hic, at, VoicePitch * Random.Range(.95f, 1.05f), .35f + .26f * Level(MushroomProperty.Hiccuping));
        }

        void Pop()
        {
            popped = true;
            var head = Bone("Head"); var at = head ? head.position : transform.position + Vector3.up * 1.6f;
            MushroomSounds.Play(MushroomSounds.Bang, at, 1, 1);
            MushroomSounds.Puff(at, Vector3.up, new Color(.55f, .08f, .06f), 70, 2.2f);
        }

        readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        readonly Dictionary<Transform, Vector3> restScale = new Dictionary<Transform, Vector3>();
        Vector3 bodyScale, momentum;
        float previousYaw, turn;
        Material skin;
        GameObject flame;
        Light glow;
        public float Balance => Level(MushroomProperty.Balloonhead) + .45f * Level(MushroomProperty.Bigfoot);
        Transform Bone(string name)
        {
            if (!body) return null;
            if (bones.Count == 0) foreach (var t in body.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            return bones.TryGetValue(name, out var b) ? b : null;
        }

        void Bind()
        {
            body = GetComponentInChildren<CharacterPresentation>();
            if (!body) return;
            bodyScale = body.transform.localScale;
            skin = body.ownedMaterial;
            previousYaw = transform.eulerAngles.y;
        }

        Vector3 RestScale(Transform t) => restScale.TryGetValue(t, out var rest) ? rest : t.localScale;

        void Scale(Transform t, float factor)
        {
            if (!t) return;
            if (!restScale.TryGetValue(t, out var rest)) restScale[t] = rest = t.localScale;
            t.localScale = rest * factor;
        }

        // Called before procedural posing so IK, weapons and hitboxes use the same skeleton.
        internal bool BeginPose(CharacterPresentation presentation)
        {
            if (!body) Bind();
            if (!body || body != presentation || !health) return true;
            if (Petrified && LockedPose && !health.IsDead) return false;
            if (LockedPose) presentation.ResetEffectContacts();
            LockedPose = false;
            body.transform.localScale = bodyScale * Size;
            foreach (var pair in restScale) if (pair.Key) pair.Key.localScale = pair.Value;
            return true;
        }

        internal void TransformPose(float dt)
        {
            if (!body || !health || health.IsDead) return;
            float yaw = transform.eulerAngles.y;
            turn = Mathf.Lerp(turn, Mathf.Clamp(Mathf.DeltaAngle(previousYaw, yaw) / Mathf.Max(dt, .001f), -180, 180), 1 - Mathf.Exp(-7 * dt));
            previousYaw = yaw;
            var targetMomentum = motor ? transform.InverseTransformDirection(motor.PlanarAcceleration) : Vector3.zero;
            momentum = Vector3.Lerp(momentum, Vector3.ClampMagnitude(targetMomentum, 20), 1 - Mathf.Exp(-6 * dt));
            float head = Level(MushroomProperty.Balloonhead), neck = Level(MushroomProperty.Longfaced);
            var skull = Bone("Head");
            var neckBone = Bone("Neck");
            float neckLength = 1 + 2.7f * neck;
            if (skull && neck > 0) Stretch(neckBone, skull, neckLength);
            if (skull && head + neck > 0)
            {
                var lean = Quaternion.AngleAxis(-momentum.z * (head + neck) * 1.3f, transform.right);
                var yawLag = Quaternion.AngleAxis(-turn * .22f * (head + .5f * neck), transform.up);
                var tilt = Quaternion.AngleAxis((momentum.x * 2 + turn * .12f) * (head + neck), transform.forward);
                skull.rotation = lean * yawLag * tilt * skull.rotation;
            }

            float fat = Level(MushroomProperty.Inflated) - Level(MushroomProperty.Deflated);
            float muscle = Level(MushroomProperty.Roided);
            Shape("Hips", "Spine", fat, .21f, .35f, 0);
            Shape("Spine", "Chest", fat, .29f, .48f, muscle * .08f);
            Shape("Chest", "Neck", fat, .20f, .23f, muscle * .29f);
            Shape("Neck", "Head", fat, .13f, .15f, 0);
            Width(skull, neckBone, fat, .09f, .13f, 0);

            float noodles = Level(MushroomProperty.NoodleArms);
            for (int side = 0; side < 2; side++)
            {
                string suffix = side == 0 ? ".L" : ".R";
                var upper = Bone("UpperArm" + suffix);
                var lower = Bone("LowerArm" + suffix);
                var hand = Bone("Hand" + suffix);
                if (upper && lower && hand && noodles > 0)
                {
                    float phase = (motor ? motor.Speed : 0) * Mathf.Sin(Time.time * 5 + side * Mathf.PI);
                    float flop = Mathf.Clamp((phase * 4 - momentum.z * 2) * noodles, -80, 80);
                    upper.rotation = Quaternion.AngleAxis(flop, transform.right) * upper.rotation;
                    lower.rotation = Quaternion.AngleAxis((turn * .20f + momentum.x * 2 + phase * 6) * noodles, transform.forward) * lower.rotation;
                    Stretch(upper, lower, 1 + 1.65f * noodles);
                    Stretch(lower, hand, 1 + 1.65f * noodles);
                }
                Shape("UpperArm" + suffix, "LowerArm" + suffix, fat, .15f, .15f, muscle * .40f);
                Shape("LowerArm" + suffix, "Hand" + suffix, fat, .10f, .10f, muscle * .24f);
                Shape("UpperLeg" + suffix, "LowerLeg" + suffix, fat, .22f, .24f, muscle * .30f);
                Shape("LowerLeg" + suffix, "Foot" + suffix, fat, .12f, .13f, muscle * .22f);
            }
            MultiplyScale(skull, 1 + 3.2f * head);
            MultiplyScale(Bone("Foot.L"), 1 + 1.25f * Level(MushroomProperty.Bigfoot));
            MultiplyScale(Bone("Foot.R"), 1 + 1.25f * Level(MushroomProperty.Bigfoot));
            jolt = Mathf.MoveTowards(jolt, 0, dt * 7);
            if (skull && jolt > 0) skull.rotation = Quaternion.AngleAxis(-12 * jolt, transform.right) * skull.rotation;
            LockedPose = Petrified;
        }

        void MultiplyScale(Transform bone, float factor)
        {
            if (!bone || factor == 1) return;
            if (!restScale.ContainsKey(bone)) restScale.Add(bone, bone.localScale);
            bone.localScale *= factor;
        }

        // Preserve joint placement and child world scale while deforming the parent's skinned segment.
        void Rescale(Transform bone, Vector3 factors, Transform movedChild = null, float extension = 1)
        {
            if (!bone || (factors == Vector3.one && extension == 1)) return;
            if (!restScale.ContainsKey(bone)) restScale.Add(bone, bone.localScale);
            bone.localScale = Vector3.Scale(bone.localScale, factors);
            foreach (Transform child in bone)
            {
                if (!bones.TryGetValue(child.name, out var joint) || joint != child) continue;
                if (!restScale.ContainsKey(child)) restScale.Add(child, child.localScale);
                Vector3 inverse = new Vector3(1 / factors.x, 1 / factors.y, 1 / factors.z);
                child.localPosition = Vector3.Scale(child.localPosition, inverse) * (child == movedChild ? extension : 1);
                child.localScale = Vector3.Scale(child.localScale, inverse);
            }
        }

        static int LongAxis(Vector3 direction)
        {
            direction = new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z));
            return direction.x > direction.y && direction.x > direction.z ? 0 : direction.y > direction.z ? 1 : 2;
        }

        void Stretch(Transform parent, Transform child, float factor)
        {
            if (!parent || !child) return;
            if (child.parent != parent) { child.localPosition *= factor; return; }
            Vector3 stretch = Vector3.one;
            stretch[LongAxis(child.localPosition)] = factor;
            Rescale(parent, stretch, child, factor);
        }

        void Shape(string bone, string axis, float fat, float width, float depth, float muscle) =>
            Width(Bone(bone), Bone(axis), fat, width, depth, muscle);

        void Width(Transform bone, Transform joint, float fat, float width, float depth, float muscle)
        {
            if (!bone || !joint || (fat == 0 && muscle == 0)) return;
            int length = LongAxis(bone.InverseTransformDirection(joint.position - bone.position));
            int front = LongAxis(bone.InverseTransformDirection(transform.forward));
            if (front == length) front = (length + 1) % 3;
            Vector3 factors = Vector3.one * Mathf.Max(.38f, 1 + fat * width + muscle);
            factors[front] = Mathf.Max(.32f, 1 + fat * depth + muscle * .85f);
            factors[length] = 1;
            Rescale(bone, factors);
        }

        void LateUpdate()
        {
            UpdateMirages();
            if (!body) { Bind(); if (!body) return; }
            if (popped && !health.IsDead) popped = false;
            if (popped) Scale(Bone("Head"), .02f);
            float vanish = Mathf.Clamp01(Level(MushroomProperty.Vanishing));
            body.EffectVisibility = 1 - vanish;
            Skin();
            Flame(popped ? 0 : Level(MushroomProperty.Hothead) * (1 - vanish));
            Glow(Level(MushroomProperty.Radioactive) * (1 - vanish));
        }
        MaterialPropertyBlock skinBlock;
        bool skinChanged;

        void Skin()
        {
            if (!skin || !body.Body) return;
            float stone = Mathf.Clamp01(Level(MushroomProperty.Stoned));
            float tone = Mathf.Clamp01(Level(MushroomProperty.Transracial));
            float green = Level(MushroomProperty.Radioactive);
            float bald = Mathf.Clamp01(Level(MushroomProperty.Balding));
            bool changed = stone + tone + green + bald > 0;
            if (!changed && !skinChanged) return;
            skinBlock ??= new MaterialPropertyBlock();
            body.Body.GetPropertyBlock(skinBlock);
            int original = body.look.Valid.skin;
            int opposite = original <= 2 ? 4 : 0;
            skinBlock.SetVector("_MushroomSkin", new Vector4(opposite - original, tone, green, bald));
            skinBlock.SetVector("_MushroomStone", new Vector4(stone, cracks, 0, 0));
            if (cracks > 0) skinBlock.SetTexture("_CrackTex", StoneDamage.CrackTexture());
            body.Body.SetPropertyBlock(skinBlock);
            skinChanged = changed;
        }

        void RestoreSkin()
        {
            if (!body || !body.Body || skinBlock == null) return;
            body.Body.GetPropertyBlock(skinBlock);
            skinBlock.SetVector("_MushroomSkin", Vector4.zero);
            skinBlock.SetVector("_MushroomStone", Vector4.zero);
            body.Body.SetPropertyBlock(skinBlock);
            skinChanged = false;
        }
        void Flame(float level)
        {
            if (level <= 0) { if (flame) flame.SetActive(false); return; }
            var head = Bone("Head"); if (!head) return;
            if (!flame)
            {
                flame = new GameObject("Hothead flames");
                flame.transform.SetParent(head, false);
                var env = FindObjectOfType<CampsiteEnvironment>();
                var light = new GameObject("Flame light", typeof(Light)).GetComponent<Light>();
                light.transform.SetParent(flame.transform, false); light.type = LightType.Point; light.range = 4; light.color = new Color(1f, .55f, .24f);
                light.shadows = LightShadows.None;
                var fire = flame.AddComponent<Campfire>();
                fire.fireLight = light; fire.baseIntensity = 1.2f; fire.particleShader = env ? env.unlitShader : Shader.Find("Primal/PS1 Unlit");
                fire.smokeTex = Resources.Load<Texture2D>("Camp/smoke");
            }
            flame.SetActive(true);
            float size = body.transform.lossyScale.y;
            flame.transform.SetPositionAndRotation(head.position + Vector3.up * .14f * size * Mathf.Max(1, head.localScale.y / Mathf.Max(1e-4f, RestScale(head).y)), Quaternion.identity);
            flame.transform.localScale = Vector3.one * .45f * Mathf.Sqrt(level) * size * Mathf.Max(1, head.localScale.y / Mathf.Max(1e-4f, RestScale(head).y)) / Mathf.Max(1e-4f, head.lossyScale.y);
            flame.GetComponent<Campfire>().strength = Mathf.Clamp01(level * .68f);
        }

        void Glow(float level)
        {
            if (level <= 0) { if (glow) glow.enabled = false; return; }
            if (!glow)
            {
                var chest = Bone("Chest") ? Bone("Chest") : body.transform;
                glow = new GameObject("Radioactive glow", typeof(Light)).GetComponent<Light>();
                glow.transform.SetParent(chest, false);
                glow.type = LightType.Point; glow.color = new Color(.7f, 1f, .55f); glow.shadows = LightShadows.None;
                glow.renderMode = LightRenderMode.ForceVertex; // PS1 shader lights per vertex
            }
            glow.enabled = true; glow.range = 2 + 6 * level; glow.intensity = 2.5f * level * level;
        }

        void OnDisable()
        {
            if (body) body.transform.localScale = bodyScale == Vector3.zero ? Vector3.one : bodyScale;
            foreach (var pair in restScale) if (pair.Key) pair.Key.localScale = pair.Value;
            RestoreSkin();
            if (body) body.EffectVisibility = 1;
            if (flame) flame.SetActive(false);
            if (glow) glow.enabled = false;
            LockedPose = false;
            if (health && owner) { health.dozing = false; health.effectSpeed = 1; health.styptic = health.antiseptic = health.restorative = 0; }
            mirages?.Dispose();
            mirages = null;
        }

        GameplaySession session;
        void UpdateMirages()
        {
            if (!local || health.IsDead)
            {
                mirages?.Dispose();
                mirages = null;
                return;
            }

            float intensity = Level(MushroomProperty.Schizophrenic);
            if (mirages == null)
            {
                if (intensity <= .12f || !TryGetComponent(out LocalPlayerInput input) || !input.view) return;
                if (!session) session = FindObjectOfType<GameplaySession>();
                if (!session || !session.environment || !input.view.TryGetComponent(out Camera camera)) return;
                mirages = new MushroomMirages(camera, transform, session);
            }
            mirages.Update(intensity, Time.deltaTime);
        }
    }

    /// <summary>Sounds for mushroom effects, synthesised like the building sounds until recorded ones exist.</summary>
    internal static class MushroomSounds
    {
        static AudioClip fart, hic, bang;
        static ParticleSystem puffs;
        internal static AudioClip Fart => fart ? fart : fart = Make("Mushroom fart", .55f, t =>
            (Mathf.Sin(2 * Mathf.PI * (70 + 25 * Mathf.Sin(t * 31)) * t) * .6f + Noise() * .35f) * Envelope(t, .02f, .55f));
        internal static AudioClip Hic => hic ? hic : hic = Make("Mushroom hiccup", .16f, t =>
            Mathf.Sin(2 * Mathf.PI * (380 + 900 * t) * t) * Mathf.Exp(-t * 26) * .8f + Noise() * .15f * Mathf.Exp(-t * 60));
        internal static AudioClip Bang => bang ? bang : bang = Make("Mushroom burst", .5f, t =>
            (Noise() * .9f + Mathf.Sin(2 * Mathf.PI * 55 * t) * .5f) * Mathf.Exp(-t * 9));

        static System.Random rng = new System.Random(11);
        static float Noise() => (float)rng.NextDouble() * 2 - 1;
        static float Envelope(float t, float attack, float length) => Mathf.Clamp01(t / attack) * Mathf.Clamp01((length - t) / (length * .4f));

        static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            const int rate = 22050; int n = (int)(rate * seconds); var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)rate), -1, 1);
            var clip = AudioClip.Create(name, n, 1, rate, false); clip.SetData(data, 0); return clip;
        }

        internal static void Play(AudioClip clip, Vector3 at, float pitch, float volume)
        {
            var go = new GameObject("Mushroom sound"); go.transform.position = at;
            var src = go.AddComponent<AudioSource>(); src.clip = clip; src.spatialBlend = 1; src.minDistance = 2; src.maxDistance = 35; src.pitch = pitch;
            src.volume = Mathf.Clamp01(volume) * ChannelVolume.Get(AudioChannel.Effects); src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(.2f, pitch) + .1f);
        }

        internal static void Puff(Vector3 at, Vector3 direction, Color color, int count, float size = 1) =>
            Puff(ref puffs, at, direction, color, count, size);

        internal static void Puff(ref ParticleSystem emitter, Vector3 at, Vector3 direction, Color color, int count, float size)
        {
            if (!emitter)
            {
                var go = new GameObject("Mushroom puffs"); emitter = go.AddComponent<ParticleSystem>();
                emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = emitter.main; main.playOnAwake = false; main.loop = false; main.startLifetime = .8f; main.startSpeed = new ParticleSystem.MinMaxCurve(.4f, 1.6f);
                main.gravityModifier = -.05f; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 300;
                var emission = emitter.emission; emission.enabled = false;
                var shape = emitter.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35; shape.radius = .05f;
                var env = Object.FindObjectOfType<CampsiteEnvironment>();
                go.GetComponent<ParticleSystemRenderer>().sharedMaterial = new Material(env && env.unlitShader ? env.unlitShader : Shader.Find("Primal/PS1 Unlit")) { name = "Puffs", color = Color.white };
            }
            emitter.transform.position = at; emitter.transform.rotation = Quaternion.LookRotation(direction.sqrMagnitude > 0 ? direction : Vector3.up);
            var look = emitter.main; look.startColor = new ParticleSystem.MinMaxGradient(color * .8f, color * 1.2f);
            look.startSize = new ParticleSystem.MinMaxCurve(.05f * size, .12f * size);
            emitter.Emit(count);
        }
    }
}
