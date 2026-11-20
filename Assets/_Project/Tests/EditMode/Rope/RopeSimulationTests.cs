using FireDemo.Rope;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Rope
{
    public class RopeSimulationTests
    {
        /// <summary>Підлога y = 0 і (за бажанням) вертикальний стовп-циліндр.</summary>
        sealed class FakeWorld : IRopeCollision
        {
            public bool Floor = true;
            /// <summary>Підлога — тонка плита (y від -0.02 до 0): виштовхує лише те, що всередині плити.</summary>
            public bool ThinFloor;
            public bool Post;
            public Vector3 PostCenter;
            public float PostRadius;

            public bool Resolve(ref Vector3 point, float radius, out Vector3 normal)
            {
                normal = Vector3.zero;
                bool hit = false;
                if (Floor && point.y < radius && (!ThinFloor || point.y > -0.02f - radius))
                {
                    point.y = radius;
                    normal += Vector3.up;
                    hit = true;
                }
                if (Post)
                {
                    var flat = new Vector3(point.x - PostCenter.x, 0f, point.z - PostCenter.z);
                    float min = PostRadius + radius;
                    if (flat.sqrMagnitude < min * min)
                    {
                        var dir = flat.sqrMagnitude > 1e-8f ? flat.normalized : Vector3.left;
                        point = new Vector3(PostCenter.x, point.y, PostCenter.z) + dir * min;
                        normal += dir;
                        hit = true;
                    }
                }
                if (hit) normal.Normalize();
                return hit;
            }

            public bool Sweep(Vector3 from, ref Vector3 to, float radius, out Vector3 normal)
            {
                normal = Vector3.zero;
                // Тонка підлога y = 0 (без товщини): шлях згори вниз через неї — зупинити.
                // Як реальний каст з відступом назад: точка, що лежить на підлозі (центр вище за неї), її бачить.
                if (!Floor || from.y < 0f || to.y >= radius) return false;
                float t = Mathf.Clamp01((from.y - radius) / (from.y - to.y));
                to = Vector3.Lerp(from, to, t);
                normal = Vector3.up;
                return true;
            }
        }

        static RopeSettings Settings(Vector3 gravity) => new()
        {
            Radius = 0.04f,
            Iterations = 20,
            Gravity = gravity,
            Damping = 0.95f,
            Friction = 0.4f,
            WrapMaxNormalY = 0.7f,
            SleepThreshold = 0.0015f,
            TeleportDistance = 3f,
        };

        static void Run(RopeSimulation rope, Vector3 a, Vector3 b, float length, int count, int steps,
            RopeSettings s, IRopeCollision world)
        {
            for (int i = 0; i < steps; i++) rope.Step(a, b, length, count, 0.02f, s, world);
        }

        [Test]
        public void Hanging_SegmentsDoNotStretch_AndSag()
        {
            var rope = new RopeSimulation();
            var a = new Vector3(0f, 3f, 0f);
            var b = new Vector3(2f, 3f, 0f);
            Run(rope, a, b, 3f, 11, 300, Settings(new Vector3(0f, -9.81f, 0f)), null);

            float segment = 3f / 10f;
            for (int i = 0; i < rope.Count - 1; i++)
                Assert.LessOrEqual(Vector3.Distance(rope[i], rope[i + 1]), segment * 1.05f);
            Assert.Less(rope[5].y, 2.5f, "середина провисає");
            Assert.AreEqual(a, rope[0]);
            Assert.AreEqual(b, rope[rope.Count - 1]);
        }

        [Test]
        public void Floor_StopsRope_AndIsNotAWrap()
        {
            var rope = new RopeSimulation();
            var world = new FakeWorld();
            Run(rope, new Vector3(0f, 0.5f, 0f), new Vector3(3f, 0.5f, 0f), 6f, 21, 300,
                Settings(new Vector3(0f, -9.81f, 0f)), world);

            for (int i = 0; i < rope.Count; i++) Assert.GreaterOrEqual(rope[i].y, 0.04f - 1e-4f);
            Assert.IsFalse(rope.GetLeash(6f, out var pivot, out float remaining));
            Assert.AreEqual(6f, remaining, 1e-4f);
            Assert.AreEqual(new Vector3(0f, 0.5f, 0f), pivot);
        }

        [Test]
        public void Post_WrapsRope_AndShortensLeash()
        {
            var rope = new RopeSimulation();
            var world = new FakeWorld { Floor = false, Post = true, PostCenter = new Vector3(0.15f, 0f, 0f), PostRadius = 0.3f };
            var a = new Vector3(0f, 0f, -2f);
            var b = new Vector3(0f, 0f, 2f);
            // Натягнута мотузка через стовп: огинає його і тисне — зачеп.
            // (З провисом, що не тисне на стовп, зачепу немає — і це правильно.)
            Run(rope, a, b, 4.0f, 29, 200, Settings(Vector3.zero), world);

            Assert.IsTrue(rope.GetLeash(4.0f, out var pivot, out float remaining));
            Assert.Less(remaining, 4.0f - 1.5f, "витрачено щонайменше шлях до стовпа");
            Assert.Greater(remaining, 0f);
            Assert.Less(Mathf.Abs(pivot.z), 1f, "зачеп — біля стовпа");
            for (int i = 0; i < rope.Count; i++)
            {
                var flat = new Vector2(rope[i].x - 0.15f, rope[i].z);
                Assert.GreaterOrEqual(flat.magnitude, 0.3f + 0.04f - 0.02f, $"точка {i} не в стовпі");
            }
        }

        [Test]
        public void FastFall_DoesNotTunnelThroughThinFloor()
        {
            var rope = new RopeSimulation();
            var world = new FakeWorld { ThinFloor = true };
            var a = new Vector3(0f, 0.5f, 0f);
            var b = new Vector3(2f, 0.5f, 0f);
            // Велика гравітація і крок: без перевірки шляху точки проскочили б 2-сантиметрову плиту.
            var s = Settings(new Vector3(0f, -400f, 0f));
            for (int i = 0; i < 60; i++) rope.Step(a, b, 4f, 15, 0.05f, s, world);

            for (int i = 0; i < rope.Count; i++) Assert.GreaterOrEqual(rope[i].y, 0f, $"точка {i} під підлогою");
        }

        [Test]
        public void StillRope_FallsAsleep_AndWakesWhenEndMoves()
        {
            var rope = new RopeSimulation();
            var world = new FakeWorld();
            var a = new Vector3(0f, 0.04f, 0f);
            var b = new Vector3(1f, 0.04f, 0f);
            Run(rope, a, b, 1.5f, 8, 400, Settings(new Vector3(0f, -9.81f, 0f)), world);
            Assert.IsTrue(rope.IsSleeping);

            rope.Step(a, b + Vector3.forward * 0.3f, 1.5f, 8, 0.02f, Settings(new Vector3(0f, -9.81f, 0f)), world);
            Assert.IsFalse(rope.IsSleeping);
        }

        [Test]
        public void EndTeleport_RelaysRope()
        {
            var rope = new RopeSimulation();
            var s = Settings(Vector3.zero);
            rope.Step(Vector3.zero, Vector3.right, 2f, 5, 0.02f, s, null);
            var far = new Vector3(50f, 0f, 0f);
            rope.Step(far, far + Vector3.right, 2f, 5, 0.02f, s, null);
            Assert.Less(Vector3.Distance(rope[2], far), 3f);
        }

        [Test]
        public void PointCount_Clamped()
        {
            Assert.AreEqual(13, RopeSimulation.PointCount(6f, 0.5f, 6, 56));
            Assert.AreEqual(56, RopeSimulation.PointCount(30f, 0.3f, 6, 56));
            Assert.AreEqual(6, RopeSimulation.PointCount(0.5f, 0.3f, 6, 56));
        }
    }
}
