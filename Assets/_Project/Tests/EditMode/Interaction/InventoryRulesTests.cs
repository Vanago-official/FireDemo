using FireDemo.Interaction;
using NUnit.Framework;

namespace FireDemo.Tests.Interaction
{
    public class InventoryRulesTests
    {
        static InventoryState With(ulong s0, ulong s1, ulong s2, sbyte active)
        {
            var state = InventoryState.New;
            state.Slot0 = s0;
            state.Slot1 = s1;
            state.Slot2 = s2;
            state.Active = active;
            return state;
        }

        const ulong E = InventoryState.Empty;

        [Test]
        public void EmptyHands_Pickup_StoresInFirstFreeAndActivates()
        {
            var plan = InventoryRules.ResolvePickup(InventoryState.New, HandsState.Empty, stowable: true);
            Assert.AreEqual(PickupKind.StoreAndActivate, plan.Kind);
            Assert.AreEqual(0, plan.Slot);
        }

        [Test]
        public void ActiveEmptySlot_IsPreferred()
        {
            var state = With(E, E, E, active: 2);
            Assert.AreEqual(2, InventoryRules.ResolvePickup(state, HandsState.Empty, true).Slot);
        }

        [Test]
        public void ItemInHands_NewItem_GoesToFreeSlotAndActivates()
        {
            var state = With(10, E, E, active: 0);
            var plan = InventoryRules.ResolvePickup(state, HandsState.SlotItem, true);
            Assert.AreEqual(PickupKind.StoreAndActivate, plan.Kind);
            Assert.AreEqual(1, plan.Slot);
        }

        [Test]
        public void HoseInHands_Item_StoredHidden()
        {
            var plan = InventoryRules.ResolvePickup(InventoryState.New, HandsState.Occupied, true);
            Assert.AreEqual(PickupKind.StoreHidden, plan.Kind);
        }

        [Test]
        public void AllSlotsFull_InventoryFull()
        {
            var state = With(1, 2, 3, active: -1);
            Assert.AreEqual(PickupKind.InventoryFull, InventoryRules.ResolvePickup(state, HandsState.Empty, true).Kind);
            Assert.IsFalse(InventoryRules.ResolvePickup(state, HandsState.Empty, true).CanPickUp);
        }

        [Test]
        public void Hose_WithFullInventory_StillGoesToHands()
        {
            var state = With(1, 2, 3, active: 1);
            Assert.AreEqual(PickupKind.ToHands, InventoryRules.ResolvePickup(state, HandsState.SlotItem, stowable: false).Kind);
        }

        [Test]
        public void Hose_WhenHandsOccupied_HandsFull()
        {
            Assert.AreEqual(PickupKind.HandsFull,
                InventoryRules.ResolvePickup(InventoryState.New, HandsState.Occupied, stowable: false).Kind);
        }

        [Test]
        public void Select_SameSlot_EmptiesHands()
        {
            var state = With(1, E, E, active: 0);
            Assert.AreEqual(-1, InventoryRules.Select(state, HandsState.SlotItem, 0));
            Assert.AreEqual(2, InventoryRules.Select(state, HandsState.SlotItem, 2));
        }

        [Test]
        public void Select_WithHose_Ignored()
        {
            var state = With(1, 2, E, active: -1);
            Assert.AreEqual(-1, InventoryRules.Select(state, HandsState.Occupied, 1));
            Assert.AreEqual(-1, InventoryRules.Scroll(state, HandsState.Occupied, 1));
        }

        [Test]
        public void Scroll_WrapsAround()
        {
            Assert.AreEqual(0, InventoryRules.Scroll(With(E, E, E, 2), HandsState.Empty, 1));
            Assert.AreEqual(2, InventoryRules.Scroll(With(E, E, E, 0), HandsState.Empty, -1));
            Assert.AreEqual(0, InventoryRules.Scroll(With(E, E, E, -1), HandsState.Empty, 1));
            Assert.AreEqual(2, InventoryRules.Scroll(With(E, E, E, -1), HandsState.Empty, -1));
        }

        [Test]
        public void Remove_ClearsSlot_KeepsActive()
        {
            var state = InventoryRules.Remove(With(1, 7, E, active: 1), 7);
            Assert.IsTrue(state.IsEmpty(1));
            Assert.AreEqual(1, state.Active);
            Assert.AreEqual(E, state.ActiveItem);
            Assert.AreEqual(1UL, state.Slot0);
        }
    }
}
