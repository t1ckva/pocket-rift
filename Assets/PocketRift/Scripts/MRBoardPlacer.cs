using Meta.XR.MRUtilityKit;
using UnityEngine;

// Установка доски на стол или пол правым контроллером.
// Стик - поворот и размер, курок - поставить, B - поднять доску снова.
public class MRBoardPlacer : MonoBehaviour
{
    public MapPlacement board;
    public Transform rayOrigin;
    public Transform viewer;
    public LineRenderer line;
    public Transform reticle;

    public float maxDistance = 8f;
    public float rotateSpeed = 90f;
    public float resizeSpeed = 0.8f;

    public Color validColor = new Color(0.35f, 1f, 0.55f);
    public Color invalidColor = new Color(1f, 0.35f, 0.3f);

    public bool IsPlacing;

    float extraRotation;
    float extraScale = 1f;
    Renderer[] boardRenderers;
    Collider[] boardColliders;
    Camera viewerCamera;

    void Awake()
    {
        boardRenderers = board.GetComponentsInChildren<Renderer>(true);
        boardColliders = board.GetComponentsInChildren<Collider>(true);
        viewerCamera = viewer.GetComponent<Camera>();
    }

    void Start()
    {
        BeginPlacement();
    }

    public void BeginPlacement()
    {
        IsPlacing = true;
        SetBoardVisible(false);
        SetBoardColliders(false);
        line.enabled = true;
    }

    void Confirm()
    {
        IsPlacing = false;
        SetBoardColliders(true);
        line.enabled = false;
        reticle.gameObject.SetActive(false);
        StartCoroutine(PointerInput.Vibrate(PointerInput.Hand, 0.6f, 0.15f));
    }

    void Update()
    {
        if (!IsPlacing)
        {
            // B - переставить доску
            if (OVRInput.GetDown(OVRInput.Button.Two, PointerInput.Hand))
            {
                BeginPlacement();
            }
            return;
        }

        Ray ray = PointerInput.GetRay(rayOrigin, viewerCamera);
        Vector3 point;
        bool isFloor;
        bool found = FindSurface(ray, out point, out isFloor);

        Vector3 end = ray.GetPoint(maxDistance);
        if (found)
        {
            end = point;
        }
        DrawRay(ray.origin, end, found);

        if (!found)
        {
            SetBoardVisible(false);
            return;
        }

        // стик: влево-вправо поворот, вверх-вниз размер
        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, PointerInput.Hand);
        if (Mathf.Abs(stick.x) > 0.2f)
        {
            extraRotation += stick.x * rotateSpeed * Time.deltaTime;
        }
        if (Mathf.Abs(stick.y) > 0.2f)
        {
            extraScale += stick.y * resizeSpeed * Time.deltaTime;
            extraScale = Mathf.Clamp(extraScale, 0.4f, 2.5f);
        }

        board.Place(point, isFloor, viewer);
        board.transform.localScale *= extraScale;
        board.transform.Rotate(0f, extraRotation, 0f, Space.World);
        SetBoardVisible(true);

        if (PointerInput.SelectDown())
        {
            Confirm();
        }
    }

    // ищем стол или пол из скана комнаты
    bool FindSurface(Ray ray, out Vector3 point, out bool isFloor)
    {
        point = Vector3.zero;
        isFloor = false;

        MRUKRoom room = null;
        if (MRUK.Instance != null && MRUK.Instance.IsInitialized)
        {
            room = MRUK.Instance.GetCurrentRoom();
        }

        if (room != null)
        {
            RaycastHit hit;
            MRUKAnchor anchor;
            // подходят только горизонтальные поверхности
            if (room.Raycast(ray, maxDistance, out hit, out anchor) && hit.normal.y > 0.8f)
            {
                point = hit.point;
                isFloor = anchor != null && anchor.Label == MRUKAnchor.SceneLabels.FLOOR;
                return true;
            }
            return false;
        }

        // скана нет - ставим на пол (высота 0)
        Plane floor = new Plane(Vector3.up, Vector3.zero);
        float distance;
        if (floor.Raycast(ray, out distance) && distance <= maxDistance)
        {
            point = ray.GetPoint(distance);
            isFloor = true;
            return true;
        }
        return false;
    }

    void DrawRay(Vector3 from, Vector3 to, bool ok)
    {
        Color color = invalidColor;
        if (ok)
        {
            color = validColor;
        }

        // луч рисуем только с контроллером, с мышью он не нужен
        line.enabled = !PointerInput.UsingMouse();
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.material.SetColor("_BaseColor", color);

        reticle.gameObject.SetActive(ok);
        reticle.position = to + Vector3.up * 0.002f;
        reticle.GetComponent<Renderer>().material.SetColor("_BaseColor", color);
    }

    void SetBoardVisible(bool visible)
    {
        foreach (Renderer r in boardRenderers)
        {
            r.enabled = visible;
        }
    }

    void SetBoardColliders(bool enabled)
    {
        foreach (Collider c in boardColliders)
        {
            c.enabled = enabled;
        }
    }
}
