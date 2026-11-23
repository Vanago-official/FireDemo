using System;
using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>
    /// З'єднує кінцівки з тілом: для кожного ланцюга (плече → кисть, стегно → стопа) ставить два сегменти
    /// (мешi вздовж локальної +Z, від суглоба) за <see cref="TwoBoneIK"/>. Кисті й стопи рухає хтось інший
    /// (<see cref="PlayerAvatar"/>, <see cref="HumanRig"/>), ланцюг лише «дотягує» до них руки й ноги.
    /// Лише візуал. Порядок виконання — після аватара, щоб брати позиції кистей цього кадру.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class LimbChain : MonoBehaviour
    {
        [Serializable]
        public struct Chain
        {
            [Tooltip("Перший суглоб (плече, стегно).")]
            public Transform Root;
            [Tooltip("Ціль кінця (зап'ясток, щиколотка).")]
            public Transform Target;
            [Tooltip("Сегмент від Root (меш уздовж +Z). Позиція й поворот — світові, ставить ланцюг.")]
            public Transform Upper;
            [Tooltip("Сегмент від середнього суглоба до кінця.")]
            public Transform Lower;
            [Tooltip("Осі, у яких заданий полюс (зазвичай тіло).")]
            public Transform PoleFrame;
            [Tooltip("Напрям згину середнього суглоба в осях PoleFrame (лікоть — назад і вбік, коліно — вперед).")]
            public Vector3 PoleLocal;
            [Min(0.01f)] public float UpperLength;
            [Min(0.01f)] public float LowerLength;
        }

        [SerializeField] Chain[] _chains = new Chain[0];
        [Tooltip("Наскільки кінцівка може мультяшно розтягнутися (1 — не розтягується).")]
        [SerializeField, Range(1f, 2.5f)] float _maxStretch = 1.6f;
        [Tooltip("Не рахувати в LateUpdate — Solve() викликає власник (HumanRig, з LOD).")]
        [SerializeField] bool _manual;

        public bool Manual { get => _manual; set => _manual = value; }

        public void Configure(Chain[] chains, float maxStretch, bool manual)
        {
            _chains = chains;
            _maxStretch = maxStretch;
            _manual = manual;
        }

        void LateUpdate()
        {
            if (!_manual) Solve();
        }

        /// <summary>Поставити сегменти всіх ланцюгів за поточними позиціями суглобів і цілей.</summary>
        public void Solve()
        {
            float scale = Mathf.Max(1e-3f, transform.lossyScale.y);
            for (int i = 0; i < _chains.Length; i++)
            {
                ref var c = ref _chains[i];
                if (c.Root == null || c.Target == null || c.Upper == null || c.Lower == null) continue;
                var root = c.Root.position;
                var pole = c.PoleFrame != null ? c.PoleFrame.TransformDirection(c.PoleLocal) : c.PoleLocal;
                TwoBoneIK.Solve(root, c.Target.position, pole, c.UpperLength * scale, c.LowerLength * scale,
                    _maxStretch, out var mid, out var end, out _);
                Place(c.Upper, root, mid, pole, c.UpperLength * scale);
                Place(c.Lower, mid, end, pole, c.LowerLength * scale);
            }
        }

        static void Place(Transform segment, Vector3 from, Vector3 to, Vector3 up, float restLength)
        {
            var delta = to - from;
            float length = delta.magnitude;
            if (length < 1e-5f) return;
            var forward = delta / length;
            if (Mathf.Abs(Vector3.Dot(forward, up.normalized)) > 0.999f) up = Vector3.Cross(forward, Vector3.right);
            segment.SetPositionAndRotation(from, Quaternion.LookRotation(forward, up));
            // Розтяг — лише вздовж кістки. Батько сегмента має той самий масштаб, що й ланцюг (ріст NPC),
            // тож світова довжина / світова довжина спокою = локальний масштаб по Z.
            var s = segment.localScale;
            segment.localScale = new Vector3(s.x, s.y, length / restLength);
        }
    }
}
