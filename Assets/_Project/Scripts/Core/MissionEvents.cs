using System;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// [Server] Події сюжету будинку для слабкого зв'язку фіч із місією (лічильники, етапи, катсцени).
    /// Підписуйся в OnNetworkSpawn і відписуйся в OnNetworkDespawn.
    /// </summary>
    public static class MissionEvents
    {
        /// <summary>Ракета влучила в будинок (вступ): поверхи 1–2 спалахують, групи вогню запалюються.</summary>
        public static event Action MissileImpact;
        /// <summary>NPC врятовано (викинуто у вікно / винесено). Аргумент — поверх NPC.</summary>
        public static event Action<int> NpcRescued;
        /// <summary>Струм у будинку вимкнено (щиток у провулку).</summary>
        public static event Action PowerCut;
        /// <summary>Спрацював Ansul (спринклери) на поверсі.</summary>
        public static event Action<int> SprinklersTriggered;
        /// <summary>Обвалилась стеля на поверсі.</summary>
        public static event Action<int> CeilingCollapsed;
        /// <summary>Гравець уперше зайшов на поверх (0 — вулиця, 6 — дах). Аргумент 1 — поверх, 2 — OwnerClientId.</summary>
        public static event Action<int, ulong> FloorEntered;
        /// <summary>Ракета знесла поверхи: аргумент — об'єм знесеного (усе, що всередині, має зникнути).</summary>
        public static event Action<Bounds> FloorsRemoved;

        public static void RaiseMissileImpact() => MissileImpact?.Invoke();
        public static void RaiseNpcRescued(int floor) => NpcRescued?.Invoke(floor);
        public static void RaisePowerCut() => PowerCut?.Invoke();
        public static void RaiseSprinklersTriggered(int floor) => SprinklersTriggered?.Invoke(floor);
        public static void RaiseCeilingCollapsed(int floor) => CeilingCollapsed?.Invoke(floor);
        public static void RaiseFloorEntered(int floor, ulong clientId) => FloorEntered?.Invoke(floor, clientId);
        public static void RaiseFloorsRemoved(Bounds region) => FloorsRemoved?.Invoke(region);
    }
}
