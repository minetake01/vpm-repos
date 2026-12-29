using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Compares and displays the prefab value and the scene value of one property.</summary>
    internal static class PropertyValues
    {
        const double Tolerance = 1e-6;

        public static bool AreSame(SerializedProperty scene, SerializedProperty prefab, GameObject instanceRoot)
        {
            if (scene.propertyType != prefab.propertyType) return false;
            if (scene.propertyType != SerializedPropertyType.ObjectReference)
                return SerializedProperty.DataEquals(scene, prefab);

            var sceneObject = scene.objectReferenceValue;
            var prefabObject = prefab.objectReferenceValue;
            if (sceneObject == prefabObject) return true;
            if (sceneObject == null || prefabObject == null) return false;
            // Another instance of the same prefab has the same source, so the source alone does not prove equality.
            return PrefabUtility.GetCorrespondingObjectFromSource(sceneObject) == prefabObject
                   && PrefabUtility.GetOutermostPrefabInstanceRoot(sceneObject) == instanceRoot;
        }

        public static bool DiffersOnlyByNoise(SerializedProperty scene, SerializedProperty prefab)
        {
            if (scene.propertyType != prefab.propertyType) return false;
            var a = Components(scene);
            if (a == null) return false;
            var b = Components(prefab);

            // q and -q are the same rotation.
            if (scene.propertyType == SerializedPropertyType.Quaternion)
                return Near(a, b, Tolerance) || Near(a, b.Select(x => -x).ToArray(), Tolerance);

            return Near(a, b, a.Concat(b).Max(Math.Abs) * Tolerance);
        }

        static bool Near(double[] a, double[] b, double tolerance)
        {
            return a.Zip(b, (x, y) => Math.Abs(x - y) <= tolerance).All(near => near);
        }

        static double[] Components(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Float:
                    return new[] { p.doubleValue };
                case SerializedPropertyType.Vector2:
                    return new double[] { p.vector2Value.x, p.vector2Value.y };
                case SerializedPropertyType.Vector3:
                    return new double[] { p.vector3Value.x, p.vector3Value.y, p.vector3Value.z };
                case SerializedPropertyType.Vector4:
                    return new double[] { p.vector4Value.x, p.vector4Value.y, p.vector4Value.z, p.vector4Value.w };
                case SerializedPropertyType.Quaternion:
                    var q = p.quaternionValue;
                    return new double[] { q.x, q.y, q.z, q.w };
                case SerializedPropertyType.Color:
                    var c = p.colorValue;
                    return new double[] { c.r, c.g, c.b, c.a };
                default:
                    return null;
            }
        }

        public static string Format(SerializedProperty p)
        {
            if (p == null) return "なし";
            if (p.isArray && p.propertyType == SerializedPropertyType.Generic) return $"{p.arraySize} 個";
            switch (p.propertyType)
            {
                case SerializedPropertyType.Boolean:
                    return p.boolValue ? "オン" : "オフ";
                case SerializedPropertyType.Float:
                    return p.doubleValue.ToString("G6");
                case SerializedPropertyType.String:
                    return string.IsNullOrEmpty(p.stringValue) ? "なし" : p.stringValue;
                case SerializedPropertyType.ObjectReference:
                    return p.objectReferenceValue != null ? p.objectReferenceValue.name : "なし";
                case SerializedPropertyType.Enum:
                    var names = p.enumDisplayNames;
                    return p.enumValueIndex >= 0 && p.enumValueIndex < names.Length
                        ? names[p.enumValueIndex]
                        : p.intValue.ToString();
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.ArraySize:
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.Character:
                    return p.longValue.ToString();
                case SerializedPropertyType.Vector2:
                    return p.vector2Value.ToString("G5");
                case SerializedPropertyType.Vector3:
                    return p.vector3Value.ToString("G5");
                case SerializedPropertyType.Vector4:
                    return p.vector4Value.ToString("G5");
                case SerializedPropertyType.Quaternion:
                    return p.quaternionValue.eulerAngles.ToString("G5");
                case SerializedPropertyType.Color:
                    return "#" + ColorUtility.ToHtmlStringRGBA(p.colorValue);
                default:
                    return "（比較で確認）";
            }
        }
    }
}
