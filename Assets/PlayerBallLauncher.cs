using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;
using Keyboard = UnityEngine.InputSystem.Keyboard;
using Mouse = UnityEngine.InputSystem.Mouse;

[DisallowMultipleComponent]
[RequireComponent(typeof(RabbitField))]
public sealed class PlayerBallLauncher : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;
    private const float ControlReferenceSize = 480f;

    private sealed class Ball
    {
        public GameObject Object;
        public Vector3 Direction;
        public float Speed;
        public float RemainingTime;
    }

    private readonly List<Ball> balls = new();
    private RabbitField rabbitField;
    private GameObject ballPrefab;
    private GameObject screenControls;
    private GameObject gameOverBanner;
    private Canvas timerCanvas;
    private RectTransform timerPanel;
    private Text timerLabel;
    private long displayedSeconds = -1;
    private RectTransform fireButton;
    private HoldFireButton holdFireButton;
    private bool questButtonHeld;
    private bool questFireReady;
    private bool desktopCursorCaptured;
    private bool desktopControlsActive;
    private bool fireRequested;
    private double lastFireTime = double.NegativeInfinity;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern int MobileBrowser_UsesTouch();
#endif

    private static bool UsesDesktopMouse
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return MobileBrowser_UsesTouch() == 0;
#else
            return !Application.isMobilePlatform;
#endif
        }
    }

    private void Awake()
    {
        rabbitField = GetComponent<RabbitField>();
        ballPrefab = Resources.Load<GameObject>("PlayerBall");
    }

    private void Start()
    {
        
        if (Application.isEditor || Application.isMobilePlatform ||
            Application.platform == RuntimePlatform.WebGLPlayer)
        {
            CreateScreenControls();
            screenControls.SetActive(rabbitField.HasStarted);
        }
    }

    private void LateUpdate()
    {
        if (!rabbitField.HasStarted)
            return;

        UpdateTimer();
        if (rabbitField.IsGameOver)
        {
            ReleaseDesktopCursor();
            if (gameOverBanner == null)
                ShowGameOver();
            return;
        }

        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool pressed = rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out bool held) && held;
        questFireReady |= !pressed;
        pressed &= questFireReady;
        fireRequested |= pressed && !questButtonHeld;
        questButtonHeld = pressed;

        bool desktopControls = UsesDesktopMouse && !XRSettings.isDeviceActive && !rightHand.isValid;
        bool mouseHeld = ReadDesktopFire(desktopControls);
        if (screenControls != null)
        {
            screenControls.SetActive(!desktopControls && !XRSettings.isDeviceActive && !rightHand.isValid);
            Rect safeArea = Screen.safeArea;
            if (safeArea.width <= 0f || safeArea.height <= 0f)
                safeArea = new Rect(0f, 0f, Screen.width, Screen.height);
            float screenScale = Mathf.Max(0.01f, Mathf.Min(Screen.width, Screen.height) / ControlReferenceSize);
            fireButton.anchoredPosition = new Vector2(
                (safeArea.center.x - Screen.width * 0.5f) / screenScale,
                20f + safeArea.yMin / screenScale);
        }

        if (balls.Count > 0)
        {
            Physics.SyncTransforms();
            for (int i = balls.Count - 1; i >= 0; i--)
            {
                AdvanceBall(i);
                if (rabbitField.IsGameOver)
                {
                    ShowGameOver();
                    return;
                }
            }
        }

        double now = Time.timeAsDouble;
        bool fireHeld = mouseHeld || questButtonHeld || (holdFireButton != null && holdFireButton.IsHeld);
        int tier = Mathf.Min(rabbitField.RabbitCount / Mathf.Max(1, settings.RabbitsPerFirepowerTier),
            settings.MaxFirepowerTier);
        float fireInterval = settings.FireInterval / (1f + tier * settings.FireRateBonusPerTier);
        if (fireRequested || (fireHeld && now - lastFireTime >= fireInterval))
        {
            fireRequested = false;
            LaunchVolley(tier);
            lastFireTime = now;
        }
    }

    private bool ReadDesktopFire(bool desktopControls)
    {
        var mouse = Mouse.current;
        if (!desktopControls || !Application.isFocused || mouse == null)
        {
            ReleaseDesktopCursor();
            return false;
        }

        bool rightPressed = mouse.rightButton.wasPressedThisFrame;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            ReleaseDesktopCursor();
            desktopControlsActive = true;
            return false;
        }

        if (!desktopControlsActive ||
            (Cursor.lockState != CursorLockMode.Locked && (rightPressed || mouse.leftButton.wasPressedThisFrame)))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            desktopCursorCaptured = true;
        }

        desktopControlsActive = true;
        fireRequested |= rightPressed;
        return desktopCursorCaptured && mouse.rightButton.isPressed;
    }

    private void ReleaseDesktopCursor()
    {
        desktopControlsActive = false;
        if (!desktopCursorCaptured)
            return;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        desktopCursorCaptured = false;
    }

    private void ShowGameOver()
    {
        UpdateTimer();
        if (screenControls != null)
            screenControls.SetActive(false);
        for (int i = balls.Count - 1; i >= 0; i--)
            RemoveBall(i);

        gameOverBanner = CreateDisplayCanvas("Game Over", 10).gameObject;

        var panel = new GameObject("Loss Message", typeof(RectTransform), typeof(Image));
        var panelRect = (RectTransform)panel.transform;
        panelRect.SetParent(gameOverBanner.transform, false);
        panelRect.sizeDelta = new Vector2(340f, 164f);
        panel.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.12f, 0.95f);

        Text label = CreateDisplayLabel(panelRect, 27);
        bool noRabbits = rabbitField.GameOverReason == RabbitField.EndReason.NoRabbits;
        string reason = noRabbits ? "(精神崩壊)" : "ウサギに圧死した";
        label.text = $"GAME OVER\n{reason}\n耐えた時間は {timerLabel.text}";
    }

    private Canvas CreateDisplayCanvas(string canvasName, int sortingOrder)
    {
        var root = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas));
        Canvas canvas = root.GetComponent<Canvas>();
        if (!Application.isEditor && XRSettings.isDeviceActive)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            var frame = (RectTransform)root.transform;
            frame.SetParent(transform, false);
            frame.localPosition = Vector3.forward * 1.25f;
            frame.localScale = Vector3.one * 0.0025f;
            frame.sizeDelta = new Vector2(400f, 400f);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Vector2.one * ControlReferenceSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        return canvas;
    }

    private void UpdateTimer()
    {
        if (timerCanvas == null)
        {
            timerCanvas = CreateDisplayCanvas("Survival Timer", 9);
            var panel = new GameObject("Time", typeof(RectTransform), typeof(Image));
            timerPanel = (RectTransform)panel.transform;
            timerPanel.SetParent(timerCanvas.transform, false);
            timerPanel.anchorMin = timerPanel.anchorMax = new Vector2(0.5f, 1f);
            timerPanel.pivot = new Vector2(0.5f, 1f);
            timerPanel.sizeDelta = new Vector2(114f, 42f);
            panel.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.12f, 0.85f);
            timerLabel = CreateDisplayLabel(timerPanel, 24);
            displayedSeconds = -1;
        }

        float topInset = 0f;
        if (timerCanvas.renderMode == RenderMode.ScreenSpaceOverlay && Screen.safeArea.height > 0f)
            topInset = (Screen.height - Screen.safeArea.yMax) / Mathf.Max(0.01f, timerCanvas.scaleFactor);
        timerPanel.anchoredPosition = new Vector2(0f, -14f - topInset);

        long seconds = (long)rabbitField.SurvivalTime;
        if (seconds != displayedSeconds)
        {
            displayedSeconds = seconds;
            timerLabel.text = $"{seconds / 60:00}:{seconds % 60:00}";
        }
    }

    private static Text CreateDisplayLabel(RectTransform parent, int fontSize)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        label.rectTransform.SetParent(parent, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.Load<Font>("GameOverJapanese");
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    private void LaunchVolley(int tier)
    {
        float speed = settings.BallSpeed * (1f + tier * settings.BallSpeedBonusPerTier);
        Vector3 forward = transform.forward;
        LaunchBall(forward, speed);

        int extraBalls = tier * settings.ExtraBallsPerTier;
        float spread = Mathf.Min(85f, tier * settings.SpreadAnglePerTier) * Mathf.Deg2Rad;
        float minimumForwardWeight = Mathf.Cos(spread);
        for (int i = 0; i < extraBalls; i++)
        {
            // Sampling the forward component uniformly covers the whole cone, not just its rim.
            float angle = UnityEngine.Random.Range(0f, 2f * Mathf.PI);
            float forwardWeight = UnityEngine.Random.Range(minimumForwardWeight, 1f);
            float spreadWeight = Mathf.Sqrt(Mathf.Max(0f, 1f - forwardWeight * forwardWeight));
            Vector3 radial = transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle);
            LaunchBall(forward * forwardWeight + radial * spreadWeight, speed);
        }
    }

    private void LaunchBall(Vector3 direction, float speed)
    {
        float diameter = 2f * settings.BallRadius;
        Vector3 origin = transform.position + direction * diameter;
        GameObject ball = Instantiate(ballPrefab, origin, Quaternion.identity);
        ball.transform.localScale = Vector3.one * diameter;
        if (settings.BallVisualPrefab != null)
        {
            ball.GetComponent<MeshRenderer>().enabled = false;
            GameObject visual = Instantiate(settings.BallVisualPrefab, ball.transform, false);
            PrimitiveVisual.RemoveColliders(visual);
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        balls.Add(new Ball { Object = ball, Direction = direction, Speed = speed, RemainingTime = settings.BallLifetime });
    }

    private void AdvanceBall(int index)
    {
        Ball ball = balls[index];
        Vector3 origin = ball.Object.transform.position;
        float stepTime = Mathf.Min(Time.deltaTime, ball.RemainingTime);
        float distance = ball.Speed * stepTime;
        Collider target = FindRabbit(origin, ball.Direction, distance);
        if (target != null)
        {
            rabbitField.RemoveRabbit(target);
            RemoveBall(index);
            return;
        }

        ball.RemainingTime -= stepTime;
        if (ball.RemainingTime <= 0f)
            RemoveBall(index);
        else
            ball.Object.transform.position = origin + ball.Direction * distance;
    }

    private Collider FindRabbit(Vector3 origin, Vector3 direction, float distance)
    {
        foreach (Collider overlap in Physics.OverlapSphere(
                     origin, settings.BallRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            if (rabbitField.IsBallTarget(overlap))
                return overlap;
        }

        Collider nearestRabbit = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (RaycastHit hit in Physics.SphereCastAll(
                     origin, settings.BallRadius, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            if (hit.distance < nearestDistance && rabbitField.IsBallTarget(hit.collider))
            {
                nearestDistance = hit.distance;
                nearestRabbit = hit.collider;
            }
        }

        return nearestRabbit;
    }

    private void RemoveBall(int index)
    {
        Destroy(balls[index].Object);
        balls.RemoveAt(index);
    }

    private void CreateScreenControls()
    {
        // A screen-space overlay canvas must stay at the scene root.
        screenControls = new GameObject("On-screen Fire Controls", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        screenControls.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = screenControls.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = Vector2.one * ControlReferenceSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        if (EventSystem.current == null)
        {
            GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem),
                typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(transform, false);
        }

        GameObject buttonObject = new GameObject("Fire", typeof(RectTransform), typeof(Image), typeof(HoldFireButton));
        buttonObject.transform.SetParent(screenControls.transform, false);
        fireButton = buttonObject.GetComponent<RectTransform>();
        fireButton.anchorMin = fireButton.anchorMax = new Vector2(0.5f, 0f);
        fireButton.pivot = new Vector2(0.5f, 0f);
        fireButton.sizeDelta = new Vector2(160f, 72f);
        Image background = buttonObject.GetComponent<Image>();
        background.color = new Color(0.1f, 0.2f, 0.35f, 0.95f);
        holdFireButton = buttonObject.GetComponent<HoldFireButton>();
        holdFireButton.targetGraphic = background;
        holdFireButton.Pressed += RequestFire;
        holdFireButton.onClick.AddListener(RequestFire);

        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
        labelObject.transform.SetParent(fireButton, false);
        Text label = labelObject.GetComponent<Text>();
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.text = "FIRE";
        label.fontSize = 30;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
    }

    private void RequestFire() => fireRequested = true;

    private void OnDisable()
    {
        ReleaseDesktopCursor();
        if (screenControls != null)
            screenControls.SetActive(false);

        fireRequested = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            return;

        ReleaseDesktopCursor();
        if (holdFireButton != null)
            holdFireButton.CancelHold();
        fireRequested = false;
    }

    private void OnDestroy()
    {
        if (screenControls != null)
            Destroy(screenControls);
        if (gameOverBanner != null)
            Destroy(gameOverBanner);
        if (timerCanvas != null)
            Destroy(timerCanvas.gameObject);

        foreach (Ball ball in balls)
            Destroy(ball.Object);
    }
}
