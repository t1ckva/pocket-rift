using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// MR board placement with a Quest controller.
///  - Point the right controller at a table or the floor (from MR Utility Kit scene data).
///  - The board previews on the surface, turned towards the player.
///  - Thumbstick X: rotate, thumbstick Y: resize.  Trigger: place.  B: pick the board up again.
/// In the Editor without a headset: mouse ray, left click places (MRUK loads a prefab room).
/// </summary>
public class MRBoardPlacer : MonoBehaviour
{
    [Header("References")]
    public MapPlacement board;
    public Transform rayOrigin;      // RightControllerAnchor
    public Transform viewer;         // CenterEyeAnchor
    public LineRenderer line;
    public Transform reticle;

    [Header("Input")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public float maxDistance = 8f;
    public float rotateSpeed = 90f;      // degrees per second
    public float resizeSpeed = 0.8f;     // relative per second

    [Header("Look")]
    public Color validColor = new Color(0.35f, 1f, 0.55f);
    public Color invalidColor = new Color(1f, 0.35f, 0.3f);

    public UnityEvent onBoardPlaced;
    public bool IsPlacing { get; private set; }

    float yawOffset;
    float sizeMultiplier = 1f;
    Renderer[] boardRenderers;
    Collider[] boardColliders;
    Renderer lineRenderer, reticleRenderer;

    void Awake()
    {
        boardRenderers = board.GetComponentsInChildren<Renderer>(true);
        boardColliders = board.GetComponentsInChildren<Collider>(true);
        if (reticle) reticleRenderer = reticle.GetComponent<Renderer>();
        lineRenderer = line;
    }

    void Start() => BeginPlacement();

    public void BeginPlacement()
    {
        IsPlacing = true;
        SetBoardVisible(false);
        foreach (var c in boardColliders) c.enabled = false;
        if (line) line.enabled = true;
    }

    void Confirm()
    {
        IsPlacing = false;
        foreach (var c in boardColliders) c.enabled = true;
        if (line) line.enabled = false;
        if (reticle) reticle.gameObject.SetActive(false);
        StartCoroutine(Buzz(0.15f));
        onBoardPlaced?.Invoke();
    }

    void Update()
    {
        if (!IsPlacing)
        {
            if (OVRInput.GetDown(OVRInput.Button.Two, controller))   // B: re-place
                BeginPlacement();
            else if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, controller) || MouseClicked())
                TryCollectGold();                                    // trigger on a Gold Well: collect
            return;
        }

        Ray ray = GetRay(out bool usingMouse);
        bool ok = TryGetSurface(ray, out Vector3 point, out bool isFloor);
        Vector3 end = ok ? point : ray.GetPoint(maxDistance);
        DrawRay(ray.origin, end, ok, usingMouse);

        if (!ok)
        {
            SetBoardVisible(false);
            return;
        }

        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, controller);
        if (Mathf.Abs(stick.x) > 0.2f) yawOffset += stick.x * rotateSpeed * Time.deltaTime;
        if (Mathf.Abs(stick.y) > 0.2f)
            sizeMultiplier = Mathf.Clamp(sizeMultiplier * (1f + stick.y * resizeSpeed * Time.deltaTime), 0.4f, 2.5f);

        board.Place(point, isFloor, viewer);
        board.transform.localScale *= sizeMultiplier;
        board.transform.Rotate(Vector3.up, yawOffset, Space.World);
        SetBoardVisible(true);

        if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, controller) || MouseClicked())
            Confirm();
    }

    void TryCollectGold()
    {
        Ray ray = GetRay(out _);
        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance) &&
            hit.collider.GetComponentInParent<GoldWell>() is GoldWell well && well.Collect() > 0)
            StartCoroutine(Buzz(0.08f));
    }

    Ray GetRay(out bool usingMouse)
    {
        usingMouse = false;
        if (OVRInput.IsControllerConnected(controller) && rayOrigin != null)
            return new Ray(rayOrigin.position, rayOrigin.forward);

        var cam = viewer != null ? viewer.GetComponent<Camera>() : Camera.main;
        if (cam == null) cam = Camera.main;
        usingMouse = true;
        return cam.ScreenPointToRay(MousePosition());
    }

    bool TryGetSurface(Ray ray, out Vector3 point, out bool isFloor)
    {
        point = default;
        isFloor = false;

        var mruk = MRUK.Instance;
        var room = mruk != null && mruk.IsInitialized ? mruk.GetCurrentRoom() : null;
        if (room != null)
        {
            if (room.Raycast(ray, maxDistance, out RaycastHit hit, out MRUKAnchor anchor) && hit.normal.y > 0.8f)
            {
                point = hit.point;
                isFloor = anchor != null && (anchor.Label & MRUKAnchor.SceneLabels.FLOOR) != 0;
                return true;
            }
            return false;
        }

        // no room scan available: use a virtual floor at y = 0
        var floor = new Plane(Vector3.up, Vector3.zero);
        if (floor.Raycast(ray, out float d) && d <= maxDistance)
        {
            point = ray.GetPoint(d);
            isFloor = true;
            return true;
        }
        return false;
    }

    void DrawRay(Vector3 from, Vector3 to, bool ok, bool usingMouse)
    {
        var col = ok ? validColor : invalidColor;
        if (line)
        {
            line.enabled = !usingMouse;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            if (lineRenderer) lineRenderer.material.SetColor("_BaseColor", col);
        }
        if (reticle)
        {
            reticle.gameObject.SetActive(ok);
            reticle.position = to + Vector3.up * 0.002f;
            if (reticleRenderer) reticleRenderer.material.SetColor("_BaseColor", col);
        }
    }

    void SetBoardVisible(bool visible)
    {
        foreach (var r in boardRenderers) r.enabled = visible;
    }

    IEnumerator Buzz(float seconds)
    {
        OVRInput.SetControllerVibration(0.5f, 0.6f, controller);
        yield return new WaitForSeconds(seconds);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }

    static Vector3 MousePosition()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? (Vector3)Mouse.current.position.ReadValue() : Vector3.zero;
#else
        return Input.mousePosition;
#endif
    }

    static bool MouseClicked()
    {
#if !UNITY_EDITOR
        return false;
#elif ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }
}
