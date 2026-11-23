using FireDemo.Avatar;
using NUnit.Framework;
using UnityEngine;
using HumanPose = FireDemo.Avatar.HumanPose;

namespace FireDemo.Tests.Avatar
{
    public class TwoBoneIKTests
    {
        [Test]
        public void Solve_ReachableTarget_EndOnTargetAndBonesKeepLength()
        {
            var root = Vector3.zero;
            var target = new Vector3(0f, -0.3f, 0.1f);
            TwoBoneIK.Solve(root, target, Vector3.back, 0.2f, 0.2f, 1.6f, out var mid, out var end, out float stretch);
            Assert.AreEqual(1f, stretch, 1e-4f);
            Assert.AreEqual(0f, Vector3.Distance(end, target), 1e-3f);
            Assert.AreEqual(0.2f, Vector3.Distance(root, mid), 1e-3f);
            Assert.AreEqual(0.2f, Vector3.Distance(mid, end), 1e-3f);
        }

        [Test]
        public void Solve_BendsTowardPole()
        {
            TwoBoneIK.Solve(Vector3.zero, new Vector3(0f, -0.3f, 0f), Vector3.forward, 0.2f, 0.2f, 1f, out var mid, out _, out _);
            Assert.Greater(mid.z, 0.05f);
        }

        [Test]
        public void Solve_FarTarget_StretchesUpToLimit()
        {
            TwoBoneIK.Solve(Vector3.zero, new Vector3(0f, 0f, 0.5f), Vector3.up, 0.2f, 0.2f, 1.6f, out _, out var end, out float stretch);
            Assert.AreEqual(1.25f, stretch, 1e-3f);
            Assert.AreEqual(0.5f, end.z, 1e-2f);

            TwoBoneIK.Solve(Vector3.zero, new Vector3(0f, 0f, 2f), Vector3.up, 0.2f, 0.2f, 1.6f, out _, out end, out stretch);
            Assert.AreEqual(1.6f, stretch, 1e-4f);
            Assert.Less(end.z, 0.65f);
        }

        [Test]
        public void Solve_PoleAlongAxis_DoesNotProduceNaN()
        {
            TwoBoneIK.Solve(Vector3.zero, Vector3.down * 0.3f, Vector3.down, 0.2f, 0.2f, 1f, out var mid, out _, out _);
            Assert.IsFalse(float.IsNaN(mid.x) || float.IsNaN(mid.y) || float.IsNaN(mid.z));
        }
    }

    public class HumanPoseRulesTests
    {
        [Test]
        public void ResolveLocomotion_BySpeed()
        {
            Assert.AreEqual(HumanPose.Idle, HumanPoseRules.ResolveLocomotion(HumanPose.Walk, 0.1f, 0.25f, 3f));
            Assert.AreEqual(HumanPose.Walk, HumanPoseRules.ResolveLocomotion(HumanPose.Idle, 1.5f, 0.25f, 3f));
            Assert.AreEqual(HumanPose.Run, HumanPoseRules.ResolveLocomotion(HumanPose.Walk, 4f, 0.25f, 3f));
            Assert.AreEqual(HumanPose.Panic, HumanPoseRules.ResolveLocomotion(HumanPose.Panic, 4f, 0.25f, 3f));
        }

        [Test]
        public void PunchWeight_RisesAndReturns()
        {
            Assert.AreEqual(0f, HumanPoseRules.PunchWeight(0f));
            Assert.AreEqual(1f, HumanPoseRules.PunchWeight(0.3f), 1e-4f);
            Assert.AreEqual(0f, HumanPoseRules.PunchWeight(1f));
            Assert.AreEqual(0f, HumanPoseRules.PunchWeight(float.NaN));
        }

        static PoseTargets Eval(HumanPose pose, float punch = 0f) => HumanPoseRules.Evaluate(pose, 0f, 0f, 0f, punch,
            new Vector3(0.44f, 0.85f, 0.06f), new Vector3(0.15f, 0.08f, 0.02f), 0.3f, 0.16f, 0.22f, 0.06f, 0.14f, 11f, 0.35f);

        [Test]
        public void Panic_HandsAboveHead()
        {
            var t = Eval(HumanPose.Panic);
            Assert.Greater(t.HandLeft.y, 1.3f);
            Assert.Greater(t.HandRight.y, 1.3f);
        }

        [Test]
        public void Fight_PunchMovesRightFistForward()
        {
            Assert.Greater(Eval(HumanPose.Fight, 1f).HandRight.z, Eval(HumanPose.Fight, 0f).HandRight.z + 0.2f);
        }

        [Test]
        public void KnockedOutAndCarried_AreLimp()
        {
            Assert.IsTrue(Eval(HumanPose.KnockedOut).Limp);
            Assert.IsTrue(Eval(HumanPose.Carried).Limp);
            Assert.IsFalse(Eval(HumanPose.Walk).Limp);
        }

        [Test]
        public void Cower_CrouchesAndLeansForward()
        {
            var t = Eval(HumanPose.Cower);
            Assert.Greater(t.Drop, 0.1f);
            Assert.Greater(t.TorsoPitch, 10f);
        }
    }
}
