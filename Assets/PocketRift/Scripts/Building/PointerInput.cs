using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Shared pointer input: right Quest controller ray, or the mouse in the Editor (desktop test mode).
///  Select = trigger / LMB,  Cancel = grip / Esc.
/// </summary>
public static class PointerInput
{
    public static OVRInput.Controller Hand = OVRInput.Controller.RTouch;

    public static bool UsingMouse => !OVRInput.IsControllerConnected(Hand);

    public static Ray GetRay(Transform rayOrigin, Camera cam)
    {
        if (!UsingMouse && rayOrigin != null)
            return new Ray(rayOrigin.position, rayOrigin.forward);
        if (cam == null) cam = Camera.main;
        return cam.ScreenPointToRay(MousePosition());
    }

    public static bool SelectDown =>
        OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, Hand) || MouseLeftDown();

    public static bool CancelDown =>
        OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, Hand) || EscapeDown();

    public static IEnumerator Buzz(float amplitude = 0.5f, float seconds = 0.08f)
    {
        OVRInput.SetControllerVibration(0.5f, amplitude, Hand);
        yield return new WaitForSeconds(seconds);
        OVRInput.SetControllerVibration(0f, 0f, Hand);
    }

    static Vector3 MousePosition()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? (Vector3)Mouse.current.position.ReadValue() : Vector3.zero;
#else
        return Input.mousePosition;
#endif
    }

    static bool MouseLeftDown()
    {
#if !UNITY_EDITOR
        return false;
#elif ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }

    static bool EscapeDown()
    {
#if !UNITY_EDITOR
        return false;
#elif ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }
}
