using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    internal static class AutomaticRuleSettingsProvider
    {
        [SettingsProvider]
        static SettingsProvider Create()
        {
            return new SettingsProvider("Project/Prefab Override Tracker", SettingsScope.Project)
            {
                activateHandler = (_, root) => Build(root)
            };
        }

        static void Build(VisualElement root)
        {
            root.Clear();
            var settings = AutomaticRuleSettings.instance;
            var list = new ScrollView { style = { marginLeft = 10, marginTop = 8 } };
            root.Add(list);

            list.Add(Title("自動の上書きとして除く項目"));
            foreach (var rule in AutomaticRuleSettings.BuiltIn)
            {
                var toggle = new Toggle { text = rule.description, value = settings.IsEnabled(rule), tooltip = rule.Id };
                toggle.RegisterValueChangedCallback(change => settings.SetEnabled(rule, change.newValue));
                list.Add(toggle);
            }

            list.Add(Title("このプロジェクトで追加した項目"));
            if (settings.ProjectRules.Count == 0)
                list.Add(new Label("一覧の「適用」ボタン付近を右クリックすると追加できます。"));
            foreach (var rule in settings.ProjectRules.ToList())
            {
                var row = new VisualElement { tooltip = rule.Id, style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label(rule.description) { style = { flexGrow = 1 } });
                row.Add(new Button(() =>
                {
                    settings.Remove(rule);
                    Build(root);
                }) { text = "削除" });
                list.Add(row);
            }
        }

        static Label Title(string text)
        {
            return new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 4 } };
        }
    }
}
