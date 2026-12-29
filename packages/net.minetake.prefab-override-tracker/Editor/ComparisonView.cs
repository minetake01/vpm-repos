using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Shows the inspectors of the prefab side and the scene side next to each other.</summary>
    internal sealed class ComparisonView : ScrollView
    {
        (Object prefab, Object scene) shown;

        public ComparisonView()
        {
            contentContainer.style.flexDirection = FlexDirection.Row;
            Show(null);
        }

        public void Show(OverrideEntry entry)
        {
            var sides = entry == null ? (null, null) : SidesOf(entry);
            // Rebuilding on every rescan would drop focus and scroll position while the user is editing.
            if (childCount > 0 && sides == shown && sides != (null, null)) return;
            shown = sides;
            Clear();
            if (entry == null)
            {
                Add(new Label("変更を1つ選ぶと、プレハブとシーンの状態を並べて確認できます。") { style = { marginLeft = 8, marginTop = 8 } });
                return;
            }
            Add(CreateColumn("プレハブ", sides.Item1, false));
            Add(CreateColumn("シーン（オーバーライド）", sides.Item2, true));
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

        static VisualElement CreateColumn(string title, Object target, bool editable)
        {
            var column = new VisualElement
                { style = { flexGrow = 1, flexBasis = 0, minWidth = 0, marginLeft = 4, marginRight = 4 } };
            column.Add(new Label(title) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 4, marginBottom = 4 } });
            if (target == null)
            {
                column.Add(new Label("なし"));
                return column;
            }

            var body = target is GameObject go ? CreateHeader(go) : new InspectorElement(target);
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
