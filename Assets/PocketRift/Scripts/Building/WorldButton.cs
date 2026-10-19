using System;
using TMPro;
using UnityEngine;

/// <summary>Simple 3D button for controller rays (needs a collider).</summary>
public class WorldButton : MonoBehaviour
{
    public Action onClick;
    public Renderer background;
    public TextMeshPro label;
    public Color normalColor = new(0.2f, 0.22f, 0.28f);
    public Color hoverColor = new(0.32f, 0.36f, 0.46f);
    public Color disabledColor = new(0.15f, 0.15f, 0.15f);
    public bool interactable = true;

    bool hover;

    public void SetHover(bool value)
    {
        hover = value;
        Refresh();
    }

    public void SetInteractable(bool value)
    {
        interactable = value;
        Refresh();
    }

    public void Refresh()
    {
        if (background == null) return;
        var c = !interactable ? disabledColor : hover ? hoverColor : normalColor;
        background.material.SetColor("_BaseColor", c);
        if (label != null) label.alpha = interactable ? 1f : 0.45f;
    }
}
