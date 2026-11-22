using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Мигалки й сирена спецмашини (локально). Лампи блимають, поки машину видно (<see cref="BeaconPattern.Lamp"/>):
    /// колір ламп через MaterialPropertyBlock, точкові світла — без тіней. Сирена — у катсцені й під час повернення
    /// камери (<see cref="BeaconPattern.SirenVolume"/>). Компонент — на корені машини; видимість машини — за першим
    /// рендерером кузова (його вмикає <see cref="ScenarioStage"/>).
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class EmergencyVehicle : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] ScenarioDirector _director;
        [Tooltip("Рендерер кузова: видно його — видно машину.")]
        [SerializeField] Renderer _body;
        [Tooltip("Лампи: ліва (0), права (1).")]
        [SerializeField] Renderer[] _lamps = new Renderer[2];
        [SerializeField] Light[] _lights = new Light[2];
        [SerializeField] Color[] _colors = { Color.red, new(0.15f, 0.35f, 1f) };
        [Tooltip("Зсув фази мигалки, с (щоб машини не блимали синхронно).")]
        [SerializeField] float _offset;
        [Tooltip("Сирена (зациклена). Кліп можна не задавати.")]
        [SerializeField] AudioSource _siren;

        MaterialPropertyBlock _block;
        float _cutsceneStartTime = -1f;
        readonly float[] _lastLamp = { -1f, -1f };

        void Awake() => _block = new MaterialPropertyBlock();

        void Update()
        {
            if (_director == null || _director.Config == null) return;
            var config = _director.Config;
            var frame = _director.Frame;
            bool visible = _body == null || _body.enabled;

            for (int side = 0; side < 2; side++)
            {
                float on = visible ? BeaconPattern.Lamp(Time.time, config.BeaconPeriod, side, _offset) : 0f;
                if (Mathf.Approximately(on, _lastLamp[side])) continue;
                _lastLamp[side] = on;
                var color = side < _colors.Length ? _colors[side] : Color.white;
                if (side < _lamps.Length && _lamps[side] != null)
                {
                    _block.SetColor(BaseColor, on > 0f ? color * 1.6f : color * 0.25f);
                    _lamps[side].SetPropertyBlock(_block);
                }
                if (side < _lights.Length && _lights[side] != null)
                {
                    var light = _lights[side];
                    bool lit = on > 0f;
                    if (light.enabled != lit) light.enabled = lit;
                    light.color = color;
                    light.intensity = config.BeaconIntensity;
                    light.range = config.BeaconRange;
                }
            }

            UpdateSiren(frame, config);
        }

        void UpdateSiren(ScenarioFrame frame, ScenarioConfig config)
        {
            if (_siren == null || _siren.clip == null) return;
            if (frame.Phase == ScenarioPhase.Cutscene)
            {
                if (_cutsceneStartTime < 0f) _cutsceneStartTime = Time.time;
            }
            else if (frame.Phase != ScenarioPhase.Return) _cutsceneStartTime = -1f;
            float since = _cutsceneStartTime < 0f ? 0f : Time.time - _cutsceneStartTime;
            float volume = BeaconPattern.SirenVolume(frame, config, since);
            if (volume <= 0.001f)
            {
                if (_siren.isPlaying) _siren.Stop();
                return;
            }
            _siren.volume = volume;
            if (!_siren.isPlaying) _siren.Play();
        }
    }
}
