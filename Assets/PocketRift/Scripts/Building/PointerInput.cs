using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Общий ввод: луч правого контроллера или мышь (тест на ПК без очков).
public static class PointerInput
{
    public static OVRInput.Controller Hand = OVRInput.Controller.RTouch;

    // нет контроллера - значит тест на ПК мышью
    public static bool UsingMouse()
    {
        return !OVRInput.IsControllerConnected(Hand);
    }

    public static Ray GetRay(Transform rayOrigin, Camera cam)
    {
        if (!UsingMouse() && rayOrigin != null)
        {
            return new Ray(rayOrigin.position, rayOrigin.forward);
        }

        Vector2 mouse = Vector2.zero;
        if (Mouse.current != null)
        {
            mouse = Mouse.current.position.ReadValue();
        }
        return cam.ScreenPointToRay(mouse);
    }

    // курок или левая кнопка мыши
    public static bool SelectDown()
    {
        if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, Hand))
        {
            return true;
        }
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
    }

    // грип или Esc
    public static bool CancelDown()
    {
        if (OVRInput.GetDown(OVRInput.Button.PrimaryHandTrigger, Hand))
        {
            return true;
        }
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
    }

    // вибрация контроллера
    public static IEnumerator Vibrate(OVRInput.Controller controller, float strength, float time)
    {
        OVRInput.SetControllerVibration(0.5f, strength, controller);
        yield return new WaitForSeconds(time);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
