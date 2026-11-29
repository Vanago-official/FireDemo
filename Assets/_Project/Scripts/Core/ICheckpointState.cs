using System.Collections.Generic;
using Unity.Netcode;

namespace FireDemo.Core
{
    /// <summary>
    /// [Server] Система, стан якої відкочується на чекпойнт. Компонент на <see cref="NetworkObject"/> — знаходиться сам
    /// (реєструвати не треба). Стан — незмінний: той самий знімок можуть відновити кілька разів.
    /// Посилання на інші мережеві об'єкти — лише за id (<see cref="CheckpointContext.Find"/>): зниклий предмет
    /// відновлюється новим об'єктом.
    /// </summary>
    public interface ICheckpointState
    {
        object CaptureCheckpoint();
        void RestoreCheckpoint(object state, CheckpointContext context);
    }

    /// <summary>
    /// [Server] Відпустити зв'язки з іншими об'єктами (руки, рукав, вилка) — до відновлення будь-якого стану.
    /// </summary>
    public interface ICheckpointRelease
    {
        void ReleaseForCheckpoint();
    }

    /// <summary>Відновлення знімка: час і мережеві об'єкти за їхніми id на момент знімка.</summary>
    public sealed class CheckpointContext
    {
        readonly Dictionary<ulong, NetworkObject> _objects = new();

        public CheckpointContext(double capturedAt, double now)
        {
            CapturedAt = capturedAt;
            Now = now;
        }

        public double CapturedAt { get; }
        public double Now { get; }

        public void Map(ulong capturedId, NetworkObject obj) => _objects[capturedId] = obj;

        /// <summary>Об'єкт, що на момент знімка мав цей id (можливо, створений заново), або null.</summary>
        public NetworkObject Find(ulong capturedId) =>
            _objects.TryGetValue(capturedId, out var obj) && obj != null ? obj : null;

        public T Find<T>(ulong capturedId) where T : class
        {
            var obj = Find(capturedId);
            return obj != null && obj.TryGetComponent<T>(out var component) ? component : null;
        }

        /// <summary>
        /// Серверний час події зі знімка → такий, щоб минуло стільки ж, скільки на момент знімка. Від'ємний (не було) — як є.
        /// </summary>
        public double ShiftTime(double time) => time < 0.0 ? time : Now - (CapturedAt - time);
    }
}
