using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Primal.Gameplay
{
    // These are presentation objects owned by one camera. They never spawn through the resource or animal fields.
    internal sealed class MushroomMirages : IDisposable
    {
        internal enum Kind { Watcher, Resource, Wildlife, Person }
        const float WatcherNear = 55, WatcherFar = 82, WatcherCooldown = 75, WatcherFade = .42f;

        sealed class Vision
        {
            public Kind kind;
            public GameObject root;
            public Renderer[] renderers;
            public Vector3 position, drift, scale;
            public float born, life, fade, nextCall;
            public AudioClip call;
            public AnimalDistortion animal;
            public Mesh personMesh;
            public List<Material> personMaterials;
        }

        readonly Camera camera;
        readonly Transform viewer;
        readonly GameplaySession session;
        readonly List<Vision> visions = new List<Vision>();
        readonly Plane[] planes = new Plane[6];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        Material silhouette;
        ParticleSystem dust;
        float next, nextWatcher;

        internal MushroomMirages(Camera camera, Transform viewer, GameplaySession session)
        {
            this.camera = camera;
            this.viewer = viewer;
            this.session = session;
            Camera.onPreCull += Cull;
            Camera.onPostRender += AfterRender;
        }

        internal void Cull(Camera renderingCamera) => SetVisible(renderingCamera == camera);
        void AfterRender(Camera renderingCamera) => SetVisible(false);
        void SetVisible(bool visible)
        {
            foreach (var vision in visions)
                foreach (var renderer in vision.renderers)
                    if (renderer) renderer.forceRenderingOff = !visible;
            if (dust && dust.TryGetComponent(out ParticleSystemRenderer particles)) particles.forceRenderingOff = !visible;
        }

        internal void RestorePose()
        {
            foreach (var vision in visions) vision.animal?.Restore();
        }

        internal void Update(float intensity, float dt)
        {
            if (!camera || !viewer || !session || !session.environment) return;
            if (intensity > .12f && Time.time >= next && visions.Count < 1 + Mathf.CeilToInt(intensity * 2))
            {
                next = Time.time + Random.Range(4f, 9f) / (.45f + intensity);
                bool haveFigure = visions.Exists(vision => IsFigure(vision.kind));
                TryPlace(ChooseKind(Random.value, Time.time >= nextWatcher, haveFigure), intensity);
            }

            for (int i = visions.Count - 1; i >= 0; i--)
            {
                var vision = visions[i];
                float age = Time.time - vision.born;
                bool watcher = vision.kind == Kind.Watcher;
                bool close = Vector3.Distance(viewer.position, vision.position) < (watcher ? 18 : vision.kind == Kind.Person ? 6 : 4.5f);
                if (close || age >= vision.life || intensity <= 0) vision.fade += dt / (watcher ? WatcherFade : 2.3f);
                if (vision.fade >= 1)
                {
                    MushroomSounds.Puff(ref dust, vision.position + Vector3.up * .65f, Vector3.up, new Color(.62f, .57f, .47f), 18, 1);
                    dust.GetComponent<ParticleSystemRenderer>().forceRenderingOff = true;
                    DestroyVision(vision);
                    visions.RemoveAt(i);
                    continue;
                }

                float dissolve = Mathf.SmoothStep(0, 1, vision.fade);
                if (vision.kind == Kind.Watcher)
                {
                    var face = Vector3.ProjectOnPlane(viewer.position - vision.position, Vector3.up);
                    if (face.sqrMagnitude > .001f)
                        vision.root.transform.rotation = Quaternion.RotateTowards(vision.root.transform.rotation, Quaternion.LookRotation(face), 90 * dt);
                }
                else if (vision.animal != null)
                {
                    var step = vision.position + vision.drift * (dt * (1 - dissolve));
                    step.y = session.environment.GroundHeight(step.x, step.z);
                    if (Mathf.Abs(step.y - vision.position.y) < .35f) vision.position = step;
                    vision.root.transform.position = vision.position;
                    vision.animal.Pose(age);
                }

                vision.root.transform.localScale = Vector3.Scale(vision.scale, new Vector3(1 + .17f * dissolve, 1 - .24f * dissolve, 1 + .17f * dissolve));
                if (!close && vision.call && Time.time >= vision.nextCall)
                {
                    vision.nextCall = Time.time + Random.Range(6f, 12f);
                    MushroomSounds.Play(vision.call, vision.position, .59f, .55f * (1 - dissolve));
                }
                float opacity = Mathf.SmoothStep(0, 1, age / (watcher ? .28f : 1.1f)) * (1 - dissolve);
                foreach (var renderer in vision.renderers)
                    if (renderer)
                    {
                        renderer.GetPropertyBlock(block);
                        block.SetFloat("_CameraVisibility", opacity);
                        renderer.SetPropertyBlock(block);
                    }
            }
        }

        static bool IsFigure(Kind kind) => kind == Kind.Watcher || kind == Kind.Person;

        internal static Kind ChooseKind(float roll, bool watcherReady, bool haveFigure)
        {
            if (!haveFigure)
            {
                if (roll < .065f && watcherReady) return Kind.Watcher;
                if (roll >= .065f && roll < .22f) return Kind.Person;
            }
            return roll < .58f ? Kind.Resource : Kind.Wildlife;
        }

        void TryPlace(Kind kind, float intensity)
        {
            var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f) forward = viewer.forward;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                float angle = kind == Kind.Resource ? Random.Range(105f, 180f) * (Random.value < .5f ? -1 : 1)
                    : kind == Kind.Watcher ? Random.Range(-31f, 31f) : Random.Range(-48f, 48f);
                var direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                float distance = kind switch
                {
                    Kind.Watcher => Random.Range(WatcherNear, WatcherFar),
                    Kind.Person => Random.Range(23f, 39f),
                    Kind.Resource => Random.Range(12f, 23f),
                    _ => Random.Range(14f, 25f)
                };
                var spot = viewer.position + direction * distance;
                if (!Physics.Raycast(spot + Vector3.up * 25, Vector3.down, out var ground, 60, 1, QueryTriggerInteraction.Ignore)) continue;
                spot = ground.point;
                if ((Terrain.activeTerrain && spot.y <= MapPanel.SeaLevel + .8f) || ground.normal.y < .86f) continue;
                if (Physics.CheckSphere(spot + Vector3.up, kind == Kind.Resource ? .85f : .46f, 1, QueryTriggerInteraction.Ignore)) continue;
                if (IsFigure(kind) && Physics.Linecast(camera.transform.position, spot + Vector3.up * 1.3f, 1, QueryTriggerInteraction.Ignore)) continue;
                if (TryAdd(kind, spot, intensity)) return;
            }
        }

        internal GameObject TryAdd(Kind kind, Vector3 position, float intensity, AnimalSpecies species = null)
        {
            var direction = Vector3.ProjectOnPlane(viewer.position - position, Vector3.up);
            if (kind == Kind.Watcher && (Time.time < nextWatcher || direction.sqrMagnitude < WatcherNear * WatcherNear)) return null;
            AudioClip call = null;
            AnimalDistortion animal = null;
            Mesh personMesh = null;
            List<Material> personMaterials = null;
            var terrain = Terrain.activeTerrain;
            var biome = terrain ? Biomes.At(terrain, position) : Biomes.All[Biomes.Woodland];
            GameObject root;
            switch (kind)
            {
                case Kind.Watcher:
                case Kind.Person: root = Figure(kind, out personMesh, out personMaterials); break;
                case Kind.Resource: root = Resource(biome); break;
                default: root = Wildlife(species ? species : ChooseSpecies(biome), intensity, out animal, out call); break;
            }
            if (!root) return null;
            var facing = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            if (kind != Kind.Watcher) facing *= Quaternion.Euler(0, Random.Range(55f, 125f), 0);
            root.transform.SetPositionAndRotation(position, facing);
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0 || kind == Kind.Resource && InView(renderers))
            {
                DisposeFigure(personMesh, personMaterials);
                Object.Destroy(root);
                return null;
            }
            foreach (var renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.forceRenderingOff = true;
                renderer.GetPropertyBlock(block);
                block.SetFloat("_CameraVisibility", kind == Kind.Resource ? 1 : 0);
                renderer.SetPropertyBlock(block);
            }
            if (kind == Kind.Watcher) nextWatcher = Time.time + WatcherCooldown;
            visions.Add(new Vision
            {
                kind = kind, root = root, renderers = renderers, position = position, scale = root.transform.localScale,
                born = Time.time - (kind == Kind.Resource ? 1.1f : 0),
                life = kind == Kind.Watcher ? Random.Range(2f, 3.4f) : Random.Range(12f, 19f) * (1 + .36f * intensity),
                animal = animal, call = call, personMesh = personMesh, personMaterials = personMaterials, nextCall = Time.time + Random.Range(2f, 6f),
                drift = animal == null ? Vector3.zero : root.transform.forward * animal.Drift
            });
            return root;
        }

        bool InView(Renderer[] renderers)
        {
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            foreach (var renderer in renderers)
                if (GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) return true;
            return false;
        }

        GameObject Figure(Kind kind, out Mesh mesh, out List<Material> ownedMaterials)
        {
            mesh = null;
            ownedMaterials = null;
            bool watcher = kind == Kind.Watcher;
            var character = watcher || Random.value < .5f ? CharacterKind.Caveman : CharacterKind.Cavewoman;
            int index = (int)character;
            if (session.characters == null || index >= session.characters.Length) return null;
            var entry = session.characters[index];
            if (entry == null || !entry.model || !session.characterShader) return null;
            var appearance = watcher ? default : new CharacterAppearance(Random.Range(0, 5), Random.Range(0, 3), Random.Range(0, 4));
            var prefab = appearance.Model(character, entry.model);
            Material skin = null;
            if (watcher && !silhouette)
            {
                silhouette = new Material(session.characterShader) { name = "Mirage silhouette" };
                silhouette.SetFloat("_MirageSilhouette", 1);
            }
            else if (!watcher)
            {
                skin = new Material(session.characterShader) { name = "Mirage survivor" };
                appearance.Apply(skin, character);
                skin.SetFloat("_ActorDetail", 1);
                ownedMaterials = new List<Material> { skin };
            }
            var rig = DisplayRig(prefab);
            rig.transform.localPosition = Vector3.zero;
            rig.transform.localRotation = Quaternion.Euler(0, entry.yawOffset, 0);
            foreach (var animator in rig.GetComponentsInChildren<Animator>()) animator.enabled = false;
            foreach (var animation in rig.GetComponentsInChildren<Animation>())
            {
                AnimationState idle = null;
                foreach (AnimationState state in animation)
                    if (state.name.Contains("Idle") && (idle == null || state.name.Length < idle.name.Length)) idle = state;
                if (idle != null) idle.clip.SampleAnimation(animation.gameObject, 0);
                animation.enabled = false;
            }
            if (!watcher)
            {
                var worn = CharacterOutfit.For(character);
                if (character == CharacterKind.Caveman) worn |= Outfit.HideVest;
                CharacterOutfit.Show(rig.GetComponentInChildren<SkinnedMeshRenderer>(), skin, character, appearance, worn);
            }

            // Bake the stationary silhouette once, then normalize the actual vertices in one space.
            // Scaling the live skinned rig after baking can make Unity reapply the import scale.
            var parts = new List<CombineInstance>();
            var samples = new List<Mesh>();
            var materials = new List<Material>();
            foreach (var renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var sample = new Mesh();
                samples.Add(sample);
                renderer.BakeMesh(sample, false);
                var material = watcher ? silhouette : skin;
                if (!watcher)
                {
                    renderer.GetPropertyBlock(block);
                    if (block.GetFloat("_Cloth") > .5f)
                    {
                        material = new Material(skin) { name = "Mirage clothing" };
                        material.SetFloat("_Cloth", 1);
                        material.SetTexture("_ClothTex", block.GetTexture("_ClothTex"));
                        ownedMaterials.Add(material);
                    }
                }
                for (int i = 0; i < sample.subMeshCount; i++)
                {
                    parts.Add(new CombineInstance { mesh = sample, subMeshIndex = i, transform = renderer.localToWorldMatrix });
                    materials.Add(material);
                }
            }
            Object.Destroy(rig);
            if (parts.Count == 0)
            {
                foreach (var sample in samples) Object.Destroy(sample);
                DisposeFigure(null, ownedMaterials);
                return null;
            }
            mesh = new Mesh { name = watcher ? "Watcher silhouette" : "Mirage survivor", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), watcher);
            foreach (var sample in samples) Object.Destroy(sample);
            var bounds = mesh.bounds;
            if (bounds.size.y <= .001f)
            {
                DisposeFigure(mesh, ownedMaterials);
                mesh = null;
                return null;
            }
            var vertices = mesh.vertices;
            var feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - feet) * (1.76f / bounds.size.y);
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            var root = new GameObject(watcher ? "Apparition (watcher)" : "Apparition (survivor)", typeof(MeshFilter), typeof(MeshRenderer));
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            root.GetComponent<MeshRenderer>().sharedMaterials = watcher ? new[] { silhouette } : materials.ToArray();
            return root;
        }

        static GameObject Resource(Biome biome)
        {
            string group = biome.trees < .015f || Random.value < .3f ? "Rock"
                : biome.acacia > .4f ? "Acacia" : biome.tall > .4f ? "Tall" : Random.value < biome.pine ? "Pine" : "Broadleaf";
            float scale = Random.Range(.78f, 1.07f);
            int index = Array.IndexOf(Biomes.All, biome);
            string model = EnvironmentModels.Slots(group)[EnvironmentModels.Pick(group, index, scale, Random.Range(0, 1000))];
            var prefab = EnvironmentModels.Load(model);
            if (!prefab) return null;
            var root = new GameObject("Apparition (false resource)");
            foreach (var mesh in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (!mesh.sharedMesh || !mesh.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled) continue;
                bool lod = false;
                for (var part = mesh.transform; part != prefab.transform && part; part = part.parent)
                    lod |= TreeLod.IsLod(part.name);
                if (lod) continue;
                var copy = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                copy.transform.SetParent(root.transform, false);
                copy.transform.SetLocalPositionAndRotation(mesh.transform.position - prefab.transform.position, mesh.transform.rotation);
                copy.transform.localScale = mesh.transform.lossyScale;
                copy.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                copy.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            root.transform.localScale = Vector3.one * scale;
            return root;
        }

        AnimalSpecies ChooseSpecies(Biome biome)
        {
            var kinds = session.Animals ? session.Animals.species : null;
            if (kinds == null || kinds.Length == 0) return null;
            float total = 0;
            AnimalSpecies chosen = null;
            foreach (var kind in kinds)
            {
                if (!kind || !kind.prefab || kind.body.hitboxes.Length == 0) continue;
                float weight = kind.population.ForBiome(biome.name).weight;
                total += weight;
                if (weight > 0 && Random.value * total < weight) chosen = kind;
            }
            return chosen;
        }

        static GameObject Wildlife(AnimalSpecies species, float intensity, out AnimalDistortion animal, out AudioClip call)
        {
            animal = null;
            call = null;
            if (!species || !species.prefab) return null;
            var root = DisplayRig(species.prefab);
            root.name = "Apparition (distorted " + species.displayName + ")";
            animal = new AnimalDistortion(root, species, intensity);
            if (species.voice?.calls?.Length > 0) call = species.voice.calls[Random.Range(0, species.voice.calls.Length)];
            return root;
        }

        static GameObject DisplayRig(GameObject prefab)
        {
            // Keep scripts and colliders inactive while stripping the authored gameplay components.
            var holder = new GameObject("Mirage rig setup");
            holder.SetActive(false);
            var rig = Object.Instantiate(prefab, holder.transform);
            foreach (var part in rig.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(part);
            foreach (var part in rig.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(part);
            foreach (var part in rig.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(part);
            foreach (var part in rig.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(part);
            foreach (var part in rig.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(part);
            rig.transform.SetParent(null, false);
            Object.Destroy(holder);
            return rig;
        }

        static void DestroyVision(Vision vision)
        {
            DisposeFigure(vision.personMesh, vision.personMaterials);
            if (vision.root)
            {
                vision.root.SetActive(false);
                Object.Destroy(vision.root);
            }
        }

        static void DisposeFigure(Mesh mesh, List<Material> materials)
        {
            if (mesh) Object.Destroy(mesh);
            if (materials != null)
                foreach (var material in materials) Object.Destroy(material);
        }

        public void Dispose()
        {
            Camera.onPreCull -= Cull;
            Camera.onPostRender -= AfterRender;
            foreach (var vision in visions) DestroyVision(vision);
            visions.Clear();
            if (silhouette) Object.Destroy(silhouette);
            if (dust)
            {
                Object.Destroy(dust.GetComponent<ParticleSystemRenderer>().sharedMaterial);
                Object.Destroy(dust.gameObject);
            }
        }

        sealed class AnimalDistortion
        {
            readonly List<(Transform bone, Transform tip, bool rotate)> joints = new List<(Transform, Transform, bool)>();
            readonly List<(Transform bone, Vector3 scale, Quaternion rotation)> previous = new List<(Transform, Vector3, Quaternion)>();
            readonly Animator animator;
            readonly float severity;
            readonly float direction = Random.value < .5f ? -1 : 1;
            public float Drift { get; }

            internal AnimalDistortion(GameObject root, AnimalSpecies species, float intensity)
            {
                severity = Mathf.Clamp(.75f + .47f * intensity, .85f, 1.7f);
                var bones = new Dictionary<string, Transform>();
                foreach (var bone in root.GetComponentsInChildren<Transform>()) bones[bone.name] = bone;
                if (bones.TryGetValue("Head", out var head)) joints.Add((head, null, true));
                bool forelegs = Random.value < .5f;
                foreach (var hitbox in species.body.hitboxes)
                {
                    if ((uint)hitbox.region >= species.anatomy.regions.Length) continue;
                    var region = species.anatomy.regions[hitbox.region].kind;
                    if (region != AnimalRegionKind.Limb && region != AnimalRegionKind.Mobility) continue;
                    if (forelegs != (hitbox.bone.Contains("Arm") || hitbox.bone.Contains("Fore")) && intensity < 1.35f) continue;
                    if (bones.TryGetValue(hitbox.bone, out var bone) && bones.TryGetValue(hitbox.to, out var tip) && tip.parent == bone)
                        joints.Add((bone, tip, false));
                }

                animator = root.GetComponentInChildren<Animator>();
                Drift = direction * Random.Range(.34f, .78f);
                if (!animator || !animator.runtimeAnimatorController) return;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                bool frozenGait = Random.value < .35f;
                foreach (var parameter in animator.parameters)
                {
                    if (parameter.name == "Speed" && parameter.type == AnimatorControllerParameterType.Float)
                        animator.SetFloat(parameter.nameHash, frozenGait ? 0 : species.animation.runClipSpeed);
                    if (parameter.name == "Resting" && parameter.type == AnimatorControllerParameterType.Bool)
                        animator.SetBool(parameter.nameHash, frozenGait);
                }
                animator.speed = frozenGait ? .45f : Random.Range(1.2f, 1.65f);
            }

            internal void Pose(float age)
            {
                foreach (var (bone, tip, rotate) in joints)
                {
                    previous.Add((bone, bone.localScale, bone.localRotation));
                    if (rotate)
                    {
                        bone.localRotation *= Quaternion.Euler(24 * Mathf.Sin(age * 2), direction * 36 * severity, 56 * severity);
                        continue;
                    }
                    var line = tip.localPosition;
                    var weights = new Vector3(Mathf.Abs(line.x), Mathf.Abs(line.y), Mathf.Abs(line.z)).normalized;
                    bone.localScale = Vector3.Scale(bone.localScale, Vector3.one + weights * (.42f * severity));
                }
            }

            internal void Restore()
            {
                foreach (var (bone, scale, rotation) in previous)
                    if (bone) { bone.localScale = scale; bone.localRotation = rotation; }
                previous.Clear();
            }
        }
    }
}
