using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Общий ввод: луч правого контроллера или мышь (тест на ПК без очков).
public static class PointerInput
{
    public static OVRInput.Controller Hand = OVRInput.Controller.RTouch;
    static int selectFrame = -1;

    public static bool UsingMouse()
    {
        return DesktopTestMode.IsActive;
    }

    public static bool IsTracked(OVRInput.Controller hand)
    {
        return OVRInput.IsControllerConnected(hand) &&
            OVRInput.GetControllerPositionTracked(hand) &&
            OVRInput.GetControllerOrientationTracked(hand);
    }

    public static bool TryGetRay(Transform rayOrigin, Camera cam, out Ray ray)
    {
        if (UsingMouse() && Mouse.current != null && cam != null)
        {
            ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            return true;
        }
        if (!UsingMouse() && rayOrigin != null && IsTracked(Hand))
        {
            ray = new Ray(rayOrigin.position, rayOrigin.forward);
            return true;
        }
        ray = default;
        return false;
    }

    // Одно нажатие не может одновременно поставить доску и нажать кнопку игры.
    public static bool SelectDown()
    {
        if (selectFrame == Time.frameCount)
        {
            return false;
        }
        bool pressed;
        if (UsingMouse())
        {
            pressed = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        }
        else
        {
            pressed = IsTracked(Hand) && OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, Hand);
        }
        if (pressed) selectFrame = Time.frameCount;
        return pressed;
    }

    // грип или Esc
    public static bool CancelDown()
    {
        if (UsingMouse())
        {
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        }
        return IsTracked(Hand) && OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, Hand);
    }

    // вибрация контроллера
    public static IEnumerator Vibrate(OVRInput.Controller controller, float strength, float time)
    {
        OVRInput.SetControllerVibration(0.5f, strength, controller);
        yield return new WaitForSeconds(time);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
