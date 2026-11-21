using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>
    /// Пожежник у головному меню: спирається на машину, дихає, курить (рука з цигаркою до рота, вогник
    /// розгорається, видих диму), озирається й постукує чоботом. Ставить пози частинам моделі за
    /// <see cref="MenuFirefighterRules"/>. Лише візуал, без мережі; модель будує <c>FireDemo/Build Main Menu</c>.
    /// </summary>
    public sealed class MenuFirefighterIdle : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] MenuFirefighterConfig _config;
        [SerializeField] Transform _upperBody;
        [SerializeField] Transform _headPivot;
        [SerializeField] Transform _handRight;
        [SerializeField] Transform _footRight;
        [Tooltip("Права рукавиця (з цигаркою): внизу і біля рота, у локальних осях пожежника.")]
        [SerializeField] Vector3 _handRestPosition = new(0.36f, 0.82f, 0.18f);
        [SerializeField] Vector3 _handRestEuler = new(-20f, -30f, 0f);
        [SerializeField] Vector3 _handMouthPosition = new(0.12f, 1.38f, 0.3f);
        [SerializeField] Vector3 _handMouthEuler = new(-10f, -70f, 0f);
        [Tooltip("Вогник цигарки — колір розжарюється при затяжці.")]
        [SerializeField] Renderer _tip;
        [Tooltip("Дим із рота (емісія лише під час видиху).")]
        [SerializeField] ParticleSystem _exhale;

        Vector3 _upperRest, _footRest;
        Quaternion _headRest;
        MaterialPropertyBlock _block;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (_upperBody != null) _upperRest = _upperBody.localPosition;
            if (_headPivot != null) _headRest = _headPivot.localRotation;
            if (_footRight != null) _footRest = _footRight.localPosition;
        }

        void LateUpdate()
        {
            if (_config == null) return;
            var pose = MenuFirefighterRules.Evaluate(Time.time, _config);

            if (_upperBody != null) _upperBody.localPosition = _upperRest + Vector3.up * (pose.Breath * _config.BreathAmount);
            if (_headPivot != null)
                _headPivot.localRotation = _headRest * Quaternion.Euler(-pose.Exhale * _config.ExhaleHeadTilt, pose.HeadYaw, 0f);
            if (_footRight != null) _footRight.localPosition = _footRest + Vector3.up * pose.FootTap;

            if (_handRight != null)
            {
                var rest = Quaternion.Euler(_handRestEuler);
                var mouth = Quaternion.Euler(_handMouthEuler);
                var breath = Vector3.up * (pose.Breath * _config.BreathAmount);
                _handRight.SetLocalPositionAndRotation(
                    Vector3.Lerp(_handRestPosition, _handMouthPosition, pose.HandToMouth) + breath,
                    Quaternion.Slerp(rest, mouth, pose.HandToMouth));
            }

            if (_tip != null)
            {
                _tip.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, Color.Lerp(_config.TipIdle, _config.TipHot, pose.Drag));
                _tip.SetPropertyBlock(_block);
            }

            if (_exhale != null)
            {
                var emission = _exhale.emission;
                emission.rateOverTime = pose.Exhale * _config.ExhaleRate;
            }
        }
    }
}
