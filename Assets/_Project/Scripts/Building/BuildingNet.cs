using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Health;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>Спільні зручності механік поверхів: контекст гри, кооп, гравці.</summary>
    public static class BuildingNet
    {
        /// <summary>GameContext (лежить на NetworkManager) або null.</summary>
        public static GameContext Context(NetworkBehaviour behaviour) =>
            behaviour.NetworkManager != null ? behaviour.NetworkManager.GetComponent<GameContext>() : null;

        /// <summary>Кооп-варіант: зі стану місії, а без місії — гравців більше одного.</summary>
        public static bool IsCoop(NetworkBehaviour behaviour)
        {
            var manager = behaviour.NetworkManager;
            if (manager == null) return false;
            var context = manager.GetComponent<GameContext>();
            bool? mission = context != null && context.Mission != null ? context.Mission.IsCoop : null;
            int players = manager.IsServer ? manager.ConnectedClientsIds.Count : CountPlayers(manager);
            return BuildingRules.IsCoop(mission, players);
        }

        static int CountPlayers(NetworkManager manager)
        {
            int count = 0;
            foreach (var obj in manager.SpawnManager.SpawnedObjectsList)
                if (obj.IsPlayerObject) count++;
            return count;
        }

        /// <summary>[Server] Здоров'я всіх підключених гравців.</summary>
        public static void Players(NetworkManager manager, List<PlayerHealth> result)
        {
            result.Clear();
            if (manager == null) return;
            foreach (var client in manager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health != null) result.Add(health);
            }
        }

        /// <summary>Локальна підказка гравцю (субтитри без мовця).</summary>
        public static void Hint(NetworkBehaviour behaviour, string text, float seconds = 2.5f)
        {
            var context = Context(behaviour);
            if (context != null && context.Subtitles != null) context.Subtitles.Show(string.Empty, text, seconds);
            else Debug.Log($"[Building] Hint: {text}");
        }

        /// <summary>Репліка по рації: 2D-звук + субтитри (локально на машині).</summary>
        public static void Radio(NetworkBehaviour behaviour, SoundId voice, string text, float seconds = 4f)
        {
            var context = Context(behaviour);
            if (context == null) return;
            context.Sounds?.Play2D(voice);
            context.Subtitles?.Show("Рація", text, seconds);
        }
    }
}
