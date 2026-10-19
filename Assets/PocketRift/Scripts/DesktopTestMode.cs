using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Test the MR scene in the Editor WITHOUT a headset.
/// Turns on automatically when no XR device is running (no headset, no Meta XR Simulator):
///  - MRUK loads a sample room (prefab fallback), shown as grey geometry (EffectMesh);
///  - the camera becomes a fly camera: hold RMB to look, WASD to move, Q/E down/up, Shift faster;
///  - LMB places the board (MRBoardPlacer mouse fallback), R picks it up again.
/// With a headset / Quest Link / XR Simulator it disables itself.
/// </summary>
public class DesktopTestMode : MonoBehaviour
{
    public Transform rig;              // OVRCameraRig
    public Camera eyeCamera;           // CenterEyeAnchor camera
    public EffectMesh roomVisual;      // grey room geometry (desktop only)
    public MRBoardPlacer placer;
    public Color background = new Color(0.55f, 0.6f, 0.68f);
    public float eyeHeight = 1.6f;
    public float moveSpeed = 1.5f;
    public float lookSensitivity = 0.15f;

    public static bool Active { get; private set; }

    float yaw, pitch;

    IEnumerator Start()
    {
        yield return null;   // give XR a frame to start
        Active = !XRSettings.isDeviceActive;
        if (!Active)
        {
            enabled = false;
            yield break;
        }

        Debug.Log("[PocketRift] Desktop test mode: no headset detected");
        eyeCamera.clearFlags = CameraClearFlags.SolidColor;
        eyeCamera.backgroundColor = background;

        // controller models sit inside the camera without tracking - hide them
        foreach (var helper in rig.GetComponentsInChildren<OVRControllerHelper>(true))
            helper.gameObject.SetActive(false);

        var mruk = MRUK.Instance;
        if (mruk != null)
            mruk.RegisterSceneLoadedCallback(OnRoomLoaded);
        pitch = 25f;    // look slightly down, towards tables
        rig.SetPositionAndRotation(new Vector3(0f, eyeHeight, 0f), Quaternion.Euler(pitch, yaw, 0f));
    }

    void OnRoomLoaded()
    {
        var room = MRUK.Instance.GetCurrentRoom();
        if (roomVisual != null && room != null) roomVisual.CreateMesh(room);
        if (room != null && room.FloorAnchor != null)
        {
            var c = room.FloorAnchor.transform.position;
            rig.position = new Vector3(c.x, c.y + eyeHeight, c.z);
        }
    }

    void Update()
    {
        if (!Active) return;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (mouse.rightButton.isPressed)
        {
            Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
            rig.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed) move += Vector3.forward;
        if (kb.sKey.isPressed) move += Vector3.back;
        if (kb.aKey.isPressed) move += Vector3.left;
        if (kb.dKey.isPressed) move += Vector3.right;
        if (kb.eKey.isPressed) move += Vector3.up;
        if (kb.qKey.isPressed) move += Vector3.down;
        float speed = moveSpeed * (kb.leftShiftKey.isPressed ? 3f : 1f);
        Vector3 flat = Quaternion.Euler(0f, yaw, 0f) * new Vector3(move.x, 0f, move.z);
        rig.position += (flat + Vector3.up * move.y) * speed * Time.deltaTime;

        if (kb.rKey.wasPressedThisFrame && placer != null && !placer.IsPlacing)
            placer.BeginPlacement();
#endif
    }

    void OnGUI()
    {
        if (!Active) return;
        GUI.Label(new Rect(12, 10, 900, 22),
            "DESKTOP TEST (no headset):  RMB + mouse = look   WASD = move   Q/E = down/up   Shift = fast   " +
            "LMB = place board / take card / build / tower menu   Esc = cancel   R = re-place board");
    }
}
