using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Шматок фасаду навколо вікна вибуху. До вибуху шматки — кінематичні тіла на місці стіни (проріз закритий).
    /// [Server] у мить вибуху стають фізичними й отримують швидкість з <see cref="ChunkBallistics.Launch"/> —
    /// падають на вулицю, лежать до кінця раунду (мережеві тіла: NetworkTransform + NetworkRigidbody).
    /// Коли вибуху ще немає (нове коло, скидання раунду) — сервер ставить їх назад.
    /// Локально: рами вікна зникають разом зі стіною; у сповільненому повторі катсцени справжні шматки ховаються,
    /// а їхні копії без фізики падають знову по аналітичній траєкторії — однаково на всіх машинах.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class FacadeBreach : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Шматки стіни (корені з NetworkObject, Rigidbody — кінематичне в сцені).")]
        [SerializeField] Rigidbody[] _chunks = new Rigidbody[0];
        [Tooltip("Що зникає разом зі стіною (рами вікна, дрібний пил стіни).")]
        [SerializeField] Renderer[] _hideOnBlast = new Renderer[0];
        [Tooltip("Димні хвости шматків (частинки за відстанню), димлять кілька секунд після вибуху.")]
        [SerializeField] ParticleSystem[] _trails = new ParticleSystem[0];
        [Tooltip("Скільки секунд після вибуху шматки димлять.")]
        [SerializeField, Min(0f)] float _trailTime = 3.5f;

        Pose[] _homes;
        Vector3[] _velocities, _spins;
        float[] _restHeights;
        Renderer[][] _chunkRenderers;
        Transform[] _ghosts;
        NetworkTransform[] _networkTransforms;
        bool _released, _launchReady, _ghostsShown, _realHidden, _framesHidden, _trailing, _clientLocked;

        void Awake()
        {
            int n = _chunks.Length;
            _homes = new Pose[n];
            _velocities = new Vector3[n];
            _spins = new Vector3[n];
            _restHeights = new float[n];
            _chunkRenderers = new Renderer[n][];
            _ghosts = new Transform[n];
            _networkTransforms = new NetworkTransform[n];
            for (int i = 0; i < n; i++)
            {
                var chunk = _chunks[i];
                if (chunk == null) continue;
                _homes[i] = new Pose(chunk.transform.position, chunk.transform.rotation);
                _chunkRenderers[i] = chunk.GetComponentsInChildren<Renderer>(true);
                _networkTransforms[i] = chunk.GetComponent<NetworkTransform>();
                _ghosts[i] = CreateGhost(chunk, out _restHeights[i]);
            }
        }

        // Копія шматка без колайдера й фізики — лише для повтору.
        Transform CreateGhost(Rigidbody chunk, out float restHeight)
        {
            var go = new GameObject($"{chunk.name}_Replay");
            go.transform.SetParent(transform, false);
            var scale = chunk.transform.lossyScale;
            go.transform.localScale = scale;
            restHeight = 0.1f;
            if (chunk.TryGetComponent<MeshFilter>(out var filter) && chunk.TryGetComponent<MeshRenderer>(out var source))
            {
                go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.enabled = false;
                if (filter.sharedMesh != null)
                {
                    var e = Vector3.Scale(filter.sharedMesh.bounds.extents, scale);
                    restHeight = Mathf.Min(e.x, Mathf.Min(e.y, e.z));
                }
            }
            go.SetActive(false);
            return go.transform;
        }

        void Update()
        {
            if (_director == null || _director.Config == null || _director.ExplosionPoint == null) return;
            var config = _director.Config;
            var frame = _director.Frame;
            EnsureLaunch(config);

            // Клієнт лише бачить позу з сервера — тіла завжди кінематичні (AutoUpdateKinematicState вимкнено).
            if (_director.IsSpawned && !_director.IsServer && !_clientLocked)
            {
                _clientLocked = true;
                foreach (var body in _chunks)
                {
                    if (body != null) body.isKinematic = true;
                }
            }
            if (_director.IsSpawned && _director.IsServer)
            {
                if (frame.Exploded && !_released) Release();
                else if (!frame.Exploded && _released) Restore();
            }

            bool replay = ScenarioBeats.IsReplay(frame, config);
            float replayAge = replay ? ScenarioBeats.BlastAge(frame, config, out _) : -1f;
            SetRealHidden(replay);
            SetGhostsShown(replay);
            SetFramesHidden(replay ? replayAge >= 0f : frame.Exploded);
            if (replay) PoseGhosts(replayAge, config);
            SetTrailing(!replay && frame.Exploded && frame.SinceExplosion < _trailTime);
        }

        void SetTrailing(bool value)
        {
            if (_trailing == value) return;
            _trailing = value;
            foreach (var trail in _trails)
            {
                if (trail == null) continue;
                if (value) trail.Play(true);
                else trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        void EnsureLaunch(ScenarioConfig config)
        {
            if (_launchReady) return;
            _launchReady = true;
            var point = _director.ExplosionPoint;
            for (int i = 0; i < _chunks.Length; i++)
                ChunkBallistics.Launch(i, _homes[i].position - point.position, point.forward, config, out _velocities[i], out _spins[i]);
        }

        // ---------- Сервер ----------

        void Release()
        {
            _released = true;
            for (int i = 0; i < _chunks.Length; i++)
            {
                var body = _chunks[i];
                if (body == null) continue;
                body.isKinematic = false;
                body.WakeUp();
                body.linearVelocity = _velocities[i];
                body.angularVelocity = _spins[i];
            }
            Debug.Log($"[Scenario] Facade breached: {_chunks.Length} chunks");
        }

        void Restore()
        {
            _released = false;
            for (int i = 0; i < _chunks.Length; i++)
            {
                var body = _chunks[i];
                if (body == null) continue;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.isKinematic = true;
                var home = _homes[i];
                body.position = home.position;
                body.rotation = home.rotation;
                var nt = _networkTransforms[i];
                if (nt != null && nt.IsSpawned) nt.Teleport(home.position, home.rotation, body.transform.localScale);
                else body.transform.SetPositionAndRotation(home.position, home.rotation);
            }
        }

        // ---------- Вигляд ----------

        void PoseGhosts(float age, ScenarioConfig config)
        {
            for (int i = 0; i < _ghosts.Length; i++)
            {
                var ghost = _ghosts[i];
                if (ghost == null) continue;
                var home = _homes[i];
                if (age < 0f)
                {
                    ghost.SetPositionAndRotation(home.position, home.rotation);
                    continue;
                }
                var position = ChunkBallistics.Position(home.position, _velocities[i], config.ChunkGroundY + _restHeights[i],
                    config.ChunkBounce, age, out _, out float flight);
                var spin = _spins[i];
                var rotation = spin.sqrMagnitude > 1e-6f
                    ? Quaternion.AngleAxis(spin.magnitude * flight * Mathf.Rad2Deg, spin.normalized) * home.rotation
                    : home.rotation;
                ghost.SetPositionAndRotation(position, rotation);
            }
        }

        void SetRealHidden(bool value)
        {
            if (_realHidden == value) return;
            _realHidden = value;
            foreach (var renderers in _chunkRenderers)
            {
                if (renderers == null) continue;
                foreach (var r in renderers)
                {
                    if (r != null) r.enabled = !value;
                }
            }
        }

        void SetGhostsShown(bool value)
        {
            if (_ghostsShown == value) return;
            _ghostsShown = value;
            foreach (var ghost in _ghosts)
            {
                if (ghost == null) continue;
                ghost.gameObject.SetActive(value);
                if (ghost.TryGetComponent<MeshRenderer>(out var r)) r.enabled = value;
            }
        }

        void SetFramesHidden(bool value)
        {
            if (_framesHidden == value) return;
            _framesHidden = value;
            foreach (var r in _hideOnBlast)
            {
                if (r != null) r.enabled = !value;
            }
        }
    }
}
