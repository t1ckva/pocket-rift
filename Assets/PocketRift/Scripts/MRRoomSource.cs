using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.XR;

// Откуда брать комнату. Срабатывает раньше MRUK (он грузит комнату в своём Awake).
// В очках - только отсканированная комната, на ПК без очков - тестовая.
[DefaultExecutionOrder(-10000)]
public class MRRoomSource : MonoBehaviour
{
    MRUK mruk;
    OVRManager linkManager;
    bool loadOverLink;
    bool enablePassthrough;

    public static MRUKRoom GetLoadedRoom()
    {
        MRUK mruk = MRUK.Instance;
        if (mruk == null)
        {
            return null;
        }

        // У тестовой комнаты нет положения гарнитуры.
        if (DesktopTestMode.IsActive)
        {
            return mruk.Rooms.Count > 0 ? mruk.Rooms[0] : null;
        }

        return mruk.IsInitialized ? mruk.GetCurrentRoom() : null;
    }

    void Awake()
    {
        mruk = GetComponent<MRUK>();

        bool desktop = DesktopTestMode.ShouldUseDesktop();
        mruk.SceneSettings.DataSource = desktop
            ? MRUK.SceneDataSource.Prefab
            : MRUK.SceneDataSource.Device;

        // Первый префаб MRUK (Bedroom00) содержит стол, случайный может быть пустым.
        if (desktop && mruk.SceneSettings.RoomIndex < 0)
        {
            mruk.SceneSettings.RoomIndex = 0;
        }

        loadOverLink = Application.isEditor && !desktop;
        if (loadOverLink)
        {
            mruk.SceneSettings.LoadSceneOnStartup = false;
            linkManager = FindAnyObjectByType<OVRManager>();
            if (linkManager != null)
            {
                enablePassthrough = linkManager.isInsightPassthroughEnabled;
                linkManager.isInsightPassthroughEnabled = false;
            }
        }

        Debug.Log("Комната: " + mruk.SceneSettings.DataSource);
    }

    IEnumerator Start()
    {
        if (!loadOverLink) yield break;

        // Запрашиваем реальную комнату после входа Quest в приложение.
        yield return new WaitUntil(() => XRSettings.isDeviceActive && OVRManager.hasVrFocus);

        if (linkManager != null)
        {
            linkManager.isInsightPassthroughEnabled = enablePassthrough;
        }

        var loading = mruk.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound: false);
        yield return new WaitUntil(() => loading.IsCompleted);
        if (loading.IsFaulted)
        {
            Debug.LogException(loading.Exception.GetBaseException(), this);
        }
        else if (!loading.IsCanceled)
        {
            Debug.Log("Загрузка комнаты Quest через Link: " + loading.Result);
        }
    }
}
