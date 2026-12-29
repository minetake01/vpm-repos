using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Shows the inspectors of the prefab side and the scene side next to each other.</summary>
    internal sealed class ComparisonView : VisualElement
    {
        const long LocateIntervalMs = 50;
        const int LocateAttempts = 20;

        readonly VisualElement titles = CreateRow();
        readonly Label hint = new("変更を1つ選ぶと、プレハブとシーンの状態を並べて確認できます。")
            { style = { marginLeft = 8, marginTop = 8 } };
        readonly ScrollView scroll = new(ScrollViewMode.Vertical) { style = { flexGrow = 1, flexBasis = 0 } };
        readonly VisualElement columns = CreateRow();

        (Object prefab, Object scene) shown;
        string shownPath;
        PropertyLocator locator;
        IVisualElementScheduledItem locating;

        public ComparisonView()
        {
            titles.Add(CreateTitle("プレハブ"));
            titles.Add(CreateTitle("シーン（オーバーライド）"));
            scroll.Add(columns);
            Add(titles);
            Add(hint);
            Add(scroll);
            // The user's own scrolling wins over a pending automatic one.
            scroll.RegisterCallback<WheelEvent>(_ => locating?.Pause(), TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerDownEvent>(_ => locating?.Pause(), TrickleDown.TrickleDown);
            Show(null);
        }

        public void Show(OverrideEntry entry)
        {
            SetVisible(hint, entry == null);
            SetVisible(titles, entry != null);
            SetVisible(scroll, entry != null);

            var sides = entry == null ? (null, null) : SidesOf(entry);
            var path = entry?.PropertyPath;
            // Rescans show the same entry again; rebuilding or scrolling then would interrupt the user's editing.
            if (sides == shown && path == shownPath) return;

            locating?.Pause();
            // An inspector that is already open keeps its own foldout state, so newly opened foldouts need a new one.
            var expanded = path != null && ExpandParents(entry.FindProperty());
            if (sides != shown || expanded)
            {
                columns.Clear();
                locator = null;
                scroll.scrollOffset = Vector2.zero;
                if (entry != null)
                {
                    columns.Add(CreateColumn(sides.Item1, false));
                    var scene = CreateColumn(sides.Item2, true);
                    columns.Add(scene);
                    locator = new PropertyLocator(scene);
                }
            }
            shown = sides;
            shownPath = path;
            if (path != null) ScrollToProperty(path);
        }

        void ScrollToProperty(string path)
        {
            locator.Search(path);
            var attempts = 0;
            var previous = (float.NaN, float.NaN);
            // Inspectors reach their final height only after a few layout passes, so wait until the position settles.
            locating = schedule.Execute(() =>
            {
                attempts++;
                var position = (locator.FindTop(columns), columns.layout.height);
                if (float.IsNaN(position.Item1) || !position.Equals(previous))
                {
                    previous = position;
                    locator.Repaint();
                    if (attempts == LocateAttempts) locating.Pause();
                    return;
                }
                locating.Pause();
                scroll.scrollOffset = new Vector2(0, Mathf.Max(0, position.Item1 - scroll.contentViewport.layout.height / 3));
            }).Every(LocateIntervalMs);
        }

        /// <returns>True when a foldout that was closed is now open.</returns>
        static bool ExpandParents(SerializedProperty property)
        {
            var changed = false;
            var path = property.propertyPath;
            for (var dot = path.IndexOf('.'); dot >= 0; dot = path.IndexOf('.', dot + 1))
            {
                var parent = property.serializedObject.FindProperty(path.Substring(0, dot));
                if (parent == null || parent.isExpanded) continue;
                parent.isExpanded = true;
                changed = true;
            }
            return changed;
        }

        static (Object, Object) SidesOf(OverrideEntry entry)
        {
            switch (entry.Structural)
            {
                case null:
                    return (PrefabUtility.GetCorrespondingObjectFromSource(entry.PropertyTarget), entry.PropertyTarget);
                case AddedComponent added: return (null, added.instanceComponent);
                case AddedGameObject added: return (null, added.instanceGameObject);
                default: return (entry.Structural.GetAssetObject(), null);
            }
        }

        static void SetVisible(VisualElement element, bool visible)
        {
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        static VisualElement CreateRow() => new() { style = { flexDirection = FlexDirection.Row, flexShrink = 0 } };

        static Label CreateTitle(string text)
        {
            return new Label(text)
            {
                style =
                {
                    flexGrow = 1, flexBasis = 0, unityFontStyleAndWeight = FontStyle.Bold,
                    marginLeft = 4, marginRight = 4, marginTop = 4, marginBottom = 4
                }
            };
        }

        static VisualElement CreateColumn(Object target, bool editable)
        {
            var column = new VisualElement
                { style = { flexGrow = 1, flexBasis = 0, minWidth = 0, marginLeft = 4, marginRight = 4 } };
            if (target == null)
            {
                column.Add(new Label("なし"));
                return column;
            }

            var body = target is GameObject go ? CreateHeader(go) : new InspectorElement(target);
            // Inspectors shrink to the space they are given by default, which leaves nothing to scroll.
            body.style.flexGrow = 0;
            body.style.flexShrink = 0;
            body.style.flexBasis = StyleKeyword.Auto;
            body.Query<IMGUIContainer>().ForEach(container => container.style.flexShrink = 0);
            body.SetEnabled(editable);
            column.Add(body);
            return column;
        }

        static VisualElement CreateHeader(GameObject go)
        {
            var editor = UnityEditor.Editor.CreateEditor(go);
            var header = new IMGUIContainer(() =>
            {
                if (editor != null && editor.target != null) editor.DrawHeader();
            });
            header.RegisterCallback<DetachFromPanelEvent>(_ => Object.DestroyImmediate(editor));
            return header;
        }
    }
}
