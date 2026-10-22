using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Chooses where MR Utility Kit gets the room from, BEFORE it loads (MRUK loads in its Awake):
///  - on the headset (APK) or over Quest Link: only the real scanned room (Space Setup).
///    If there is no scan, the headset offers Space Setup; the fake test room is never used here.
///  - in the Editor without a headset: a sample room (desktop test mode).
/// Put on the MRUK object.
/// </summary>
[DefaultExecutionOrder(-10000)]
public class MRRoomSource : MonoBehaviour
{
    void Awake()
    {
        var mruk = GetComponent<MRUK>();
        if (mruk == null) mruk = FindFirstObjectByType<MRUK>(FindObjectsInactive.Include);
        if (mruk == null) return;

        bool headset = XRSettings.isDeviceActive || !Application.isEditor;
        mruk.SceneSettings.DataSource = headset ? MRUK.SceneDataSource.Device : MRUK.SceneDataSource.Prefab;
        Debug.Log($"[PocketRift] room source: {mruk.SceneSettings.DataSource} (headset: {headset})");
    }
}
