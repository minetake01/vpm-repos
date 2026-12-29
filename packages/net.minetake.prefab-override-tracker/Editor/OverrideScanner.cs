using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Minetake.PrefabOverrideTracker.Editor
{
    internal static class OverrideScanner
    {
        const string BlendShapeWeights = "m_BlendShapeWeights";

        public static List<GameObject> FindInstanceRoots()
        {
            var roots = new List<GameObject>();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                roots.AddRange(scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Select(transform => transform.gameObject)
                    .Where(go => IsSaved(go) && PrefabUtility.IsOutermostPrefabInstanceRoot(go)
                                             && !PrefabUtility.IsPrefabAssetMissing(go)));
            }
            return roots;
        }

        public static List<OverrideEntry> ScanInstance(GameObject root)
        {
            var entries = new List<OverrideEntry>();

            foreach (var added in PrefabUtility.GetAddedGameObjects(root))
                if (IsSaved(added.instanceGameObject))
                    entries.Add(OverrideEntry.ForStructure(root, added.instanceGameObject, OverrideKind.Added,
                        "ゲームオブジェクト", added));
            foreach (var removed in PrefabUtility.GetRemovedGameObjects(root))
                entries.Add(OverrideEntry.ForStructure(root, removed.parentOfRemovedGameObjectInInstance,
                    OverrideKind.Removed, $"ゲームオブジェクト '{removed.assetGameObject.name}'", removed));
            foreach (var added in PrefabUtility.GetAddedComponents(root))
                if (IsSaved(added.instanceComponent))
                    entries.Add(OverrideEntry.ForStructure(root, added.instanceComponent.gameObject,
                        OverrideKind.Added, TypeLabel(added.instanceComponent), added));
            foreach (var removed in PrefabUtility.GetRemovedComponents(root))
                entries.Add(OverrideEntry.ForStructure(root, removed.containingInstanceGameObject,
                    OverrideKind.Removed, TypeLabel(removed.assetComponent), removed));

            foreach (var changed in PrefabUtility.GetObjectOverrides(root))
                CollectProperties(root, changed.instanceObject, entries);

            return entries;
        }

        static bool IsSaved(Object obj) => (obj.hideFlags & HideFlags.DontSaveInEditor) == 0;

        static void CollectProperties(GameObject root, Object target, List<OverrideEntry> entries)
        {
            var prefab = new SerializedObject(PrefabUtility.GetCorrespondingObjectFromSource(target));
            var visitedReferences = new HashSet<long>();
            var property = new SerializedObject(target).GetIterator();
            var enterChildren = true;

            while (property.Next(enterChildren))
            {
                enterChildren = false;
                if (!property.prefabOverride || property.isDefaultOverride) continue;

                var source = prefab.FindProperty(property.propertyPath);
                var isBlendShape = target is SkinnedMeshRenderer &&
                                   property.propertyPath.StartsWith(BlendShapeWeights, StringComparison.Ordinal);
                if (IsContainer(property, source, visitedReferences))
                {
                    // Unity cannot apply an element the prefab's array lacks, so a resized array is one override.
                    var resized = property.isArray && (source == null || source.arraySize != property.arraySize);
                    if (!resized || isBlendShape)
                    {
                        enterChildren = true;
                        continue;
                    }
                }

                // The weight array only grows to reach the last edited shape; a missing weight means 0.
                if (isBlendShape && property.propertyType == SerializedPropertyType.ArraySize) continue;

                entries.Add(OverrideEntry.ForProperty(root, property, Label(target, property),
                    isBlendShape && source == null ? "0" : PropertyValues.Format(source),
                    PropertyValues.Format(property),
                    FindAutomaticReason(root, target, property, source, isBlendShape)));
            }
        }

        static bool IsContainer(SerializedProperty property, SerializedProperty source, HashSet<long> visitedReferences)
        {
            if (property.propertyType == SerializedPropertyType.Generic) return true;
            return property.propertyType == SerializedPropertyType.ManagedReference
                   && source != null
                   && source.managedReferenceFullTypename == property.managedReferenceFullTypename
                   && visitedReferences.Add(property.managedReferenceId);
        }

        static string FindAutomaticReason(GameObject root, Object target, SerializedProperty property,
            SerializedProperty source, bool isBlendShape)
        {
            var owner = target is Component component ? component.gameObject : (GameObject)target;
            var rule = AutomaticRuleSettings.instance.Find(owner, target.GetType(), property.propertyPath);
            if (rule != null) return rule.description;
            if (target == root && property.propertyPath == "m_IsActive") return "シーンごとの表示状態";
            if (source == null) return isBlendShape && property.floatValue == 0 ? "プレハブと同じ値" : null;
            // Generic properties reach here only as resized arrays, which always differ.
            if (property.propertyType == SerializedPropertyType.Generic) return null;
            if (PropertyValues.AreSame(property, source, root)) return "プレハブと同じ値";
            if (PropertyValues.DiffersOnlyByNoise(property, source)) return "ごく小さな誤差";
            return null;
        }

        static string Label(Object target, SerializedProperty property)
        {
            var path = property.propertyPath;
            if (target is GameObject) return path == "m_IsActive" ? "アクティブ" : property.displayName;

            var weight = Regex.Match(path, @"^m_BlendShapeWeights\.Array\.data\[(\d+)\]$");
            if (target is SkinnedMeshRenderer renderer && weight.Success)
            {
                var index = int.Parse(weight.Groups[1].Value);
                var mesh = renderer.sharedMesh;
                var name = mesh != null && index < mesh.blendShapeCount ? mesh.GetBlendShapeName(index) : $"#{index}";
                return $"{TypeLabel(target)} › ブレンドシェイプ › {name}";
            }

            return PathLabel(target.GetType(), path);
        }

        public static string PathLabel(Type type, string path)
        {
            var names = Regex.Replace(path, @"\.Array\.data\[(\d*)\]", ".[$1]").Split('.')
                .Select(part => part.StartsWith("[") ? part : ObjectNames.NicifyVariableName(part));
            return $"{ObjectNames.NicifyVariableName(type.Name)} › {string.Join(" › ", names)}";
        }

        static string TypeLabel(Object target)
        {
            return target == null ? "見つからないスクリプト" : ObjectNames.NicifyVariableName(target.GetType().Name);
        }
    }
}
