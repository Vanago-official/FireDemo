using System;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Які предмети локації — фізичні (мережеві тіла, які можна тягати), їхня маса і чи беруться в руки.
    /// Ключ — ім'я моделі Kenney (<c>chairDesk</c>, <c>dumpster</c>, <c>cone</c>) або процедурного предмета
    /// (<c>StreetBin</c>, <c>StreetBench</c>, <c>Pallet</c>, <c>Sawhorse</c>). Чого немає в списку — лишається статичним
    /// (сантехніка, кухонні шафки, килими). Важче за <see cref="FireDemo.Interaction.InteractionConfig.GrabMaxForce"/>/9.8 кг
    /// не піднімається — лише волочиться. Використовується лише в редакторі (<see cref="WorldPropBuilder"/>).
    /// </summary>
    [CreateAssetMenu(fileName = "WorldPropsConfig", menuName = "FireDemo/World Props Config")]
    public sealed class WorldPropsConfig : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string Key;
            [Min(0.1f)] public float Mass;
            [Tooltip("Легкий предмет: можна взяти в руку (E), а не лише тягнути (ЛКМ).")]
            public bool Pickup;
            [Tooltip("Електроприлад: у розетці під струмом електризує калюжу, вогонь біля нього — електричний.")]
            public bool Powered;
        }

        public Entry[] Entries =
        {
            // Легкі — у руку.
            E("cone", 3f, true), E("trashcan", 4f, true), E("cardboardBoxClosed", 3f, true), E("cardboardBoxOpen", 2f, true),
            E("pottedPlant", 6f, true), E("chair", 5f, true), E("chairCushion", 6f, true), E("chairModernCushion", 6f, true),
            E("stoolBar", 4f, true), E("chairDesk", 8f, true), E("computerScreen", 4f, true), E("computerKeyboard", 1f, true),
            E("kitchenCoffeeMachine", 4f, true), E("kitchenMicrowave", 8f, true), E("televisionVintage", 8f, true),
            // Середні — тягнути, гойдаються.
            E("tableRound", 15f, false), E("table", 25f, false), E("tableCross", 20f, false), E("tableCloth", 20f, false),
            E("tableCoffee", 15f, false), E("tableCoffeeGlass", 15f, false), E("desk", 30f, false), E("sideTable", 10f, false),
            E("bench", 30f, false), E("benchCushion", 35f, false), E("loungeChair", 25f, false), E("loungeDesignChair", 20f, false),
            E("cabinetTelevision", 25f, false), E("televisionModern", 15f, false), E("cabinetBed", 20f, false),
            E("bathroomCabinet", 15f, false), E("StreetBin", 12f, false), E("Pallet", 15f, false), E("StreetBench", 40f, false),
            E("Sawhorse", 20f, false),
            // Важкі — лише волочити.
            E("loungeSofa", 60f, false), E("loungeSofaLong", 80f, false), E("loungeSofaCorner", 90f, false),
            E("loungeDesignSofa", 60f, false), E("bedDouble", 90f, false), E("bedSingle", 60f, false), E("bedBunk", 80f, false),
            E("kitchenFridgeLarge", 90f, false), E("kitchenFridge", 70f, false), E("bookcaseOpen", 50f, false),
            E("bookcaseClosed", 60f, false), E("bookcaseClosedDoors", 60f, false), E("bookcaseClosedWide", 80f, false),
            E("washer", 70f, false), E("dryer", 60f, false), E("washerDryerStacked", 120f, false), E("dumpster", 150f, false),
        };

        static Entry E(string key, float mass, bool pickup) => new() { Key = key, Mass = mass, Pickup = pickup, Powered = IsAppliance(key) };

        // Прилади за замовчуванням (для нового асета; в наявному — галочка Powered).
        static bool IsAppliance(string key) => key.StartsWith("television") || key.StartsWith("kitchenFridge") ||
            key is "computerScreen" or "kitchenMicrowave" or "kitchenCoffeeMachine" or "washer" or "dryer" or "washerDryerStacked";

        public bool TryGet(string key, out Entry entry)
        {
            foreach (var e in Entries)
            {
                if (e.Key != key) continue;
                entry = e;
                return true;
            }
            entry = default;
            return false;
        }
    }
}
