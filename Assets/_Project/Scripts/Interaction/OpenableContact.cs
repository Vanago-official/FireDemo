using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// На кінематичному тілі шарніра стулки: передає зіткнення з тілами в <see cref="Openable"/>
    /// (повідомлення про зіткнення приходять на об'єкт із Rigidbody, а <see cref="Openable"/> — на корені).
    /// </summary>
    public sealed class OpenableContact : MonoBehaviour
    {
        [SerializeField] Openable _openable;

        void OnCollisionEnter(Collision collision)
        {
            if (_openable != null) _openable.HandleCollision(collision);
        }
    }
}
