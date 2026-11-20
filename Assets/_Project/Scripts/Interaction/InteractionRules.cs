using System;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Що можна зробити з об'єктом під прицілом (може бути кілька одразу).</summary>
    [Flags]
    public enum TargetKind
    {
        None = 0,
        /// <summary>Двері, вікна, шафки, вимикачі — E.</summary>
        Interactable = 1,
        /// <summary>Можна взяти в руки — E.</summary>
        Pickup = 2,
        /// <summary>Можна нести перед прицілом — ЛКМ з порожніми руками.</summary>
        Carryable = 4,
    }

    /// <summary>Що робить E.</summary>
    public enum UseAction
    {
        None,
        Interact,
        PickUp,
        HandsFull,
    }

    /// <summary>Що робить ЛКМ.</summary>
    public enum PrimaryAction
    {
        None,
        UseTool,
        Carry,
    }

    /// <summary>
    /// Правила керування взаємодією. Чиста логіка — одне місце, де вирішується,
    /// що означає кнопка в поточній ситуації.
    /// </summary>
    public static class InteractionRules
    {
        /// <summary>E: об'єкти світу — завжди; предмет — лише з порожніми руками.</summary>
        public static UseAction ResolveUse(TargetKind target, bool handsFull)
        {
            if ((target & TargetKind.Interactable) != 0) return UseAction.Interact;
            if ((target & TargetKind.Pickup) != 0) return handsFull ? UseAction.HandsFull : UseAction.PickUp;
            return UseAction.None;
        }

        /// <summary>ЛКМ: інструмент у руках — використати; порожні руки — нести предмет.</summary>
        public static PrimaryAction ResolvePrimary(TargetKind target, bool holdingItem, bool holdingTool)
        {
            if (holdingTool) return PrimaryAction.UseTool;
            if (holdingItem) return PrimaryAction.None;
            return (target & TargetKind.Carryable) != 0 ? PrimaryAction.Carry : PrimaryAction.None;
        }

        public static bool IsInReach(Vector3 from, Vector3 to, float reach) =>
            (to - from).sqrMagnitude <= reach * reach;

        /// <summary>Множник швидкості від маси: важчі — повільніші, але не повільніше за minFactor.</summary>
        public static float MassFactor(float mass, float referenceMass, float minFactor = 0.2f)
        {
            if (mass <= 0f) return 1f;
            return Mathf.Clamp(referenceMass / mass, minFactor, 1f);
        }

        /// <summary>Швидкість кидка за зарядом 0..1 з урахуванням маси, м/с.</summary>
        public static float ThrowSpeed(float charge01, float minSpeed, float maxSpeed, float mass, float referenceMass) =>
            Mathf.Lerp(minSpeed, maxSpeed, Mathf.Clamp01(charge01)) * MassFactor(mass, referenceMass, 0.25f);

        /// <summary>
        /// Сила пружини, на якій висить схоплене тіло (прикладається в точці захоплення):
        /// маса × (жорсткість × зсув − згасання × відносна швидкість − гравітація), але не більше <paramref name="maxForce"/>.
        /// Легке — тримається біля руки й гойдається; важке — сили не вистачає, відстає і волочиться.
        /// </summary>
        /// <param name="offset">Ціль − точка захоплення, м.</param>
        /// <param name="relativeVelocity">Швидкість точки − швидкість цілі, м/с.</param>
        public static Vector3 GrabForce(Vector3 offset, Vector3 relativeVelocity, Vector3 gravity, float mass,
            float stiffness, float damping, float maxForce)
        {
            var acceleration = offset * stiffness - relativeVelocity * damping - gravity;
            return Vector3.ClampMagnitude(acceleration * Mathf.Max(0f, mass), maxForce);
        }
    }

    /// <summary>Результат відпускання Q.</summary>
    public readonly struct ThrowRelease
    {
        public readonly bool IsThrow;
        public readonly float Charge;

        public ThrowRelease(bool isThrow, float charge)
        {
            IsThrow = isThrow;
            Charge = charge;
        }
    }

    /// <summary>
    /// Q: коротке натискання — скинути, утримання — заряд кидка. Чиста логіка, час ззовні.
    /// </summary>
    public sealed class ThrowCharge
    {
        readonly float _tapThreshold;
        readonly float _maxChargeTime;
        double _pressTime;

        public bool IsHolding { get; private set; }

        public ThrowCharge(float tapThreshold, float maxChargeTime)
        {
            _tapThreshold = Mathf.Max(0f, tapThreshold);
            _maxChargeTime = Mathf.Max(0.01f, maxChargeTime);
        }

        public void Press(double now)
        {
            IsHolding = true;
            _pressTime = now;
        }

        public void Cancel() => IsHolding = false;

        /// <summary>Поточний заряд 0..1 (0 — ще «тап» або не тримається).</summary>
        public float Charge(double now)
        {
            if (!IsHolding) return 0f;
            float held = (float)(now - _pressTime);
            if (held < _tapThreshold) return 0f;
            return Mathf.Clamp01((held - _tapThreshold) / _maxChargeTime);
        }

        public ThrowRelease Release(double now)
        {
            if (!IsHolding) return new ThrowRelease(false, 0f);
            float held = (float)(now - _pressTime);
            float charge = Charge(now);
            IsHolding = false;
            return new ThrowRelease(held >= _tapThreshold, charge);
        }
    }
}
