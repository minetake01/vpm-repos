using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>A property that some tool rewrites on its own, so an override on it says nothing about user intent.</summary>
    [Serializable]
    internal sealed class AutomaticRule
    {
        public string typeName;
        public string propertyPath;
        public string description;

        /// <summary>GlobalObjectId of the prefab object the rule is limited to; empty for the whole project.</summary>
        public string scopeId = "";

        [NonSerialized] GameObject scope;

        public string Id => IsScoped ? $"{typeName}:{propertyPath}:{scopeId}" : $"{typeName}:{propertyPath}";

        public bool IsScoped => !string.IsNullOrEmpty(scopeId);

        /// <summary>Null when the rule is not scoped, or when the prefab object no longer exists.</summary>
        public GameObject Scope
        {
            get
            {
                if (scope == null && IsScoped && GlobalObjectId.TryParse(scopeId, out var id))
                    scope = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
                return scope;
            }
        }

        public AutomaticRule(string typeName, string propertyPath, string description)
        {
            this.typeName = typeName;
            this.propertyPath = propertyPath;
            this.description = description;
        }

        /// <summary>
        /// Covers one parameter on every component of the type, and on every element when it is in an array.
        /// A scope limits it to that prefab object and everything below it.
        /// </summary>
        public static AutomaticRule ForParameter(Type targetType, string path, GameObject scope)
        {
            path = Normalize(path);
            var label = OverrideScanner.PathLabel(targetType, path).Replace("[]", "すべての要素");
            return new AutomaticRule(targetType.FullName, path, label)
            {
                scopeId = scope == null ? "" : GlobalObjectId.GetGlobalObjectIdSlow(scope).ToString()
            };
        }

        public bool Matches(GameObject owner, Type targetType, string path)
        {
            if (!MatchesParameter(targetType, path)) return false;
            // A rule whose scope is gone covers nothing, so its overrides become visible instead of staying hidden.
            return !IsScoped || Scope != null && PrefabScope.Contains(Scope, owner);
        }

        public bool MatchesParameter(Type targetType, string path)
        {
            path = Normalize(path);
            if (path != propertyPath && !path.StartsWith(propertyPath + ".", StringComparison.Ordinal)) return false;
            for (var type = targetType; type != null; type = type.BaseType)
                if (type.FullName == typeName)
                    return true;
            return false;
        }

        public static string Normalize(string path) => Regex.Replace(path, @"\[\d+\]", "[]");
    }

    [FilePath("ProjectSettings/PrefabOverrideTracker.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class AutomaticRuleSettings : ScriptableSingleton<AutomaticRuleSettings>
    {
        // Types are named by string so that the package works without any of these tools installed.
        public static readonly IReadOnlyList<AutomaticRule> BuiltIn = new[]
        {
            new AutomaticRule("UnityEngine.Transform", "m_LocalEulerAnglesHint", "回転のInspector表示用の値"),
            new AutomaticRule("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor", "animationHashSet", "VRChat SDKの照合情報"),
            new AutomaticRule("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor", "unityVersion", "Unityのバージョン記録"),
            new AutomaticRule("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor", "sdkVersion", "VRChat SDKのバージョン記録"),
            new AutomaticRule("VRC.Core.PipelineManager", "fallbackStatus", "VRChat SDKのフォールバック状態"),
            new AutomaticRule("VRC.Dynamics.VRCConstraintBase", "latestValidExecutionGroupIndex", "VRChat Constraintの実行順"),
            new AutomaticRule("VRC.Dynamics.VRCConstraintBase", "cachedExecutionGroupIndex", "VRChat Constraintの実行順の控え"),
            new AutomaticRule("nadena.dev.modular_avatar.core.AvatarTagComponent", "_modularAvatarVersionTag", "Modular Avatarのバージョン記録")
        };

        [SerializeField] List<AutomaticRule> projectRules = new();
        // Published 1.0.0 saved this list under the old name; losing it would silently hide overrides again.
        [FormerlySerializedAs("disabledBuiltInIds")]
        [SerializeField] List<string> disabledIds = new();

        public static event Action Changed;

        public IEnumerable<AutomaticRule> Rules => BuiltIn.Concat(projectRules);

        public bool IsRemovable(AutomaticRule rule) => projectRules.Contains(rule);

        public bool IsEnabled(AutomaticRule rule) => !disabledIds.Contains(rule.Id);

        public AutomaticRule Find(GameObject owner, Type targetType, string path)
        {
            return Rules.Where(IsEnabled).FirstOrDefault(rule => rule.Matches(owner, targetType, path));
        }

        public void SetEnabled(AutomaticRule rule, bool enabled)
        {
            disabledIds.Remove(rule.Id);
            if (!enabled) disabledIds.Add(rule.Id);
            Commit();
        }

        /// <summary>Adds the rule, or turns it back on when it is already listed.</summary>
        public void Add(AutomaticRule rule)
        {
            if (Rules.All(existing => existing.Id != rule.Id)) projectRules.Add(rule);
            SetEnabled(rule, true);
        }

        public void Remove(AutomaticRule rule)
        {
            projectRules.Remove(rule);
            disabledIds.Remove(rule.Id);
            Commit();
        }

        void Commit()
        {
            Save(true);
            Changed?.Invoke();
        }
    }
}
