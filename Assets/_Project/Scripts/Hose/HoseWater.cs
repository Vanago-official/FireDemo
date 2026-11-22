using FireDemo.Core;
using FireDemo.Extinguish;
using FireDemo.Fire;
using FireDemo.Water;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>Куди дістав струмінь і що він зробив (для удару струмом).</summary>
    public struct StreamResult
    {
        public bool HasHit;
        public Vector3 End;
        /// <summary>Куди впала вода (підлога або водойма); має сенс, коли <see cref="HasHit"/>.</summary>
        public Vector3 Floor;
        public CoolingResult Cooling;
    }

    /// <summary>Звідки й як летить вода струменя (сопло, швидкість) — для рідини з частинок.</summary>
    public struct StreamFlow
    {
        /// <summary>Сопло: звідси вилітають краплі.</summary>
        public Vector3 Nozzle;
        /// <summary>Швидкість крапель біля сопла, м/с (вектор).</summary>
        public Vector3 Velocity;
        /// <summary>Скільки води вилетіло за тік, л.</summary>
        public float Water;
        /// <summary>Тривалість тіку, с: краплі розкладаються по дузі за цей час.</summary>
        public float Duration;
        /// <summary>Розкид поперек струменя, м/с.</summary>
        public float Spread;
    }

    /// <summary>
    /// [Server] Спільний струмінь води шланга і відкритого патрубка: промінь (охолодження першого вогню
    /// на шляху, куди дістав — для удару струмом) і справжня вода — краплі рідини летять із сопла дугою,
    /// б'ються об стіни й гравців і стікають у калюжу (<see cref="PuddleSystem.EmitStream"/>).
    /// </summary>
    public static class HoseWater
    {
        public static StreamResult Pour(FireSystem fire, PuddleSystem puddles, Transform ignore,
            Vector3 origin, Vector3 direction, float range, float coolingRadius, float cooling, StreamFlow flow)
        {
            var result = new StreamResult();
            result.HasHit = PhysicsQueries.RaycastIgnoring(ignore, origin, direction, range, out var hit);
            result.End = result.HasHit ? hit.point : origin + direction * range;
            result.Cooling = Cool(fire, origin, result.End, coolingRadius, cooling);
            if (fire != null) fire.ReportAgent(origin, result.End, coolingRadius, CoolingAgent.Water);
            result.Floor = result.End;
            if (puddles != null) puddles.EmitStream(flow.Nozzle, flow.Velocity, flow.Water, flow.Duration, flow.Spread);

            if (!result.HasHit) return result;
            if (WaterSource.Of(hit.collider) != null) result.Floor = hit.point;
            else if (SprayTool.TryFindFloor(hit, out var floor)) result.Floor = floor;
            return result;
        }

        /// <summary>Охолодити перший вогонь, повз який проходить відрізок; якщо такого немає — його кінець.</summary>
        public static CoolingResult Cool(FireSystem fire, Vector3 origin, Vector3 end, float radius, float amount)
        {
            if (fire == null) return default;
            var point = end;
            float bestAlong = float.MaxValue;
            for (int i = 0; i < fire.NodeCount; i++)
            {
                if (fire.GetNodeState(i, out _) != FireNodeState.Burning) continue;
                if (!SprayMath.PassesNear(origin, end, fire.NodePosition(i), radius, out float along, out var closest)) continue;
                if (along >= bestAlong) continue;
                bestAlong = along;
                point = closest;
            }
            return fire.ApplyCooling(point, radius, amount);
        }
    }
}
