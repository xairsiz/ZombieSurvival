using UnityEngine;
using UnityEngine.InputSystem;

namespace ZS
{
    /// <summary>First-person movement and mouse look (CharacterController based).</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        public Camera cam;
        public Transform cameraPivot;

        [Header("Movement")]
        public float walkSpeed = 3.3f;
        public float sprintSpeed = 5.3f;
        public float crouchSpeed = 1.7f;
        [Tooltip("How quickly you reach full speed on the ground (lower = heavier)")] public float groundAccel = 24f;
        public float jumpHeight = 1.05f;
        public float gravity = -22f;
        public float standHeight = 1.8f;
        public float crouchHeight = 1.2f;

        [Header("Look")]
        public float mouseSensitivity = 0.085f;
        public float baseFov = 68f;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsMoving { get; private set; }
        public float MoveAmount { get; private set; }   // 0..1 of sprint speed
        /// <summary>The speed the player would move at this frame with a key held (after load, wounds, aiming): tests read it.</summary>
        public float SpeedLimit { get; private set; }
        public Vector2 LookDelta { get; private set; }  // degrees this frame (for weapon sway)
        public float Pitch => pitch;

        /// <summary>Set by the weapon each frame (ADS slows you down and zooms).</summary>
        [HideInInspector] public float moveMultiplier = 1f;
        [HideInInspector] public float targetFov;
        [HideInInspector] public float lookMultiplier = 1f;
        [HideInInspector] public float recoilRecovery = 6f;

        CharacterController cc;
        PlayerStats stats;
        float yaw, pitch;
        Vector3 planarVel;
        float verticalVel, lastVerticalVel;
        Vector2 recoilDebt;
        float stepTimer, noiseTimer, bobPhase, landingDip, cameraRoll, rollVel;
        bool wasGrounded = true;
        float pivotHeight;
        float slowTimer, slowFactor = 1f;
        bool noclip;

        /// <summary>True while sitting in a car: the Vehicle moves the player and owns the camera.</summary>
        public bool Driving { get; private set; }

        public void SetDriving(bool driving)
        {
            Driving = driving;
            cc.enabled = !driving && !noclip;
            planarVel = Vector3.zero; verticalVel = 0f;
            IsSprinting = IsCrouching = IsMoving = false;
            MoveAmount = 0f;
            LookDelta = Vector2.zero;
        }

        /// <summary>Testing: fly through everything (F11).</summary>
        public bool Noclip
        {
            get => noclip;
            set { noclip = value; cc.enabled = !value; planarVel = Vector3.zero; verticalVel = 0f; }
        }

        /// <summary>Being grabbed or hit slows you for a moment, which is what makes slow zombies dangerous in numbers.</summary>
        public void Slow(float seconds, float factor)
        {
            slowTimer = Mathf.Max(slowTimer, seconds);
            slowFactor = Mathf.Min(slowTimer > 0f ? slowFactor : 1f, factor);
        }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            stats = GetComponent<PlayerStats>();
            yaw = transform.eulerAngles.y;
            pivotHeight = standHeight - 0.14f;
        }

        bool InputEnabled => GameManager.I == null || GameManager.I.GameplayInputEnabled;

        void Update()
        {
            if (Driving) return;
            float dt = Time.deltaTime;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool input = InputEnabled && kb != null;

            // ---------------------------------------------------------- look
            Vector2 look = Vector2.zero;
            if (input && mouse != null)
                look = mouse.delta.ReadValue() * mouseSensitivity * lookMultiplier;
            if (GameSettings.InvertY) look.y = -look.y;   // settings screen option
            LookDelta = look;
            yaw += look.x;
            pitch -= look.y;

            // recoil settles back over time
            Vector2 rec = recoilDebt * Mathf.Min(1f, recoilRecovery * dt);
            pitch += rec.x;
            yaw -= rec.y;
            recoilDebt -= rec;

            pitch = Mathf.Clamp(pitch, -86f, 86f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // ---------------------------------------------------------- move
            Vector2 move = Vector2.zero;
            bool wantCrouch = false, wantSprint = false, wantJump = false;
            if (input)
            {
                if (kb.wKey.isPressed) move.y += 1;
                if (kb.sKey.isPressed) move.y -= 1;
                if (kb.dKey.isPressed) move.x += 1;
                if (kb.aKey.isPressed) move.x -= 1;
                wantCrouch = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
                wantSprint = kb.leftShiftKey.isPressed;
                wantJump = kb.spaceKey.wasPressedThisFrame && !PlayerGrab.BlocksJump;     // held by a zombie, Space shoves (PlayerGrab)
            }
            move = Vector2.ClampMagnitude(move, 1f);
            if (noclip)
            {
                // free flight along the view direction, no collisions
                float up = (input && kb.spaceKey.isPressed ? 1f : 0f) - (wantCrouch ? 1f : 0f);
                var viewRot = Quaternion.Euler(pitch, yaw, 0f);
                Vector3 fly = viewRot * new Vector3(move.x, 0f, move.y) + Vector3.up * up;
                transform.position += fly * (wantSprint ? 24f : 8f) * Time.unscaledDeltaTime;
                IsCrouching = IsSprinting = IsMoving = false;
                IsGrounded = false;
                MoveAmount = 0f;
                cameraPivot.localPosition = new Vector3(0f, pivotHeight, 0f);
                cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                return;
            }
            IsCrouching = wantCrouch || (IsCrouching && !CanStandUp());
            IsSprinting = wantSprint && move.y > 0.1f && !IsCrouching && moveMultiplier > 0.99f && stats != null && stats.CanSprint;

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            speed *= moveMultiplier;
            // load, broken legs, pain and bad health (rework 2 survival rules; the badly-hurt slowdown lives there now)
            if (stats != null) speed *= stats.MoveSpeedMultiplier * (IsSprinting ? stats.SprintSpeedMultiplier : 1f);
            if (slowTimer > 0f) { slowTimer -= dt; speed *= slowFactor; if (slowTimer <= 0f) slowFactor = 1f; }
            SpeedLimit = speed;
            Vector3 desired = (transform.right * move.x + transform.forward * move.y) * speed;
            IsGrounded = cc.isGrounded;
            float accel = IsGrounded ? groundAccel : 7f;
            planarVel = Vector3.MoveTowards(planarVel, desired, accel * dt);

            if (IsGrounded && verticalVel < 0f) verticalVel = -2f;
            if (wantJump && IsGrounded && !IsCrouching && stats != null && stats.CanJump && stats.TrySpendStamina(8f))
            {
                verticalVel = Mathf.Sqrt(2f * jumpHeight * -gravity);
            }
            lastVerticalVel = verticalVel;
            verticalVel += gravity * dt;
            cc.Move((planarVel + Vector3.up * verticalVel) * dt);

            IsGrounded = cc.isGrounded;
            float hSpeed = new Vector3(cc.velocity.x, 0, cc.velocity.z).magnitude;
            IsMoving = hSpeed > 0.4f;
            MoveAmount = Mathf.Clamp01(hSpeed / sprintSpeed);
            if (IsSprinting && IsMoving) stats.DrainSprint(dt);

            // ---------------------------------------------------------- landing
            if (IsGrounded && !wasGrounded)
            {
                if (lastVerticalVel < -6f)
                {
                    landingDip = Mathf.Clamp(-lastVerticalVel * 0.012f, 0.03f, 0.15f);
                    AudioFX.Play2D("step1", 0.9f, 0.8f);
                    NoiseSystem.Emit(transform.position, 10f, NoiseKind.Impact);
                }
                if (lastVerticalVel < -13f && stats != null)
                    stats.TakeDamage((-lastVerticalVel - 13f) * 6f, transform.position + Vector3.down, 0f);
            }
            wasGrounded = IsGrounded;

            // ---------------------------------------------------------- crouch / camera
            float h = IsCrouching ? crouchHeight : standHeight;
            cc.height = Mathf.MoveTowards(cc.height, h, dt * 4f);
            cc.center = new Vector3(0, cc.height * 0.5f, 0);
            pivotHeight = Mathf.Lerp(pivotHeight, h - 0.14f, dt * 10f);

            Vector3 bob = Vector3.zero;
            if (IsMoving && IsGrounded)
            {
                bobPhase += dt * hSpeed * 1.7f;
                float amp = IsSprinting ? 0.05f : 0.028f;
                bob = new Vector3(Mathf.Cos(bobPhase) * amp * 0.6f, Mathf.Abs(Mathf.Sin(bobPhase)) * amp, 0);

                stepTimer -= dt * hSpeed;
                if (stepTimer <= 0f)
                {
                    stepTimer = 2.1f;
                    // footstep sound for what you're standing on (grass, paving, wooden floors...)
                    string step = "step";
                    if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var ground, 1.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                        step = Surface.StepClip(Surface.Of(ground.collider, ground.point));
                    AudioFX.Play2D(step, IsCrouching ? 0.35f : IsSprinting ? 1f : 0.7f, 1f, 0.12f);
                }
                noiseTimer -= dt;
                if (noiseTimer <= 0f)
                {
                    noiseTimer = 0.5f;
                    // rework 2 footstep radii: sneaking 3.5 m, walking 7 m, sprinting 14 m; each zombie in range rolls to
                    // hear a step (ZombieNoise). A heavy pack clanks: +1 to +4 m (SUR6).
                    float radius = IsCrouching ? 3.5f : IsSprinting ? 14f : 7f;
                    if (stats != null) radius += stats.LoadNoise;
                    NoiseSystem.Emit(transform.position, radius, IsCrouching ? NoiseKind.FootstepSneak : NoiseKind.Footstep);
                }
            }
            landingDip = Mathf.MoveTowards(landingDip, 0f, dt * 0.6f);
            cameraRoll = Mathf.SmoothDamp(cameraRoll, 0f, ref rollVel, 0.12f);
            cameraPivot.localPosition = new Vector3(bob.x, pivotHeight + bob.y - landingDip, 0f);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, cameraRoll - move.x * 1.2f * MoveAmount);

            if (cam)
            {
                float fov = targetFov > 1f ? targetFov : baseFov + (IsSprinting ? 6f : 0f);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-14f * dt));
            }
        }

        bool CanStandUp()
        {
            var p = transform.position + Vector3.up * (cc.radius + 0.05f);
            return !Physics.SphereCast(p, cc.radius * 0.9f, Vector3.up, out _, standHeight - cc.radius * 2f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
        }

        public void AddRecoil(float up, float side)
        {
            pitch -= up;
            yaw += side;
            recoilDebt += new Vector2(up * 0.85f, side * 0.6f);
        }

        public void Punch(float roll) => cameraRoll += roll;

        /// <summary>Points the view at a world position (used by tests, cutscenes, spawning).</summary>
        public void LookAt(Vector3 worldPoint)
        {
            Vector3 eye = cam ? cam.transform.position : transform.position + Vector3.up * 1.66f;
            Vector3 d = worldPoint - eye;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            recoilDebt = Vector2.zero;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        public void Teleport(Vector3 position, float newYaw)
        {
            cc.enabled = false;
            transform.position = position;
            cc.enabled = true;
            yaw = newYaw;
            pitch = 0f;
            planarVel = Vector3.zero;
            verticalVel = 0f;
            recoilDebt = Vector2.zero;
        }
    }
}
