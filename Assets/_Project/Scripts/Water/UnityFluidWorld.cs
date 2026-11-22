using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// [Server] Світ для <see cref="FluidSimulation"/> через фізику Unity: підлога — промінь униз,
    /// перешкоди — SphereCast. Тригери не заважають; гравці — лише краплям у польоті (вода на підлозі
    /// обтікає їх через <see cref="FluidSimulation.Push"/>, а не як стіну). Провідна водойма (ставок, колодязь) ковтає воду.
    /// </summary>
    public sealed class UnityFluidWorld : IFluidWorld
    {
        readonly int _mask;
        readonly RaycastHit[] _hits = new RaycastHit[8];

        public UnityFluidWorld(int mask) => _mask = mask;

        public bool ProbeFloor(Vector3 from, float maxDistance, out Vector3 point, out Vector3 normal, out bool sink)
        {
            int count = Physics.RaycastNonAlloc(from, Vector3.down, _hits, maxDistance, _mask, QueryTriggerInteraction.Ignore);
            int best = Closest(count, false, out sink);
            if (best < 0)
            {
                point = default;
                normal = Vector3.up;
                return false;
            }
            point = _hits[best].point;
            normal = _hits[best].normal;
            return true;
        }

        public bool Cast(Vector3 from, Vector3 to, float radius, out FluidHit hit) => CastInternal(from, to, radius, false, out hit);

        public bool CastAirborne(Vector3 from, Vector3 to, float radius, out FluidHit hit) => CastInternal(from, to, radius, true, out hit);

        bool CastInternal(Vector3 from, Vector3 to, float radius, bool players, out FluidHit hit)
        {
            hit = default;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < 1e-5f) return false;
            int count = Physics.SphereCastNonAlloc(from, radius, delta / distance, _hits, distance, _mask, QueryTriggerInteraction.Ignore);
            int best = Closest(count, players, out bool sink);
            if (best < 0) return false;
            var h = _hits[best];
            // SphereCast, що стартує всередині колайдера, дає distance 0 і нульову точку — беремо початок.
            hit.Point = h.distance > 0f ? h.point : from;
            hit.Normal = h.distance > 0f ? h.normal : -delta / distance;
            hit.Distance = h.distance;
            hit.Sink = sink;
            hit.Body = players && IsPlayer(h.collider);
            return true;
        }

        // Найближче влучання. Гравців вода на підлозі обтікає поштовхом, а не стіною — їх пропускаємо;
        // крапля в польоті (players) об гравця б'ється, але не тоді, коли вилетіла зсередини нього
        // (сопло в руках, камера в капсулі — distance 0).
        int Closest(int count, bool players, out bool sink)
        {
            int best = -1;
            sink = false;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var h = _hits[i];
                if (h.distance >= bestDistance) continue;
                if (IsPlayer(h.collider) && (!players || h.distance <= 0f)) continue;
                bestDistance = h.distance;
                best = i;
            }
            if (best >= 0)
            {
                var source = WaterSource.Of(_hits[best].collider);
                sink = source != null && source.Conductive;
            }
            return best;
        }

        readonly System.Collections.Generic.Dictionary<int, bool> _isPlayer = new();

        // Гравець і все, що він тримає (предмет у руках — у його ієрархії). Кеш за колайдером:
        // корінь і компонент на кожен промінь дорогі. Рухомі предмети не кешуємо — їх кладуть і беруть.
        bool IsPlayer(Collider collider)
        {
            int key = collider.GetInstanceID();
            if (_isPlayer.TryGetValue(key, out bool cached)) return cached;
            var root = collider.transform.root.GetComponent<Unity.Netcode.NetworkObject>();
            bool player = root != null && root.IsPlayerObject;
            if (player || collider.attachedRigidbody == null) _isPlayer[key] = player;
            return player;
        }
    }
}
