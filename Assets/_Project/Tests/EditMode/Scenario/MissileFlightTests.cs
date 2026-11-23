using FireDemo.EditorTools;
using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class MissileFlightTests
    {
        static MissileFlight Flight() => new(new Vector3(11f, 1.8f, 0f), Vector3.left,
            new Vector3(70f, 420f, 60f), new Vector3(25f, 160f, 30f), 2f, 1.35f);

        [Test]
        public void StartsHighInSky_EndsInsideBuilding()
        {
            var f = Flight();
            Assert.Greater(f.Evaluate(0f).y, 400f);
            var end = f.Evaluate(1f);
            Assert.Greater(end.x, 11f, "Кінець — за фасадом, усередині будинку");
            Assert.Less(end.y, 1.8f, "Ракета йде вниз");
        }

        [Test]
        public void DivesSteeply_AndAccelerates()
        {
            var f = Flight();
            Assert.Less(f.Direction(0.95f).y, -0.7f, "Крутий кут падіння");
            float slow = Vector3.Distance(f.Evaluate(0f), f.Evaluate(0.1f));
            float fast = Vector3.Distance(f.Evaluate(0.9f), f.Evaluate(1f));
            Assert.Greater(slow, 0f);
            Assert.Greater(f.Evaluate(0.5f).y, f.Evaluate(0.9f).y);
            Assert.That(fast, Is.GreaterThan(0f));
        }

        [Test]
        public void Timeline_ShahedApproachAt5_5s_CrowdReactsAfterBlast_WithDefaults()
        {
            var c = ScriptableObject.CreateInstance<ScenarioConfig>();
            var t = ScenarioTimeline.FromConfig(c);
            Assert.AreEqual(5.5f, t.ApproachStart, 1e-4f, "Гудіння й підліт шахеда — на 5.5-й секунді (за 6 с до вибуху)");
            Assert.Greater(t.ExplosionTime + c.CrowdAlertLead, t.ExplosionTime, "Натовп реагує лише після вибуху");
            Assert.Greater(t.CutsceneEnd, t.ExplosionTime + c.RunOutDelay, "Люди вибігають ще в катсцені");
            Object.DestroyImmediate(c);
        }
    }

    public class IntroGeometryTests
    {
        [Test]
        public void BreachArch_FullWidthAtGround_ClosesAtTopOfSecondFloor()
        {
            const float fh = 3.6f;
            Assert.Less(StreetLevelBuilder.BreachArchDistance(0f, 0.5f, fh, 0f), 0.5f, "Центр унизу — дірка");
            Assert.Less(StreetLevelBuilder.BreachArchDistance(3.5f, 0.5f, fh, 0f), 1f, "Унизу — широко (можна зайти)");
            Assert.Less(StreetLevelBuilder.BreachArchDistance(0f, 5.5f, fh, 0f), 1f, "Дірка сягає 2-го поверху");
            Assert.Greater(StreetLevelBuilder.BreachArchDistance(0f, 7.1f, fh, 0f), 1f, "Під стелею 2-го поверху стіна лишається");
            Assert.Greater(StreetLevelBuilder.BreachArchDistance(4.9f, 6f, fh, 0f), 1f, "Верхні кути — стіна (рвана арка)");
        }

        [Test]
        public void CraterProfile_FlatBottom_RaisedRim_MeetsGround()
        {
            Assert.AreEqual(0.03f, IntroLevelBuilder.CraterProfile(0f, 0.5f, 0.5f), 1e-5f);
            Assert.Greater(IntroLevelBuilder.CraterProfile(0.72f, 0.5f, 0.5f), 0.3f, "Вал");
            Assert.AreEqual(0f, IntroLevelBuilder.CraterProfile(1f, 0.5f, 0.5f), 1e-5f, "Край — урівень із землею");
        }
    }
}
