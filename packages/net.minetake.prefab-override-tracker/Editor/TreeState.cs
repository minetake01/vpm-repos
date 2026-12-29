using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Keeps the foldouts and the selection of a tree when its items are replaced.</summary>
    internal sealed class TreeState<T>
    {
        readonly MultiColumnTreeView tree;
        readonly HashSet<int> collapsedIds = new();

#if UNITY_6000_0_OR_NEWER
        public TreeState(MultiColumnTreeView tree)
        {
            this.tree = tree;
            tree.itemExpandedChanged += change =>
            {
                if (change.isExpanded) collapsedIds.Remove(change.id);
                else collapsedIds.Add(change.id);
            };
        }

        List<int> SelectedIds() => tree.selectedIds.ToList();

        bool Exists(int id) => tree.viewController.Exists(id);
#else
        // Unity 2022.3 reports neither foldout changes nor selected ids, so both are read back from the tree.
        List<int> shownGroupIds = new();

        public TreeState(MultiColumnTreeView tree)
        {
            this.tree = tree;
            // The tree rejects typed selection queries until it has been given items of that type.
            tree.SetRootItems(new List<TreeViewItemData<T>>());
        }

        void ReadFoldouts()
        {
            foreach (var id in shownGroupIds)
            {
                if (tree.IsExpanded(id)) collapsedIds.Remove(id);
                else collapsedIds.Add(id);
            }
        }

        List<int> SelectedIds() => tree.GetSelectedItems<T>().Select(item => item.id).ToList();

        bool Exists(int id) => tree.viewController.GetAllItemIds().Contains(id);
#endif

        public void Replace(List<TreeViewItemData<T>> items, List<int> groupIds)
        {
#if !UNITY_6000_0_OR_NEWER
            ReadFoldouts();
            shownGroupIds = groupIds;
#endif
            var expandedIds = groupIds.Where(id => !collapsedIds.Contains(id)).ToList();
            var selectedIds = SelectedIds();
            tree.SetRootItems(items);
            tree.Rebuild();
            foreach (var id in expandedIds) tree.ExpandItem(id);
            tree.SetSelectionByIdWithoutNotify(selectedIds.Where(Exists).ToList());
        }
    }
}
