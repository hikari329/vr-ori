using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR;

[DisallowMultipleComponent]
[RequireComponent(typeof(RabbitField))]
public sealed class OpeningStory : MonoBehaviour
{
    private static readonly string[] Lines =
    {
        "あなたは、檻の中に閉じ込められている。",
        "孤独に心を蝕まれたあなたは、大好きなウサギを思い浮かべた。",
        "すると、目の前に想像のウサギが現れた。",
        "「カワイイ。もっとウサギに囲まれたい」\nそう思うと、ウサギは跳ねるたびに倍に増えた。",
        "最初は幸せだった。けれど、ウサギが増えるにつれ、あなたは押しつぶされそうになった。",
        "そこであなたは、想像のウサギを間引くという苦渋の決断をした。",
        "頭の中で放ったファイヤーボールに当たり、ウサギは消えた。",
        "悲しい。"
    };

    private GameObject overlay;
    private RabbitField rabbitField;
    private Text dialogue;
    private Text advanceLabel;
    private int page;
    private int lastAdvanceFrame = -1;
    private bool questMode;
    private bool questButtonHeld;

    private void Start()
    {
        rabbitField = GetComponent<RabbitField>();
        questMode = !Application.isEditor && XRSettings.isDeviceActive;
        Font font = Resources.Load<Font>("GameOverJapanese");

        overlay = new GameObject("Opening Story", typeof(RectTransform), typeof(Canvas));
        Canvas canvas = overlay.GetComponent<Canvas>();
        var root = (RectTransform)overlay.transform;
        if (questMode)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            root.SetParent(transform, false);
            root.localPosition = Vector3.forward * 1.5f;
            root.localScale = Vector3.one * 0.0025f;
            root.sizeDelta = new Vector2(520f, 520f);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Vector2.one * 520f;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            overlay.AddComponent<GraphicRaycaster>();

            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
            }
        }

        var bubble = new Color(0.99f, 0.95f, 0.88f);
        var ink = new Color(0.16f, 0.12f, 0.20f);
        RectTransform frame = CreateRect(root, "Dialogue", new Vector2(420f, 230f), Vector2.zero);
        RectTransform tail = CreateRect(frame, "Tail", new Vector2(25f, 25f), new Vector2(-148f, -114f));
        tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
        tail.gameObject.AddComponent<Image>().color = bubble;
        var panel = CreateRect(frame, "Bubble", frame.sizeDelta, Vector2.zero).gameObject.AddComponent<Image>();
        panel.color = bubble;

        dialogue = CreateLabel(frame, font, new Vector2(364f, 146f), new Vector2(0f, 40f), 22, ink);
        var control = CreateRect(frame, "Continue", new Vector2(190f, 72f), new Vector2(0f, -70f));
        Image background = control.gameObject.AddComponent<Image>();
        advanceLabel = CreateLabel(control, font, control.sizeDelta, Vector2.zero, 21, Color.white);
        background.color = new Color(0.35f, 0.22f, 0.45f);
        if (!questMode)
        {
            Button button = control.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(Advance);
            button.Select();
        }

        ShowPage();
    }

    private void Update()
    {
        if (!questMode || rabbitField.HasStarted)
            return;

        var controller = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool pressed = controller.TryGetFeatureValue(CommonUsages.primaryButton, out bool held) && held;
        if (pressed && !questButtonHeld)
            Advance();
        questButtonHeld = pressed;
    }

    private void Advance()
    {
        if (lastAdvanceFrame == Time.frameCount || rabbitField.HasStarted)
            return;

        lastAdvanceFrame = Time.frameCount;
        page++;
        if (page == Lines.Length)
        {
            overlay.SetActive(false);
            rabbitField.StartGame();
            return;
        }

        ShowPage();
    }

    private void ShowPage()
    {
        if (page == 2)
            rabbitField.RevealFirstRabbit();

        dialogue.text = Lines[page];
        string action = page == Lines.Length - 1 ? "ゲーム開始" : "次へ";
        advanceLabel.text = questMode ? "A： " + action : action;
    }

    private static RectTransform CreateRect(Transform parent, string objectName, Vector2 size, Vector2 position)
    {
        var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static Text CreateLabel(Transform parent, Font font, Vector2 size, Vector2 position,
        int fontSize, Color color)
    {
        var label = CreateRect(parent, "Text", size, position).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }

    private void OnDestroy()
    {
        if (overlay != null)
            Destroy(overlay);
    }
}
