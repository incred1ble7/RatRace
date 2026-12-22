using System.Collections.Generic;
using MouseGame.Net;
using Unity.Netcode;
using UnityEngine;

namespace MouseGame
{
    [RequireComponent(typeof(CharacterController))]
    public class NetMouse : NetworkBehaviour
    {
        public static readonly List<NetMouse> All = new List<NetMouse>();
        public static NetMouse Local { get; private set; }

        [SerializeField] MouseVisual visual;
        [SerializeField] GameObject carryVisualPrefab;
        [SerializeField] Material[] ringMaterials;

        public readonly NetworkVariable<int> Slot = new NetworkVariable<int>(1);
        public readonly NetworkVariable<int> CarriedCount = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> CarriedValue = new NetworkVariable<int>(0);
        public readonly NetworkVariable<double> StunUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<double> SlowUntil = new NetworkVariable<double>(0);
        public readonly NetworkVariable<bool> InputEnabled = new NetworkVariable<bool>(false);

        CharacterController cc;
        Transform cam;
        Vector3 velocity;
        float verticalVelocity;
        float dashUntil, dashReadyAt, trapReadyAt;
        float nextAutoTake, staggerUntil;
        float lastGroundedAt = -10f, jumpQueuedAt = -10f;
        bool shovedThisDash;
        float stepDistance, nextFootstepAt, airborneTime;
        Vector3 knock;
        double shoveImmuneUntil;
        Vector3 spawnPos;
        Quaternion spawnRot;

        Vector3 lastPos;
        float shownSpeed;
        Transform carried;
        Transform model;
        Renderer ring;
        Renderer[] bodyRenderers;
        MaterialPropertyBlock mpb;
        bool tinted;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public float DashCooldown01 => Mathf.Clamp01((dashReadyAt - Time.time) / GameConfig.DashCooldown);
        public float TrapCooldown01 => Mathf.Clamp01((trapReadyAt - Time.time) / GameConfig.TrapCooldown);
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0;
        public bool IsStunned => Now < StunUntil.Value;
        public bool IsProtected => Now < StunUntil.Value + GameConfig.CatGraceSeconds;
        public float FreezeLeft => Mathf.Max(0f, (float)(StunUntil.Value - Now));
        public bool IsSlowed => Now < SlowUntil.Value;
        public string PlayerName => SessionManager.Instance != null ? SessionManager.Instance.NameOf(OwnerClientId) : "?";
        public FoodItem NearbyFood { get; private set; }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (visual == null) visual = GetComponent<MouseVisual>();
            model = transform.Find("Model");
            bodyRenderers = model != null ? model.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsOwner)
            {
                Local = this;
                var follow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
                if (follow != null) { follow.Target = transform; follow.Snap(); }
                cam = Camera.main != null ? Camera.main.transform : null;
            }
            else
            {
                cc.enabled = false;
            }
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            lastPos = transform.position;
            CarriedCount.OnValueChanged += (_, n) => RefreshCarryVisual(n);
            Slot.OnValueChanged += (_, s) => ColourRing(s);
            BuildRing();
            ColourRing(Slot.Value);
            RefreshCarryVisual(CarriedCount.Value);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) Local = null;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) OwnerUpdate();
            UpdateVisuals();
        }

        void OwnerUpdate()
        {
            bool frozen = IsStunned;
            bool staggered = Time.time < staggerUntil;
            bool canAct = InputEnabled.Value && !frozen && !staggered;
            Vector2 input = canAct ? GameInput.Move : Vector2.zero;
            if (frozen)
            {
                velocity = Vector3.zero;
                dashUntil = 0f;
            }

            Vector3 fwd = Vector3.forward, right = Vector3.right;
            if (cam != null)
            {
                fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
                right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            }
            Vector3 wish = fwd * input.y + right * input.x;

            bool grounded = cc.isGrounded;
            if (grounded) lastGroundedAt = Time.time;
            if (GameInput.Jump && canAct) jumpQueuedAt = Time.time;

            float speed = GameConfig.MoveSpeed * SpeedFactor();
            if (!grounded) speed = Mathf.Max(speed, GameConfig.MoveSpeed * GameConfig.AirMinSpeedFactor);
            if (Time.time < dashUntil) speed *= GameConfig.DashSpeedMultiplier;
            velocity = Vector3.MoveTowards(velocity, wish * speed, 12f * Time.deltaTime);
            if (Time.time < dashUntil && wish.sqrMagnitude < 0.01f)
                velocity = transform.forward * GameConfig.MoveSpeed * GameConfig.DashSpeedMultiplier;

            if (wish.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish), 720f * Time.deltaTime);

            if (frozen) knock = Vector3.zero;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (grounded && verticalVelocity < 0f) verticalVelocity = -1f;
            else verticalVelocity -= GameConfig.Gravity * dt;
            if (canAct && Time.time - jumpQueuedAt <= GameConfig.JumpBuffer && Time.time - lastGroundedAt <= GameConfig.JumpCoyote && verticalVelocity <= 0.5f)
            {
                MovementSoundRpc(SpatialCue.Jump, transform.position);
                verticalVelocity = GameConfig.JumpVelocity;
                stepDistance = 0f;
                jumpQueuedAt = -10f;
                lastGroundedAt = -10f;
            }
            Vector3 beforeMove = transform.position;
            var flags = cc.Move((velocity + knock + Vector3.up * verticalVelocity) * dt);
            UpdateMovementAudio(beforeMove, grounded, (flags & CollisionFlags.Below) != 0, canAct, dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;
            knock *= Mathf.Exp(-7f * dt);
            if (knock.sqrMagnitude < 0.01f) knock = Vector3.zero;
            if (transform.position.y < -5f) Respawn();
            var map = KitchenMap.Instance;
            if (map != null && map.InWater(transform.position))
            {
                Respawn();
                FellInWaterRpc();
            }

            NearbyFood = CarriedCount.Value < GameConfig.MaxCarry ? FoodItem.FindNearest(transform.position, GameConfig.PickupRadius) : null;

            if (!canAct) return;
            if (NearbyFood != null && Time.time >= nextAutoTake)
            {
                nextAutoTake = Time.time + GameConfig.AutoPickupInterval;
                TakeRpc(NearbyFood.NetworkObject);
            }
            if (GameInput.Dash && Time.time >= dashReadyAt)
            {
                dashUntil = Time.time + GameConfig.DashDuration;
                dashReadyAt = Time.time + GameConfig.DashCooldown;
                shovedThisDash = false;
                MovementSoundRpc(SpatialCue.Dash, transform.position);
            }
            if (!shovedThisDash && Time.time < dashUntil + 0.08f) TryShove();
            if (GameInput.Trap && Time.time >= trapReadyAt)
            {
                trapReadyAt = Time.time + GameConfig.TrapCooldown;
                PlaceTrapRpc(transform.position - transform.forward * 0.35f);
            }
        }

        // The owner measures real displacement after CharacterController.Move.
        // Steps are sent only when grounded, at a bounded distance-based cadence.
        void UpdateMovementAudio(Vector3 beforeMove, bool wasGrounded, bool grounded, bool canAct, float dt)
        {
            if (!InputEnabled.Value)
            {
                stepDistance = airborneTime = 0f;
                return;
            }

            if (!grounded)
            {
                airborneTime += dt;
                stepDistance = 0f;
                return;
            }

            if (!wasGrounded && airborneTime >= 0.08f && verticalVelocity <= 0f)
                MovementSoundRpc(SpatialCue.Landing, transform.position);
            airborneTime = 0f;

            Vector3 delta = transform.position - beforeMove;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (!canAct || !wasGrounded || dt <= 0f || distance / dt < 0.12f || distance > 0.65f)
            {
                stepDistance = 0f;
                return;
            }

            stepDistance += distance;
            const float stride = 0.42f;
            if (stepDistance >= stride && Time.time >= nextFootstepAt)
            {
                stepDistance = Mathf.Min(stepDistance - stride, stride);
                nextFootstepAt = Time.time + 0.12f;
                FootstepSoundRpc(transform.position);
            }
        }

        // ClientsAndHost includes the owner once, so no extra local playback is needed.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Owner)]
        void MovementSoundRpc(SpatialCue cue, Vector3 position)
        {
            if (cue == SpatialCue.Jump || cue == SpatialCue.Landing || cue == SpatialCue.Dash)
                GameAudio.PlaySpatial(cue, position);
        }

        // An occasional lost footstep is preferable to a backlog of late footsteps.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void FootstepSoundRpc(Vector3 position) => GameAudio.PlaySpatial(SpatialCue.Footstep, position);

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void FoodPickupSoundRpc() => GameAudio.Play(GameAudio.FoodPickup);

        void TryShove()
        {
            Vector3 p = transform.position;
            float r = GameConfig.ShoveRadius;
            foreach (var other in All)
            {
                if (other == this || !other.IsSpawned) continue;
                Vector3 d = other.transform.position - p;
                if (Mathf.Abs(d.y) > 0.5f) continue;
                d.y = 0f;
                if (d.sqrMagnitude > r * r) continue;
                shovedThisDash = true;
                Vector3 dir = d.sqrMagnitude > 0.0001f ? d.normalized : transform.forward;
                ShoveRpc(other.NetworkObject, dir);
                return;
            }
        }

        [Rpc(SendTo.Server)]
        void ShoveRpc(NetworkObjectReference targetRef, Vector3 dir)
        {
            if (!InputEnabled.Value || IsStunned) return;
            if (!targetRef.TryGet(out var no) || !no.TryGetComponent(out NetMouse target) || target == this) return;
            if (target.IsStunned || Now < target.shoveImmuneUntil) return;
            Vector3 d = target.transform.position - transform.position;
            d.y = 0f;
            float slack = GameConfig.ShoveRadius + 1.0f;
            if (d.sqrMagnitude > slack * slack) return;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
            target.shoveImmuneUntil = Now + GameConfig.ShoveImmuneSeconds;
            MatchManager.Instance?.ServerShove(this, target, dir);
        }

        [Rpc(SendTo.Owner)]
        public void KnockbackRpc(Vector3 impulse)
        {
            knock = impulse;
            staggerUntil = Time.time + GameConfig.ShoveStagger;
            dashUntil = 0f;
        }

        float SpeedFactor()
        {
            float f = Mathf.Max(GameConfig.CarryMinSpeedFactor, 1f - GameConfig.CarrySlowPerItem * CarriedCount.Value);
            if (IsSlowed) f *= GameConfig.TrapSlowFactor;
            return f;
        }

        void Respawn()
        {
            stepDistance = airborneTime = 0f;
            cc.enabled = false;
            transform.SetPositionAndRotation(spawnPos, spawnRot);
            cc.enabled = true;
            velocity = Vector3.zero;
            verticalVelocity = 0f;
            knock = Vector3.zero;
            dashUntil = 0f;
        }

        [Rpc(SendTo.Server)]
        void FellInWaterRpc()
        {
            MatchManager.Instance?.OnFellInWater(this);
        }

        [Rpc(SendTo.Owner)]
        public void TeleportRpc(Vector3 pos, Quaternion rot)
        {
            spawnPos = pos;
            spawnRot = rot;
            Respawn();
        }

        [Rpc(SendTo.Server)]
        void TakeRpc(NetworkObjectReference foodRef)
        {
            if (!InputEnabled.Value || IsStunned || CarriedCount.Value >= GameConfig.MaxCarry) return;
            if (!foodRef.TryGet(out var no) || !no.TryGetComponent(out FoodItem food) || !food.IsSpawned) return;
            if (Vector3.Distance(food.transform.position, transform.position) > GameConfig.PickupRadius + 0.6f) return;
            CarriedCount.Value += 1;
            CarriedValue.Value += food.Value.Value;
            MatchManager.Instance?.OnFoodTaken(food);
            FoodPickupSoundRpc();
        }

        [Rpc(SendTo.Server)]
        void PlaceTrapRpc(Vector3 pos)
        {
            if (!InputEnabled.Value) return;
            MatchManager.Instance?.PlaceTrap(this, pos);
        }

        public (int count, int value) ServerTakeAllFood()
        {
            var r = (CarriedCount.Value, CarriedValue.Value);
            CarriedCount.Value = 0;
            CarriedValue.Value = 0;
            return r;
        }

        [Rpc(SendTo.Server)]
        public void ReportCatHitRpc(int paw, double strikeAt, Vector3 ownerPos)
        {
            MatchManager.Instance?.ServerCatHitReport(this, paw, strikeAt, ownerPos);
        }

        [Rpc(SendTo.Owner)]
        public void NotifyRpc(string key, int arg)
        {
            if (key == "delivered") GameAudio.Play(GameAudio.FoodDeposit);
            GameHUD.Instance?.Toast(UI.L10n.F(key, arg), key == "delivered" || key == "shove_hit" || key == "trap_hit" || key == "splash_hit");
        }

        void UpdateVisuals()
        {
            Vector3 p = transform.position;
            Vector3 d = p - lastPos; d.y = 0f;
            lastPos = p;
            float inst = Time.deltaTime > 0f ? d.magnitude / Time.deltaTime : 0f;
            shownSpeed = Mathf.Lerp(shownSpeed, inst, 1f - Mathf.Exp(-15f * Time.deltaTime));
            if (visual != null) visual.SetSpeed(shownSpeed < 0.05f ? 0f : shownSpeed);

            bool frozen = IsStunned;
            if (model != null)
            {
                Vector3 target = frozen ? new Vector3(1.35f, 0.35f, 1.35f) : Vector3.one;
                model.localScale = Vector3.Lerp(model.localScale, target, 1f - Mathf.Exp(-14f * Time.deltaTime));
            }
            if (visual != null && frozen) visual.SetSpeed(0f);

            if (frozen != tinted)
            {
                tinted = frozen;
                if (mpb == null) mpb = new MaterialPropertyBlock();
                foreach (var r in bodyRenderers)
                {
                    if (r == null) continue;
                    if (frozen)
                    {
                        r.GetPropertyBlock(mpb);
                        mpb.SetColor(BaseColorId, new Color(0.55f, 0.8f, 1f, 1f));
                        r.SetPropertyBlock(mpb);
                    }
                    else r.SetPropertyBlock(null);
                }
            }

            bool blink = !frozen && IsProtected && Mathf.Repeat(Time.time * 8f, 1f) < 0.35f;
            foreach (var r in bodyRenderers) if (r != null && r.enabled == blink) r.enabled = !blink;
        }

        void RefreshCarryVisual(int count)
        {
            if (visual == null) return;
            if (count <= 0)
            {
                if (carried != null) { visual.Drop(); Destroy(carried.gameObject); carried = null; }
                return;
            }
            if (carried == null && carryVisualPrefab != null)
            {
                carried = Instantiate(carryVisualPrefab).transform;
                foreach (var c in carried.GetComponentsInChildren<Collider>()) Destroy(c);
                visual.PickUp(carried);
            }
            if (carried != null) carried.localScale = Vector3.one * Mathf.Min(1.3f + 0.25f * count, 3.2f);
        }

        void BuildRing()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SlotRing";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.01f, 0.02f);
            go.transform.localScale = new Vector3(0.38f, 0.004f, 0.5f);
            ring = go.GetComponent<Renderer>();
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
        }

        void ColourRing(int slot)
        {
            if (ring == null || ringMaterials == null || ringMaterials.Length == 0) return;
            ring.sharedMaterial = ringMaterials[Mathf.Clamp(slot - 1, 0, ringMaterials.Length - 1)];
        }
    }
}
