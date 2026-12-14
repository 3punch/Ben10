using UnityEngine;

namespace Ben10.PhaseZero
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        private CharacterController controller;
        private PhaseZeroGame game;
        private PhaseZeroTuning tuning;
        private IPlayableCity city;
        private ThirdPersonCamera cameraRig;
        private PlayerAbilities abilities;
        private ProceduralAudio audio;
        private float verticalVelocity;
        private float coyoteTimer;
        private float jumpBuffer;
        private float strideDistance;

        public bool IsFlying { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsAtBoundary { get; private set; }
        public float Speed01 { get; private set; }
        public float PlanarSpeed { get; private set; }
        public float VerticalSpeed => verticalVelocity;
        public OmnitrixState Omnitrix { get; private set; }

        public void Initialize(
            PhaseZeroGame owner,
            PhaseZeroTuning settings,
            IPlayableCity world,
            ThirdPersonCamera camera,
            PlayerAbilities playerAbilities,
            OmnitrixState omnitrix,
            ProceduralAudio proceduralAudio)
        {
            game = owner;
            tuning = settings;
            city = world;
            cameraRig = camera;
            abilities = playerAbilities;
            Omnitrix = omnitrix;
            audio = proceduralAudio;
            controller = GetComponent<CharacterController>();
            IsGrounded = true;
        }

        public void StopFlight()
        {
            IsFlying = false;
        }

        private void Update()
        {
            if (controller == null || game == null)
                return;
            if (!game.IsPlaying)
            {
                Speed01 = 0f;
                PlanarSpeed = 0f;
                cameraRig.FovBoost = 0f;
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool canControl = game.CanControl;
            Vector2 moveInput = canControl ? ReadMoveInput() : Vector2.zero;
            bool shift = canControl && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

            if (canControl && Input.GetKeyDown(KeyCode.F) && abilities.CanUseAlienAbilities)
            {
                IsFlying = !IsFlying;
                verticalVelocity = 0f;
                audio.Play("ui", 0.6f);
            }
            if (Omnitrix.Form != AlienForm.Chromastone)
                IsFlying = false;

            Quaternion cameraYaw = Quaternion.Euler(0f, cameraRig.Yaw, 0f);
            Vector3 planarDirection = cameraYaw * new Vector3(moveInput.x, 0f, moveInput.y);
            if (planarDirection.sqrMagnitude > 1f)
                planarDirection.Normalize();

            IsSprinting = shift && planarDirection.sqrMagnitude > 0.01f;
            float speed = Omnitrix.Form == AlienForm.Chromastone ? tuning.player.alienMoveSpeed : tuning.player.benMoveSpeed;
            if (IsFlying)
                speed = shift ? tuning.player.flightBoostSpeed : tuning.player.flightSpeed;
            else if (IsSprinting && Omnitrix.Form == AlienForm.Ben)
                speed = tuning.player.benSprintSpeed;
            if (abilities.IsShieldActive) speed *= 0.55f;
            else if (abilities.IsBeamActive) speed *= 0.7f;

            IsGrounded = !IsFlying && controller.isGrounded;
            if (IsGrounded) coyoteTimer = 0.12f;
            else coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
            if (canControl && Input.GetKeyDown(KeyCode.Space)) jumpBuffer = 0.12f;
            else jumpBuffer = Mathf.Max(0f, jumpBuffer - dt);

            if (IsFlying)
            {
                float up = 0f;
                if (canControl && Input.GetKey(KeyCode.Space)) up += 1f;
                if (canControl && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.C))) up -= 1f;
                verticalVelocity = up * tuning.player.flightVerticalSpeed;
            }
            else
            {
                if (IsGrounded && verticalVelocity < 0f)
                    verticalVelocity = -2f;
                if (jumpBuffer > 0f && coyoteTimer > 0f && !abilities.IsShieldActive)
                {
                    verticalVelocity = tuning.player.jumpSpeed;
                    jumpBuffer = 0f;
                    coyoteTimer = 0f;
                    IsGrounded = false;
                }
                verticalVelocity = Mathf.Max(-45f, verticalVelocity - tuning.player.gravity * dt);
            }

            if (abilities.IsAiming)
            {
                Quaternion aimRotation = Quaternion.Euler(0f, cameraRig.Yaw, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRotation, 1f - Mathf.Exp(-dt * 16f));
            }
            else if (planarDirection.sqrMagnitude > 0.01f)
            {
                Quaternion moveRotation = Quaternion.LookRotation(planarDirection, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, moveRotation, 1f - Mathf.Exp(-dt * 13f));
            }

            Vector3 displacement = (planarDirection * speed + Vector3.up * verticalVelocity) * dt;
            Vector3 desired = transform.position + displacement;
            Vector3 clamped = city.ClampGameplayPosition(desired, tuning.mission.boundaryHalfSize, tuning.player.maxFlightHeight);
            IsAtBoundary = (clamped - desired).sqrMagnitude > 0.0001f;
            if (clamped.y < desired.y && verticalVelocity > 0f)
                verticalVelocity = 0f;
            controller.Move(clamped - transform.position);
            IsGrounded = !IsFlying && controller.isGrounded;

            Vector3 velocity = controller.velocity;
            float planarSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            PlanarSpeed = planarSpeed;
            Speed01 = Mathf.Clamp01(planarSpeed / Mathf.Max(1f, speed));
            cameraRig.FovBoost = IsFlying ? (IsSprinting ? 12f : 6f) : (IsSprinting ? 5f : 0f);

            if (IsGrounded && planarSpeed > 1f)
            {
                strideDistance += planarSpeed * dt;
                if (strideDistance >= 2.25f)
                {
                    strideDistance = 0f;
                    audio.Play("step", 0.16f);
                }
            }
            else
            {
                strideDistance = 1.6f;
            }
        }

        private static Vector2 ReadMoveInput()
        {
            float x = 0f;
            float y = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
            return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
        }
    }
}
