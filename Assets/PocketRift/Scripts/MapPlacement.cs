using UnityEngine;

/// <summary>
/// Places the TD map on a real surface (table or floor) in MR.
/// Put on the map prefab root (pivot = bottom center of the board).
/// SDK-agnostic: call Place(...) with the hit point from your raycast
/// (Meta MRUK / AR Foundation / XR Interaction Toolkit - any of them).
/// </summary>
public class MapPlacement : MonoBehaviour
{
    // Board size in map units (tiles) including the stone border.
    public const float MapWidthTiles = 20.24f;
    public const float MapLengthTiles = 34.24f;

    [Header("Board length in meters")]
    public float tableLength = 1.0f;   // ~3 cm per tile
    public float floorLength = 3.0f;   // ~9 cm per tile

    [Tooltip("The 'Base' marker from the map. The board is turned so the base faces the player.")]
    public Transform baseMarker;

    public bool IsPlaced { get; private set; }

    /// <summary>Place the board on a horizontal surface point, facing the viewer.</summary>
    public void Place(Vector3 surfacePoint, bool isFloor, Transform viewer)
    {
        SetLength(isFloor ? floorLength : tableLength);
        transform.position = surfacePoint;
        FaceViewer(viewer);
        IsPlaced = true;
    }

    /// <summary>Place and fit the board into a detected surface rectangle (meters), with a margin.</summary>
    public void PlaceFitted(Vector3 surfaceCenter, Vector2 surfaceSize, Transform viewer, float margin = 0.9f)
    {
        float scale = Mathf.Min(surfaceSize.x / MapWidthTiles, surfaceSize.y / MapLengthTiles) * margin;
        transform.localScale = Vector3.one * scale;
        transform.position = surfaceCenter;
        FaceViewer(viewer);
        IsPlaced = true;
    }

    public void SetLength(float meters)
    {
        transform.localScale = Vector3.one * (meters / MapLengthTiles);
    }

    void FaceViewer(Transform viewer)
    {
        if (viewer == null || baseMarker == null) return;

        // direction center -> base in the map's own space
        Vector3 baseDirLocal = transform.InverseTransformPoint(baseMarker.position);
        baseDirLocal.y = 0f;

        Vector3 toViewer = viewer.position - transform.position;
        toViewer.y = 0f;
        if (baseDirLocal.sqrMagnitude < 1e-6f || toViewer.sqrMagnitude < 1e-6f) return;

        transform.rotation = Quaternion.LookRotation(toViewer.normalized, Vector3.up)
                           * Quaternion.Inverse(Quaternion.LookRotation(baseDirLocal.normalized, Vector3.up));
    }
}
