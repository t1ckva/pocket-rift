using UnityEngine;

// Ставит доску на стол или на пол и поворачивает её базой к игроку.
// Висит на корне карты (точка опоры - центр дна доски).
public class MapPlacement : MonoBehaviour
{
    // длина доски вместе со стеной, в клетках
    internal const float MapLengthTiles = 34.24f;
    internal const float MapWidthTiles = 20.24f;

    [Header("Длина доски в метрах")]
    public float tableLength = 1.0f;
    public float floorLength = 3.0f;

    // маркер базы на карте
    public Transform baseMarker;

    public void Place(Vector3 point, bool isFloor, Transform viewer, Vector3? surfaceNormal = null)
    {
        float length = tableLength;
        if (isFloor)
        {
            length = floorLength;
        }

        transform.localScale = Vector3.one * (length / MapLengthTiles);
        transform.position = point;
        FaceViewer(viewer, surfaceNormal ?? Vector3.up);
    }

    // поворот доски так, чтобы база смотрела на игрока
    void FaceViewer(Transform viewer, Vector3 up)
    {
        if (viewer == null || baseMarker == null)
        {
            return;
        }

        Vector3 toBase = transform.InverseTransformPoint(baseMarker.position);
        toBase.y = 0f;

        Vector3 toViewer = Vector3.ProjectOnPlane(viewer.position - transform.position, up);

        if (toViewer.sqrMagnitude < 0.000001f)
        {
            toViewer = Vector3.ProjectOnPlane(transform.forward, up);
        }
        if (toBase.sqrMagnitude < 0.000001f || toViewer.sqrMagnitude < 0.000001f)
        {
            return;
        }

        Quaternion lookAtViewer = Quaternion.LookRotation(toViewer, up);
        Quaternion baseRotation = Quaternion.LookRotation(toBase);
        transform.rotation = lookAtViewer * Quaternion.Inverse(baseRotation);
    }
}
