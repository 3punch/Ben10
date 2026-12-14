using UnityEngine;

namespace Ben10.PhaseZero
{
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        private Transform target;
        private Vector3 smoothedPivot;
        private float shake;
        private float shakeClock;

        public Camera ViewCamera { get; private set; }
        public float Yaw { get; set; }
        public float Pitch { get; set; } = 17f;
        public float Distance { get; set; } = 6.4f;
        public float FovBoost { get; set; }
        public bool InputEnabled { get; set; }

        public void Initialize(Camera viewCamera, Transform followTarget, float initialYaw)
        {
            ViewCamera = viewCamera;
            target = followTarget;
            Yaw = initialYaw;
            smoothedPivot = target.position + Vector3.up * 1.5f;
            ViewCamera.fieldOfView = 60f;
            ViewCamera.nearClipPlane = 0.08f;
            ViewCamera.farClipPlane = 1200f;
            ApplyTransform(1f);
        }

        public void AddShake(float amount)
        {
            shake = Mathf.Min(0.35f, shake + amount);
        }

        private void LateUpdate()
        {
            if (target == null || ViewCamera == null)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (InputEnabled && Cursor.lockState == CursorLockMode.Locked)
            {
                Yaw += Input.GetAxisRaw("Mouse X") * 2.1f;
                Pitch = Mathf.Clamp(Pitch - Input.GetAxisRaw("Mouse Y") * 1.8f, -32f, 66f);
            }

            ApplyTransform(dt);
        }

        private void ApplyTransform(float dt)
        {
            Vector3 pivot = target.position + Vector3.up * 1.5f;
            smoothedPivot = dt >= 1f
                ? pivot
                : Vector3.Lerp(smoothedPivot, pivot, 1f - Mathf.Exp(-dt * 18f));
            Quaternion orbit = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 shoulderPivot = smoothedPivot + orbit * new Vector3(0.52f, 0f, 0f);
            Vector3 back = orbit * Vector3.back;
            float resolvedDistance = Distance;
            if (Physics.SphereCast(shoulderPivot, 0.24f, back, out RaycastHit hit, Distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                resolvedDistance = Mathf.Max(0.35f, hit.distance - 0.12f);
            }

            shake = Mathf.Max(0f, shake - dt * 1.8f);
            shakeClock += dt * 43f;
            Vector3 shakeOffset = new Vector3(Mathf.Sin(shakeClock * 1.3f), Mathf.Cos(shakeClock * 1.7f), 0f) * shake;
            transform.SetPositionAndRotation(shoulderPivot + back * resolvedDistance + orbit * shakeOffset, orbit);
            float targetFov = 60f + FovBoost;
            ViewCamera.fieldOfView = Mathf.Lerp(ViewCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-dt * 7f));
        }

        public Vector3 GetAimPoint(float range)
        {
            Ray ray = ViewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float cameraRayDistance = range + Distance + 2f;
            if (Physics.Raycast(ray, out RaycastHit hit, cameraRayDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.point;
            return ray.origin + ray.direction * cameraRayDistance;
        }
    }
}
