using TMPro;
using UnityEngine;

// Кнопка в мире, нажимается лучом контроллера (нужен коллайдер).
public class WorldButton : MonoBehaviour
{
    public System.Action onClick;
    public Renderer background;
    public TextMeshPro label;
    public Color normalColor = new Color(0.2f, 0.22f, 0.28f);
    public Color hoverColor = new Color(0.32f, 0.36f, 0.46f);
    public Color disabledColor = new Color(0.15f, 0.15f, 0.15f);
    public bool interactable = true;

    bool hover;

    public void SetHover(bool value)
    {
        hover = value;
        UpdateColor();
    }

    public void SetInteractable(bool value)
    {
        interactable = value;
        UpdateColor();
    }

    public void UpdateColor()
    {
        Color color = normalColor;
        if (hover)
        {
            color = hoverColor;
        }
        if (!interactable)
        {
            color = disabledColor;
        }
        background.sharedMaterial.SetColor("_BaseColor", color);

        // неактивная кнопка - текст бледнее
        if (interactable)
        {
            label.alpha = 1f;
        }
        else
        {
            label.alpha = 0.45f;
        }
    }
}
