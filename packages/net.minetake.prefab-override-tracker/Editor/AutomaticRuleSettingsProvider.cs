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
                    var rules = new VisualElement();
                    root.Add(Build(rules));
                    rebuild = () => ShowRules(rules);
                    rebuild();
                    // Rules can also be added from the tracker window while this page is open.
                    AutomaticRuleSettings.Changed += rebuild;
                },
                deactivateHandler = () => AutomaticRuleSettings.Changed -= rebuild
            };
        }

        static VisualElement Build(VisualElement rules)
        {
            var page = new ScrollView { style = { marginLeft = 10, marginTop = 8, marginRight = 10 } };
            page.Add(new Label("自動の上書きとして除く項目")
                { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 4 } });
            page.Add(rules);
            page.Add(CreateAddForm());
            return page;
        }

        static VisualElement CreateAddForm()
        {
            var form = new VisualElement { style = { marginTop = 12, marginBottom = 8 } };
            var note = new Label { style = { opacity = 0.7f, marginLeft = 4, whiteSpace = WhiteSpace.Normal } };
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var branch = new ObjectField("範囲（任意）")
            {
                objectType = typeof(GameObject), allowSceneObjects = true,
                tooltip = "指定すると、このオブジェクトとその下だけで除きます。空ならプロジェクト全体で除きます。",
                style = { flexGrow = 1, flexShrink = 1 }
            };
            var level = new PopupField<GameObject>("対象のプレハブ")
            {
                formatListItemCallback = FormatLevel, formatSelectedValueCallback = FormatLevel,
                tooltip = "選んだプレハブと、それを元に作られたすべてのプレハブで除きます。"
            };
            var add = new Button { name = "add", text = "項目を追加 ▼" };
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
                note.text = target == null ? "開いているシーンにある種類から選びます。選んだ項目は、プロジェクト全体で除かれます。"
                    : levels.Count > 0 ? "選んだ項目は、このオブジェクトとその下だけで除かれます。"
                    : "プレハブに含まれるオブジェクトを指定してください。";
            }
        }

        static string FormatLevel(GameObject level) => level == null ? "" : PrefabScope.Label(level).Replace('/', '∕');

        static void ShowRules(VisualElement container)
        {
            var settings = AutomaticRuleSettings.instance;
            container.Clear();
            foreach (var rule in settings.Rules)
            {
                var row = new VisualElement
                    { tooltip = rule.Id, style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                var toggle = new Toggle { text = rule.description, value = settings.IsEnabled(rule) };
                toggle.RegisterValueChangedCallback(change => settings.SetEnabled(rule, change.newValue));
                row.Add(toggle);
                if (settings.IsRemovable(rule))
                {
                    row.Add(new Label(ScopeText(rule))
                        { style = { flexGrow = 1, flexShrink = 1, flexBasis = 0, marginLeft = 16, opacity = 0.7f, whiteSpace = WhiteSpace.Normal } });
                    row.Add(new Button(() => settings.Remove(rule)) { text = "削除" });
                }
                container.Add(row);
            }
        }

        static string ScopeText(AutomaticRule rule)
        {
            if (!rule.IsScoped) return "範囲: プロジェクト全体";
            return rule.Scope != null
                ? $"範囲: {PrefabScope.Label(rule.Scope)}"
                : "範囲のオブジェクトが見つからないため、効いていません";
        }
    }
}
