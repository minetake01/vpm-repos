using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>A prefab an override can be applied to, offered under the same rules as Unity's own Apply menu.</summary>
    internal sealed class ApplyTarget
    {
        public string PrefabPath { get; private set; }
        public string Label { get; private set; }

        /// <summary>Why this prefab cannot be chosen; null when it can.</summary>
        public string DisabledReason { get; private set; }

        public static List<ApplyTarget> Find(OverrideEntry entry)
        {
            var sources = entry.Structural != null ? StructuralSources(entry.Structural) : PropertySources(entry);
            return sources.Select((source, i) =>
            {
                var prefabRoot = GameObjectOf(source).transform.root.gameObject;
                return new ApplyTarget
                {
                    PrefabPath = AssetDatabase.GetAssetPath(source),
                    Label = i == sources.Count - 1
                        ? $"プレハブ '{prefabRoot.name}' に適用"
                        : $"プレハブ '{prefabRoot.name}' のオーバーライドとして適用",
                    DisabledReason = FindDisabledReason(entry, prefabRoot, AssetDatabase.GetAssetPath(source))
                };
            }).ToList();
        }

        /// <summary>Prefabs offered by every entry, so that one choice is valid for the whole selection.</summary>
        public static List<ApplyTarget> FindCommon(IReadOnlyList<OverrideEntry> entries)
        {
            if (entries.Count == 1) return Find(entries[0]);
            var perEntry = entries.Select(Find).ToList();
            return perEntry[0]
                .Select(first => perEntry.Select(list => list.Find(t => t.PrefabPath == first.PrefabPath)).ToList())
                .Where(matches => matches.All(match => match != null))
                .Select(matches => new ApplyTarget
                {
                    PrefabPath = matches[0].PrefabPath,
                    Label = $"プレハブ '{Path.GetFileNameWithoutExtension(matches[0].PrefabPath)}' に適用",
                    DisabledReason = matches.Select(m => m.DisabledReason).FirstOrDefault(reason => reason != null)
                }).ToList();
        }

        static List<Object> PropertySources(OverrideEntry entry)
        {
            var chain = Chain(PrefabUtility.GetCorrespondingObjectFromSource(entry.PropertyTarget));
            if (!(entry.PropertyTarget is Transform || entry.PropertyTarget is GameObject)) return chain;

            // The placement of a nested prefab belongs to the prefab containing it, not to the nested prefab itself.
            var innermostInstance = chain.Count >= 2 ? chain[chain.Count - 2] : entry.PropertyTarget;
            var property = new SerializedObject(innermostInstance).FindProperty(entry.PropertyPath);
            if (property == null || !property.isDefaultOverride) return chain;
            return chain.TakeWhile(source => GameObjectOf(source).transform.parent != null).ToList();
        }

        static List<Object> StructuralSources(PrefabOverride structural)
        {
            var chain = Chain(structural.GetAssetObject());
            // A nested prefab's root can be removed from its containers but not from its own asset.
            if (structural is RemovedGameObject && chain.Any(source => GameObjectOf(source).transform.parent == null))
                chain.RemoveAt(chain.Count - 1);
            return chain;
        }

        static List<Object> Chain(Object source)
        {
            var chain = new List<Object>();
            for (; source != null; source = PrefabUtility.GetCorrespondingObjectFromSource(source)) chain.Add(source);
            return chain;
        }

        static string FindDisabledReason(OverrideEntry entry, GameObject prefabRoot, string prefabPath)
        {
            if (PrefabUtility.IsPartOfImmutablePrefab(prefabRoot)) return "読み取り専用";
            if (!PrefabUtility.IsPartOfPrefabThatCanBeAppliedTo(prefabRoot)) return "見つからないスクリプトあり";
            if (entry.PropertyTarget != null && ReferencesOutside(entry, prefabPath)) return "プレハブ外を参照";
            return null;
        }

        static bool ReferencesOutside(OverrideEntry entry, string prefabPath)
        {
            var home = InstanceRootOf(entry.Owner, prefabPath);
            var property = entry.FindProperty();
            var end = property.GetEndProperty();
            do
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                var reference = property.objectReferenceValue;
                if (reference == null || EditorUtility.IsPersistent(reference)) continue;
                var go = GameObjectOf(reference);
                if (go == null || InstanceRootOf(go, prefabPath) != home) return true;
            } while (property.Next(true) && !SerializedProperty.EqualContents(property, end));
            return false;
        }

        static GameObject InstanceRootOf(GameObject go, string prefabPath)
        {
            // An object added in the scene has no counterpart in the prefab, so nothing there could refer to it.
            if (PrefabUtility.GetCorrespondingObjectFromSourceAtPath(go, prefabPath) == null) return null;
            for (var transform = go.transform; transform != null; transform = transform.parent)
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(transform.gameObject, prefabPath);
                if (source != null && source.transform.parent == null) return transform.gameObject;
            }
            return null;
        }

        static GameObject GameObjectOf(Object obj) => obj is Component component ? component.gameObject : obj as GameObject;
    }
}
