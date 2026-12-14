using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;

// Тест MR-сцены на ПК без очков.
// В редакторе без очков или при запуске Windows-сборки с -desktop.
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

    public static bool IsActive { get; private set; }

    public static bool ShouldUseDesktop()
    {
        if (Application.isEditor)
        {
            // Загрузчик XR может быть готов раньше, чем гарнитура получит первый кадр.
            return !XRSettings.isDeviceActive && XRGeneralSettings.Instance?.Manager?.activeLoader == null;
        }

        return !XRSettings.isDeviceActive && Application.platform == RuntimePlatform.WindowsPlayer &&
            System.Array.Exists(System.Environment.GetCommandLineArgs(), arg => arg == "-desktop");
    }

    MRUK roomSource;
    float yaw;
    float pitch = 25f;

    IEnumerator Start()
    {
        // ждём кадр, чтобы XR успел запуститься
        yield return null;

        if (!ShouldUseDesktop())
        {
            // очки подключены - режим теста не нужен
            enabled = false;
            yield break;
        }

        IsActive = true;
        eyeCamera.clearFlags = CameraClearFlags.SolidColor;
        eyeCamera.backgroundColor = background;

        // модели контроллеров без очков стоят прямо в камере - прячем
        foreach (OVRControllerHelper controller in rig.GetComponentsInChildren<OVRControllerHelper>(true))
        {
            controller.gameObject.SetActive(false);
        }

        rig.position = new Vector3(0f, eyeHeight, 0f);
        rig.rotation = Quaternion.Euler(pitch, yaw, 0f);

        roomSource = MRUK.Instance;
        if (roomSource != null)
        {
            roomSource.RegisterSceneLoadedCallback(OnRoomLoaded);
        }

    }

    void OnDisable()
    {
        if (roomSource != null)
        {
            roomSource.SceneLoadedEvent.RemoveListener(OnRoomLoaded);
            roomSource = null;
        }
        IsActive = false;
    }

    // комната загрузилась - показываем её и встаём в центр
    void OnRoomLoaded()
    {
        MRUKRoom room = MRRoomSource.GetLoadedRoom();
        if (room == null)
        {
            return;
        }

        roomVisual.CreateMesh(room);

        if (room.FloorAnchors.Count > 0)
        {
            Vector3 center = room.FloorAnchors[0].transform.position;
            rig.position = new Vector3(center.x, center.y + eyeHeight, center.z);
        }
    }

    void Update()
    {
        if (!IsActive || Keyboard.current == null || Mouse.current == null)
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
        if (!IsActive)
        {
            return;
        }

        GUI.Label(new Rect(12, 10, 900, 22),
            "ТЕСТ БЕЗ ОЧКОВ:  ПКМ + мышь - осмотр   WASD - ходьба   Q/E - вниз/вверх   Shift - быстрее   " +
            "ЛКМ - доска / карта / постройка / меню башни   Esc - отмена   R - переставить доску");
    }
}
