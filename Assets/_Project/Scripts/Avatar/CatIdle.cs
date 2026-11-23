using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>
    /// Поранений кіт: важко дихає (тулуб «надувається»), повільно махає хвостом, іноді смикає вухом.
    /// Лише візуал, рахується локально. Частини будує <c>HumanModelBuilder.BuildCat</c>.
    /// </summary>
    public sealed class CatIdle : MonoBehaviour
    {
        [SerializeField] Transform _body;
        [SerializeField] Transform _head;
        [SerializeField] Transform _tail;
        [SerializeField] Transform _earLeft;
        [SerializeField] Transform _earRight;
        [Tooltip("Частота дихання, вдихів/с (поранений — часто).")]
        [SerializeField, Min(0.1f)] float _breathRate = 1.4f;
        [Tooltip("Наскільки «надувається» тулуб, частка.")]
        [SerializeField, Range(0f, 0.2f)] float _breathAmount = 0.06f;
        [Tooltip("Розмах хвоста, °.")]
        [SerializeField, Range(0f, 60f)] float _tailSwing = 25f;
        [Tooltip("Частота махання хвостом, рад/с.")]
        [SerializeField, Min(0f)] float _tailRate = 1.6f;

        Vector3 _bodyScale, _headPosition;
        Quaternion _tailRotation, _earLeftRotation, _earRightRotation;
        float _seed;

        public void Configure(Transform body, Transform head, Transform tail, Transform earLeft, Transform earRight)
        {
            _body = body;
            _head = head;
            _tail = tail;
            _earLeft = earLeft;
            _earRight = earRight;
        }

        void Awake()
        {
            _seed = (transform.position.x * 13.1f + transform.position.z * 7.7f) % 10f;
            if (_body != null) _bodyScale = _body.localScale;
            if (_head != null) _headPosition = _head.localPosition;
            if (_tail != null) _tailRotation = _tail.localRotation;
            if (_earLeft != null) _earLeftRotation = _earLeft.localRotation;
            if (_earRight != null) _earRightRotation = _earRight.localRotation;
        }

        void Update()
        {
            float t = Time.time + _seed;
            float breath = Mathf.Sin(t * _breathRate * Mathf.PI * 2f);
            if (_body != null)
                _body.localScale = new Vector3(_bodyScale.x * (1f + breath * _breathAmount), _bodyScale.y * (1f + breath * _breathAmount), _bodyScale.z);
            if (_head != null) _head.localPosition = _headPosition + Vector3.up * (breath * 0.006f);
            if (_tail != null)
                _tail.localRotation = _tailRotation * Quaternion.Euler(Mathf.Sin(t * _tailRate * 0.5f) * 8f, Mathf.Sin(t * _tailRate) * _tailSwing, 0f);
            // Смикає вухом раз на кілька секунд.
            float twitch = Mathf.Max(0f, Mathf.Sin(t * 0.9f) - 0.93f) * 14f;
            if (_earLeft != null) _earLeft.localRotation = _earLeftRotation * Quaternion.Euler(0f, 0f, twitch * 25f);
            if (_earRight != null) _earRight.localRotation = _earRightRotation * Quaternion.Euler(0f, 0f, -Mathf.Max(0f, Mathf.Sin(t * 0.7f + 1f) - 0.95f) * 14f * 25f);
        }
    }
}
