using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// HUD: приціл, підказки взаємодії, заряд кидка, таймер, стан гри, результати.
    /// Лише показує дані з <see cref="GameContext"/>; нічого не змінює.
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        [SerializeField] GameContext _context;
        [Tooltip("Корінь HUD — ховається, поки немає сесії.")]
        [SerializeField] GameObject _root;
        [SerializeField] GameObject _crosshair;
        [SerializeField] Text _targetPrompt;
        [SerializeField] Text _heldPrompt;
        [SerializeField] Text _timer;
        [SerializeField] Text _status;
        [Tooltip("Смужка заряду кидка: масштаб по X = заряд.")]
        [SerializeField] RectTransform _chargeFill;
        [SerializeField] GameObject _chargeRoot;
        [Tooltip("Смужка інструмента під прицілом (напір шланга): масштаб по X = значення.")]
        [SerializeField] RectTransform _gaugeFill;
        [SerializeField] GameObject _gaugeRoot;
        [SerializeField] GameObject _resultsPanel;
        [SerializeField] Text _resultsText;
        [Tooltip("Система вогню — для рядка «скільки горить». Може бути порожнім.")]
        [SerializeField] FireSystem _fire;
        [Header("Здоров'я")]
        [SerializeField] GameObject _vitalsRoot;
        [Tooltip("Смужка здоров'я: масштаб по X = здоров'я.")]
        [SerializeField] RectTransform _healthFill;
        [Tooltip("Смужка захисту костюма від вогню: масштаб по X = захист.")]
        [SerializeField] RectTransform _protectionFill;
        [SerializeField] Text _playerMessage;
        [Header("Інвентар")]
        [SerializeField] GameObject _inventoryRoot;
        [Tooltip("Фон слотів (по порядку): активний підсвічується.")]
        [SerializeField] Image[] _slotBackgrounds;
        [SerializeField] Text[] _slotLabels;
        [SerializeField] Color _slotColor = new(0f, 0f, 0f, 0.55f);
        [SerializeField] Color _activeSlotColor = new(1f, 0.55f, 0.15f, 0.85f);

        void Update()
        {
            var gameState = _context.GameState;
            bool online = gameState != null && gameState.IsSpawned;
            _root.SetActive(online);
            if (!online) return;

            var player = _context.LocalPlayer;
            bool playing = CursorLock.IsLocked && player != null;
            _crosshair.SetActive(playing);
            _targetPrompt.text = playing ? player.TargetPrompt : string.Empty;
            _heldPrompt.text = playing ? player.HeldPrompt : string.Empty;

            float charge = player?.ThrowCharge ?? 0f;
            _chargeRoot.SetActive(playing && charge > 0f);
            _chargeFill.localScale = new Vector3(charge, 1f, 1f);

            float gauge = player != null ? player.ToolGauge : -1f;
            if (_gaugeRoot != null)
            {
                _gaugeRoot.SetActive(playing && gauge >= 0f);
                if (gauge >= 0f) _gaugeFill.localScale = new Vector3(gauge, 1f, 1f);
            }

            UpdateInventory(playing ? player : null);

            var status = _context.LocalStatus;
            _vitalsRoot.SetActive(status != null);
            if (status != null)
            {
                _healthFill.localScale = new Vector3(status.Health01, 1f, 1f);
                _protectionFill.localScale = new Vector3(status.Protection01, 1f, 1f);
                _playerMessage.text = status.Message;
            }
            else
            {
                _playerMessage.text = string.Empty;
            }

            UpdateGameState(gameState);
        }

        void UpdateInventory(ILocalPlayerInfo player)
        {
            if (_inventoryRoot == null) return;
            _inventoryRoot.SetActive(player != null);
            if (player == null) return;
            int count = Mathf.Min(player.InventorySlotCount, _slotLabels.Length, _slotBackgrounds.Length);
            for (int i = 0; i < count; i++)
            {
                string label = player.SlotLabel(i);
                _slotLabels[i].text = string.IsNullOrEmpty(label) ? $"{i + 1}" : $"{i + 1}  {label}";
                _slotBackgrounds[i].color = i == player.ActiveSlot ? _activeSlotColor : _slotColor;
            }
        }

        void UpdateGameState(GameStateController gameState)
        {
            double remaining = gameState.Remaining;
            switch (gameState.State)
            {
                case GameState.Lobby:
                    _timer.text = string.Empty;
                    bool isHost = gameState.NetworkManager != null && gameState.NetworkManager.IsHost;
                    _status.text = isHost ? "Lobby — press Enter to start the round" : "Lobby — waiting for host to start";
                    _resultsPanel.SetActive(false);
                    break;

                case GameState.Playing:
                    _timer.text = FormatTime(remaining);
                    _status.text = _fire != null ? $"Fires: {_fire.BurningCount}" : string.Empty;
                    _resultsPanel.SetActive(false);
                    break;

                case GameState.Results:
                    _timer.text = string.Empty;
                    _status.text = string.Empty;
                    _resultsPanel.SetActive(true);
                    _resultsText.text = $"{OutcomeText(gameState.Outcome)}\n\nBack to lobby in {Mathf.CeilToInt((float)remaining)}";
                    break;
            }
        }

        static string OutcomeText(RoundOutcome outcome) => outcome switch
        {
            RoundOutcome.Victory => "Victory!",
            RoundOutcome.Defeat => "Defeat",
            RoundOutcome.TimeUp => "Time's up",
            _ => "Round over",
        };

        static string FormatTime(double seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
