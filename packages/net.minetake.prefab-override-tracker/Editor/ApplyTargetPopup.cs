using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Makes the user name the prefab to apply to, even when there is only one.</summary>
    internal sealed class ApplyTargetPopup : PopupWindowContent
    {
        const int ListedDependents = 20;

        readonly IReadOnlyList<ApplyTarget> targets;
        readonly Action<string> onChosen;

        public ApplyTargetPopup(IReadOnlyList<ApplyTarget> targets, Action<string> onChosen)
        {
            this.targets = targets;
            this.onChosen = onChosen;
        }

        public override VisualElement CreateGUI()
        {
            var root = new VisualElement { style = { minWidth = 340, paddingTop = 4, paddingBottom = 4 } };
            if (targets.Count == 0)
                root.Add(new Label("選択した変更に共通の適用先がありません") { style = { marginLeft = 8, marginRight = 8 } });
            foreach (var target in targets) root.Add(CreateChoice(target));
            return root;
        }

        VisualElement CreateChoice(ApplyTarget target)
        {
            var dependents = PrefabDependents.Find(target.PrefabPath);
            var button = new Button(() =>
            {
                editorWindow.Close();
                onChosen(target.PrefabPath);
            })
            {
                tooltip = Describe(target, dependents),
                style = { unityTextAlign = TextAnchor.MiddleLeft, paddingTop = 4, paddingBottom = 4 }
            };
            button.Add(new Label(target.Label));
            var note = target.DisabledReason
                       ?? (dependents.Count == 0 ? "他のプレハブへの影響なし" : $"他に {dependents.Count}個のプレハブに影響する可能性");
            button.Add(new Label(note) { style = { fontSize = 10, opacity = 0.7f } });
            button.SetEnabled(target.DisabledReason == null);
            return button;
        }

        static string Describe(ApplyTarget target, List<string> dependents)
        {
            if (dependents.Count == 0) return target.PrefabPath;
            var names = dependents.Take(ListedDependents).Select(path => "・" + Path.GetFileNameWithoutExtension(path));
            var rest = dependents.Count > ListedDependents ? $"\nほか {dependents.Count - ListedDependents}個" : "";
            return $"{target.PrefabPath}\n\n影響する可能性があるプレハブ:\n{string.Join("\n", names)}{rest}";
        }
    }
}
