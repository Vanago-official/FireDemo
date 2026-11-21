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

        // Крутимо симуляцію, доки швидкість не встановиться.
        static Vector3 Settle(PlayerMotor motor, MotorInput input, float yaw = 0f, bool grounded = true, float seconds = 3f)
        {
            Vector3 v = default;
            for (float t = 0f; t < seconds; t += 0.02f) v = motor.Step(input, yaw, grounded, true, 0.02f);
            return v;
        }

        [Test]
        public void Walk_ReachesWalkSpeed()
        {
            var v = Settle(new PlayerMotor(_config), Forward());
            Assert.AreEqual(_config.WalkSpeed, v.z, 1e-3f);
        }

        [Test]
        public void Walk_AcceleratesGradually()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(), 0f, true, true, 0.02f);
            Assert.AreEqual(_config.GroundAcceleration * 0.02f, v.z, 1e-4f);
        }

        [Test]
        public void ReleaseInput_DeceleratesGradually()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward());
            var v = motor.Step(default, 0f, true, true, 0.02f);
            Assert.AreEqual(_config.WalkSpeed - _config.GroundDeceleration * 0.02f, v.z, 1e-4f);
            v = Settle(motor, default);
            Assert.AreEqual(0f, v.z, 1e-4f);
        }

        [Test]
        public void Yaw_RotatesVelocityToWorld()
        {
            var v = Settle(new PlayerMotor(_config), Forward(), yaw: 90f);
            Assert.AreEqual(_config.WalkSpeed, v.x, 1e-3f);
            Assert.AreEqual(0f, v.z, 1e-3f);
        }

        [Test]
        public void Inertia_StaysInWorld_WhenLookTurns()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward(sprint: true));
            // Різко глянули вбік — перший крок ще несе в старому напрямку.
            var v = motor.Step(Forward(sprint: true), 90f, true, true, 0.02f);
            Assert.Greater(v.z, _config.SprintSpeed * 0.9f);
        }

        [Test]
        public void SharpTurnAtSprint_Skids()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward(sprint: true));
            motor.Step(Forward(sprint: true), 120f, true, true, 0.02f);
            Assert.Greater(motor.Skid, 0.3f);
        }

        [Test]
        public void SlowTurn_DoesNotSkid()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward());
            motor.Step(Forward(), 20f, true, true, 0.02f);
            Assert.AreEqual(0f, motor.Skid, 1e-4f);
        }

        [Test]
        public void Air_KeepsMomentum_AndControlIsWeak()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward(sprint: true));
            var v = motor.Step(default, 0f, false, true, 0.1f);
            Assert.Greater(v.z, _config.SprintSpeed * 0.95f);

            var back = new MotorInput { Move = Vector2.down };
            v = motor.Step(back, 0f, false, true, 0.1f);
            Assert.AreEqual(v.z, motor.HorizontalVelocity.z, 1e-4f);
            Assert.Greater(v.z, _config.SprintSpeed - _config.AirAcceleration * 0.2f - 1e-3f);
        }

        [Test]
        public void Landing_ReportsFallSpeed_Once()
        {
            var motor = new PlayerMotor(_config);
            motor.Step(default, 0f, false, true, 0.5f);
            motor.Step(default, 0f, true, true, 0.02f);
            Assert.AreEqual(_config.Gravity * 0.5f, motor.LandingSpeed, 1e-3f);
            motor.Step(default, 0f, true, true, 0.02f);
            Assert.AreEqual(0f, motor.LandingSpeed);
        }

        [Test]
        public void GroundFlicker_IsNotLanding()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward(sprint: true));
            // Один кадр «у повітрі» на стику підлоги.
            motor.Step(Forward(sprint: true), 0f, false, true, 0.02f);
            motor.Step(Forward(sprint: true), 0f, true, true, 0.02f);
            Assert.AreEqual(0f, motor.LandingSpeed);
        }

        [Test]
        public void Push_HasInertia_AndFades()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, default);
            // Ривок: 0.1 с сильної сили назад, потім нічого.
            for (int i = 0; i < 5; i++) motor.Step(default, 0f, true, true, 0.02f, 1f, new Vector3(0f, 0f, -30f));
            Assert.Less(motor.HorizontalVelocity.z, -1.5f);
            // Розгін гравця цю швидкість не «з'їдає» одразу — гасне тертям.
            var v = motor.Step(default, 0f, true, true, 0.02f);
            Assert.Less(v.z, -1f);
            v = Settle(motor, default);
            Assert.AreEqual(0f, v.z, 1e-3f);
        }

        [Test]
        public void LimitHorizontal_CutsToActual()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, Forward(sprint: true));
            motor.LimitHorizontal(new Vector3(0f, -1f, 1f));
            Assert.AreEqual(1f, motor.HorizontalVelocity.magnitude, 1e-4f);
            motor.LimitHorizontal(new Vector3(0f, 0f, 5f));
            Assert.AreEqual(1f, motor.HorizontalVelocity.magnitude, 1e-4f);
        }

        [Test]
        public void ClipAgainst_KeepsSlideAlongWall()
        {
            var motor = new PlayerMotor(_config);
            Settle(motor, new MotorInput { Move = new Vector2(1f, 1f) });
            // Стіна попереду (нормаль -Z): вперед — зрізано, вбік — лишилось.
            motor.ClipAgainst(Vector3.back);
            Assert.AreEqual(0f, motor.HorizontalVelocity.z, 1e-4f);
            Assert.Greater(motor.HorizontalVelocity.x, 2f);
        }

        [Test]
        public void SpeedMultiplier_ScalesTarget()
        {
            var motor = new PlayerMotor(_config);
            Vector3 v = default;
            for (int i = 0; i < 200; i++) v = motor.Step(Forward(), 0f, true, true, 0.02f, 0.5f);
            Assert.AreEqual(_config.WalkSpeed * 0.5f, v.z, 1e-3f);
        }

        [Test]
        public void SprintForward_ReachesSprintSpeed()
        {
            var v = Settle(new PlayerMotor(_config), Forward(sprint: true));
            Assert.AreEqual(_config.SprintSpeed, v.z, 1e-3f);
        }

        [Test]
        public void SprintBackward_UsesWalkSpeed()
        {
            var v = Settle(new PlayerMotor(_config), new MotorInput { Move = Vector2.down, Sprint = true });
            Assert.AreEqual(-_config.WalkSpeed, v.z, 1e-3f);
        }

        [Test]
        public void Crouch_UsesCrouchSpeed_AndLowersHeight()
        {
            var motor = new PlayerMotor(_config);
            var v = Settle(motor, Forward(sprint: true, crouch: true));
            Assert.AreEqual(_config.CrouchSpeed, v.z, 1e-3f);
            Assert.AreEqual(_config.CrouchHeight, motor.CurrentHeight, 1e-4f);
            Assert.IsTrue(motor.IsCrouching);
        }

        [Test]
        public void CannotStandUp_UnderCeiling()
        {
            var motor = new PlayerMotor(_config);
            motor.Step(Forward(crouch: true), 0f, true, true, 1f);
            motor.Step(Forward(), 0f, true, false, 1f);
            Assert.IsTrue(motor.IsCrouching);
            Assert.AreEqual(_config.CrouchHeight, motor.CurrentHeight, 1e-4f);
        }

        [Test]
        public void DiagonalInput_IsClamped()
        {
            var v = Settle(new PlayerMotor(_config), new MotorInput { Move = new Vector2(1f, 1f) });
            Assert.AreEqual(_config.WalkSpeed, new Vector2(v.x, v.z).magnitude, 1e-3f);
        }

        [Test]
        public void Jump_OnGround_GivesExpectedVelocity()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(jump: true), 0f, true, true, 0.02f);
            Assert.AreEqual(Mathf.Sqrt(2f * _config.Gravity * _config.JumpHeight), v.y, 1e-4f);
        }

        [Test]
        public void Jump_InAir_IsIgnored()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(jump: true), 0f, false, true, 0.1f);
            Assert.Less(v.y, 0f);
        }

        [Test]
        public void Jump_WhileCrouching_UsesCrouchJumpHeight()
        {
            var motor = new PlayerMotor(_config);
            var v = motor.Step(Forward(crouch: true, jump: true), 0f, true, true, 0.02f);
            Assert.AreEqual(Mathf.Sqrt(2f * _config.Gravity * _config.CrouchJumpHeight), v.y, 1e-3f);
            Assert.IsTrue(motor.IsCrouching);
        }

        [Test]
        public void Gravity_AccumulatesInAir()
        {
            var motor = new PlayerMotor(_config);
            motor.Step(default, 0f, false, true, 0.5f);
            var v = motor.Step(default, 0f, false, true, 0.5f);
            Assert.AreEqual(-_config.Gravity, v.y, 1e-4f);
        }
    }
}
