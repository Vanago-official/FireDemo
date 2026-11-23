using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Tools;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Аптечка (предмет з <see cref="PickupItem"/>): ЛКМ — підлікуватися (+<see cref="BuildingConfig.MedkitHeal"/>
    /// здоров'я) і аптечка зникає. З повним здоров'ям не витрачається. Скидання раунду перестворює її (PropSpawner).
    /// </summary>
    public sealed class MedkitTool : NetworkBehaviour, ITool
    {
        [SerializeField] BuildingConfig _config;

        ulong _user = ulong.MaxValue;

        public string UsageHint => "ЛКМ — підлікуватися";

        public void Equip(ToolUseContext context) => _user = context.UserClientId;
        public void Unequip() => _user = ulong.MaxValue;

        public void PrimaryStart(ToolUseContext context)
        {
            if (!IsServer) return;
            if (!NetworkManager.ConnectedClients.TryGetValue(context.UserClientId, out var client) || client.PlayerObject == null) return;
            var health = client.PlayerObject.GetComponent<PlayerHealth>();
            if (health == null) return;
            float amount = _config != null ? _config.MedkitHeal : 60f;
            if (!health.Heal(amount))
            {
                FullRpc(RpcTarget.Single(context.UserClientId, RpcTargetUse.Temp));
                return;
            }
            Debug.Log($"[Building] Player {context.UserClientId} used a medkit (+{amount:0} HP)");
            UsedRpc(client.PlayerObject.transform.position + Vector3.up);
            var interactor = client.PlayerObject.GetComponent<PlayerInteractor>();
            if (interactor != null) interactor.ForceDropAll();
            if (IsSpawned) NetworkObject.Despawn(destroy: true);
        }

        public void PrimaryStop(ToolUseContext context) { }
        public void SecondaryStart(ToolUseContext context) { }
        public void SecondaryStop(ToolUseContext context) { }
        public void AimUpdated(ToolUseContext context) { }

        [Rpc(SendTo.ClientsAndHost)]
        void UsedRpc(Vector3 position) => this.PlaySound(SoundId.MedkitUse, position);

        [Rpc(SendTo.SpecifiedInParams)]
        void FullRpc(RpcParams rpcParams) => BuildingNet.Hint(this, "Здоров'я й так повне.");
    }
}
