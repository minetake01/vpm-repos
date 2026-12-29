using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Finds the prefabs that a change to one prefab can reach.</summary>
    internal sealed class PrefabDependents : AssetPostprocessor
    {
        static readonly Dictionary<string, string[]> DirectDependencies = new();

        public static List<string> Find(string prefabPath)
        {
            var dependents = new Dictionary<string, List<string>>();
            foreach (var path in AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                if (!DirectDependencies.TryGetValue(path, out var dependencies))
                    DirectDependencies[path] = dependencies = AssetDatabase.GetDependencies(path, false)
                        .Where(dependency => dependency != path && IsPrefab(dependency)).ToArray();
                foreach (var dependency in dependencies)
                {
                    if (!dependents.TryGetValue(dependency, out var list)) dependents[dependency] = list = new List<string>();
                    list.Add(path);
                }
            }

            var reached = new HashSet<string> { prefabPath };
            var queue = new Queue<string>(reached);
            while (queue.Count > 0)
                if (dependents.TryGetValue(queue.Dequeue(), out var next))
                    foreach (var path in next.Where(reached.Add))
                        queue.Enqueue(path);
            reached.Remove(prefabPath);
            return reached.OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        static bool IsPrefab(string path) => path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            // A move changes the paths recorded for every prefab that depends on the moved one.
            if (moved.Any(IsPrefab)) DirectDependencies.Clear();
            foreach (var path in imported.Concat(deleted)) DirectDependencies.Remove(path);
        }
    }
}
