using FireDemo.Player;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Player
{
    public class PlayerMotorTests
    {
        PlayerMovementConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<PlayerMovementConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_config);
        }

        static MotorInput Forward(bool sprint = false, bool crouch = false, bool jump = false) =>
            new MotorInput { Move = Vector2.up, Sprint = sprint, Crouch = crouch, JumpPressed = jump };

        [Test]
        public void Walk_UsesWalkSpeed()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(), true, true, 0.02f);
            Assert.AreEqual(_config.WalkSpeed, v.z, 1e-4f);
        }

        [Test]
        public void SprintForward_UsesSprintSpeed()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(sprint: true), true, true, 0.02f);
            Assert.AreEqual(_config.SprintSpeed, v.z, 1e-4f);
        }

        [Test]
        public void SprintBackward_UsesWalkSpeed()
        {
            var motor = new PlayerMotor(_config);
            var input = new MotorInput { Move = Vector2.down, Sprint = true };
            var v = motor.Step(input, true, true, 0.02f);
            Assert.AreEqual(-_config.WalkSpeed, v.z, 1e-4f);
        }

        [Test]
        public void Crouch_UsesCrouchSpeed_AndLowersHeight()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(sprint: true, crouch: true), true, true, 1f);
            Assert.AreEqual(_config.CrouchSpeed, v.z, 1e-4f);
            Assert.AreEqual(_config.CrouchHeight, motor.CurrentHeight, 1e-4f);
            Assert.IsTrue(motor.IsCrouching);
        }

        [Test]
        public void CannotStandUp_UnderCeiling()
        {
            var motor = new PlayerMotor(_config);
            motor.Step(Forward(crouch: true), true, true, 1f);
            motor.Step(Forward(), true, false, 1f);
            Assert.IsTrue(motor.IsCrouching);
            Assert.AreEqual(_config.CrouchHeight, motor.CurrentHeight, 1e-4f);
        }

        [Test]
        public void DiagonalInput_IsClamped()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(new MotorInput { Move = new Vector2(1f, 1f) }, true, true, 0.02f);
            Assert.AreEqual(_config.WalkSpeed, new Vector2(v.x, v.z).magnitude, 1e-4f);
        }

        [Test]
        public void Jump_OnGround_GivesExpectedVelocity()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(jump: true), true, true, 0.02f);
            Assert.AreEqual(Mathf.Sqrt(2f * _config.Gravity * _config.JumpHeight), v.y, 1e-4f);
        }

        [Test]
        public void Jump_InAir_IsIgnored()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(jump: true), false, true, 0.1f);
            Assert.Less(v.y, 0f);
        }

        [Test]
        public void Jump_WhileCrouching_IsIgnored()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(crouch: true, jump: true), true, true, 0.02f);
            Assert.Less(v.y, 0f);
        }

        [Test]
        public void Gravity_AccumulatesInAir()
        {
            var motor = new PlayerMotor(_config);
            motor.Step(default, false, true, 0.5f);
            var v = motor.Step(default, false, true, 0.5f);
            Assert.AreEqual(-_config.Gravity, v.y, 1e-4f);
        }
    }
}
