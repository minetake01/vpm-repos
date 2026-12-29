using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    internal sealed class OverrideTrackerWindow : EditorWindow
    {
        public static readonly Color OverrideColor = new Color32(0x3D, 0x9B, 0xE0, 0xFF);

        sealed class Node
        {
            public GameObject Target;
            public OverrideEntry Entry;
            public int Count;

            /// <summary>What the buttons of this row act on.</summary>
            public List<OverrideEntry> Operands = new();
        }

        readonly Dictionary<string, int> idsByKey = new();
        readonly HashSet<int> collapsedIds = new();
        [SerializeField] GameObject filter;
        [SerializeField] bool showAutomatic;
        string search = "";
        bool refreshing;

        ToolbarMenu filterMenu;
        MultiColumnTreeView tree;
        Label status;
        Button applySelected;
        Button revertSelected;
        ComparisonView comparison;

        [MenuItem("Tools/Prefab Override Tracker")]
        static void OpenAll() => Open(null);

        public static void Open(GameObject root)
        {
            var window = GetWindow<OverrideTrackerWindow>();
            window.filter = root;
            window.Refresh();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("未適用の変更", EditorGUIUtility.IconContent("Prefab Icon").image);
            minSize = new Vector2(420, 240);
            OverrideTracker.Changed += Refresh;
        }

        void OnDisable() => OverrideTracker.Changed -= Refresh;

        void CreateGUI()
        {
            rootVisualElement.Add(CreateToolbar());
            var split = new TwoPaneSplitView(1, 200, TwoPaneSplitViewOrientation.Vertical);
            tree = CreateTree();
            comparison = new ComparisonView();
            split.Add(tree);
            split.Add(comparison);
            rootVisualElement.Add(split);
            rootVisualElement.Add(CreateFooter());
            Refresh();
        }

        Toolbar CreateToolbar()
        {
            var toolbar = new Toolbar();
            filterMenu = new ToolbarMenu();
            var searchField = new ToolbarSearchField { style = { flexGrow = 1, flexShrink = 1 } };
            searchField.RegisterValueChangedCallback(change =>
            {
                search = change.newValue;
                Refresh();
            });
            var automatic = new ToolbarToggle { text = "自動の上書きも表示", value = showAutomatic };
            automatic.RegisterValueChangedCallback(change =>
            {
                showAutomatic = change.newValue;
                Refresh();
            });
            toolbar.Add(filterMenu);
            toolbar.Add(searchField);
            toolbar.Add(automatic);
            return toolbar;
        }

        MultiColumnTreeView CreateTree()
        {
            var columns = new Columns
            {
                new Column { name = "name", title = "変更", stretchable = true, minWidth = 140, makeCell = CreateNameCell, bindCell = BindName },
                new Column { name = "prefab", title = "プレハブ", width = 72, minWidth = 50, makeCell = CreateValueCell, bindCell = (e, i) => BindValue(e, i, false) },
                new Column { name = "scene", title = "シーン", width = 72, minWidth = 50, makeCell = CreateValueCell, bindCell = (e, i) => BindValue(e, i, true) },
                new Column { name = "actions", title = "", width = 122, minWidth = 122, makeCell = CreateActionsCell, bindCell = BindActions }
            };
            var view = new MultiColumnTreeView(columns)
            {
                selectionType = SelectionType.Multiple,
                fixedItemHeight = 22,
                autoExpand = false,
                style = { flexGrow = 1, minHeight = 80 }
            };
            view.selectionChanged += _ =>
            {
                // Rebuilding the tree clears the selection for a moment, which is not the user's choice.
                if (!refreshing) OnSelectionChanged();
            };
            view.itemExpandedChanged += change =>
            {
                if (change.isExpanded) collapsedIds.Remove(change.id);
                else collapsedIds.Add(change.id);
            };
            return view;
        }

        VisualElement CreateFooter()
        {
            var footer = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0 } };
            status = new Label { style = { flexGrow = 1, flexShrink = 1, marginLeft = 6, overflow = Overflow.Hidden } };
            applySelected = new Button { text = "選択を適用 ▼" };
            applySelected.clicked += () => ChooseTarget(applySelected, SelectedEntries());
            revertSelected = new Button(() => Revert(SelectedEntries())) { text = "選択を元に戻す" };
            footer.Add(status);
            footer.Add(applySelected);
            footer.Add(revertSelected);
            return footer;
        }

        void Refresh()
        {
            if (tree == null) return;
            var instances = OverrideTracker.Instances.ToList();
            RefreshFilterMenu(instances.Select(instance => instance.root));

            var groupIds = new List<int>();
            var items = new List<TreeViewItemData<Node>>();
            foreach (var (root, entries) in instances)
            {
                if (filter != null && root != filter) continue;
                var visible = entries.Where(entry => entry.Owner != null && IsVisible(root, entry)).ToList();
                if (visible.Count == 0) continue;
                var rootId = GetId($"{root.GetInstanceID()}");
                groupIds.Add(rootId);
                var owners = new List<TreeViewItemData<Node>>();
                foreach (var group in visible.GroupBy(entry => entry.Owner))
                {
                    var ownerId = GetId($"{root.GetInstanceID()}/{group.Key.GetInstanceID()}");
                    groupIds.Add(ownerId);
                    // Automatic overrides are never applied in bulk; only their own row can do that.
                    var manualEntries = group.Where(entry => !entry.IsAutomatic).ToList();
                    owners.Add(new TreeViewItemData<Node>(ownerId,
                        new Node { Target = group.Key, Count = group.Count(), Operands = manualEntries },
                        group.Select(entry => new TreeViewItemData<Node>(GetId(KeyOf(entry)),
                            new Node { Target = entry.Owner, Entry = entry, Operands = new List<OverrideEntry> { entry } })).ToList()));
                }
                items.Add(new TreeViewItemData<Node>(rootId, new Node { Target = root, Count = visible.Count }, owners));
            }

            var expandedIds = groupIds.Where(id => !collapsedIds.Contains(id)).ToList();
            var selectedIds = tree.selectedIds.ToList();
            refreshing = true;
            tree.SetRootItems(items);
            tree.Rebuild();
            foreach (var id in expandedIds) tree.ExpandItem(id);
            tree.SetSelectionByIdWithoutNotify(selectedIds.Where(id => tree.viewController.Exists(id)));
            refreshing = false;

            var manual = instances.Sum(instance => instance.entries.Count(entry => !entry.IsAutomatic));
            var automatic = instances.Sum(instance => instance.entries.Count) - manual;
            status.text = $"未適用 {manual}件 / 自動 {automatic}件";
            OnSelectionChanged();
        }

        void RefreshFilterMenu(IEnumerable<GameObject> roots)
        {
            filterMenu.text = filter != null ? filter.name : "すべて";
            filterMenu.menu.ClearItems();
            AddFilter("すべて", null);
            foreach (var root in roots) AddFilter(root.name.Replace('/', '∕'), root);

            void AddFilter(string label, GameObject root) => filterMenu.menu.AppendAction(label, _ =>
            {
                filter = root;
                Refresh();
            }, _ => filter == root ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
        }

        bool IsVisible(GameObject root, OverrideEntry entry)
        {
            if (entry.IsAutomatic && !showAutomatic) return false;
            return new[] { root.name, entry.Owner.name, entry.Label }
                .Any(text => text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static string KeyOf(OverrideEntry entry)
        {
            return entry.Structural == null
                ? $"{entry.PropertyTarget.GetInstanceID()}:{entry.PropertyPath}"
                : $"{entry.Owner.GetInstanceID()}:{entry.Structural.GetType().Name}:{StructuralId(entry)}";
        }

        static int StructuralId(OverrideEntry entry)
        {
            return entry.Structural is UnityEditor.SceneManagement.AddedComponent added
                ? added.instanceComponent.GetInstanceID()
                : entry.Structural.GetAssetObject().GetInstanceID();
        }

        int GetId(string key)
        {
            if (idsByKey.TryGetValue(key, out var id)) return id;
            idsByKey[key] = id = idsByKey.Count + 1;
            return id;
        }

        Node NodeAt(int index) => tree.GetItemDataForIndex<Node>(index);

        static VisualElement CreateNameCell()
        {
            var cell = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexGrow = 1 } };
            cell.Add(new VisualElement { name = "bar", style = { width = 2, height = 18, marginRight = 4, backgroundColor = OverrideColor } });
            cell.Add(new Image { name = "icon", style = { width = 16, height = 16, flexShrink = 0, marginRight = 3 } });
            cell.Add(new Label { name = "text", style = { flexShrink = 1, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis } });
            cell.Add(new Label { name = "count", style = { flexShrink = 0, opacity = 0.7f } });
            return cell;
        }

        void BindName(VisualElement cell, int index)
        {
            var node = NodeAt(index);
            var label = cell.Q<Label>("text");
            var icon = cell.Q<Image>("icon");
            var entry = node.Entry;
            cell.Q("bar").style.visibility = entry != null && !entry.IsAutomatic ? Visibility.Visible : Visibility.Hidden;
            cell.Q<Label>("count").text = entry == null ? $"({node.Count})" : "";
            if (entry == null)
            {
                label.text = node.Target != null ? node.Target.name : "";
                label.style.unityFontStyleAndWeight = FontStyle.Normal;
                label.style.opacity = 1;
                cell.tooltip = "";
                icon.image = node.Target != null ? PrefabUtility.GetIconForGameObject(node.Target) : null;
                icon.style.display = DisplayStyle.Flex;
                return;
            }

            label.text = entry.IsAutomatic ? $"{entry.Label}（自動: {entry.AutomaticReason}）" : entry.Label;
            label.style.unityFontStyleAndWeight = entry.IsAutomatic ? FontStyle.Normal : FontStyle.Bold;
            label.style.opacity = entry.IsAutomatic ? 0.6f : 1;
            cell.tooltip = label.text;
            icon.style.display = entry.Kind == OverrideKind.Property ? DisplayStyle.None : DisplayStyle.Flex;
            if (entry.Kind != OverrideKind.Property)
                icon.image = EditorGUIUtility.IconContent(entry.Kind == OverrideKind.Added
                    ? "PrefabOverlayAdded Icon"
                    : "PrefabOverlayRemoved Icon").image;
        }

        static VisualElement CreateValueCell()
        {
            return new Label
            {
                style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis }
            };
        }

        void BindValue(VisualElement cell, int index, bool scene)
        {
            var entry = NodeAt(index).Entry;
            var label = (Label)cell;
            label.text = entry == null ? "" : scene ? entry.SceneValue : entry.PrefabValue;
            label.tooltip = label.text;
        }

        VisualElement CreateActionsCell()
        {
            var cell = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var apply = new Button { name = "apply", text = "適用 ▼" };
            apply.clicked += () => ChooseTarget(apply, ((Node)cell.userData).Operands);
            var revert = new Button(() => Revert(((Node)cell.userData).Operands)) { name = "revert", text = "元に戻す" };
            cell.Add(apply);
            cell.Add(revert);
            cell.AddManipulator(new ContextualMenuManipulator(menu => AddRuleMenu(menu, ((Node)cell.userData).Entry)));
            return cell;
        }

        void BindActions(VisualElement cell, int index)
        {
            var node = NodeAt(index);
            cell.userData = node;
            cell.style.visibility = node.Operands.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            var scope = node.Entry == null ? $"このオブジェクトに表示中の変更 {node.Operands.Count}件をまとめて" : "この変更を";
            cell.Q("apply").tooltip = $"{scope}適用します。適用先は次の画面で選びます。";
            cell.Q("revert").tooltip = $"{scope}元に戻します。";
        }

        static void AddRuleMenu(ContextualMenuPopulateEvent menu, OverrideEntry entry)
        {
            if (entry == null || entry.PropertyTarget == null || entry.IsAutomatic) return;
            AddExclusion("プロジェクト全体", null);
            foreach (var level in PrefabScope.LevelsOf(entry.Owner))
                AddExclusion(PrefabScope.Label(level).Replace('/', '∕'), level);

            void AddExclusion(string label, GameObject scope) => menu.menu.AppendAction($"この項目を除外/{label}", _ =>
                AutomaticRuleSettings.instance.Add(
                    AutomaticRule.ForParameter(entry.PropertyTarget.GetType(), entry.PropertyPath, scope)));
        }

        List<OverrideEntry> SelectedEntries()
        {
            return tree.GetSelectedItems<Node>().SelectMany(item => item.data.Operands).Distinct().ToList();
        }

        void OnSelectionChanged()
        {
            var entries = SelectedEntries();
            applySelected.SetEnabled(entries.Count > 0);
            revertSelected.SetEnabled(entries.Count > 0);
            comparison.Show(entries.Count == 1 ? entries[0] : null);

            var targets = tree.GetSelectedItems<Node>().Select(item => item.data.Target).Where(target => target != null)
                .Distinct().ToArray();
            if (targets.Length == 0 || targets.SequenceEqual(Selection.gameObjects)) return;
            Selection.objects = targets;
            EditorGUIUtility.PingObject(targets[0]);
        }

        static void ChooseTarget(VisualElement anchor, List<OverrideEntry> entries)
        {
            UnityEditor.PopupWindow.Show(anchor.worldBound,
                new ApplyTargetPopup(ApplyTarget.FindCommon(entries), path => Run("適用", () => OverrideBatch.Apply(entries, path))));
        }

        static void Revert(List<OverrideEntry> entries) => Run("元に戻す", () => OverrideBatch.Revert(entries));

        static void Run(string name, Action operation)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName($"オーバーライドを{name}");
            var group = Undo.GetCurrentGroup();
            try
            {
                operation();
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
                OverrideTracker.InvalidateAll();
                OverrideTracker.Flush();
            }
        }
    }
}
