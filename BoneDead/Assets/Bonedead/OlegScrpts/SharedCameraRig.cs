using UnityEngine;

namespace Bonedead
{
    /// The one local camera. In a session it sits exactly on the shared head (replicated position + yaw,
    /// smoothed only by NetworkTransform interpolation); pitch and roll stay zero; mouse does not look.
    [RequireComponent(typeof(Camera))]
    public class SharedCameraRig : MonoBehaviour
    {
        [SerializeField] GameObject hands;

        Camera cam;
        Vector3 menuPosition;
        Quaternion menuRotation;

        void Awake()
        {
            cam = GetComponent<Camera>();
            menuPosition = transform.position;
            menuRotation = transform.rotation;
        }

        void LateUpdate()
        {
            var body = SharedBody.Instance;
            bool inSession = body != null && body.IsSpawned;
            hands.SetActive(inSession);

            if (!inSession)
            {
                transform.SetPositionAndRotation(menuPosition, menuRotation);
                return;
            }

            cam.fieldOfView = body.Config.CameraFOV;
            transform.SetPositionAndRotation(body.Head.position, Quaternion.Euler(0f, body.Head.eulerAngles.y, 0f));
        }
    }
}
