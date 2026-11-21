using System;
using FireDemo.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальна камера катсцени за <see cref="ScenarioDirector.Frame"/>: у кожному кадрі камера сцени
    /// їде від From до To (плавно) і, якщо задано, дивиться на LookAt; потім повертається в голову гравця.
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
        }

        void LateUpdate()
        {
            if (_director == null) return;
            var frame = _director.Frame;
            UpdateOverlay(frame);

            if (_director.CanSkip && CursorLock.IsLocked && _skip != null && _skip.WasPressedThisFrame())
                _director.RequestSkipRpc();

            var camera = _context != null ? _context.MainCamera : null;
            if (camera == null || !frame.OwnsCamera) return;
            var t = camera.transform;

            if (frame.Phase == ScenarioPhase.Cutscene && frame.Shot >= 0 && frame.Shot < _shots.Length)
            {
                _lastShotPose = Evaluate(_shots[frame.Shot], ScenarioTimeline.EaseInOut(frame.ShotProgress));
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
            }
        }

        static Pose Evaluate(Shot shot, float k)
        {
            if (shot.From == null) return new Pose(Vector3.zero, Quaternion.identity);
            var to = shot.To != null ? shot.To : shot.From;
            var position = Vector3.Lerp(shot.From.position, to.position, k);
            var rotation = shot.LookAt != null
                ? Quaternion.LookRotation(shot.LookAt.position - position, Vector3.up)
                : Quaternion.Slerp(shot.From.rotation, to.rotation, k);
            return new Pose(position, rotation);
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
