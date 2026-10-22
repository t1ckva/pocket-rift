using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.XR;

// Откуда брать комнату. Срабатывает раньше MRUK (он грузит комнату в своём Awake).
// В очках - только отсканированная комната, на ПК без очков - тестовая.
[DefaultExecutionOrder(-10000)]
public class MRRoomSource : MonoBehaviour
{
    void Awake()
    {
        MRUK mruk = GetComponent<MRUK>();

        bool headset = XRSettings.isDeviceActive || !Application.isEditor;
        if (headset)
        {
            mruk.SceneSettings.DataSource = MRUK.SceneDataSource.Device;
        }
        else
        {
            mruk.SceneSettings.DataSource = MRUK.SceneDataSource.Prefab;
        }

        Debug.Log("Комната: " + mruk.SceneSettings.DataSource);
    }
}
