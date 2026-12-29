using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Applies or reverts several overrides in an order that never breaks a component's requirements.</summary>
    internal static class OverrideBatch
    {
        public static void Apply(IEnumerable<OverrideEntry> entries, string prefabPath)
        {
            var all = entries.ToList();
            // Removals go first so that a replaced component never exists twice; properties go last because they may
            // refer to objects added by the same batch.
            var ordered = RequirementsFirst(Of<RemovedComponent>(all)).AsEnumerable().Reverse()
                .Concat(RequirementsFirst(Of<AddedComponent>(all)))
                .Concat(GameObjectsOf(all))
                .Concat(PropertiesOf(all)).ToList();
            foreach (var entry in ordered) entry.Apply(prefabPath);
        }

        public static void Revert(IEnumerable<OverrideEntry> entries)
        {
            var all = entries.ToList();
            var ordered = PropertiesOf(all)
                .Concat(GameObjectsOf(all))
                .Concat(RequirementsFirst(Of<AddedComponent>(all)).AsEnumerable().Reverse())
                .Concat(RequirementsFirst(Of<RemovedComponent>(all))).ToList();
            foreach (var entry in ordered) entry.Revert();
        }

        static List<OverrideEntry> Of<T>(IEnumerable<OverrideEntry> entries) where T : PrefabOverride =>
            entries.Where(entry => entry.Structural is T).ToList();

        static IEnumerable<OverrideEntry> GameObjectsOf(IEnumerable<OverrideEntry> entries) =>
            entries.Where(entry => entry.Structural is AddedGameObject || entry.Structural is RemovedGameObject);

        static IEnumerable<OverrideEntry> PropertiesOf(IEnumerable<OverrideEntry> entries) =>
            entries.Where(entry => entry.Structural == null);
        static List<OverrideEntry> RequirementsFirst(List<OverrideEntry> entries)
        {
            var sorted = new List<OverrideEntry>();
            var visited = new HashSet<OverrideEntry>();
            foreach (var entry in entries) Visit(entry);
            return sorted;

            void Visit(OverrideEntry entry)
            {
                if (!visited.Add(entry)) return;
                foreach (var other in entries)
                    if (other.Owner == entry.Owner && Requires(ComponentOf(entry), ComponentOf(other)))
                        Visit(other);
                sorted.Add(entry);
            }
        }

        static Component ComponentOf(OverrideEntry entry)
        {
            return entry.Structural is AddedComponent added
                ? added.instanceComponent
                : ((RemovedComponent)entry.Structural).assetComponent;
        }

        static bool Requires(Component component, Component other)
        {
            // A component whose script is missing has no type to ask.
            if (component == null || other == null) return false;
            return component.GetType().GetCustomAttributes(typeof(RequireComponent), true).Cast<RequireComponent>()
                .SelectMany(attribute => new[] { attribute.m_Type0, attribute.m_Type1, attribute.m_Type2 })
                .Any(type => type != null && type.IsInstanceOfType(other));
        }
    }
}
