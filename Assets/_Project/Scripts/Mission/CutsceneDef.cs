using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Опис короткої катсцени в рівні: id і кадри камери. Кадр i — діти <c>Shot{i}_From</c>, <c>Shot{i}_To</c>,
    /// <c>Shot{i}_LookAt</c> (камера летить From → To і дивиться на LookAt), тривалість — <see cref="ShotDurations"/>[i].
    /// Грає <c>CutscenePlayer</c> за id (<see cref="Core.ICutscenePlayer.PlayServer"/>).
    /// </summary>
    public sealed class CutsceneDef : MonoBehaviour
    {
        [SerializeField] string _id = "";
        [SerializeField] float[] _shotDurations = { 3f };
        [Tooltip("Чи блокувати керування гравців (і забирати камеру).")]
        [SerializeField] bool _lockControls = true;
        [Tooltip("Сила тремтіння камери (0 — без).")]
        [SerializeField, Range(0f, 1f)] float _shake;

        public string Id { get => _id; set => _id = value; }
        public float[] ShotDurations { get => _shotDurations; set => _shotDurations = value; }
        public bool LockControls { get => _lockControls; set => _lockControls = value; }
        public float Shake { get => _shake; set => _shake = value; }

        public float TotalDuration
        {
            get { float t = 0f; foreach (var d in _shotDurations) t += d; return t; }
        }
    }
}
