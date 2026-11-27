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
        [SerializeField] HudBar _health;
        [Tooltip("Захист костюма від вогню.")]
        [SerializeField] HudBar _protection;
        [SerializeField] Text _playerMessage;
        [Tooltip("Лічильник смертей (видно, якщо увімкнено в налаштуваннях).")]
        [SerializeField] Text _deaths;
        [Header("Інвентар")]
        [SerializeField] GameObject _inventoryRoot;
        [Tooltip("Слоти по порядку (клавіші 1, 2, 3).")]
        [SerializeField] HudSlot[] _slots;

        void Update()
        {
            var gameState = _context.GameState;
            bool online = gameState != null && gameState.IsSpawned;
            _root.SetActive(online);
            if (!online) return;

            var player = _context.LocalPlayer;
            bool playing = CursorLock.IsLocked && player != null && !_context.ControlsLockedByCinematic;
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
                _health.SetValue(status.Health01);
                _protection.SetValue(status.Protection01);
                _playerMessage.text = status.Message;
            }
            else
            {
                _playerMessage.text = string.Empty;
            }
            if (_deaths != null)
            {
                var settings = _context.Settings != null ? _context.Settings.Settings : null;
                bool show = status != null && settings != null && settings.ShowDeaths;
                _deaths.text = show ? $"Смертей: {status.Deaths}" : string.Empty;
            }

            UpdateGameState(gameState);
        }

        void UpdateInventory(ILocalPlayerInfo player)
        {
            if (_inventoryRoot == null) return;
            _inventoryRoot.SetActive(player != null);
            if (player == null) return;
            int count = Mathf.Min(player.InventorySlotCount, _slots.Length);
            for (int i = 0; i < count; i++)
                _slots[i].Set(i == player.ActiveSlot, player.SlotIcon(i), player.SlotLabel(i));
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
                    // Раунд без ліміту часу (місія закінчується фіналом) — таймер не показуємо.
                    _timer.text = double.IsInfinity(remaining) || remaining > 86400 ? string.Empty : FormatTime(remaining);
                    // Dev-інфо (кількість вогню) гравцю не показуємо.
                    _status.text = string.Empty;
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
