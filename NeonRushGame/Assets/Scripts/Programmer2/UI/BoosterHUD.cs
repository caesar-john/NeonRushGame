using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[AddComponentMenu("Neon Rush/UI/Booster HUD")]
public class BoosterHUD : MonoBehaviour
{
    private sealed class SlotView
    {
        public GameObject root;
        public RectTransform rect;
        public Image fillBar;
        public TMP_Text label;
        public TMP_Text timer;
    }

    private static readonly BoosterType[] Order =
    {
        BoosterType.Speed,
        BoosterType.Phase,
        BoosterType.Magnet
    };

    private readonly Dictionary<BoosterType, SlotView> slots = new Dictionary<BoosterType, SlotView>();
    private RectTransform container;
    private TMP_FontAsset fontAsset;

    public static BoosterHUD Install(Transform hudParent)
    {
        if (hudParent == null) return null;

        BoosterHUD existing = hudParent.GetComponentInChildren<BoosterHUD>(true);
        if (existing != null) return existing;

        GameObject go = new GameObject("__BoosterHUD", typeof(RectTransform));
        go.transform.SetParent(hudParent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -172f);
        rect.sizeDelta = new Vector2(270f, 220f);

        BoosterHUD hud = go.AddComponent<BoosterHUD>();
        hud.container = rect;
        hud.BuildSlots(hudParent);
        return hud;
    }

    private void Awake()
    {
        if (container == null) container = transform as RectTransform;
        if (slots.Count == 0 && transform.parent != null)
            BuildSlots(transform.parent);
    }

    private void Update()
    {
        PlayerBoosterController controller = PlayerBoosterController.ActiveInstance;
        int visibleIndex = 0;

        for (int i = 0; i < Order.Length; i++)
        {
            BoosterType type = Order[i];
            if (!slots.TryGetValue(type, out SlotView slot) || slot.root == null) continue;

            float remaining = controller != null ? controller.GetRemainingTime(type) : 0f;
            bool active = remaining > 0f;

            if (slot.root.activeSelf != active)
                slot.root.SetActive(active);

            if (!active) continue;

            slot.rect.anchoredPosition = new Vector2(0f, -visibleIndex * 66f);
            visibleIndex++;

            float normalized = controller.GetNormalizedRemaining(type);
            if (slot.fillBar != null)
            {
                slot.fillBar.fillAmount = normalized;
            }

            if (slot.timer != null)
            {
                slot.timer.text = remaining.ToString("0.0") + "s";
            }
        }
    }

    private void BuildSlots(Transform hudParent)
    {
        TMP_Text sample = hudParent.GetComponentInChildren<TMP_Text>(true);
        if (sample != null) fontAsset = sample.font;

        for (int i = 0; i < Order.Length; i++)
        {
            BoosterType type = Order[i];
            slots[type] = CreateSlot(type);
        }
    }

    private SlotView CreateSlot(BoosterType type)
    {
        Color accent = BoosterItem.GetColor(type);

        GameObject root = new GameObject("BoosterSlot_" + type, typeof(RectTransform), typeof(Image));
        root.transform.SetParent(container, false);

        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(260f, 56f);

        Image bg = root.GetComponent<Image>();
        bg.sprite = NeonUISprites.ButtonFill;
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.02f, 0.04f, 0.085f, 0.86f);
        bg.raycastTarget = false;

        GameObject borderObj = new GameObject("Border", typeof(RectTransform), typeof(Image));
        borderObj.transform.SetParent(root.transform, false);
        Stretch(borderObj.GetComponent<RectTransform>(), -1.5f);
        Image border = borderObj.GetComponent<Image>();
        border.sprite = NeonUISprites.ButtonOutline;
        border.type = Image.Type.Sliced;
        border.color = new Color(accent.r, accent.g, accent.b, 0.85f);
        border.raycastTarget = false;

        GameObject accentObj = new GameObject("Accent", typeof(RectTransform), typeof(Image));
        accentObj.transform.SetParent(root.transform, false);
        RectTransform accentRect = accentObj.GetComponent<RectTransform>();
        accentRect.anchorMin = new Vector2(0f, 0.5f);
        accentRect.anchorMax = new Vector2(0f, 0.5f);
        accentRect.pivot = new Vector2(0f, 0.5f);
        accentRect.anchoredPosition = new Vector2(10f, 0f);
        accentRect.sizeDelta = new Vector2(6f, 34f);
        Image accentImg = accentObj.GetComponent<Image>();
        accentImg.color = accent;
        accentImg.raycastTarget = false;

        TMP_Text label = CreateText("Label", root.transform, BoosterItem.GetDisplayName(type), 22f,
            TextAlignmentOptions.Left, accent,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -6f), new Vector2(150f, 28f));

        TMP_Text timer = CreateText("Timer", root.transform, "0.0s", 22f,
            TextAlignmentOptions.Right, Color.white,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -6f), new Vector2(80f, 28f));

        GameObject trackObj = new GameObject("BarTrack", typeof(RectTransform), typeof(Image));
        trackObj.transform.SetParent(root.transform, false);
        RectTransform trackRect = trackObj.GetComponent<RectTransform>();
        trackRect.anchorMin = new Vector2(0f, 0f);
        trackRect.anchorMax = new Vector2(1f, 0f);
        trackRect.pivot = new Vector2(0.5f, 0f);
        trackRect.offsetMin = new Vector2(24f, 8f);
        trackRect.offsetMax = new Vector2(-14f, 15f);
        Image trackImg = trackObj.GetComponent<Image>();
        trackImg.color = new Color(1f, 1f, 1f, 0.14f);
        trackImg.raycastTarget = false;

        GameObject fillObj = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
        fillObj.transform.SetParent(trackObj.transform, false);
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        Image fillImg = fillObj.GetComponent<Image>();
        fillImg.color = accent;
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Horizontal;
        fillImg.fillAmount = 1f;
        fillImg.raycastTarget = false;

        root.SetActive(false);

        return new SlotView
        {
            root = root,
            rect = rect,
            fillBar = fillImg,
            label = label,
            timer = timer
        };
    }

    private TMP_Text CreateText(string name, Transform parent, string content, float size,
        TextAlignmentOptions alignment, Color color, Vector2 anchor, Vector2 pivot,
        Vector2 position, Vector2 sizeDelta)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = sizeDelta;

        TextMeshProUGUI text = obj.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        if (fontAsset != null) text.font = fontAsset;
        return text;
    }

    private static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = new Vector2(-padding, -padding);
    }
}
