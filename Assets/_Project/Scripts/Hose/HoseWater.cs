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

    /// <summary>
    /// [Server] Спільний струмінь води шланга і відкритого патрубка: промінь, охолодження першого
    /// вогню на шляху, калюжа під точкою влучання (у водойму — без калюжі).
    /// </summary>
    public static class HoseWater
    {
        public static StreamResult Pour(FireSystem fire, PuddleSystem puddles, Transform ignore,
            Vector3 origin, Vector3 direction, float range, float coolingRadius, float cooling, float water)
        {
            var result = new StreamResult();
            result.HasHit = PhysicsQueries.RaycastIgnoring(ignore, origin, direction, range, out var hit);
            result.End = result.HasHit ? hit.point : origin + direction * range;
            result.Cooling = Cool(fire, origin, result.End, coolingRadius, cooling);
            if (fire != null) fire.ReportAgent(origin, result.End, coolingRadius, CoolingAgent.Water);
            result.Floor = result.End;

            if (!result.HasHit) return result;
            if (WaterSource.Of(hit.collider) != null)
            {
                result.Floor = hit.point;
                return result;
            }
            if (SprayTool.TryFindFloor(hit, out var floor))
            {
                result.Floor = floor;
                if (water > 0f && puddles != null) puddles.AddWater(floor, water, Vector3.ProjectOnPlane(direction, Vector3.up) * 2f);
            }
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
