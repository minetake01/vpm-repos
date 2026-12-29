using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Minetake.PrefabOverrideTracker.Editor.Tests
{
    public class OverrideTrackingTests
    {
        const string Folder = "Assets/PrefabOverrideTrackerTests";
        const string BasePath = Folder + "/Base.prefab";
        const string VariantPath = Folder + "/Variant.prefab";
        const string OuterPath = Folder + "/Outer.prefab";

        GameObject instance;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            AssetDatabase.CreateFolder("Assets", "PrefabOverrideTrackerTests");

            var root = new GameObject("Base", typeof(MeshRenderer));
            var child = new GameObject("Child", typeof(MeshFilter), typeof(LineRenderer));
            child.transform.SetParent(root.transform);
            child.transform.localPosition = new Vector3(1, 2, 3);
            new GameObject("Other").transform.SetParent(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, BasePath);
            Object.DestroyImmediate(root);

            var variant = Instantiate(BasePath);
            PrefabUtility.SaveAsPrefabAsset(variant, VariantPath);
            Object.DestroyImmediate(variant);

            instance = Instantiate(VariantPath);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            AssetDatabase.DeleteAsset(Folder);
        }

        static GameObject Instantiate(string path) =>
            (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));

        Transform Child => instance.transform.Find("Child");

        static void Record(Object obj) => PrefabUtility.RecordPrefabInstancePropertyModifications(obj);

        List<OverrideEntry> Manual() => OverrideScanner.ScanInstance(instance).Where(e => !e.IsAutomatic).ToList();

        void MoveChild(Vector3 position)
        {
            Child.localPosition = position;
            Record(Child);
        }

        void ReferenceFromRoot(Transform anchor)
        {
            var renderer = instance.GetComponent<MeshRenderer>();
            renderer.probeAnchor = anchor;
            Record(renderer);
        }

        [Test]
        public void PlacingRenamingAndHidingTheInstanceIsNotManual()
        {
            instance.transform.position = Vector3.one;
            instance.name = "Renamed";
            instance.SetActive(false);
            Record(instance.transform);
            Record(instance);
            Assert.That(Manual(), Is.Empty);
        }

        [Test]
        public void SmallButIntentionalMoveIsOneManualOverride()
        {
            MoveChild(new Vector3(1.0001f, 2, 3));
            Assert.That(Manual().Select(e => e.PropertyPath), Is.EqualTo(new[] { "m_LocalPosition" }));
        }

        [Test]
        public void RotationNoiseIsAutomaticAndSmallRotationIsManual()
        {
            Child.localRotation = new Quaternion(0, 0, 0.00000005f, 1);
            Record(Child);
            Assert.That(Manual(), Is.Empty);

            Child.localRotation = Quaternion.Euler(0, 0, 0.1f);
            Record(Child);
            Assert.That(Manual().Select(e => e.PropertyPath), Is.EqualTo(new[] { "m_LocalRotation" }));
        }

        [Test]
        public void HidingAChildIsManual()
        {
            Child.gameObject.SetActive(false);
            Record(Child.gameObject);
            Assert.That(Manual().Single().Owner, Is.EqualTo(Child.gameObject));
        }

        [Test]
        public void ResizedArrayIsOneOverride()
        {
            var line = Child.GetComponent<LineRenderer>();
            line.positionCount += 3;
            Record(line);
            Assert.That(Manual().Select(e => e.PropertyPath), Is.EqualTo(new[] { "m_Positions" }));
        }

        [Test]
        public void AddedAndRemovedObjectsAreReported()
        {
            Child.gameObject.AddComponent<Light>();
            new GameObject("New").transform.SetParent(instance.transform);
            Object.DestroyImmediate(Child.GetComponent<MeshFilter>());
            Object.DestroyImmediate(instance.transform.Find("Other").gameObject);
            Assert.That(Manual().Select(e => e.Kind), Is.EquivalentTo(new[]
                { OverrideKind.Added, OverrideKind.Added, OverrideKind.Removed, OverrideKind.Removed }));
        }

        [Test]
        public void ToolRuleCoversDerivedTypesAndNestedPathsOnly()
        {
            var rule = new AutomaticRule("UnityEngine.Renderer", "list.Array.data[]", "");
            Assert.That(rule.MatchesParameter(typeof(LineRenderer), "list.Array.data[12].hash"), Is.True);
            Assert.That(rule.MatchesParameter(typeof(LineRenderer), "listing.Array.data[12]"), Is.False);
            Assert.That(rule.MatchesParameter(typeof(Light), "list.Array.data[12]"), Is.False);
        }

        [Test]
        public void EveryPrefabInTheVariantChainIsOffered()
        {
            MoveChild(Vector3.zero);
            var targets = ApplyTarget.Find(Manual().Single());
            Assert.That(targets.Select(t => t.PrefabPath), Is.EqualTo(new[] { VariantPath, BasePath }));
            Assert.That(targets.All(t => t.DisabledReason == null), Is.True);
        }

        [Test]
        public void AddedRuleIsAutomaticWhileItIsEnabledAndListed()
        {
            MoveChild(Vector3.zero);
            Child.gameObject.SetActive(false);
            Record(Child.gameObject);
            WithRule(null, rule =>
            {
                Assert.That(Manual().Select(e => e.PropertyPath), Is.EqualTo(new[] { "m_IsActive" }));
                AutomaticRuleSettings.instance.SetEnabled(rule, false);
                Assert.That(Manual(), Has.Count.EqualTo(2));
                // Adding a listed rule again turns it back on instead of duplicating it.
                AutomaticRuleSettings.instance.Add(AutomaticRule.ForParameter(typeof(Transform), "m_LocalPosition", null));
                Assert.That(Manual(), Has.Count.EqualTo(1));
                Assert.That(AutomaticRuleSettings.instance.Rules.Count(r => r.Id == rule.Id), Is.EqualTo(1));
            });
            Assert.That(Manual(), Has.Count.EqualTo(2));
        }

        [Test]
        public void ScopedRuleCoversOnlyTheBranchBelowTheChosenObject()
        {
            var other = instance.transform.Find("Other");
            var added = new GameObject("Added").transform;
            added.SetParent(Child);
            MoveChild(Vector3.zero);
            other.localPosition = Vector3.one;
            Record(other);

            var branch = PrefabScope.LevelsOf(Child.gameObject)[0];
            WithRule(branch, _ => Assert.That(
                Manual().Where(e => e.Structural == null).Select(e => e.Owner), Is.EqualTo(new[] { other.gameObject })));
            Assert.That(PrefabScope.Contains(branch, added.gameObject), Is.True);
        }

        [Test]
        public void ScopeReachesOnlyInstancesOfTheChosenPrefab()
        {
            MoveChild(Vector3.zero);
            var levels = PrefabScope.LevelsOf(Child.gameObject);
            Assert.That(levels.Select(AssetDatabase.GetAssetPath), Is.EqualTo(new[] { VariantPath, BasePath }));

            instance = Instantiate(BasePath);
            MoveChild(Vector3.zero);
            WithRule(levels[0], _ => Assert.That(Manual(), Has.Count.EqualTo(1)));
            WithRule(levels[1], _ => Assert.That(Manual(), Is.Empty));
        }

        static void WithRule(GameObject scope, System.Action<AutomaticRule> check)
        {
            var settings = AutomaticRuleSettings.instance;
            var rule = AutomaticRule.ForParameter(typeof(Transform), "m_LocalPosition", scope);
            settings.Add(rule);
            try
            {
                check(rule);
            }
            finally
            {
                settings.Remove(rule);
            }
        }

        [Test]
        public void NestedPrefabPlacementIsOfferedOnlyToItsContainer()
        {
            var outer = new GameObject("Outer");
            Instantiate(BasePath).transform.SetParent(outer.transform);
            PrefabUtility.SaveAsPrefabAsset(outer, OuterPath);
            Object.DestroyImmediate(outer);

            instance = Instantiate(OuterPath);
            var nested = instance.transform.Find("Base");
            nested.localPosition = Vector3.one;
            Record(nested);
            Assert.That(ApplyTarget.Find(Manual().Single()).Select(t => t.PrefabPath), Is.EqualTo(new[] { OuterPath }));
        }

        [Test]
        public void OnlyReferencesInsideThePrefabCanBeApplied()
        {
            ReferenceFromRoot(Child);
            Assert.That(ApplyTarget.Find(Manual().Single()).All(t => t.DisabledReason == null), Is.True);

            ReferenceFromRoot(new GameObject("Outside").transform);
            Assert.That(ApplyTarget.Find(Manual().Single()).All(t => t.DisabledReason != null), Is.True);
        }

        [Test]
        public void ApplyingToTheVariantLeavesTheBaseUntouched()
        {
            MoveChild(Vector3.zero);
            Manual().Single().Apply(VariantPath);
            Assert.That(ChildPositionIn(VariantPath), Is.EqualTo(Vector3.zero));
            Assert.That(ChildPositionIn(BasePath), Is.EqualTo(new Vector3(1, 2, 3)));
            Assert.That(Manual(), Is.Empty);
        }

        [Test]
        public void RevertingRestoresThePrefabValue()
        {
            MoveChild(Vector3.zero);
            Manual().Single().Revert();
            Assert.That(Child.localPosition, Is.EqualTo(new Vector3(1, 2, 3)));
            Assert.That(Manual(), Is.Empty);
        }

        [Test]
        public void ComponentsRequiringEachOtherAreAppliedAndRevertedTogether()
        {
            var other = instance.transform.Find("Other").gameObject;
            AddText(other);
            OverrideBatch.Revert(Manual());
            Assert.That(TextPartsOf(other), Is.Zero);

            AddText(other);
            other.transform.localPosition = Vector3.up;
            Record(other.transform);
            OverrideBatch.Apply(Manual(), VariantPath);
            Assert.That(TextPartsOf(OtherIn(VariantPath)), Is.EqualTo(2));
            Assert.That(OtherIn(VariantPath).transform.localPosition, Is.EqualTo(Vector3.up));
            Assert.That(TextPartsOf(OtherIn(BasePath)), Is.Zero);
            Assert.That(Manual(), Is.Empty);

            RemoveText(other);
            OverrideBatch.Revert(Manual());
            Assert.That(TextPartsOf(other), Is.EqualTo(2));

            RemoveText(other);
            OverrideBatch.Apply(Manual(), VariantPath);
            Assert.That(TextPartsOf(OtherIn(VariantPath)), Is.Zero);
            Assert.That(Manual(), Is.Empty);
        }

        // TextMesh requires MeshRenderer.
        static void AddText(GameObject go)
        {
            go.AddComponent<MeshRenderer>();
            go.AddComponent<TextMesh>();
        }

        static void RemoveText(GameObject go)
        {
            Object.DestroyImmediate(go.GetComponent<TextMesh>());
            Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
        }

        static int TextPartsOf(GameObject go) =>
            go.GetComponents<TextMesh>().Length + go.GetComponents<MeshRenderer>().Length;

        static GameObject OtherIn(string path) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find("Other").gameObject;

        static Vector3 ChildPositionIn(string path) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find("Child").localPosition;
    }
}
