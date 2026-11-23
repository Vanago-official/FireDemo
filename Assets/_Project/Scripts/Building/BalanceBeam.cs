using System.Collections.Generic;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Вузька балка через дірку (кооп, 4-й поверх): є лише в коопі. Пройти можна тільки з порожніми руками:
    /// предмет у руках падає в дірку, а хто ще щось несе в інвентарі — втрачає рівновагу й летить униз.
    /// Тож сокиру товаришеві на тому боці доводиться кидати. Видимість кожна машина рахує зі стану місії.
    /// </summary>
    public sealed class BalanceBeam : NetworkBehaviour
    {
        [SerializeField] BuildingConfig _config;
        [SerializeField] Renderer[] _renderers = new Renderer[0];
        [SerializeField] Collider[] _colliders = new Collider[0];
        [Tooltip("Кути об'єму над балкою (хто в ньому — на балці).")]
        [SerializeField] Transform _zoneMin, _zoneMax;

        readonly List<PlayerHealth> _players = new();
        readonly Dictionary<ulong, float> _nextHint = new();
        int _shown = -1;

        void Update()
        {
            if (!IsSpawned) return;
            bool coop = BuildingNet.IsCoop(this);
            if ((coop ? 1 : 0) != _shown)
            {
                _shown = coop ? 1 : 0;
                foreach (var r in _renderers) if (r != null) r.enabled = coop;
                foreach (var c in _colliders) if (c != null) c.enabled = coop;
            }
            if (IsServer && coop) CheckBalance();
        }

        // [Server]
        void CheckBalance()
        {
            if (_zoneMin == null || _zoneMax == null || _config == null) return;
            BuildingNet.Players(NetworkManager, _players);
            foreach (var p in _players)
            {
                if (p.IsDown || !BuildingRules.InBox(_zoneMin.position, _zoneMax.position, p.transform.position + Vector3.up * 0.3f)) continue;
                var interactor = p.GetComponent<PlayerInteractor>();
                if (interactor == null) continue;
                var inventory = interactor.Inventory;
                bool holding = interactor.HeldItem != null;
                int stowed = 0;
                for (int i = 0; i < InventoryState.SlotCount; i++)
                {
                    if (inventory.IsEmpty(i)) continue;
                    if (holding && inventory[i] == interactor.HeldItem.NetworkObjectId) continue;
                    stowed++;
                }
                if (!BuildingRules.MustDropOnBeam(holding, stowed)) continue;

                if (holding) interactor.ForceDropAll();
                if (stowed > 0)
                {
                    // З повним інвентарем не втримати рівновагу — летить у дірку.
                    var side = Vector3.Dot(p.transform.position - transform.position, transform.right) >= 0f ? transform.right : -transform.right;
                    p.Knock((side + Vector3.up * 0.3f).normalized * _config.BeamFallImpulse, _config.BeamFallSeconds);
                }
                if (!_nextHint.TryGetValue(p.OwnerClientId, out float next) || Time.time >= next)
                {
                    _nextHint[p.OwnerClientId] = Time.time + 3f;
                    BalanceHintRpc(RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
                }
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void BalanceHintRpc(RpcParams rpcParams) =>
            BuildingNet.Hint(this, "На балці треба балансувати обома руками — предмети не втримати! Хай товариш кине.");
    }
}
