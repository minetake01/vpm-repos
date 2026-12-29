using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>
    /// A branch of a prefab's hierarchy, named by its top object in the prefab asset. It covers that branch in every
    /// instance of the prefab and of the prefabs built on it.
    /// </summary>
    internal static class PrefabScope
    {
        /// <summary>The object as it exists in each prefab it comes from, from the most specific prefab to the original.</summary>
        public static List<GameObject> LevelsOf(GameObject go)
        {
            var levels = new List<GameObject>();
            var level = EditorUtility.IsPersistent(go) ? go : PrefabUtility.GetCorrespondingObjectFromSource(go);
            for (; level != null; level = PrefabUtility.GetCorrespondingObjectFromSource(level)) levels.Add(level);
            return levels;
        }

        public static bool Contains(GameObject top, GameObject go)
        {
            for (var transform = go.transform; transform != null; transform = transform.parent)
                if (LevelsOf(transform.gameObject).Contains(top))
                    return true;
            return false;
        }

        public static string Label(GameObject top)
        {
            var root = top.transform.root.gameObject;
            return top == root ? $"プレハブ '{root.name}' 全体" : $"プレハブ '{root.name}' の '{top.name}' 以下";
        }
    }
}
