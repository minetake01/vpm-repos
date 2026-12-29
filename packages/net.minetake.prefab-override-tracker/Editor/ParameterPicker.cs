using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Searchable tree of component types and their parameters, taken from the components actually in use.</summary>
    internal sealed class ParameterPicker : AdvancedDropdown
    {
        // Unity's own bookkeeping, which is never reported as an override.
        static readonly HashSet<string> Internal = new()
        {
            "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject",
            "m_Component", "m_Father", "m_Children", "m_Script", "m_EditorHideFlags", "m_EditorClassIdentifier"
        };

        static readonly HashSet<string> PlainElementTypes = new()
            { "int", "uint", "long", "ulong", "short", "ushort", "byte", "sbyte", "char", "bool", "float", "double", "string", "Enum" };

        sealed class ParameterItem : AdvancedDropdownItem
        {
            public readonly Type TargetType;
            public readonly string Path;

            public ParameterItem(string name, Type targetType, string path) : base(name)
            {
                TargetType = targetType;
                Path = path;
            }
        }

        readonly GameObject branch;
        readonly Action<Type, string> onChosen;

        /// <param name="branch">Limits the types to those on this object and below; null for all open scenes.</param>
        public ParameterPicker(GameObject branch, Action<Type, string> onChosen) : base(new AdvancedDropdownState())
        {
            this.branch = branch;
            this.onChosen = onChosen;
            minimumSize = new Vector2(320, 400);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem("コンポーネントの種類");
            var types = Tops().SelectMany(top => top.GetComponentsInChildren<Component>(true))
                // A component whose script is missing is null and has no parameters to list.
                .Where(component => component != null)
                .SelectMany(component => component is Transform
                    ? new Object[] { component.gameObject, component }
                    : new Object[] { component })
                .GroupBy(target => target.GetType())
                .OrderBy(group => ObjectNames.NicifyVariableName(group.Key.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var type in types)
            {
                var samples = type.ToList();
                var group = new AdvancedDropdownItem(ObjectNames.NicifyVariableName(type.Key.Name));
                var property = new SerializedObject(samples[0]).GetIterator();
                for (var more = property.Next(true); more; more = property.Next(false))
                    if (!Internal.Contains(property.propertyPath))
                        AddParameter(group, type.Key, property, samples);
                root.AddChild(group);
            }
            return root;
        }

        IEnumerable<GameObject> Tops()
        {
            if (branch != null) return new[] { branch };
            return Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(scene => scene.isLoaded).SelectMany(scene => scene.GetRootGameObjects());
        }

        static void AddParameter(AdvancedDropdownItem parent, Type type, SerializedProperty property, List<Object> samples)
        {
            var children = ChildrenOf(property, samples).ToList();
            if (children.Count == 0)
            {
                parent.AddChild(new ParameterItem(property.displayName, type, property.propertyPath));
                return;
            }

            var group = new AdvancedDropdownItem(property.displayName);
            group.AddChild(new ParameterItem($"{property.displayName}（全体）", type, property.propertyPath));
            foreach (var child in children) AddParameter(group, type, child, samples);
            parent.AddChild(group);
        }

        static IEnumerable<SerializedProperty> ChildrenOf(SerializedProperty property, List<Object> samples)
        {
            if (property.propertyType != SerializedPropertyType.Generic) yield break;
            var container = property.isArray ? FindElement(property, samples) : property.Copy();
            if (container == null || container.propertyType != SerializedPropertyType.Generic) yield break;

            var end = container.GetEndProperty();
            var child = container.Copy();
            for (var more = child.Next(true); more && !SerializedProperty.EqualContents(child, end); more = child.Next(false))
                yield return child.Copy();
        }

        // A rule covers every element of an array, so any one element stands for all of them.
        static SerializedProperty FindElement(SerializedProperty array, List<Object> samples)
        {
            if (array.arraySize > 0) return array.GetArrayElementAtIndex(0);
            if (PlainElementTypes.Contains(array.arrayElementType) || array.arrayElementType.StartsWith("PPtr<")) return null;
            return samples.Select(sample => new SerializedObject(sample).FindProperty(array.propertyPath))
                .FirstOrDefault(other => other != null && other.arraySize > 0)?.GetArrayElementAtIndex(0);
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            var parameter = (ParameterItem)item;
            onChosen(parameter.TargetType, parameter.Path);
        }
    }
}
