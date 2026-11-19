using UnityEngine;

namespace FireDemo.Tools
{
    /// <summary>Хто і куди цілиться інструментом.</summary>
    public struct ToolUseContext
    {
        public ulong UserClientId;
        /// <summary>Точка очей гравця.</summary>
        public Vector3 AimOrigin;
        /// <summary>Напрямок погляду (нормалізований).</summary>
        public Vector3 AimDirection;
    }

    /// <summary>
    /// Інструмент гравця (шланг, вогнегасник, сокира…). Лежить на предметі разом з
    /// <c>PickupItem</c>. Усі методи викликає <see cref="ToolHolder"/> лише на сервері;
    /// ефекти для клієнтів інструмент розсилає сам (NetworkVariable / Rpc).
    /// ЛКМ — Primary, ПКМ — Secondary. Скинути/кинути (Q) — спільне для всіх предметів,
    /// інструмент тут ні до чого.
    /// </summary>
    public interface ITool
    {
        /// <summary>Підказка для HUD, коли інструмент у руках: "LMB — Spray · RMB — Aim".</summary>
        string UsageHint { get; }

        void Equip(ToolUseContext context);
        void Unequip();

        void PrimaryStart(ToolUseContext context);
        void PrimaryStop(ToolUseContext context);
        void SecondaryStart(ToolUseContext context);
        void SecondaryStop(ToolUseContext context);

        /// <summary>Свіжий напрямок прицілу, поки затиснута ЛКМ або ПКМ.</summary>
        void AimUpdated(ToolUseContext context);
    }
}
