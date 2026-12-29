using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    internal static class AutomaticRuleSettingsProvider
    {
        [SettingsProvider]
        static SettingsProvider Create()
        {
            Action rebuild = null;
            return new SettingsProvider("Project/Prefab Override Tracker", SettingsScope.Project)
            {
                activateHandler = (_, root) =>
                {
                    var projectRules = new VisualElement();
                    root.Add(Build(projectRules));
                    rebuild = () => ShowProjectRules(projectRules);
                    rebuild();
                    // Rules can also be added from the tracker window while this page is open.
                    AutomaticRuleSettings.Changed += rebuild;
                },
                deactivateHandler = () => AutomaticRuleSettings.Changed -= rebuild
            };
        }

        static VisualElement Build(VisualElement projectRules)
        {
            var settings = AutomaticRuleSettings.instance;
            var page = new ScrollView { style = { marginLeft = 10, marginTop = 8, marginRight = 10 } };

            page.Add(Title("自動の上書きとして除く項目"));
            foreach (var rule in AutomaticRuleSettings.BuiltIn)
            {
                var toggle = new Toggle { text = rule.description, value = settings.IsEnabled(rule), tooltip = rule.Id };
                toggle.RegisterValueChangedCallback(change => settings.SetEnabled(rule, change.newValue));
                page.Add(toggle);
            }

            page.Add(Title("このプロジェクトで除外するパラメーター"));
            page.Add(CreateAddRow());
            page.Add(new Label("選んだパラメーターは、同じ種類のすべてのコンポーネントで除外されます。")
                { style = { opacity = 0.7f, marginLeft = 4, marginBottom = 6, whiteSpace = WhiteSpace.Normal } });
            page.Add(projectRules);
            return page;
        }

        static VisualElement CreateAddRow()
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var source = new ObjectField("対象のオブジェクト")
            {
                objectType = typeof(GameObject), allowSceneObjects = true, value = Selection.activeGameObject,
                tooltip = "除外したいパラメーターを持つ、シーンのオブジェクトまたはプレハブ",
                style = { flexGrow = 1, flexShrink = 1 }
            };
            var add = new Button { name = "add", text = "パラメーターを追加 ▼" };
            add.clicked += () =>
                new ParameterPicker((GameObject)source.value, AutomaticRuleSettings.instance.Add).Show(add.worldBound);
            add.SetEnabled(source.value != null);
            source.RegisterValueChangedCallback(change => add.SetEnabled(change.newValue != null));
            row.Add(source);
            row.Add(add);
            return row;
        }

        static void ShowProjectRules(VisualElement container)
        {
            var settings = AutomaticRuleSettings.instance;
            container.Clear();
            if (settings.ProjectRules.Count == 0) container.Add(new Label("なし") { style = { marginLeft = 4 } });
            foreach (var rule in settings.ProjectRules.ToList())
            {
                var row = new VisualElement
                    { tooltip = rule.Id, style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label(rule.description)
                    { style = { flexGrow = 1, flexShrink = 1, marginLeft = 4, whiteSpace = WhiteSpace.Normal } });
                row.Add(new Button(() => settings.Remove(rule)) { text = "削除" });
                container.Add(row);
            }
        }

        static Label Title(string text)
        {
            return new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 4 } };
        }
    }
}
