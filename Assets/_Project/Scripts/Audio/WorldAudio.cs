using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Water;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Звуки світу, що не належать жодному предмету: фон вулиці, плюх рідини, яка впала з висоти,
    /// предмет розсипався на попіл, початок і кінець раунду. Лежить на <c>[Game]</c>; слухає локальні події
    /// систем (вони вже приходять на кожну машину), тож мережевого трафіку не додає.
    /// </summary>
    public sealed class WorldAudio : MonoBehaviour
    {
        [SerializeField] GameContext _context;
        [Tooltip("Системи рідини (вода, піна): їхні приземлення хлюпають.")]
        [SerializeField] PuddleSystem[] _fluids = new PuddleSystem[0];
        [Tooltip("Гучність фону вулиці.")]
        [SerializeField, Range(0f, 1f)] float _ambientVolume = 0.6f;
        [Tooltip("Плюхів рідини за секунду — не більше (струмінь у стелю дає їх десятки).")]
        [SerializeField, Min(1f)] float _dripsPerSecond = 6f;

        ISoundLoop _ambient;
        GameState _lastState;
        bool _stateKnown;
        float _dripBudget;

        void OnEnable()
        {
            foreach (var fluid in _fluids)
            {
                if (fluid != null) fluid.Landed += HandleLanded;
            }
            FlammableBody.Crumbled += HandleCrumbled;
        }

        void OnDisable()
        {
            foreach (var fluid in _fluids)
            {
                if (fluid != null) fluid.Landed -= HandleLanded;
            }
            FlammableBody.Crumbled -= HandleCrumbled;
            _ambient?.Release();
            _ambient = null;
        }

        ISoundPlayer Sounds => _context != null ? _context.Sounds : null;

        void Update()
        {
            var sounds = Sounds;
            if (sounds == null) return;

            if (_ambient == null)
            {
                _ambient = sounds.StartLoop(SoundId.AmbientCityLoop, null);
                if (_ambient != null) _ambient.Volume = _ambientVolume;
            }
            if (_ambient != null && _context.MainCamera != null) _ambient.Position = _context.MainCamera.transform.position;

            _dripBudget = Mathf.Min(_dripsPerSecond, _dripBudget + _dripsPerSecond * Time.deltaTime);
            TrackRound(sounds);
        }

        void TrackRound(ISoundPlayer sounds)
        {
            var game = _context.GameState;
            if (game == null || !game.IsSpawned)
            {
                _stateKnown = false;
                return;
            }
            var state = game.State;
            if (_stateKnown && state != _lastState)
            {
                if (state == GameState.Playing) sounds.Play2D(SoundId.RoundStart);
                else if (state == GameState.Results) sounds.Play2D(SoundId.RoundEnd);
            }
            _lastState = state;
            _stateKnown = true;
        }

        void HandleLanded(Vector3 point)
        {
            if (_dripBudget < 1f) return;
            _dripBudget -= 1f;
            Sounds?.Play(SoundId.WaterDrip, point);
        }

        void HandleCrumbled(Vector3 center, Vector3 size) => Sounds?.Play(SoundId.FireCrumble, center);
    }
}
