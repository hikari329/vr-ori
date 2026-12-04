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
    private bool hasSensorOrigin;
    private int sensorScreenOrientation;
    private Quaternion sensorOrigin;
    private Quaternion viewOrigin;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BrowserOrientation
    {
        public float Alpha;
        public float Beta;
        public float Gamma;
        public float ScreenAngle;
    }

    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void MobileBrowser_Start();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern int MobileBrowser_Read(out BrowserOrientation sample);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void MobileBrowser_Stop();
#elif (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    private AttitudeSensor enabledSensor;
#endif

    private void Awake()
    {
        look = InputSystem.actions.FindAction("Player/Look", throwIfNotFound: true);
        Vector3 angles = transform.localEulerAngles;
        yaw = angles.y;
        pitch = Mathf.DeltaAngle(0f, angles.x);
    }

    private void OnEnable()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        MobileBrowser_Start();
#endif
    }

    private void OnDisable()
    {
        hasSensorOrigin = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        MobileBrowser_Stop();
#elif (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (enabledSensor != null && enabledSensor.added)
            InputSystem.DisableDevice(enabledSensor);
        enabledSensor = null;
#endif
    }

    private void Update()
    {
        var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (headset.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion rotation))
        {
            hasSensorOrigin = false;
            transform.localRotation = rotation;
            return;
        }

        if (TryReadMobileOrientation(out rotation, out int orientation))
        {
            if (!hasSensorOrigin || sensorScreenOrientation != orientation)
            {
                sensorOrigin = rotation;
                viewOrigin = transform.localRotation;
                sensorScreenOrientation = orientation;
                hasSensorOrigin = true;
            }

            transform.localRotation = viewOrigin * Quaternion.Inverse(sensorOrigin) * rotation;
            Vector3 angles = transform.localEulerAngles;
            yaw = angles.y;
            pitch = Mathf.DeltaAngle(0f, angles.x);
            return;
        }

        hasSensorOrigin = false;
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

    private static Quaternion ToUnityRotation(Quaternion rotation) =>
        new Quaternion(-rotation.x, -rotation.y, rotation.z, rotation.w);

    private bool TryReadMobileOrientation(out Quaternion rotation, out int orientation)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (MobileBrowser_Read(out BrowserOrientation sample) != 0)
        {
            // Convert the browser's device angles to a camera pose, then account for screen rotation.
            Quaternion device = Quaternion.AngleAxis(sample.Alpha, Vector3.up) *
                     Quaternion.AngleAxis(sample.Beta, Vector3.right) *
                     Quaternion.AngleAxis(-sample.Gamma, Vector3.forward) *
                     Quaternion.AngleAxis(-90f, Vector3.right) *
                     Quaternion.AngleAxis(-sample.ScreenAngle, Vector3.forward);
            rotation = ToUnityRotation(device);
            orientation = (int)sample.ScreenAngle;
            return true;
        }
#elif (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        AttitudeSensor sensor = AttitudeSensor.current;
        if (sensor != null)
        {
            if (!sensor.enabled)
            {
                InputSystem.EnableDevice(sensor);
                enabledSensor = sensor;
            }

            Quaternion attitude = sensor.attitude.ReadValue();
            if (Quaternion.Dot(attitude, attitude) > 0.5f)
            {
                rotation = Quaternion.AngleAxis(90f, Vector3.right) * ToUnityRotation(attitude);
                orientation = (int)Screen.orientation;
                return true;
            }
        }
#endif
        rotation = Quaternion.identity;
        orientation = 0;
        return false;
    }
}
