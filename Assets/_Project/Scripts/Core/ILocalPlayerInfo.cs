namespace FireDemo.Core
{
    /// <summary>
    /// Що HUD знає про локального гравця. Реалізує компонент гравця на власнику
    /// і реєструє себе в <see cref="GameContext.LocalPlayer"/>.
    /// </summary>
    public interface ILocalPlayerInfo
    {
        /// <summary>Підказка для цілі під прицілом ("E — Open door"), або порожньо.</summary>
        string TargetPrompt { get; }

        /// <summary>Підказка для предмета в руках ("Q — Drop · hold Q — Throw"), або порожньо.</summary>
        string HeldPrompt { get; }

        /// <summary>Заряд кидка 0..1 (0 — не заряджається).</summary>
        float ThrowCharge { get; }

        /// <summary>Смуга інструмента в руках 0..1 (напір шланга), або від'ємне — смуги немає.</summary>
        float ToolGauge { get; }

        /// <summary>Скільки слотів в інвентарі.</summary>
        int InventorySlotCount { get; }

        /// <summary>Активний слот (у руках), або -1 — руки порожні.</summary>
        int ActiveSlot { get; }

        /// <summary>Назва предмета в слоті, або порожньо.</summary>
        string SlotLabel(int index);

        /// <summary>Іконка предмета в слоті, або null.</summary>
        UnityEngine.Sprite SlotIcon(int index);
    }
}
