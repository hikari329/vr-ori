using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

[DisallowMultipleComponent]
public sealed class FixedPlayerView : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;

    private InputAction look;
    private float yaw;
    private float pitch;

    private void Awake()
    {
        look = InputSystem.actions.FindAction("Player/Look", throwIfNotFound: true);
        Vector3 angles = transform.localEulerAngles;
        yaw = angles.y;
        pitch = Mathf.DeltaAngle(0f, angles.x);
    }

    private void Update()
    {
        var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion rotation))
        {
            transform.localRotation = rotation;
            return;
        }

        Vector2 input = look.ReadValue<Vector2>();
        if (input == Vector2.zero)
            return;

        float sensitivity = look.activeControl?.device is Pointer
            ? settings.PointerSensitivity
            : settings.StickDegreesPerSecond * Time.unscaledDeltaTime;

        yaw = Mathf.Repeat(yaw + input.x * sensitivity, 360f);
        pitch = Mathf.Clamp(pitch - input.y * sensitivity, -settings.PitchLimit, settings.PitchLimit);
        transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }
}
