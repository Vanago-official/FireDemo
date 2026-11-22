using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Проріз, через який вогонь іде на поверх вище: вікно (полум'я з розбитого чи відчиненого вікна лиже фасад
    /// і підпалює кімнату над ним) або край атріуму (завжди відкритий). <see cref="FireSystem"/> знаходить клітинки
    /// біля прорізу на цьому поверсі (джерела) і клітинку над ними на поверсі вище (ціль) і, поки біля прорізу горить,
    /// а проріз відкритий, з'єднує з ціллю найсильніший вогонь серед джерел. Закрите вікно над сильним вогнем довго гріється й лопається —
    /// подія <see cref="Overheated"/> (сервер), її слухає адаптер у модулі, що вміє ламати скло.
    /// </summary>
    public sealed class FireVent : MonoBehaviour
    {
        [Tooltip("Край атріуму, сходовий проліт: відкритий завжди, без перевірки скла.")]
        [SerializeField] bool _alwaysOpen;
        [Tooltip("Точка в приміщенні біля прорізу (локально), де шукаємо клітинку-джерело.")]
        [SerializeField] Vector3 _inside = new(0f, 0f, -0.6f);
        [Tooltip("Промінь крізь проріз (локально, від — до): щось тверде на ньому — проріз закритий.")]
        [SerializeField] Vector3 _probeFrom = new(0f, 0.3f, -0.4f);
        [SerializeField] Vector3 _probeTo = new(0f, 0.3f, 0.4f);

        static readonly RaycastHit[] Hits = new RaycastHit[8];

        public bool AlwaysOpen => _alwaysOpen;
        public Vector3 InsidePoint => transform.TransformPoint(_inside);

        /// <summary>Зовнішній кінець променя: тут малюється полум'я, що б'є з вікна.</summary>
        public Vector3 OutsidePoint => transform.TransformPoint(_probeTo);

        /// <summary>[Server] Сильний вогонь довго гріє закритий проріз — скло лопається.</summary>
        public event Action<FireVent> Overheated;

        internal void RaiseOverheated() => Overheated?.Invoke(this);

        /// <summary>Налаштування з editor-збирача рівня.</summary>
        public void Setup(bool alwaysOpen, Vector3 inside, Vector3 probeFrom, Vector3 probeTo)
        {
            _alwaysOpen = alwaysOpen;
            _inside = inside;
            _probeFrom = probeFrom;
            _probeTo = probeTo;
        }

        /// <summary>
        /// [Server] Чи відкритий проріз: на промені немає твердого (стіна, скло, кінематична стулка).
        /// Гравці й фізичні предмети не закривають.
        /// </summary>
        public bool IsOpen()
        {
            if (_alwaysOpen) return true;
            var from = transform.TransformPoint(_probeFrom);
            var delta = transform.TransformPoint(_probeTo) - from;
            float distance = delta.magnitude;
            if (distance < 0.01f) return true;
            int count = Physics.RaycastNonAlloc(from, delta / distance, Hits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = Hits[i].collider;
                if (collider is CharacterController) continue;
                var body = collider.attachedRigidbody;
                if (body == null || body.isKinematic) return false;
            }
            return true;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = _alwaysOpen ? Color.cyan : new Color(1f, 0.5f, 0.1f);
            Gizmos.DrawWireSphere(InsidePoint, 0.15f);
            Gizmos.DrawLine(transform.TransformPoint(_probeFrom), transform.TransformPoint(_probeTo));
        }
    }

    /// <summary>Правила прорізів. Чиста логіка.</summary>
    public static class FireVentRules
    {
        /// <summary>
        /// Усі клітинки в радіусі від <paramref name="point"/> (по горизонталі) з висотою від point.y + minRise
        /// до point.y + maxRise — у <paramref name="result"/> (очищується).
        /// </summary>
        public static void FindCells(IReadOnlyList<Vector3> cells, int cellCount, Vector3 point, float radius,
            float minRise, float maxRise, List<int> result)
        {
            result.Clear();
            float radiusSqr = radius * radius;
            for (int i = 0; i < cellCount; i++)
            {
                var c = cells[i];
                float dy = c.y - point.y;
                if (dy < minRise || dy > maxRise) continue;
                float dx = c.x - point.x, dz = c.z - point.z;
                if (dx * dx + dz * dz <= radiusSqr) result.Add(i);
            }
        }

        /// <summary>
        /// Найближча за горизонталлю клітинка до <paramref name="point"/> у радіусі, висота якої — від
        /// point.y + <paramref name="minRise"/> до point.y + <paramref name="maxRise"/>. −1, якщо немає.
        /// </summary>
        public static int FindCell(IReadOnlyList<Vector3> cells, int cellCount, Vector3 point, float radius, float minRise, float maxRise)
        {
            int best = -1;
            float bestSqr = radius * radius;
            for (int i = 0; i < cellCount; i++)
            {
                var c = cells[i];
                float dy = c.y - point.y;
                if (dy < minRise || dy > maxRise) continue;
                float dx = c.x - point.x, dz = c.z - point.z;
                float sqr = dx * dx + dz * dz;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// Таймер перегріву закритого прорізу: росте, поки джерело горить (швидше на повній силі),
        /// спадає вдвічі швидше, коли не горить. true — щойно перегрівся (таймер обнуляється).
        /// </summary>
        public static bool StepOverheat(ref float timer, bool sourceBurning, float intensity, float burstSeconds, float dt)
        {
            if (sourceBurning)
                timer += dt * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(intensity));
            else
                timer = Mathf.Max(0f, timer - dt * 2f);
            if (burstSeconds <= 0f || timer < burstSeconds) return false;
            timer = 0f;
            return true;
        }
    }
}
