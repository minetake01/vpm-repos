using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Keeps the overrides of every prefab instance in the open scenes up to date.</summary>
    [InitializeOnLoad]
    internal static class OverrideTracker
    {
        const double SettleSeconds = 0.3;
        const double FrameBudgetSeconds = 0.01;

        static readonly Dictionary<GameObject, List<OverrideEntry>> EntriesByRoot = new();
        static readonly HashSet<GameObject> PendingRoots = new();
        static List<GameObject> roots = new();
        static bool rootsChanged = true;
        static double resumeAt;

        public static event Action Changed;

        static OverrideTracker()
        {
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            // hierarchyChanged alone is not enough: Unity withholds it while the editor is in the background.
            EditorApplication.hierarchyChanged += InvalidateAll;
            EditorSceneManager.sceneOpened += (_, _) => InvalidateAll();
            EditorSceneManager.newSceneCreated += (_, _, _) => InvalidateAll();
            EditorSceneManager.sceneClosed += _ => InvalidateAll();
            EditorSceneManager.sceneDirtied += _ => InvalidateAll();
            PrefabUtility.prefabInstanceUpdated += _ => InvalidateAll();
            Undo.undoRedoPerformed += InvalidateAll;
            EditorApplication.playModeStateChanged += _ => InvalidateAll();
            AutomaticRuleSettings.Changed += InvalidateAll;
            EditorApplication.update += Update;
            EditorSceneManager.sceneSaved += OnSceneSaved;
            EditorApplication.hierarchyWindowItemOnGUI += DrawHierarchyBadge;
        }

        public static IEnumerable<(GameObject root, List<OverrideEntry> entries)> Instances =>
            roots.Where(root => root != null && EntriesByRoot.ContainsKey(root))
                .Select(root => (root, EntriesByRoot[root]));

        // Play mode and animation preview write temporary values that are not edits.
        static bool IsSuspended => EditorApplication.isPlayingOrWillChangePlaymode || AnimationMode.InAnimationMode();

        public static void InvalidateAll()
        {
            rootsChanged = true;
            resumeAt = EditorApplication.timeSinceStartup + SettleSeconds;
        }

        /// <summary>Finishes all pending scans immediately.</summary>
        public static void Flush()
        {
            if (!IsSuspended && Scan(double.PositiveInfinity)) Notify();
        }

        static void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            for (var i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.ChangeGameObjectOrComponentProperties)
                {
                    InvalidateAll();
                    return;
                }
                stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var change);
                var target = EditorUtility.InstanceIDToObject(change.instanceId);
                var root = target == null ? null : PrefabUtility.GetOutermostPrefabInstanceRoot(target);
                if (root != null) PendingRoots.Add(root);
            }
            resumeAt = EditorApplication.timeSinceStartup + SettleSeconds;
        }

        static void Update()
        {
            if (!rootsChanged && PendingRoots.Count == 0) return;
            if (IsSuspended || EditorApplication.timeSinceStartup < resumeAt) return;
            if (Scan(FrameBudgetSeconds)) Notify();
        }

        /// <returns>True when nothing is left to scan.</returns>
        static bool Scan(double budget)
        {
            var deadline = EditorApplication.timeSinceStartup + budget;
            if (rootsChanged)
            {
                rootsChanged = false;
                roots = OverrideScanner.FindInstanceRoots();
                PendingRoots.Clear();
                PendingRoots.UnionWith(roots);
                foreach (var stale in EntriesByRoot.Keys.Where(root => !PendingRoots.Contains(root)).ToList())
                    EntriesByRoot.Remove(stale);
            }

            foreach (var root in PendingRoots.ToList())
            {
                PendingRoots.Remove(root);
                if (root != null && roots.Contains(root)) EntriesByRoot[root] = OverrideScanner.ScanInstance(root);
                if (EditorApplication.timeSinceStartup > deadline) break;
            }
            return PendingRoots.Count == 0;
        }

        static void Notify()
        {
            Changed?.Invoke();
            EditorApplication.RepaintHierarchyWindow();
        }

        static int CountManual(GameObject root)
        {
            return EntriesByRoot.TryGetValue(root, out var entries) ? entries.Count(entry => !entry.IsAutomatic) : 0;
        }

        static void OnSceneSaved(Scene scene)
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null || IsSuspended) return;
            // Scripts can write overrides without raising any event, so a save always looks again.
            InvalidateAll();
            Flush();
            var counts = roots.Where(root => root != null && root.scene == scene).Select(CountManual)
                .Where(count => count > 0).ToList();
            if (counts.Count == 0) return;
            view.ShowNotification(
                new GUIContent($"未適用の変更が {counts.Sum()}件あります（{counts.Count}個のプレハブ）"), 3);
        }

        static void DrawHierarchyBadge(int instanceId, Rect row)
        {
            if (EntriesByRoot.Count == 0) return;
            if (!(EditorUtility.InstanceIDToObject(instanceId) is GameObject root)) return;
            var count = CountManual(root);
            if (count == 0) return;

            var content = new GUIContent($"●{count}", $"未適用の変更が {count}件あります。クリックで一覧を開きます。");
            var width = EditorStyles.miniLabel.CalcSize(content).x;
            // Unity draws the "open prefab" arrow in the last 16 pixels.
            var rect = new Rect(row.xMax - 18 - width, row.y, width, row.height);
            var previous = GUI.contentColor;
            GUI.contentColor = OverrideTrackerWindow.OverrideColor;
            if (GUI.Button(rect, content, EditorStyles.miniLabel)) OverrideTrackerWindow.Open(root);
            GUI.contentColor = previous;
        }
    }
}
