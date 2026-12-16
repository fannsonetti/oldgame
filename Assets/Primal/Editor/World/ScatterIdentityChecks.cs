using System;
using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    [InitializeOnLoad]
    static class ScatterIdentityChecks
    {
        static ScatterIdentityChecks()
        {
            EditorApplication.hierarchyChanged += QueueCheck;
            EditorApplication.playModeStateChanged += state => { if (state == PlayModeStateChange.ExitingEditMode) Check(); };
        }

        static void QueueCheck()
        {
            EditorApplication.delayCall -= Check;
            EditorApplication.delayCall += Check;
        }

        internal static void Check()
        {
            if (EditorApplication.isPlaying) return;
            var ids = new HashSet<int>();
            foreach (var region in UnityEngine.Object.FindObjectsOfType<ScatterAuthoringRegion>())
            foreach (var item in region.GetComponentsInChildren<ScatterAuthoringItem>(true))
            {
                if (item.id >= 100000000 && ids.Add(item.id)) continue;
                Undo.RecordObject(item, "Assign scatter identity");
                do { item.id = 300000000 + (Guid.NewGuid().GetHashCode() & int.MaxValue) % 1000000000; } while (!ids.Add(item.id));
                EditorUtility.SetDirty(item);
                EditorSceneManager.MarkSceneDirty(item.gameObject.scene);
            }
        }
    }

    sealed class ScatterIdentitySaveCheck : AssetModificationProcessor
    {
        static string[] OnWillSaveAssets(string[] paths)
        {
            ScatterIdentityChecks.Check();
            return paths;
        }
    }
}
