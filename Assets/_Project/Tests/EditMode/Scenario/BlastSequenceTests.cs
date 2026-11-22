using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class BlastSequenceTests
    {
        ScenarioConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<ScenarioConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void Puffs_HiddenBeforeBlast_AndAfterLifetime()
        {
            for (int i = 0; i < BlastSequence.PuffCount; i++)
            {
                Assert.IsFalse(BlastSequence.Puff(i, -0.1f, 1f, _config, out _));
                Assert.IsFalse(BlastSequence.Puff(i, _config.FireballLifetime + 1f, 1f, _config, out _));
            }
        }

        [Test]
        public void Core_GrowsFast_ThenCoolsAndRises()
        {
            Assert.IsTrue(BlastSequence.Puff(0, 0.25f, 1f, _config, out var early));
            Assert.Greater(early.Size, _config.FireballSize * 0.8f, "За чверть секунди куля вже на повний зріст");
            Assert.Less(early.Cool, 0.4f, "Ще гаряча");

            Assert.IsTrue(BlastSequence.Puff(0, 1.6f, 1f, _config, out var late));
            Assert.Greater(late.Cool, 0.99f, "Уже дим");
            Assert.Greater(late.Offset.y, early.Offset.y, "Клуб піднімається");
        }

        [Test]
        public void Puffs_FlyOutward_FromWall()
        {
            for (int i = 0; i < BlastSequence.PuffCount; i++)
            {
                Assert.IsTrue(BlastSequence.Puff(i, 0.6f, 1f, _config, out var puff));
                Assert.Greater(puff.Offset.z, 0f, $"Клуб {i} — назовні від стіни");
            }
        }

        [Test]
        public void Puff_PopsAway_BeforeLifetimeEnds()
        {
            Assert.IsTrue(BlastSequence.Puff(0, _config.FireballLifetime * 0.5f, 1f, _config, out var mid));
            bool visible = BlastSequence.Puff(0, _config.FireballLifetime * 0.98f, 1f, _config, out var end);
            Assert.IsTrue(!visible || end.Size < mid.Size * 0.1f, "Наприкінці клуб лопається (зменшується до нуля)");
        }

        [Test]
        public void Shockwave_ExpandsToRadius_ThenEnds()
        {
            Assert.IsTrue(BlastSequence.Shockwave(0.05f, _config, out float r1, out _));
            Assert.IsTrue(BlastSequence.Shockwave(_config.ShockwaveDuration * 0.9f, _config, out float r2, out float thin));
            Assert.Greater(r2, r1);
            Assert.LessOrEqual(r2, _config.ShockwaveRadius + 1e-3f);
            Assert.Less(thin, 0.2f);
            Assert.IsFalse(BlastSequence.Shockwave(_config.ShockwaveDuration, _config, out _, out _));
        }

        [Test]
        public void Deafness_ClearAtFirst_MuffledThenRecovers()
        {
            Assert.AreEqual(22000f, BlastSequence.DeafCutoff(-1f, _config), 1f);
            Assert.AreEqual(22000f, BlastSequence.DeafCutoff(0.02f, _config), 1f, "Перший удар — чисто");
            Assert.AreEqual(_config.DeafCutoff, BlastSequence.DeafCutoff(1f, _config), 1f, "Оглух");
            Assert.AreEqual(22000f, BlastSequence.DeafCutoff(_config.DeafDuration, _config), 1f, "Відійшов");
        }

        [Test]
        public void FovKick_OnlyRightAfterBlast()
        {
            Assert.AreEqual(0f, BlastSequence.FovKick(-0.5f, _config));
            Assert.Greater(BlastSequence.FovKick(0.05f, _config), _config.FovKick * 0.5f);
            Assert.AreEqual(0f, BlastSequence.FovKick(3f, _config));
        }

        [Test]
        public void Tatters_FlyFartherThanNeighbours()
        {
            Assert.IsTrue(BlastSequence.IsTatter(3));
            Assert.IsTrue(BlastSequence.Puff(3, 0.8f, 1f, _config, out var tatter));
            Assert.IsTrue(BlastSequence.Puff(2, 0.8f, 1f, _config, out var normal));
            var flatT = new Vector3(tatter.Offset.x, 0f, tatter.Offset.z);
            var flatN = new Vector3(normal.Offset.x, 0f, normal.Offset.z);
            Assert.Greater(flatT.magnitude, flatN.magnitude, "Клапоть відлітає далі");
            Assert.Less(tatter.Size, normal.Size);
        }

        [Test]
        public void Explosion_IsLopsided_TowardBias()
        {
            float sumX = 0f, sumY = 0f;
            for (int i = 0; i < BlastSequence.PuffCount; i++)
            {
                if (!BlastSequence.Puff(i, 0.5f, 1f, _config, out var puff)) continue;
                sumX += puff.Offset.x;
                sumY += puff.Offset.y;
            }
            Assert.Greater(sumX, 0f, "Перекіс уздовж фасаду (FireballBias.x > 0)");
            Assert.Greater(sumY, 0f, "Перекіс угору");
        }

        [Test]
        public void Puffs_Boil_NonUniformly()
        {
            Assert.IsTrue(BlastSequence.Puff(5, 0.7f, 1f, _config, out var puff));
            Assert.AreNotEqual(puff.Stretch.x, puff.Stretch.y, "Кипить — розтягується по осях по-різному");
        }

        [Test]
        public void Spikes_ShootFast_ThenRetract()
        {
            int early = 0, late = 0;
            for (int i = 0; i < BlastSequence.SpikeCount; i++)
            {
                if (BlastSequence.Spike(i, 0.12f, _config, out var s) && s.Length > _config.SpikeLength * 0.25f)
                {
                    early++;
                    Assert.Greater(s.Direction.z, 0f, "Назовні від стіни");
                }
                if (BlastSequence.Spike(i, _config.SpikeTime * 1.5f, _config, out _)) late++;
            }
            Assert.Greater(early, BlastSequence.SpikeCount / 2, "За ~0.1 с більшість язиків уже довгі");
            Assert.AreEqual(0, late, "Потім втягнулись");
        }

        [Test]
        public void Embers_FallAndBurnOut()
        {
            Assert.IsTrue(BlastSequence.Ember(0, 0.3f, _config, out var a, out _));
            Assert.IsTrue(BlastSequence.Ember(0, 1.8f, _config, out var b, out _));
            Assert.Greater(b.z, a.z, "Летить назовні");
            Assert.Less(b.y, a.y + 5f);
            Assert.IsFalse(BlastSequence.Ember(0, _config.EmberLifetime + 0.1f, _config, out _, out _));
        }

        [Test]
        public void SmokeCap_AppearsAfterFire_AndOutlivesIt()
        {
            Assert.IsFalse(BlastSequence.Cap(0, _config.CapDelay * 0.5f, _config, out _));
            Assert.IsTrue(BlastSequence.Cap(0, _config.FireballLifetime + 1f, _config, out var cap));
            Assert.AreEqual(1f, cap.Cool);
            Assert.Greater(cap.Offset.y, _config.FireballRise * 0.5f, "Вгорі");
        }

        [Test]
        public void WindowBreakDelay_GrowsWithDistance()
        {
            Assert.AreEqual(0f, BlastSequence.WindowBreakDelay(0f, _config), 1e-6f);
            Assert.AreEqual(5f / _config.WindowBreakWaveSpeed, BlastSequence.WindowBreakDelay(5f, _config), 1e-6f);
            Assert.Greater(BlastSequence.WindowBreakDelay(6f, _config), BlastSequence.WindowBreakDelay(2.5f, _config));
        }
    }
}
