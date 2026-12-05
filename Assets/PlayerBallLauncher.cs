using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;

[DisallowMultipleComponent]
[RequireComponent(typeof(FlyingCylinder))]
public sealed class PlayerBallLauncher : MonoBehaviour
{
    [SerializeField] private GameplaySettings settings;
    private const float ControlReferenceSize = 480f;

    private sealed class Ball
    {
        public GameObject Object;
        public Vector3 Direction;
        public float RemainingTime;
    }

    private readonly List<Ball> balls = new();
    private FlyingCylinder flyingCylinder;
    private GameObject screenControls;
    private RectTransform fireButton;
    private HoldFireButton holdFireButton;
    private bool questButtonHeld;
    private bool fireRequested;
    private double nextFireTime;

    private void Awake()
    {
        flyingCylinder = GetComponent<FlyingCylinder>();
    }

    private void Start()
    {
        
        if (Application.isEditor || Application.isMobilePlatform ||
            Application.platform == RuntimePlatform.WebGLPlayer)
            CreateScreenControls();
    }

    private void LateUpdate()
    {
        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool pressed = rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out bool held) && held;
        fireRequested |= pressed && !questButtonHeld;
        questButtonHeld = pressed;

        if (screenControls != null)
        {
            screenControls.SetActive(Application.isEditor || (!XRSettings.isDeviceActive && !rightHand.isValid));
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
                AdvanceBall(i);
        }

        double now = Time.timeAsDouble;
        bool fireHeld = questButtonHeld || (holdFireButton != null && holdFireButton.IsHeld);
        if (fireRequested || (fireHeld && now >= nextFireTime))
        {
            fireRequested = false;
            LaunchBall();
            nextFireTime = now + settings.FireInterval;
        }
    }

    private void LaunchBall()
    {
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Player Ball";
        ball.GetComponent<SphereCollider>().enabled = false;
        PrimitiveVisual.Attach(ball, settings.BallVisualPrefab);
        foreach (Renderer renderer in ball.GetComponentsInChildren<Renderer>(true))
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        ball.transform.localScale = Vector3.one * (2f * settings.BallRadius);
        Vector3 direction = transform.forward;
        ball.transform.position = transform.position + direction * (2f * settings.BallRadius);
        balls.Add(new Ball { Object = ball, Direction = direction, RemainingTime = settings.BallLifetime });
    }

    private void AdvanceBall(int index)
    {
        Ball ball = balls[index];
        Vector3 origin = ball.Object.transform.position;
        float stepTime = Mathf.Min(Time.deltaTime, ball.RemainingTime);
        float distance = settings.BallSpeed * stepTime;
        Collider target = FindCylinder(origin, ball.Direction, distance);
        if (target != null)
        {
            if (!flyingCylinder.Protects(target))
            {
                target.gameObject.SetActive(false);
                Destroy(target.gameObject);
            }

            RemoveBall(index);
            return;
        }

        ball.RemainingTime -= stepTime;
        if (ball.RemainingTime <= 0f)
            RemoveBall(index);
        else
            ball.Object.transform.position = origin + ball.Direction * distance;
    }

    private Collider FindCylinder(Vector3 origin, Vector3 direction, float distance)
    {
        foreach (Collider overlap in Physics.OverlapSphere(
                     origin, settings.BallRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            if (flyingCylinder.IsCylinder(overlap))
                return overlap;
        }

        Collider nearestCylinder = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (RaycastHit hit in Physics.SphereCastAll(
                     origin, settings.BallRadius, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            if (hit.distance < nearestDistance && flyingCylinder.IsCylinder(hit.collider))
            {
                nearestDistance = hit.distance;
                nearestCylinder = hit.collider;
            }
        }

        return nearestCylinder;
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
        if (screenControls != null)
            screenControls.SetActive(false);

        fireRequested = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            return;

        if (holdFireButton != null)
            holdFireButton.CancelHold();
        fireRequested = false;
    }

    private void OnDestroy()
    {
        if (screenControls != null)
            Destroy(screenControls);

        foreach (Ball ball in balls)
            Destroy(ball.Object);
    }
}
