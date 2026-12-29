using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Minetake.PrefabOverrideTracker.Editor
{
    internal enum OverrideKind
    {
        Property,
        Added,
        Removed
    }

    /// <summary>One override on a prefab instance, at the granularity at which it is applied or reverted.</summary>
    internal sealed class OverrideEntry
    {
        public GameObject InstanceRoot { get; private set; }
        public GameObject Owner { get; private set; }
        public OverrideKind Kind { get; private set; }
        public string Label { get; private set; }
        public string PrefabValue { get; private set; }
        public string SceneValue { get; private set; }

        /// <summary>Why the override counts as automatic; null for a manual edit.</summary>
        public string AutomaticReason { get; private set; }

        public Object PropertyTarget { get; private set; }
        public string PropertyPath { get; private set; }
        public PrefabOverride Structural { get; private set; }

        public bool IsAutomatic => AutomaticReason != null;

        public static OverrideEntry ForProperty(GameObject root, SerializedProperty property, string label,
            string prefabValue, string sceneValue, string automaticReason)
        {
            var target = property.serializedObject.targetObject;
            return new OverrideEntry
            {
                InstanceRoot = root,
                Owner = target is Component component ? component.gameObject : (GameObject)target,
                Kind = OverrideKind.Property,
                Label = label,
                PrefabValue = prefabValue,
                SceneValue = sceneValue,
                AutomaticReason = automaticReason,
                PropertyTarget = target,
                PropertyPath = property.propertyPath
            };
        }

        public static OverrideEntry ForStructure(GameObject root, GameObject owner, OverrideKind kind, string label,
            PrefabOverride structural)
        {
            return new OverrideEntry
            {
                InstanceRoot = root,
                Owner = owner,
                Kind = kind,
                Label = label,
                PrefabValue = kind == OverrideKind.Added ? "なし" : "あり",
                SceneValue = kind == OverrideKind.Added ? "追加" : "削除",
                Structural = structural
            };
        }

        public SerializedProperty FindProperty()
        {
            return new SerializedObject(PropertyTarget).FindProperty(PropertyPath)
                   ?? throw new InvalidOperationException($"'{PropertyTarget}' に '{PropertyPath}' がありません。");
        }

        public void Apply(string prefabPath)
        {
            if (Structural != null) Structural.Apply(prefabPath, InteractionMode.UserAction);
            else PrefabUtility.ApplyPropertyOverride(FindProperty(), prefabPath, InteractionMode.UserAction);
        }

        public void Revert()
        {
            if (Structural != null) Structural.Revert(InteractionMode.UserAction);
            else PrefabUtility.RevertPropertyOverride(FindProperty(), InteractionMode.UserAction);
        }
    }
}
