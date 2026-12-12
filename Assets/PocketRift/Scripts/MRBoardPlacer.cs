using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using TMPro;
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
    public event System.Action FirstPlacementConfirmed;

    static readonly LabelFilter placementSurfaces = new LabelFilter(
        MRUKAnchor.SceneLabels.FLOOR | MRUKAnchor.SceneLabels.TABLE);
    float extraRotation;
    float extraScale = 1f;
    readonly List<Renderer> boardRenderers = new();
    readonly List<Collider> boardColliders = new();
    Camera viewerCamera;
    TextMeshPro status;
    bool hasPlaced;
    Vector3 savedPosition;
    Quaternion savedRotation;
    Vector3 savedScale;
    float savedExtraRotation;
    float savedExtraScale;

    void Awake()
    {
        viewerCamera = viewer.GetComponent<Camera>();
    }

    void Start()
    {
        status = UIHelpers.MakeText(viewer, "", 0.027f, new Vector3(0f, -0.22f, 0.85f), Color.white);
        status.outlineColor = Color.black;
        status.outlineWidth = 0.2f;
        BeginPlacement();
    }

    public void BeginPlacement()
    {
        if (IsPlacing) return;

        Transform map = board.transform;
        savedPosition = map.position;
        savedRotation = map.rotation;
        savedScale = map.localScale;
        savedExtraRotation = extraRotation;
        savedExtraScale = extraScale;

        // Переставляем всю доску, включая уже построенные башни и мобов.
        boardRenderers.Clear();
        foreach (Renderer renderer in board.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.forceRenderingOff) boardRenderers.Add(renderer);
        }
        boardColliders.Clear();
        foreach (Collider collider in board.GetComponentsInChildren<Collider>(true))
        {
            if (collider.enabled) boardColliders.Add(collider);
        }
        IsPlacing = true;
        SetBoardVisible(false);
        SetBoardColliders(false);
        line.enabled = false;
        reticle.gameObject.SetActive(false);
    }

    void Confirm()
    {
        FinishPlacement();
        if (PointerInput.IsTracked(PointerInput.Hand))
        {
            StartCoroutine(PointerInput.Vibrate(PointerInput.Hand, 0.6f, 0.15f));
        }
    }

    void FinishPlacement()
    {
        bool firstPlacement = !hasPlaced;
        hasPlaced = true;
        IsPlacing = false;
        SetBoardVisible(true);
        SetBoardColliders(true);
        line.enabled = false;
        reticle.gameObject.SetActive(false);
        ShowStatus("");
        if (firstPlacement) FirstPlacementConfirmed?.Invoke();
    }

    void CancelPlacement()
    {
        board.transform.SetPositionAndRotation(savedPosition, savedRotation);
        board.transform.localScale = savedScale;
        extraRotation = savedExtraRotation;
        extraScale = savedExtraScale;
        FinishPlacement();
    }

    void Update()
    {
        bool hasRay = PointerInput.TryGetRay(rayOrigin, viewerCamera, out Ray ray);
        if (!IsPlacing)
        {
            ShowStatus(hasRay ? "" : "Wake the right controller");
            // B - переставить доску
            if (hasRay && !PointerInput.UsingMouse() && OVRInput.GetDown(OVRInput.Button.Two, PointerInput.Hand))
            {
                BeginPlacement();
            }
            return;
        }

        if (hasPlaced && PointerInput.CancelDown())
        {
            CancelPlacement();
            return;
        }
        if (!hasRay)
        {
            line.enabled = false;
            reticle.gameObject.SetActive(false);
            SetBoardVisible(false);
            ShowStatus("Wake the right controller");
            return;
        }

        bool found = FindSurface(ray, out Vector3 point, out bool isFloor, out bool fallbackFloor);
        DrawRay(ray.origin, found ? point : ray.GetPoint(maxDistance), found);

        if (!found)
        {
            SetBoardVisible(false);
            ShowStatus("Aim at a scanned table or floor");
            return;
        }

        string select = PointerInput.UsingMouse() ? "Left click" : "Trigger";
        string cancel = PointerInput.UsingMouse() ? "Esc to cancel" : "Grip to cancel";
        string hint = fallbackFloor ? select + " to place on floor level" : select + " to place the board";
        ShowStatus(hasPlaced ? hint + "\n" + cancel : hint);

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
    bool FindSurface(Ray ray, out Vector3 point, out bool isFloor, out bool fallbackFloor)
    {
        point = Vector3.zero;
        isFloor = false;
        fallbackFloor = false;

        MRUKRoom room = null;
        if (MRUK.Instance != null && MRUK.Instance.IsInitialized)
        {
            room = MRUK.Instance.GetCurrentRoom();
        }

        if (room != null)
        {
            RaycastHit hit;
            MRUKAnchor anchor;
            if (room.Raycast(ray, maxDistance, placementSurfaces, out hit, out anchor) && hit.normal.y > 0.8f)
            {
                point = hit.point;
                isFloor = (anchor.Label & MRUKAnchor.SceneLabels.FLOOR) != 0;
                return true;
            }
            return false;
        }

        // Без скана высота 0 считается полом только при напольной системе координат.
        OVRManager manager = OVRManager.instance;
        if (!PointerInput.UsingMouse() && (manager == null || !OVRManager.isHmdPresent ||
            manager.trackingOriginType != OVRManager.TrackingOrigin.FloorLevel))
        {
            return false;
        }

        Plane floor = new Plane(Vector3.up, Vector3.zero);
        float distance;
        if (floor.Raycast(ray, out distance) && distance <= maxDistance)
        {
            point = ray.GetPoint(distance);
            isFloor = true;
            fallbackFloor = true;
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
            if (r != null) r.forceRenderingOff = !visible;
        }
    }

    void SetBoardColliders(bool enabled)
    {
        foreach (Collider c in boardColliders)
        {
            if (c != null) c.enabled = enabled;
        }
    }

    void ShowStatus(string message)
    {
        if (status.text != message) status.text = message;
        status.enabled = message.Length > 0;
    }
}
