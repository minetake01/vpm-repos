using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Minetake.PrefabOverrideTracker.Editor
{
    /// <summary>Finds where an inspector draws a property, or the closest related property it does draw.</summary>
    internal sealed class PropertyLocator
    {
        readonly VisualElement inspector;
        string path;
        int bestRank;
        VisualElement bestContainer;
        float bestTop;

        public PropertyLocator(VisualElement inspector)
        {
            this.inspector = inspector;
            inspector.Query<IMGUIContainer>().ForEach(Observe);
        }

        public void Search(string propertyPath)
        {
            path = propertyPath;
            bestRank = 0;
            Repaint();
        }

        public void Repaint() => inspector.Query<IMGUIContainer>().ForEach(container => container.MarkDirtyRepaint());

        /// <returns>The top of the property in the coordinates of <paramref name="space"/>, or NaN if it is not drawn.</returns>
        public float FindTop(VisualElement space)
        {
            var bound = inspector.Query<BindableElement>().ToList()
                .Select(element => (element, rank: Rank(element.bindingPath)))
                .Where(candidate => candidate.rank > 0)
                .OrderByDescending(candidate => candidate.rank).FirstOrDefault();
            if (bound.rank > bestRank) return bound.element.ChangeCoordinatesTo(space, Vector2.zero).y;
            return bestRank > 0 ? bestContainer.ChangeCoordinatesTo(space, new Vector2(0, bestTop)).y : float.NaN;
        }

        void Observe(IMGUIContainer container)
        {
            var draw = container.onGUIHandler;
            container.onGUIHandler = () =>
            {
                if (path == null || Event.current.type != EventType.Repaint)
                {
                    draw();
                    return;
                }

                if (bestContainer == container) bestRank = 0;
                var origin = GUIUtility.GUIToScreenPoint(Vector2.zero).y;
                using (new EditorGUIUtility.PropertyCallbackScope((rect, property) =>
                       {
                           var rank = Rank(property.propertyPath);
                           if (rank <= bestRank) return;
                           bestRank = rank;
                           bestContainer = container;
                           bestTop = GUIUtility.GUIToScreenPoint(rect.position).y - origin;
                       }))
                    draw();
            };
        }

        /// <summary>Prefers the property itself, then a part of it, then its nearest parent; 0 when unrelated.</summary>
        int Rank(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return 0;
            if (candidate == path) return int.MaxValue;
            if (candidate.StartsWith(path + ".", StringComparison.Ordinal)) return int.MaxValue - 1;
            return path.StartsWith(candidate + ".", StringComparison.Ordinal) ? candidate.Length : 0;
        }
    }
}
