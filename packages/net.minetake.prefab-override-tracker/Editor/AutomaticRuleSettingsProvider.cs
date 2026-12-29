using System;
using System.Collections.Generic;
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
            page.Add(CreateAddForm());
            page.Add(projectRules);
            return page;
        }

        static VisualElement CreateAddForm()
        {
            var form = new VisualElement { style = { marginBottom = 8 } };
            var note = new Label { style = { opacity = 0.7f, marginLeft = 4, whiteSpace = WhiteSpace.Normal } };
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var branch = new ObjectField("範囲（任意）")
            {
                objectType = typeof(GameObject), allowSceneObjects = true,
                tooltip = "指定すると、このオブジェクトとその下だけで除外します。空ならプロジェクト全体で除外します。",
                style = { flexGrow = 1, flexShrink = 1 }
            };
            var level = new PopupField<GameObject>("除外が効くプレハブ")
            {
                formatListItemCallback = FormatLevel, formatSelectedValueCallback = FormatLevel,
                tooltip = "選んだプレハブと、それを元に作られたすべてのプレハブで除外します。"
            };
            var add = new Button { name = "add", text = "パラメーターを追加 ▼" };
            add.clicked += () =>
            {
                var scope = level.value;
                new ParameterPicker((GameObject)branch.value, (type, path) =>
                    AutomaticRuleSettings.instance.Add(AutomaticRule.ForParameter(type, path, scope))).Show(add.worldBound);
            };
            branch.RegisterValueChangedCallback(_ => ShowBranch());
            ShowBranch();

            row.Add(branch);
            row.Add(add);
            form.Add(row);
            form.Add(level);
            form.Add(note);
            return form;

            void ShowBranch()
            {
                var target = (GameObject)branch.value;
                var levels = target == null ? new List<GameObject>() : PrefabScope.LevelsOf(target);
                level.choices = levels;
                level.value = levels.FirstOrDefault();
                level.style.display = levels.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                add.SetEnabled(target == null || levels.Count > 0);
                note.text = target == null ? "開いているシーンにある種類から選びます。選んだパラメーターは、プロジェクト全体で除外されます。"
                    : levels.Count > 0 ? "選んだパラメーターは、このオブジェクトとその下だけで除外されます。"
                    : "プレハブに含まれるオブジェクトを指定してください。";
            }
        }

        static string FormatLevel(GameObject level) => level == null ? "" : PrefabScope.Label(level).Replace('/', '∕');

        static void ShowProjectRules(VisualElement container)
        {
            var settings = AutomaticRuleSettings.instance;
            container.Clear();
            if (settings.ProjectRules.Count == 0) container.Add(new Label("なし") { style = { marginLeft = 4 } });
            foreach (var rule in settings.ProjectRules.ToList())
            {
                var row = new VisualElement
                    { tooltip = rule.Id, style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label($"{rule.description}\n{ScopeText(rule)}")
                    { style = { flexGrow = 1, flexShrink = 1, marginLeft = 4, whiteSpace = WhiteSpace.Normal } });
                row.Add(new Button(() => settings.Remove(rule)) { text = "削除" });
                container.Add(row);
            }
        }

        static string ScopeText(AutomaticRule rule)
        {
            if (!rule.IsScoped) return "　範囲: プロジェクト全体";
            return rule.Scope != null
                ? $"　範囲: {PrefabScope.Label(rule.Scope)}"
                : "　範囲のオブジェクトが見つからないため、効いていません";
        }

        static Label Title(string text)
        {
            return new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 4 } };
        }
    }
}
