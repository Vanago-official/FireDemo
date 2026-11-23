using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Контур навколо того, з чим локальний гравець може щось зробити під прицілом: ціль <see cref="PlayerInteractor"/>
    /// (взаємодія, підбір, хапання), а якщо її немає — найближчий під прицілом <see cref="IOutlineTarget"/> (дошки, NPC).
    /// Лише локально, на машині гравця. Лежить на <c>[Network]</c> поруч із <see cref="GameContext"/>.
    /// </summary>
    public sealed class HoverOutline : MonoBehaviour
    {
        [SerializeField] GameContext _context;
        [SerializeField] Color _color = new(1f, 0.9f, 0.55f, 0.95f);
        [Tooltip("Товщина контуру, пікселі.")]
        [SerializeField, Range(1f, 12f)] float _width = 3.5f;
        [Tooltip("Дальність пошуку IOutlineTarget (дошки, NPC), м.")]
        [SerializeField, Min(0.5f)] float _reach = 3.2f;

        readonly List<MeshFilter> _filters = new();
        GameObject _current;

        void LateUpdate()
        {
            var target = FindTarget();
            if (target != _current)
            {
                _current = target;
                OutlineDrawer.Collect(target, _filters);
            }
            if (_current == null || _filters.Count == 0) return;
            // Легке «дихання» — щоб контур читався як підказка, а не як частина моделі.
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f);
            var color = _color;
            color.a *= pulse;
            OutlineDrawer.Draw(_filters, color, _width);
        }

        GameObject FindTarget()
        {
            if (_context == null || !CursorLock.IsLocked || _context.ControlsLockedByCinematic) return null;
            if (_context.LocalPlayer is not PlayerInteractor interactor || interactor == null) return null;
            if (interactor.TargetObject != null) return interactor.TargetObject;

            var camera = _context.MainCamera;
            if (camera == null) return null;
            var eye = camera.transform;
            if (!PhysicsQueries.RaycastIgnoring(interactor.transform, eye.position, eye.forward, _reach, out var hit)) return null;
            foreach (var mb in hit.collider.GetComponentsInParent<MonoBehaviour>())
            {
                if (mb is IOutlineTarget t && t.OutlineEnabled) return mb.gameObject;
            }
            return null;
        }
    }
}
