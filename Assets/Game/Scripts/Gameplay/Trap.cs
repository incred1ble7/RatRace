using MouseGame.Net;
using Unity.Netcode;
using UnityEngine;

namespace MouseGame
{
    public class Trap : NetworkBehaviour
    {
        public readonly NetworkVariable<ulong> OwnerPlayer = new NetworkVariable<ulong>();
        public readonly NetworkVariable<int> OwnerSlot = new NetworkVariable<int>(1);
        public readonly NetworkVariable<double> ArmedAt = new NetworkVariable<double>(double.MaxValue);

        [SerializeField] Transform bar;
        [SerializeField] Renderer tint;
        [SerializeField] Material[] slotMaterials;

        bool fired;
        Renderer[] renderers;

        public override void OnNetworkSpawn()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            OwnerSlot.OnValueChanged += (_, s) => Colour(s);
            OwnerPlayer.OnValueChanged += (_, __) => UpdateVisibility();
            ArmedAt.OnValueChanged += (_, __) => UpdateVisibility();
            Colour(OwnerSlot.Value);
            UpdateVisibility();
        }

        void UpdateVisibility()
        {
            bool mine = NetworkManager != null && NetworkManager.LocalClientId == OwnerPlayer.Value && ArmedAt.Value < double.MaxValue;
            if (renderers == null) return;
            foreach (var r in renderers) if (r != null) r.enabled = mine;
        }

        void Colour(int slot)
        {
            if (tint != null && slotMaterials != null && slotMaterials.Length > 0)
                tint.sharedMaterial = slotMaterials[Mathf.Clamp(slot - 1, 0, slotMaterials.Length - 1)];
        }

        void Update()
        {
            if (bar != null)
            {
                bool armed = NetworkManager != null && NetworkManager.ServerTime.Time >= ArmedAt.Value;
                float ang = armed ? -70f : -70f + Mathf.Sin(Time.time * 20f) * 6f;
                bar.localRotation = Quaternion.Euler(ang, 0f, 0f);
            }

            if (!IsServer || fired || !IsSpawned) return;
            if (NetworkManager.ServerTime.Time < ArmedAt.Value) return;
            var mm = MatchManager.Instance;
            if (mm == null || !mm.IsPlaying) return;

            foreach (var m in NetMouse.All)
            {
                if (m.OwnerClientId == OwnerPlayer.Value) continue;
                Vector3 d = m.transform.position - transform.position;
                if (Mathf.Abs(d.y) > 0.5f) continue;
                d.y = 0f;
                if (d.sqrMagnitude > GameConfig.TrapRadius * GameConfig.TrapRadius) continue;
                fired = true;
                mm.OnTrapTriggered(this, m);
                break;
            }
        }
    }
}
