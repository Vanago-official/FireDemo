using System;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Те, що ламається сокирою: дошки, скло вікон, двері, дверцята шафок (in-scene) і ящики (предмети).
    /// Після потрібної кількості ударів ховає меші й вимикає колайдери (прохід і вогонь вільні) або,
    /// для предметів, зникає (<c>_despawnOnBreak</c>; <c>PropSpawner</c> поверне їх наступного раунду).
    /// Дрібні тріски кожна машина випускає сама (<c>BreakRpc</c>); фізичні уламки-дошки, які можна підняти,
    /// спавнить <see cref="DebrisSystem"/> за подією <see cref="Broken"/>. Стан — лічильник ударів у NetworkVariable;
    /// скидання раунду відновлює.
    /// </summary>
    public sealed class Breakable : NetworkBehaviour, FireDemo.Interaction.IOutlineTarget, ICheckpointState
    {
        [Tooltip("Назва для логів: boards, window.")]
        [SerializeField] string _displayName = "boards";
        [SerializeField, Min(1)] int _hitsToBreak = 1;
        [SerializeField] Renderer[] _renderers;
        [SerializeField] Collider[] _colliders;
        [Tooltip("Уламки (префаб частинок без емісії; випускається пачкою).")]
        [SerializeField] ParticleSystem _debris;
        [SerializeField, Min(0)] int _debrisCount = 25;
        [Tooltip("Предмет (ящик): зламаний — зникає.")]
        [SerializeField] bool _despawnOnBreak;
        [Tooltip("Скільки фізичних уламків-дошок лишає (0 — лише тріски). Розміри — від першого рендерера (куб).")]
        [SerializeField, Min(0)] int _fragmentCount;
        [Tooltip("Імпульс удару кинутим предметом, що рахується як один удар сокирою, Н·с (удвічі сильніший — два). 0 — предметами не ламається.")]
        [SerializeField, Min(0f)] float _minImpactImpulse;
        [Tooltip("Скло: дзенькає і б'ється замість стуку й тріску дерева.")]
        [SerializeField] bool _glass;

        readonly NetworkVariable<byte> _hits = new();

        public bool IsBroken => AxeRules.IsBroken(_hits.Value, _hitsToBreak);

        /// <summary>Під прицілом обводиться контуром, поки ціле (його можна рубати).</summary>
        public bool OutlineEnabled => IsSpawned && !IsBroken;
        public int FragmentCount => _fragmentCount;

        /// <summary>Імпульс удару предметом, що рахується як один удар сокирою, Н·с; 0 — предметами не ламається.</summary>
        public float MinImpactImpulse => _minImpactImpulse;

        /// <summary>Коробка, яку ріжемо на уламки: трансформ першого рендерера (куб, масштаб = розмір), або null.</summary>
        public Transform FragmentBox
        {
            get
            {
                foreach (var r in _renderers)
                {
                    if (r != null) return r.transform;
                }
                return null;
            }
        }

        /// <summary>[Server] Щойно зламано: (що, напрямок удару). До despawn предмета — трансформи ще живі.</summary>
        public static event Action<Breakable, Vector3> Broken;

        /// <summary>
        /// [Кожна машина] Скло щойно розбилось: (що, напрямок удару). Для локальних уламків скла
        /// (<see cref="GlassShatter"/>); шибки — <see cref="Renderers"/>.
        /// </summary>
        public static event Action<Breakable, Vector3> Shattered;

        /// <summary>Скло (дзенькає, розлітається уламками).</summary>
        public bool IsGlass => _glass;

        /// <summary>Те, що зникає при зламі (для скла — шибки-куби: масштаб = розмір).</summary>
        public Renderer[] Renderers => _renderers;

        public override void OnNetworkSpawn()
        {
            _hits.OnValueChanged += HandleHitsChanged;
            if (IsServer) GameEvents.RoundReset += Repair;
            Apply();
        }

        public override void OnNetworkDespawn()
        {
            _hits.OnValueChanged -= HandleHitsChanged;
            if (IsServer) GameEvents.RoundReset -= Repair;
        }

        /// <summary>[Server] Удар. <paramref name="push"/> — напрямок удару (куди полетять уламки). true — саме цей удар зламав.</summary>
        public bool Hit(Vector3 push = default) => HitCore(push, oneHit: false);

        /// <summary>
        /// [Server] Удар гравця <paramref name="attacker"/>: з читом «злам з одного удару» (<see cref="IPlayerCheats"/>)
        /// ламає одразу.
        /// </summary>
        public bool Hit(Vector3 push, ulong attacker) => HitCore(push, BreaksInOneHitFor(attacker));

        /// <summary>[Server] Чи гравець <paramref name="attacker"/> ламає з одного удару (чит).</summary>
        public bool BreaksInOneHitFor(ulong attacker)
        {
            if (!IsServer || NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(attacker, out var client)) return false;
            return client.PlayerObject != null && client.PlayerObject.TryGetComponent<IPlayerCheats>(out var cheats) && cheats.OneHitBreak;
        }

        bool HitCore(Vector3 push, bool oneHit)
        {
            if (!IsServer || IsBroken) return false;
            // Умова фічі (напр. завал рубається, лише коли хтось тримає балку).
            if (TryGetComponent<IHitGuard>(out var guard) && !guard.AllowHit(push)) return false;
            _hits.Value = (byte)Mathf.Min(255, oneHit ? Mathf.Max(_hitsToBreak, _hits.Value + 1) : _hits.Value + 1);
            if (!IsBroken) return false;
            Debug.Log($"[Axe] {_displayName} broken ({name})");
            BreakRpc(DebrisPoint(), push);
            if (_fragmentCount > 0 || _glass) Broken?.Invoke(this, push);
            if (_despawnOnBreak) NetworkObject.Despawn(destroy: true);
            return true;
        }

        /// <summary>Центр того, що ламається (разом усі рендерери), або позиція кореня.</summary>
        public Vector3 Center
        {
            get
            {
                Bounds? bounds = null;
                foreach (var r in _renderers)
                {
                    if (r == null) continue;
                    if (bounds is { } b)
                    {
                        b.Encapsulate(r.bounds);
                        bounds = b;
                    }
                    else bounds = r.bounds;
                }
                return bounds?.center ?? transform.position;
            }
        }

        Vector3 DebrisPoint()
        {
            foreach (var r in _renderers)
            {
                if (r != null) return r.bounds.center;
            }
            return transform.position;
        }

        [Rpc(SendTo.Everyone)]
        void BreakRpc(Vector3 point, Vector3 push)
        {
            if (_glass) Shattered?.Invoke(this, push);
            if (_debris == null || _debrisCount <= 0) return;
            var debris = Instantiate(_debris, point, Quaternion.LookRotation(Vector3.up));
            debris.Emit(_debrisCount);
            Destroy(debris.gameObject, debris.main.startLifetime.constantMax + 0.5f);
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => _hits.Value;

        public void RestoreCheckpoint(object state, CheckpointContext context) => _hits.Value = (byte)state;

        void Repair()
        {
            if (_hits.Value != 0) _hits.Value = 0;
        }

        void HandleHitsChanged(byte previous, byte current)
        {
            Apply();
            // Звук — на кожній машині зі зміни стану (скидання раунду мовчить).
            if (current <= previous) return;
            bool broken = AxeRules.IsBroken(current, _hitsToBreak);
            var sound = broken ? (_glass ? SoundId.GlassBreak : SoundId.WoodBreak)
                : (_glass ? SoundId.PropImpactMetal : SoundId.AxeHit);
            this.PlaySound(sound, DebrisPoint());
        }

        void Apply()
        {
            bool intact = !IsBroken;
            foreach (var r in _renderers)
            {
                if (r != null) r.enabled = intact;
            }
            foreach (var c in _colliders)
            {
                if (c != null) c.enabled = intact;
            }
        }
    }
}
