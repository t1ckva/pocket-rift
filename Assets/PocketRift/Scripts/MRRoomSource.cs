using Meta.XR.MRUtilityKit;
using UnityEngine;

// Откуда брать комнату. Срабатывает раньше MRUK (он грузит комнату в своём Awake).
// В очках - только отсканированная комната, на ПК без очков - тестовая.
[DefaultExecutionOrder(-10000)]
public class MRRoomSource : MonoBehaviour
{
    void Awake()
    {
        MRUK mruk = GetComponent<MRUK>();

        mruk.SceneSettings.DataSource = DesktopTestMode.ShouldUseDesktop()
            ? MRUK.SceneDataSource.Prefab
            : MRUK.SceneDataSource.Device;

        Debug.Log("Комната: " + mruk.SceneSettings.DataSource);
    }
}
