using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Searchable list of every parameter on a GameObject and its components.</summary>
    internal sealed class ParameterPicker : AdvancedDropdown
    {
        // Unity's own bookkeeping, which is never reported as an override.
        static readonly HashSet<string> Internal = new()
        {
            "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject",
            "m_Component", "m_Father", "m_Children", "m_Script", "m_EditorHideFlags", "m_EditorClassIdentifier"
        };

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

        readonly GameObject source;
        readonly Action<AutomaticRule> onChosen;

        public ParameterPicker(GameObject source, Action<AutomaticRule> onChosen) : base(new AdvancedDropdownState())
        {
            this.source = source;
            this.onChosen = onChosen;
            minimumSize = new Vector2(300, 360);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem(source.name);
            var targets = new Object[] { source }
                // A component whose script is missing is null and has no parameters to list.
                .Concat(source.GetComponents<Component>().Where(component => component != null))
                .GroupBy(target => target.GetType()).Select(group => group.First());
            foreach (var target in targets)
            {
                var type = target.GetType();
                var group = new AdvancedDropdownItem(ObjectNames.NicifyVariableName(type.Name));
                var property = new SerializedObject(target).GetIterator();
                for (var more = property.Next(true); more; more = property.Next(false))
                    if (!Internal.Contains(property.propertyPath))
                        AddParameter(group, type, property);
                root.AddChild(group);
            }
            return root;
        }

        static void AddParameter(AdvancedDropdownItem parent, Type type, SerializedProperty property)
        {
            var children = ChildrenOf(property).ToList();
            if (children.Count == 0)
            {
                parent.AddChild(new ParameterItem(property.displayName, type, property.propertyPath));
                return;
            }

            var group = new AdvancedDropdownItem(property.displayName);
            group.AddChild(new ParameterItem($"{property.displayName}（全体）", type, property.propertyPath));
            foreach (var child in children) AddParameter(group, type, child);
            parent.AddChild(group);
        }

        // A rule covers every element of an array, so the first element stands for all of them.
        static IEnumerable<SerializedProperty> ChildrenOf(SerializedProperty property)
        {
            if (property.propertyType != SerializedPropertyType.Generic) yield break;
            var container = property.Copy();
            if (property.isArray)
            {
                if (property.arraySize == 0) yield break;
                container = property.GetArrayElementAtIndex(0);
                if (container.propertyType != SerializedPropertyType.Generic) yield break;
            }

            var end = container.GetEndProperty();
            var child = container.Copy();
            for (var more = child.Next(true); more && !SerializedProperty.EqualContents(child, end); more = child.Next(false))
                yield return child.Copy();
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            var parameter = (ParameterItem)item;
            onChosen(AutomaticRule.ForParameter(parameter.TargetType, parameter.Path));
        }
    }
}
