using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Стартовая панель в координатах камеры. Наведение использует тот же луч, что и игра.
internal sealed class PocketRiftMenu
{
    const string GuidePreference = "PocketRift.ShowControlGuide";
    static readonly Vector2 FrameSize = new Vector2(1024f, 576f);
    static readonly Rect StartRect = new Rect(-442f, 0f, 340f, 63f);
    static readonly Rect SettingsRect = new Rect(-442f, -79f, 340f, 63f);
    static readonly Color ButtonColor = new Color32(32, 60, 98, 255);
    static readonly Color HoverColor = new Color32(56, 102, 143, 255);
    static readonly Color StartColor = new Color32(132, 84, 23, 255);

    readonly RectTransform root;
    readonly RawImage primary;
    readonly RawImage secondary;
    readonly TextMeshProUGUI title;
    readonly TextMeshProUGUI primaryText;
    readonly TextMeshProUGUI secondaryText;
    readonly TextMeshProUGUI guide;
    bool settings;

    public bool IsOpen => root.gameObject.activeSelf;
    public bool ShowGuide { get; private set; } = PlayerPrefs.GetInt(GuidePreference, 1) != 0;

    public PocketRiftMenu(Transform viewer)
    {
        GameObject menu = new GameObject("PocketRiftMenu", typeof(RectTransform), typeof(Canvas));
        root = (RectTransform)menu.transform;
        root.SetParent(viewer, false);
        root.localPosition = new Vector3(0f, 0f, 0.9f);
        root.localScale = Vector3.one * 0.00145f;
        root.sizeDelta = FrameSize;
        menu.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        RawImage art = CreateImage("MenuArtwork", new Rect(-FrameSize * 0.5f, FrameSize), Color.white);
        art.texture = Resources.Load<Texture2D>("PocketRiftMenuArt");
        if (art.texture == null) art.color = new Color32(12, 24, 45, 255);
        else
        {
            float sourceAspect = (float)art.texture.width / art.texture.height;
            float frameAspect = FrameSize.x / FrameSize.y;
            float width = Mathf.Min(1f, frameAspect / sourceAspect);
            float height = Mathf.Min(1f, sourceAspect / frameAspect);
            art.uvRect = new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
        }

        title = CreateText("MenuTitle", new Rect(-445f, 78f, 440f, 100f), 67f);
        title.color = new Color32(255, 229, 151, 255);
        primary = CreateImage("PrimaryButton", StartRect, StartColor);
        secondary = CreateImage("SecondaryButton", SettingsRect, ButtonColor);
        primaryText = CreateText("PrimaryLabel", StartRect, 32f);
        secondaryText = CreateText("SecondaryLabel", SettingsRect, 32f);
        guide = CreateText("ControlGuide", new Rect(-442f, -167f, 430f, 64f), 21f);
        guide.alignment = TextAlignmentOptions.Left;
        ShowPage(false);
    }

    public void Close() => root.gameObject.SetActive(false);

    public bool Update(Ray ray, bool hasRay, bool pressed)
    {
        if (!settings)
        {
            string inputHint = PointerInput.UsingMouse() ? "Left click to select" : "Aim and press Trigger";
            if (guide.text != inputHint) guide.text = inputHint;
        }

        Vector2 cursor = new Vector2(float.MinValue, float.MinValue);
        Plane plane = new Plane(root.forward, root.position);
        if (hasRay && plane.Raycast(ray, out float distance))
        {
            cursor = root.InverseTransformPoint(ray.GetPoint(distance));
        }

        bool onPrimary = StartRect.Contains(cursor);
        bool onSecondary = SettingsRect.Contains(cursor);
        primary.color = onPrimary ? HoverColor : settings ? ButtonColor : StartColor;
        secondary.color = onSecondary ? HoverColor : ButtonColor;
        if (!pressed) return false;
        if (onSecondary) ShowPage(!settings);
        else if (onPrimary && settings)
        {
            ShowGuide = !ShowGuide;
            PlayerPrefs.SetInt(GuidePreference, ShowGuide ? 1 : 0);
            PlayerPrefs.Save();
            ShowPage(true);
        }
        else if (onPrimary) return true;
        return false;
    }

    void ShowPage(bool showSettings)
    {
        settings = showSettings;
        title.text = settings ? "Settings" : "Pocket Rift";
        primaryText.text = settings ? (ShowGuide ? "Control guide: ON" : "Control guide: OFF") : "Start";
        secondaryText.text = settings ? "Back" : "Settings";
        guide.text = settings ? "Show extra control hints during placement."
            : PointerInput.UsingMouse() ? "Left click to select" : "Aim and press Trigger";
        guide.enabled = settings || ShowGuide;
    }

    RawImage CreateImage(string name, Rect bounds, Color color)
    {
        RawImage image = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
        Position(image.rectTransform, bounds);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    TextMeshProUGUI CreateText(string name, Rect bounds, float size)
    {
        TextMeshProUGUI text = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        Position(text.rectTransform, bounds);
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    void Position(RectTransform element, Rect bounds)
    {
        element.SetParent(root, false);
        element.sizeDelta = bounds.size;
        element.anchoredPosition = bounds.center;
    }
}
