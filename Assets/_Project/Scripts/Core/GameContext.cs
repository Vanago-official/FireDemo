using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Посилання на об'єкти сцени, потрібні системам (камера, точки спавну).
    /// Не синглтон: лежить на одному GameObject з NetworkManager, тож мережеві об'єкти
    /// отримують його як <c>NetworkManager.GetComponent&lt;GameContext&gt;()</c>,
    /// а сценні — через серіалізоване поле.
    /// </summary>
    public sealed class GameContext : MonoBehaviour
    {
        [Tooltip("Камера сцени. Локальний гравець «позичає» її собі в голову.")]
        [SerializeField] Camera _mainCamera;

        [Tooltip("Точки спавну гравців. Позиція і поворот беруться з Transform.")]
        [SerializeField] Transform[] _spawnPoints = new Transform[0];

        public Camera MainCamera => _mainCamera;
        public Transform[] SpawnPoints => _spawnPoints;
    }
}
