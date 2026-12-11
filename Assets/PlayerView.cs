using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

[DisallowMultipleComponent]
public sealed class PlayerView : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;

    private InputAction look;
    private InputAction move;
    private RabbitField rabbitField;
    private CagePlayerCollision collision;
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
        move = InputSystem.actions.FindAction("Player/Move", throwIfNotFound: true);
        rabbitField = GetComponent<RabbitField>();
        collision = new CagePlayerCollision(rabbitField, transform.position, settings.ArenaHalfSize);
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
        if (!rabbitField.HasStarted || rabbitField.IsGameOver)
            return;

        Vector2 touchMove = ReadTouchMove(out bool movementTouch);
        UpdateView(movementTouch);

        Vector2 direction = move.ReadValue<Vector2>();
        if (direction == Vector2.zero)
        {
            var leftHand = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            leftHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out direction);
        }
        direction = Vector2.ClampMagnitude(direction + touchMove, 1f);

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.Cross(Vector3.ProjectOnPlane(transform.right, Vector3.up), Vector3.up);
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 movement = (forward * direction.y + right * direction.x) *
            (settings.MoveSpeed * Time.deltaTime);
        transform.position = collision.Move(transform.position, movement, forward, Time.deltaTime);
    }

    private void OnDestroy() => collision?.Destroy();

    private static Vector2 ReadTouchMove(out bool movementTouch)
    {
        movementTouch = false;
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen == null)
            return Vector2.zero;

        foreach (var touch in touchscreen.touches)
        {
            if (!touch.press.isPressed)
                continue;

            Vector2 start = touch.startPosition.ReadValue();
            if (start.x >= Screen.width / 3f)
                continue;

            movementTouch = true;
            float dragRadius = Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height) * 0.12f);
            Vector2 displacement = (touch.position.ReadValue() - start) / dragRadius;
            return displacement.sqrMagnitude < 0.01f ? Vector2.zero : Vector2.ClampMagnitude(displacement, 1f);
        }

        return Vector2.zero;
    }

    private void UpdateView(bool movementTouch)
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
        if (movementTouch && look.activeControl?.device is Touchscreen)
            return;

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
