using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

// Тест MR-сцены на ПК без очков.
// Включается сам, если очки не подключены: тестовая комната, камера летает (ПКМ + WASD).
public class DesktopTestMode : MonoBehaviour
{
    public Transform rig;
    public Camera eyeCamera;
    public EffectMesh roomVisual;
    public MRBoardPlacer placer;
    public Color background = new Color(0.55f, 0.6f, 0.68f);
    public float eyeHeight = 1.6f;
    public float moveSpeed = 1.5f;
    public float lookSensitivity = 0.15f;

    bool active;
    float yaw;
    float pitch = 25f;

    IEnumerator Start()
    {
        // ждём кадр, чтобы XR успел запуститься
        yield return null;

        if (XRSettings.isDeviceActive)
        {
            // очки подключены - режим теста не нужен
            enabled = false;
            yield break;
        }

        active = true;
        eyeCamera.clearFlags = CameraClearFlags.SolidColor;
        eyeCamera.backgroundColor = background;

        // модели контроллеров без очков стоят прямо в камере - прячем
        foreach (OVRControllerHelper controller in rig.GetComponentsInChildren<OVRControllerHelper>(true))
        {
            controller.gameObject.SetActive(false);
        }

        if (MRUK.Instance != null)
        {
            MRUK.Instance.RegisterSceneLoadedCallback(OnRoomLoaded);
        }

        rig.position = new Vector3(0f, eyeHeight, 0f);
        rig.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    // комната загрузилась - показываем её и встаём в центр
    void OnRoomLoaded()
    {
        MRUKRoom room = MRUK.Instance.GetCurrentRoom();
        if (room == null)
        {
            return;
        }

        roomVisual.CreateMesh(room);

        if (room.FloorAnchor != null)
        {
            Vector3 center = room.FloorAnchor.transform.position;
            rig.position = new Vector3(center.x, center.y + eyeHeight, center.z);
        }
    }

    void Update()
    {
        if (!active || Keyboard.current == null || Mouse.current == null)
        {
            return;
        }

        Keyboard keys = Keyboard.current;

        // осмотр с зажатой ПКМ
        if (Mouse.current.rightButton.isPressed)
        {
            Vector2 delta = Mouse.current.delta.ReadValue() * lookSensitivity;
            yaw += delta.x;
            pitch -= delta.y;
            pitch = Mathf.Clamp(pitch, -85f, 85f);
            rig.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        // движение
        Vector3 move = Vector3.zero;
        if (keys.wKey.isPressed) move += Vector3.forward;
        if (keys.sKey.isPressed) move += Vector3.back;
        if (keys.aKey.isPressed) move += Vector3.left;
        if (keys.dKey.isPressed) move += Vector3.right;

        float speed = moveSpeed;
        if (keys.leftShiftKey.isPressed)
        {
            speed = moveSpeed * 3f;
        }

        Vector3 flatMove = Quaternion.Euler(0f, yaw, 0f) * move;
        if (keys.eKey.isPressed) flatMove += Vector3.up;
        if (keys.qKey.isPressed) flatMove += Vector3.down;
        rig.position += flatMove * speed * Time.deltaTime;

        // R - переставить доску
        if (keys.rKey.wasPressedThisFrame && !placer.IsPlacing)
        {
            placer.BeginPlacement();
        }
    }

    void OnGUI()
    {
        if (!active)
        {
            return;
        }

        GUI.Label(new Rect(12, 10, 900, 22),
            "ТЕСТ БЕЗ ОЧКОВ:  ПКМ + мышь - осмотр   WASD - ходьба   Q/E - вниз/вверх   Shift - быстрее   " +
            "ЛКМ - доска / карта / постройка / меню башни   Esc - отмена   R - переставить доску");
    }
}
