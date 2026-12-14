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
        ~(MRUKAnchor.SceneLabels.CEILING | MRUKAnchor.SceneLabels.GLOBAL_MESH),
        MRUKAnchor.ComponentType.Plane | MRUKAnchor.ComponentType.Volume);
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
    ManualTable manualTable;
    readonly Vector3[] tableCorners = new Vector3[3];
    int cornerCount = -1;
    string cornerError;
    LineRenderer tableOutline;
    PocketRiftMenu menu;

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
        menu = new PocketRiftMenu(viewer);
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
        ShowTableOutline();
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
        menu?.Close();
        bool firstPlacement = !hasPlaced;
        hasPlaced = true;
        IsPlacing = false;
        SetBoardVisible(true);
        SetBoardColliders(true);
        line.enabled = false;
        reticle.gameObject.SetActive(false);
        if (tableOutline != null) tableOutline.enabled = false;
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
        if (menu != null && menu.IsOpen)
        {
            // Луч продолжает работать, пока игровая доска скрыта.
            DrawRay(ray.origin, ray.GetPoint(1f), false);
            line.enabled = hasRay && !PointerInput.UsingMouse();
            if (menu.Update(ray, hasRay, hasRay && PointerInput.SelectDown())) StartGame();
            return;
        }
        bool moveDown = hasRay && !PointerInput.UsingMouse() &&
            OVRInput.GetDown(OVRInput.Button.Two, PointerInput.Hand);
        if (!IsPlacing)
        {
            ShowStatus(hasRay ? "" : "Wake the right controller");
            // B - переставить доску
            if (moveDown)
            {
                BeginPlacement();
            }
            return;
        }

        if (PointerInput.CancelDown())
        {
            if (cornerCount >= 0)
            {
                cornerCount = -1;
                ShowTableOutline();
                return;
            }
            if (hasPlaced)
            {
                CancelPlacement();
                return;
            }
        }
        if (!hasRay)
        {
            line.enabled = false;
            reticle.gameObject.SetActive(false);
            SetBoardVisible(false);
            ShowStatus("Wake the right controller");
            return;
        }

        if (moveDown) BeginTableMarking();
        if (cornerCount >= 0)
        {
            MarkTable(ray.origin);
            return;
        }

        bool found = FindSurface(ray, out RaycastHit hit, out MRUKAnchor surface);

        if (!found)
        {
            DrawRay(ray.origin, ray.GetPoint(maxDistance), false);
            SetBoardVisible(false);
            string aimHint = manualTable.IsDefined ? "Aim inside the marked table" : "Aim at a flat surface";
            ShowStatus(PointerInput.UsingMouse() ? aimHint : aimHint + "\nB: mark a table");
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

        bool fits = PreviewBoard(hit, surface);
        DrawRay(ray.origin, hit.point, fits);
        SetBoardVisible(fits);
        if (!fits)
        {
            ShowStatus("Aim farther from the edge");
            return;
        }

        string select = PointerInput.UsingMouse() ? "Left click" : "Trigger";
        string cancel = PointerInput.UsingMouse() ? "Esc to cancel" : "Grip to cancel";
        string hint = surface == null && !manualTable.IsDefined
            ? select + " to place on floor level" : select + " to place the board";
        if (!PointerInput.UsingMouse()) hint += "\nB: mark a table";
        ShowStatus(hasPlaced && (menu == null || menu.ShowGuide) ? hint + "\n" + cancel : hint);

        if (PointerInput.SelectDown())
        {
            Confirm();
        }
    }

    internal void StartGame()
    {
        menu?.Close();
        line.enabled = false;
    }

    void BeginTableMarking()
    {
        cornerCount = 0;
        cornerError = "";
        if (tableOutline == null)
        {
            tableOutline = UIHelpers.MakeLine("ManualTableOutline", transform, true, line.sharedMaterial);
            tableOutline.widthMultiplier = 0.004f;
            tableOutline.material.SetColor("_BaseColor", validColor);
        }
        tableOutline.enabled = false;
        SetBoardVisible(false);
        line.enabled = false;
        reticle.GetComponent<Renderer>().material.SetColor("_BaseColor", validColor);
    }

    void MarkTable(Vector3 controllerPosition)
    {
        reticle.gameObject.SetActive(true);
        reticle.position = controllerPosition;
        string step = cornerCount == 0 ? "Put the green dot on a table corner"
            : "Move along the edge to the next corner";
        ShowStatus(step + "\nTrigger: corner " + (cornerCount + 1) + "/3  |  Grip: cancel" + cornerError);
        if (cornerCount > 0)
        {
            tableOutline.loop = false;
            tableOutline.positionCount = cornerCount + 1;
            for (int i = 0; i < cornerCount; i++) tableOutline.SetPosition(i, tableCorners[i]);
            tableOutline.SetPosition(cornerCount, controllerPosition);
            tableOutline.enabled = true;
        }

        if (!PointerInput.SelectDown()) return;

        if (cornerCount == 1 && Vector3.Distance(tableCorners[0], controllerPosition) < ManualTable.MinEdge)
        {
            cornerError = "\nChoose a corner farther away";
            return;
        }

        tableCorners[cornerCount] = controllerPosition;
        if (cornerCount < 2)
        {
            cornerCount++;
            cornerError = "";
            return;
        }

        if (!TrySetManualTable(tableCorners[0], tableCorners[1], tableCorners[2]))
        {
            cornerError = "\nUse three adjacent corners on the same table";
            return;
        }

        cornerCount = -1;
        reticle.gameObject.SetActive(false);
        ShowTableOutline();
        ShowStatus("Table marked\nAim inside it and press Trigger");
    }

    bool TrySetManualTable(Vector3 first, Vector3 second, Vector3 third)
    {
        if (!ManualTable.TryCreate(first, second, third, out ManualTable table)) return false;
        manualTable = table;
        return true;
    }

    void ShowTableOutline()
    {
        if (tableOutline == null) return;
        tableOutline.enabled = manualTable.IsDefined;
        if (!manualTable.IsDefined) return;

        Vector3 origin = manualTable.Origin + manualTable.Normal * 0.003f;
        Vector3 right = manualTable.Right * manualTable.Size.x;
        Vector3 forward = manualTable.Forward * manualTable.Size.y;
        tableOutline.loop = true;
        tableOutline.positionCount = 4;
        tableOutline.SetPosition(0, origin);
        tableOutline.SetPosition(1, origin + right);
        tableOutline.SetPosition(2, origin + right + forward);
        tableOutline.SetPosition(3, origin + forward);
    }

    bool PreviewBoard(RaycastHit hit, MRUKAnchor surface)
    {
        bool manual = surface == null && manualTable.IsDefined;
        bool isFloor = !manual && (surface == null || (surface.Label & MRUKAnchor.SceneLabels.FLOOR) != 0);
        board.Place(hit.point, isFloor, viewer, manual ? hit.normal : Vector3.up);
        Transform map = board.transform;
        map.Rotate(0f, extraRotation, 0f, Space.Self);
        float scale = map.localScale.x * extraScale;
        if (manual)
        {
            Vector2 right = manualTable.ToTableVector(map.right) * (MapPlacement.MapWidthTiles * 0.5f);
            Vector2 forward = manualTable.ToTableVector(map.forward) * (MapPlacement.MapLengthTiles * 0.5f);
            Vector2 center = manualTable.ToTableVector(hit.point - manualTable.Origin);
            scale = FitInsideRect(new Rect(Vector2.zero, manualTable.Size), center, right, forward, scale);
        }
        else if (surface != null)
        {
            scale = FitToSurface(surface, hit, scale);
        }
        map.localScale = Vector3.one * scale;
        return scale * MapPlacement.MapLengthTiles >= 0.08f;
    }

    // Учитываем габариты повёрнутой карты и расстояние от курсора до краёв.
    float FitToSurface(MRUKAnchor surface, RaycastHit hit, float scale)
    {
        Transform anchor = surface.transform;
        Vector3 center = anchor.InverseTransformPoint(hit.point);
        Vector3 normal = anchor.InverseTransformDirection(hit.normal);
        int u = 0;
        int v = 1;
        Rect bounds;
        bool plane = !surface.VolumeBounds.HasValue;
        if (plane)
        {
            if (!surface.PlaneRect.HasValue) return 0f;
            bounds = surface.PlaneRect.Value;
        }
        else
        {
            if (Mathf.Abs(normal.x) > 0.9f) u = 2;
            if (Mathf.Abs(normal.y) > 0.9f) v = 2;
            Bounds volume = surface.VolumeBounds.Value;
            bounds = Rect.MinMaxRect(volume.min[u], volume.min[v], volume.max[u], volume.max[v]);
        }

        Vector3 right = anchor.InverseTransformVector(board.transform.right) * (MapPlacement.MapWidthTiles * 0.5f);
        Vector3 forward = anchor.InverseTransformVector(board.transform.forward) * (MapPlacement.MapLengthTiles * 0.5f);
        scale = FitInsideRect(bounds, new Vector2(center[u], center[v]),
            new Vector2(right[u], right[v]), new Vector2(forward[u], forward[v]), scale);

        // Контур пола может быть уже прямоугольника, который его описывает.
        if (plane)
        {
            float minScale = 0.08f / MapPlacement.MapLengthTiles;
            while (scale >= minScale && !InsideBoundary(surface, center, right * scale, forward * scale))
            {
                scale *= 0.75f;
            }
        }
        return scale;
    }

    static float FitInsideRect(Rect bounds, Vector2 center, Vector2 right, Vector2 forward, float scale)
    {
        float width = Mathf.Abs(right.x) + Mathf.Abs(forward.x);
        float depth = Mathf.Abs(right.y) + Mathf.Abs(forward.y);
        float roomX = Mathf.Min(center.x - bounds.xMin, bounds.xMax - center.x);
        float roomY = Mathf.Min(center.y - bounds.yMin, bounds.yMax - center.y);
        float limit = 0.95f * Mathf.Min(roomX / width, roomY / depth);
        return Mathf.Clamp(limit, 0f, scale);
    }

    static bool InsideBoundary(MRUKAnchor surface, Vector3 center, Vector3 right, Vector3 forward)
    {
        return surface.IsPositionInBoundary(center + right + forward) &&
            surface.IsPositionInBoundary(center + right - forward) &&
            surface.IsPositionInBoundary(center - right + forward) &&
            surface.IsPositionInBoundary(center - right - forward);
    }

    // Берём ближайшее попадание, чтобы боковина мебели не пропускала луч к полу за ней.
    bool FindSurface(Ray ray, out RaycastHit hit, out MRUKAnchor surface)
    {
        hit = default;
        surface = null;

        if (manualTable.IsDefined) return manualTable.Raycast(ray, maxDistance, out hit);

        MRUKRoom room = MRRoomSource.GetLoadedRoom();

        if (room != null)
        {
            return room.Raycast(ray, maxDistance, placementSurfaces, out hit, out surface) && hit.normal.y > 0.95f;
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
            hit.point = ray.GetPoint(distance);
            hit.normal = Vector3.up;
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
