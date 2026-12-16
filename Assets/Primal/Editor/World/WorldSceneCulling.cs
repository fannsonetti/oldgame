using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    [FilePath("ProjectSettings/WorldSceneCulling.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class WorldSceneCullingSettings : ScriptableSingleton<WorldSceneCullingSettings>
    {
        public bool displayEntireWorld;
        [Min(0)] public float bushesAndFerns = 150, logsAndStumps = 200, rocks = 400, trees = 600;

        [MenuItem("PRIMAL/World/Scene Culling Settings")]
        static void SelectSettings() => Selection.activeObject = instance;

        void OnValidate()
        {
            Save(true);
            WorldSceneCulling.Invalidate();
            SceneView.RepaintAll();
        }
    }

    [InitializeOnLoad]
    static class WorldSceneCulling
    {
        sealed class Group
        {
            public Bounds bounds;
            public Renderer[] renderers;
            public bool[] original;
            public int category;
            public bool hidden;
        }

        static readonly List<Group> groups = new List<Group>();
        static bool dirty = true;

        static WorldSceneCulling()
        {
            Camera.onPreCull += Cull;
            RenderPipelineManager.beginCameraRendering += (context, camera) => Cull(camera);
            EditorApplication.hierarchyChanged += Invalidate;
            Undo.undoRedoPerformed += Invalidate;
            Undo.postprocessModifications += Modified;
            AssemblyReloadEvents.beforeAssemblyReload += Restore;
            EditorApplication.quitting += Restore;
            EditorApplication.playModeStateChanged += state => { Restore(); dirty = true; };
        }

        static UndoPropertyModification[] Modified(UndoPropertyModification[] changes)
        {
            foreach (var change in changes)
                if (change.currentValue.target is Transform) { Invalidate(); break; }
            return changes;
        }

        internal static void Invalidate() { Restore(); dirty = true; }

        static void Restore()
        {
            foreach (var group in groups)
                if (group.hidden)
                    for (int i = 0; i < group.renderers.Length; i++)
                        if (group.renderers[i]) group.renderers[i].forceRenderingOff = group.original[i];
            groups.Clear();
        }

        static void Rebuild()
        {
            Restore(); dirty = false;
            foreach (var region in Object.FindObjectsOfType<ScatterAuthoringRegion>())
                foreach (Transform child in region.transform)
                {
                    int category = child.name == "Bushes" || child.name == "Ferns" ? 0 :
                        child.name == "Logs" || child.name == "Stumps" ? 1 :
                        child.name == "Rocks" ? 2 : child.name == "Trees" ? 3 : -1;
                    if (category < 0) continue;
                    var renderers = child.GetComponentsInChildren<Renderer>(true);
                    if (renderers.Length == 0) continue;
                    var group = new Group { category = category, renderers = renderers, original = new bool[renderers.Length], bounds = renderers[0].bounds };
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        group.original[i] = renderers[i].forceRenderingOff;
                        group.bounds.Encapsulate(renderers[i].bounds);
                    }
                    groups.Add(group);
                }
        }

        static void Cull(Camera camera)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !camera || camera.cameraType != CameraType.SceneView) return;
            if (dirty) Rebuild();
            var settings = WorldSceneCullingSettings.instance;
            Vector3 position = camera.transform.position;
            foreach (var group in groups)
            {
                float distance = group.category == 0 ? settings.bushesAndFerns : group.category == 1 ? settings.logsAndStumps : group.category == 2 ? settings.rocks : settings.trees;
                bool hide = !settings.displayEntireWorld && group.bounds.SqrDistance(position) > distance * distance;
                if (hide == group.hidden) continue;
                for (int i = 0; i < group.renderers.Length; i++)
                    if (group.renderers[i]) group.renderers[i].forceRenderingOff = hide || group.original[i];
                group.hidden = hide;
            }
        }
    }
}
