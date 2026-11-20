using System;
using Unity.Netcode;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Стан інвентаря: 3 слоти (id мережевих об'єктів) і активний слот.
    /// Активний слот — те, що в руках; -1 — руки порожні (предмети лишаються в слотах).
    /// </summary>
    public struct InventoryState : INetworkSerializable, IEquatable<InventoryState>
    {
        public const int SlotCount = 3;
        public const ulong Empty = ulong.MaxValue;

        public ulong Slot0, Slot1, Slot2;
        public sbyte Active;

        public static InventoryState New => new() { Slot0 = Empty, Slot1 = Empty, Slot2 = Empty, Active = -1 };

        public ulong this[int index]
        {
            readonly get => index switch { 0 => Slot0, 1 => Slot1, 2 => Slot2, _ => Empty };
            set
            {
                switch (index)
                {
                    case 0: Slot0 = value; break;
                    case 1: Slot1 = value; break;
                    case 2: Slot2 = value; break;
                }
            }
        }

        /// <summary>id предмета в активному слоті, або <see cref="Empty"/>.</summary>
        public readonly ulong ActiveItem => Active >= 0 ? this[Active] : Empty;

        public readonly bool IsEmpty(int index) => this[index] == Empty;

        /// <summary>Індекс слота з цим предметом, або -1.</summary>
        public readonly int IndexOf(ulong id)
        {
            if (id == Empty) return -1;
            for (int i = 0; i < SlotCount; i++)
            {
                if (this[i] == id) return i;
            }
            return -1;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Slot0);
            serializer.SerializeValue(ref Slot1);
            serializer.SerializeValue(ref Slot2);
            serializer.SerializeValue(ref Active);
        }

        public readonly bool Equals(InventoryState other) =>
            Slot0 == other.Slot0 && Slot1 == other.Slot1 && Slot2 == other.Slot2 && Active == other.Active;

        public override readonly bool Equals(object obj) => obj is InventoryState other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(Slot0, Slot1, Slot2, Active);
    }

    /// <summary>Чим зайняті руки.</summary>
    public enum HandsState
    {
        /// <summary>Порожні.</summary>
        Empty,
        /// <summary>Предмет з активного слота.</summary>
        SlotItem,
        /// <summary>Те, що не лягає в інвентар (шланг), або товариш / допомога з рукавом.</summary>
        Occupied,
    }

    /// <summary>Що станеться з предметом, на який натиснули E.</summary>
    public enum PickupKind
    {
        /// <summary>Не можна: руки зайняті, а предмет не лягає в інвентар.</summary>
        HandsFull,
        /// <summary>Не можна: усі слоти зайняті.</summary>
        InventoryFull,
        /// <summary>Предмет не лягає в інвентар — одразу в руки (предмет з рук ховається у свій слот).</summary>
        ToHands,
        /// <summary>У слот і в руки.</summary>
        StoreAndActivate,
        /// <summary>У слот, руки не чіпаємо (в руках шланг).</summary>
        StoreHidden,
    }

    public readonly struct PickupPlan
    {
        public readonly PickupKind Kind;
        /// <summary>Слот для предмета (для Store*), інакше -1.</summary>
        public readonly int Slot;

        public PickupPlan(PickupKind kind, int slot = -1)
        {
            Kind = kind;
            Slot = slot;
        }

        public bool CanPickUp => Kind is PickupKind.ToHands or PickupKind.StoreAndActivate or PickupKind.StoreHidden;
    }

    /// <summary>
    /// Правила інвентаря (чиста логіка). 3 предмети в слотах + те, що не лягає в інвентар (шланг), у руках.
    /// </summary>
    public static class InventoryRules
    {
        /// <summary>Куди піде підібраний предмет.</summary>
        public static PickupPlan ResolvePickup(InventoryState state, HandsState hands, bool stowable)
        {
            if (!stowable)
                return hands == HandsState.Occupied ? new PickupPlan(PickupKind.HandsFull) : new PickupPlan(PickupKind.ToHands);

            int slot = FreeSlot(state);
            if (slot < 0) return new PickupPlan(PickupKind.InventoryFull);
            return hands == HandsState.Occupied
                ? new PickupPlan(PickupKind.StoreHidden, slot)
                : new PickupPlan(PickupKind.StoreAndActivate, slot);
        }

        /// <summary>Вільний слот: спершу активний (якщо порожній), потім перший вільний. -1 — немає.</summary>
        public static int FreeSlot(InventoryState state)
        {
            if (state.Active >= 0 && state.IsEmpty(state.Active)) return state.Active;
            for (int i = 0; i < InventoryState.SlotCount; i++)
            {
                if (state.IsEmpty(i)) return i;
            }
            return -1;
        }

        /// <summary>
        /// Натиснули клавішу слота: той самий активний — руки порожні (-1), інший — він стає активним.
        /// Руки зайняті (шланг, товариш) — без змін.
        /// </summary>
        public static int Select(InventoryState state, HandsState hands, int index)
        {
            if (hands == HandsState.Occupied || index < 0 || index >= InventoryState.SlotCount) return state.Active;
            return state.Active == index ? -1 : index;
        }

        /// <summary>Коліщатко: наступний (+1) / попередній (-1) слот по колу. З порожніх рук — перший / останній.</summary>
        public static int Scroll(InventoryState state, HandsState hands, int direction)
        {
            if (hands == HandsState.Occupied || direction == 0) return state.Active;
            int n = InventoryState.SlotCount;
            if (state.Active < 0) return direction > 0 ? 0 : n - 1;
            return ((state.Active + Math.Sign(direction)) % n + n) % n;
        }

        /// <summary>Прибрати предмет зі слота (скинули, кинули, зник). Активний слот лишається — руки порожні.</summary>
        public static InventoryState Remove(InventoryState state, ulong id)
        {
            int index = state.IndexOf(id);
            if (index >= 0) state[index] = InventoryState.Empty;
            return state;
        }
    }
}
