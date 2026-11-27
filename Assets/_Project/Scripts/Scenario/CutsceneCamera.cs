using System;
using FireDemo.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальна камера катсцени за <see cref="ScenarioDirector.Frame"/>: у кожному кадрі камера сцени
    /// їде від From до To (плавною кривою через Via-точки поруч, <see cref="CinematicShot"/>) і, якщо задано,
    /// дивиться на LookAt (→ LookAtTo); FOV і нахил — <see cref="ShotLens"/> на From. Потім повертається в голову гравця.
    /// Кіношні смуги й підказка пропуску. Хост пропускає вступ пробілом (або A на геймпаді).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class CutsceneCamera : MonoBehaviour
    {
        [Serializable]
        public struct Shot
        {
            public Transform From;
            public Transform To;
            [Tooltip("Куди дивиться камера (порожньо — поворот From → To).")]
            public Transform LookAt;
        }

        [SerializeField] ScenarioDirector _director;
        [SerializeField] GameContext _context;
        [Tooltip("Кадри в порядку ScenarioConfig.ShotDurations.")]
        [SerializeField] Shot[] _shots = new Shot[0];
        [Tooltip("Чорні смуги згори й знизу (висуваються під час катсцени).")]
        [SerializeField] RectTransform _barTop;
        [SerializeField] RectTransform _barBottom;
        [Tooltip("Підказка «пробіл — пропустити» (лише хосту).")]
        [SerializeField] Text _skipHint;
        [SerializeField] float _barHeight = 110f;

        InputAction _skip;
        Pose _lastShotPose;
        float _bars;
        CinematicShot[] _cinematic;
        readonly CameraFovOffset _fov = new();
        float _lastFovOffset;

        void Awake()
        {
            _cinematic = new CinematicShot[_shots.Length];
            for (int i = 0; i < _shots.Length; i++)
                _cinematic[i] = CinematicShot.FromPoints(_shots[i].From, _shots[i].To, _shots[i].LookAt);
        }

        void OnEnable()
        {
            _skip = new InputAction("SkipCutscene", InputActionType.Button);
            _skip.AddBinding("<Keyboard>/space");
            _skip.AddBinding("<Gamepad>/buttonSouth");
            _skip.Enable();
        }

        void OnDisable()
        {
            _skip?.Disable();
            _skip?.Dispose();
            _skip = null;
            _fov.Clear();
        }

        void LateUpdate()
        {
            if (_director == null) return;
            var frame = _director.Frame;
            UpdateOverlay(frame);

            if (_director.CanSkip && CursorLock.IsLocked && _skip != null && _skip.WasPressedThisFrame())
                _director.RequestSkipRpc();

            var camera = _context != null ? _context.MainCamera : null;
            if (camera == null || !frame.OwnsCamera)
            {
                _fov.Clear();
                return;
            }
            var t = camera.transform;

            if (frame.Phase == ScenarioPhase.Cutscene && frame.Shot >= 0 && frame.Shot < _shots.Length)
            {
                var shot = _cinematic != null && frame.Shot < _cinematic.Length ? _cinematic[frame.Shot] : null;
                float fov = 0f;
                _lastShotPose = shot != null ? shot.Evaluate(frame.ShotProgress, Time.time, out fov) : new Pose(Vector3.zero, Quaternion.identity);
                if (fov > 0f) _fov.SetAbsolute(camera, fov);
                else _fov.Set(camera, 0f);
                _lastFovOffset = _fov.Applied;
                t.SetPositionAndRotation(_lastShotPose.position, _lastShotPose.rotation);
                return;
            }

            // Повернення: камера — дитина голови гравця; летимо з останнього кадру в голову.
            if (frame.Phase == ScenarioPhase.Return && t.parent != null)
            {
                float k = ScenarioTimeline.EaseInOut(frame.ReturnProgress);
                var head = t.parent;
                t.SetPositionAndRotation(Vector3.Lerp(_lastShotPose.position, head.position, k),
                    Quaternion.Slerp(_lastShotPose.rotation, head.rotation, k));
                _fov.Set(camera, Mathf.Lerp(_lastFovOffset, 0f, k));
            }
        }

        void UpdateOverlay(ScenarioFrame frame)
        {
            float target = frame.Phase == ScenarioPhase.Cutscene ? 1f : 0f;
            _bars = Mathf.MoveTowards(_bars, target, Time.deltaTime * 2.5f);
            float height = _barHeight * ScenarioTimeline.EaseInOut(_bars);
            if (_barTop != null) _barTop.sizeDelta = new Vector2(0f, height);
            if (_barBottom != null) _barBottom.sizeDelta = new Vector2(0f, height);
            if (_skipHint != null)
            {
                bool show = _director.CanSkip && frame.OwnsCamera;
                if (_skipHint.gameObject.activeSelf != show) _skipHint.gameObject.SetActive(show);
            }
        }
    }
}
