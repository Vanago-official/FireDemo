using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// З'єднання рукава на гідранті / машині (дитина <see cref="HoseConnector"/> з власним колайдером).
    /// E, наведене саме на з'єднання, — від'єднати шланг (вентиль закривається). Корпус гідранта
    /// лишається за <see cref="HoseConnector"/>: підключити шланг / вентиль.
    /// </summary>
    public sealed class HoseCoupling : Unity.Netcode.NetworkBehaviour, IInteractable
    {
        [SerializeField] HoseConnector _connector;

        public string Prompt => "Disconnect hose";

        // Лише коли шланг підключений і не «переміг».
        public bool CanInteract => IsSpawned && _connector != null && _connector.CanDisconnect;

        public void Interact(InteractionContext context)
        {
            if (!IsServer || _connector == null) return;
            _connector.Disconnect();
        }
    }
}
