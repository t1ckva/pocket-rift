using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Tower building in MR (Clash Royale-like cards):
///  - card panel on the LEFT controller (in desktop test mode: at the bottom of the screen);
///  - right ray + trigger on a card -> a ghost tower follows the ray on the board (green = ok, red = not);
///  - trigger again -> build (2x2 cells, gold is spent); grip / Esc -> cancel;
///  - trigger on a building -> panel UPGRADE / SELL (+ collects gold from a Gold Well).
/// Buildings are children of the board, so they move and scale with it.
/// </summary>
public class BuildManager : MonoBehaviour
{
    [Header("Buildings (card order)")]
    public TowerDef[] towers;

    [Header("References")]
    public MapPlacement board;
    public BuildGrid grid;
    public MRBoardPlacer placer;
    public Transform rayOrigin;      // RightControllerAnchor
    public Transform leftHand;       // LeftControllerAnchor
    public Camera viewerCamera;      // CenterEyeAnchor camera
    public Material uiMaterial;      // URP Unlit, opaque
    public Material ghostMaterial;   // URP Unlit, transparent

    [Header("Economy")]
    public int startGold = 150;
    [Range(0f, 1f)] public float sellRefund = 0.5f;

    [Header("Layout (meters)")]
    public Vector3 handOffset = new(0f, 0.075f, 0.03f);
    public Vector3 desktopOffset = new(0f, -0.165f, 0.4f);
    public float cardSpacing = 0.064f;
    public float maxRayDistance = 20f;

    public enum HandAxis { Up, Down, Left, Right, Forward, Back }

    [Header("Hand Reveal (cards appear when the left hand is turned to the face)")]
    [Tooltip("Side of the left controller that must look at the face to show the cards")]
    public HandAxis faceAxis = HandAxis.Up;
    [Tooltip("Show when the angle between that side and the direction to the head is below this")]
    public float showHandAngle = 55f;
    [Tooltip("Hide when it grows above this (hysteresis, prevents flicker)")]
    public float hideHandAngle = 70f;
    [Tooltip("The player must look at the hand: angle between gaze and the hand")]
    public float showLookAngle = 35f;
    public float hideLookAngle = 45f;
    [Tooltip("Seconds for the show / hide animation")]
    public float revealTime = 0.15f;
    public bool hideWhileDragging = true;
    [Tooltip("Shows the current angles next to the left controller (tuning on the headset)")]
    public bool debugAngles;

    enum Mode { Idle, Dragging, Selected }

    bool handShown;
    bool handPinned;      // Y on the left controller: cards always visible
    float handReveal;     // 0 hidden .. 1 shown
    TextMeshPro debugText;

    Mode mode;
    int dragIndex = -1;
    PlacedTower selected;

    Transform hand;
    TextMeshPro goldText;
    readonly List<BuildCard> cards = new();

    GameObject ghost;
    Material ghostMat;
    Vector2Int ghostCell;
    bool ghostValid;

    LineRenderer ring;
    LineRenderer pointer;

    Transform panel;
    TextMeshPro panelTitle;
    WorldButton upgradeButton, sellButton, hovered;

    static readonly Color ValidColor = new(0.3f, 1f, 0.45f, 0.45f);
    static readonly Color InvalidColor = new(1f, 0.3f, 0.25f, 0.45f);
    static readonly Color GoldColor = new(1f, 0.8f, 0.25f);

    // ------------------------------------------------------------------ setup
    void Start()
    {
        GoldBank.Set(startGold);
        if (viewerCamera == null) viewerCamera = Camera.main;
        ghostMat = new Material(ghostMaterial);
        BuildHand();
        BuildPanel();
        ring = MakeLine("RangeRing", board.transform, false, true);
        ring.gameObject.SetActive(false);
        pointer = MakeLine("BuildPointer", transform, true, false);
        pointer.startWidth = 0.004f;
        pointer.endWidth = 0.0015f;
    }

    void Update()
    {
        bool active = placer == null || !placer.IsPlacing;
        if (!active || !grid.EnsureReady())
        {
            hand.gameObject.SetActive(false);
            handReveal = 0f;
            CancelAll();
            pointer.enabled = false;
            return;
        }

        UpdateHandParent();
        UpdateHandReveal();
        UpdateCards();
        if (mode == Mode.Selected && selected == null) Deselect();

        Ray ray = PointerInput.GetRay(rayOrigin, viewerCamera);
        bool any = Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, ~0, QueryTriggerInteraction.Ignore);
        Collider hitCol = any ? hit.collider : null;
        Vector3 end = any ? hit.point : ray.GetPoint(Mathf.Min(maxRayDistance, 3f));

        var button = hitCol != null ? hitCol.GetComponentInParent<WorldButton>() : null;
        if (button != hovered)
        {
            if (hovered != null) hovered.SetHover(false);
            hovered = button;
            if (hovered != null) hovered.SetHover(true);
        }

        if (mode == Mode.Dragging && button == null && (hitCol == null || hitCol.GetComponentInParent<BuildCard>() == null))
            UpdateGhost(ray, ref end);
        else if (ghost != null)
            ghost.SetActive(false);     // pointing at a card / button

        if (mode == Mode.Selected) RefreshPanel();

        pointer.enabled = !PointerInput.UsingMouse;
        if (pointer.enabled)
        {
            pointer.SetPosition(0, ray.origin);
            pointer.SetPosition(1, end);
        }

        if (PointerInput.CancelDown)
        {
            CancelAll();
            return;
        }
        if (PointerInput.SelectDown) OnSelect(hitCol);
    }

    void LateUpdate()
    {
        if (viewerCamera == null) return;
        var eye = viewerCamera.transform;
        if (hand != null) FaceViewer(hand, eye);
        if (panel != null && panel.gameObject.activeSelf)
        {
            PositionPanel();
            FaceViewer(panel, eye);
        }
    }

    /// <summary>Turns a UI object so its front faces the viewer (skips the degenerate case on the first frame).</summary>
    static void FaceViewer(Transform t, Transform eye)
    {
        Vector3 dir = t.position - eye.position;
        if (dir.sqrMagnitude > 1e-8f) t.rotation = Quaternion.LookRotation(dir, eye.up);
    }

    // ------------------------------------------------------------------ input
    void OnSelect(Collider hitCol)
    {
        var card = hitCol != null ? hitCol.GetComponentInParent<BuildCard>() : null;
        if (card != null)
        {
            BeginDrag(card.index);
            return;
        }
        var button = hitCol != null ? hitCol.GetComponentInParent<WorldButton>() : null;
        if (button != null)
        {
            if (button.interactable) button.onClick?.Invoke();
            else Buzz(false);
            return;
        }
        if (mode == Mode.Dragging)
        {
            TryBuild();
            return;
        }
        var tower = hitCol != null ? hitCol.GetComponentInParent<PlacedTower>() : null;
        if (tower != null) Select(tower);
        else Deselect();
    }

    void CancelAll()
    {
        EndDrag();
        Deselect();
    }

    // ------------------------------------------------------------------ dragging / building
    void BeginDrag(int index)
    {
        var def = towers[index];
        if (GoldBank.Gold < def.costs[0])
        {
            Buzz(false);
            return;
        }
        Deselect();
        EndDrag();
        mode = Mode.Dragging;
        dragIndex = index;
        ghost = Instantiate(def.prefab, board.transform);
        ghost.name = "Ghost_" + def.id;
        Strip(ghost, ghostMat);
        ghost.transform.localRotation = Quaternion.identity;
        ghost.transform.localScale = Vector3.one;
        ghost.SetActive(false);
        Buzz(true);
    }

    void EndDrag()
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
        dragIndex = -1;
        if (mode == Mode.Dragging) mode = Mode.Idle;
        if (mode != Mode.Selected) ring.gameObject.SetActive(false);
    }

    void UpdateGhost(Ray ray, ref Vector3 end)
    {
        var def = towers[dragIndex];
        if (!grid.BoardPlane.Raycast(ray, out float d) || d > maxRayDistance)
        {
            ghost.SetActive(false);
            ring.gameObject.SetActive(false);
            ghostValid = false;
            return;
        }
        Vector3 p = ray.GetPoint(d);
        end = p;
        bool inside = grid.IsInsideField(p);
        ghostCell = grid.FootprintAt(p);
        Vector3 local = grid.FootprintCenterLocal(ghostCell);
        ghost.transform.localPosition = local;
        ghost.SetActive(inside);
        ghostValid = inside && grid.CanBuild(ghostCell) && GoldBank.Gold >= def.costs[0];
        ghostMat.SetColor("_BaseColor", ghostValid ? ValidColor : InvalidColor);
        ShowRing(local, def.range.Length > 0 ? def.range[0] : 0f, ghostValid ? ValidColor : InvalidColor);
        if (!inside) ring.gameObject.SetActive(false);
    }

    void TryBuild()
    {
        if (dragIndex < 0 || !ghostValid)
        {
            Buzz(false);
            return;
        }
        var def = towers[dragIndex];
        if (!GoldBank.TrySpend(def.costs[0]))
        {
            Buzz(false);
            return;
        }
        var go = Instantiate(def.prefab, board.transform);
        go.name = def.id;
        go.transform.localPosition = grid.FootprintCenterLocal(ghostCell);
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        var placed = go.AddComponent<PlacedTower>();
        placed.def = def;
        placed.cell = ghostCell;
        placed.spent = def.costs[0];
        FitCollider(placed);
        grid.Occupy(ghostCell, go);
        Buzz(true);
        EndDrag();
    }

    // ------------------------------------------------------------------ selection / upgrade / sell
    void Select(PlacedTower tower)
    {
        selected = tower;
        mode = Mode.Selected;
        var well = tower.GetComponentInChildren<GoldWell>();
        if (well != null)
        {
            int gold = well.Collect();
            if (gold > 0)
                StartCoroutine(FloatText($"+{gold}", well.coinPoint != null ? well.coinPoint.position : tower.transform.position));
        }
        panel.gameObject.SetActive(true);
        RefreshPanel();
        ShowRing(tower.transform.localPosition, tower.Range, Color.white);
        Buzz(true);
    }

    void Deselect()
    {
        selected = null;
        if (mode == Mode.Selected) mode = Mode.Idle;
        if (panel != null) panel.gameObject.SetActive(false);
        if (mode != Mode.Dragging && ring != null) ring.gameObject.SetActive(false);
    }

    void UpgradeSelected()
    {
        if (selected == null || selected.IsMaxLevel) return;
        int cost = selected.NextCost;
        if (!GoldBank.TrySpend(cost))
        {
            Buzz(false);
            return;
        }
        selected.spent += cost;
        selected.Upgrade.Upgrade();
        FitCollider(selected);
        ShowRing(selected.transform.localPosition, selected.Range, Color.white);
        RefreshPanel();
        Buzz(true);
    }

    void SellSelected()
    {
        if (selected == null) return;
        int refund = Refund(selected);
        GoldBank.Add(refund);
        StartCoroutine(FloatText($"+{refund}", selected.transform.position));
        grid.Release(selected.cell);
        Destroy(selected.gameObject);
        Deselect();
        Buzz(true);
    }

    int Refund(PlacedTower t) => Mathf.RoundToInt(t.spent * sellRefund);

    void RefreshPanel()
    {
        if (selected == null) return;
        panelTitle.text = $"{selected.def.label}  LV {selected.Level + 1}";
        if (selected.IsMaxLevel)
        {
            upgradeButton.label.text = "MAX LEVEL";
            upgradeButton.SetInteractable(false);
        }
        else
        {
            upgradeButton.label.text = $"UPGRADE  {selected.NextCost}";
            upgradeButton.SetInteractable(GoldBank.Gold >= selected.NextCost);
        }
        sellButton.label.text = $"SELL  +{Refund(selected)}";
    }

    void PositionPanel()
    {
        if (selected == null) return;
        var up = board.transform.up;
        Vector3 top = selected.transform.position;
        if (selected.TryGetComponent<BoxCollider>(out var bc))
            top = bc.bounds.center + up * bc.bounds.extents.y;
        panel.position = top + up * 0.08f;
    }

    // ------------------------------------------------------------------ hand (cards)
    void BuildHand()
    {
        hand = new GameObject("BuildHand").transform;
        goldText = MakeText(hand, "", 0.016f, new Vector3(0f, 0.056f, 0f), GoldColor);
        for (int i = 0; i < towers.Length; i++)
        {
            var def = towers[i];
            var root = new GameObject("Card_" + def.id).transform;
            root.SetParent(hand, false);
            root.localPosition = new Vector3((i - (towers.Length - 1) * 0.5f) * cardSpacing, 0f, 0f);

            var bg = MakeBox(root, new Vector3(0.058f, 0.078f, 0.004f), Vector3.zero, def.color);
            var mini = Instantiate(def.prefab, root);
            mini.name = "Mini_" + def.id;
            Strip(mini, null);
            FitInto(mini.transform, root, 0.042f, new Vector3(0f, 0.004f, -0.016f), Quaternion.Euler(-25f, 35f, 0f));

            MakeText(root, def.label.ToUpperInvariant(), 0.0075f, new Vector3(0f, 0.031f, -0.004f), Color.white);
            var cost = MakeText(root, def.costs[0].ToString(), 0.014f, new Vector3(0f, -0.029f, -0.004f), GoldColor);

            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(0.058f, 0.078f, 0.014f);
            var card = root.gameObject.AddComponent<BuildCard>();
            card.index = i;
            card.background = bg;
            card.costText = cost;
            cards.Add(card);
        }
    }

    void UpdateHandParent()
    {
        Transform want = PointerInput.UsingMouse || leftHand == null ? viewerCamera.transform : leftHand;
        if (hand.parent != want)
        {
            hand.SetParent(want, false);
            hand.localPosition = want == leftHand ? handOffset : desktopOffset;
        }
    }

    /// <summary>
    /// Cards appear when the left controller is turned to the face AND the player looks at it.
    /// Y on the left controller pins them (always visible). Desktop test mode: always visible.
    /// </summary>
    void UpdateHandReveal()
    {
        bool vr = !PointerInput.UsingMouse && leftHand != null;
        if (vr && OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.LTouch))   // Y
        {
            handPinned = !handPinned;
            StartCoroutine(BuzzLeft());
        }

        float handAngle = 0f, lookAngle = 0f;
        bool want = true;
        if (vr)
        {
            var eye = viewerCamera.transform;
            Vector3 toHead = eye.position - leftHand.position;
            handAngle = Vector3.Angle(leftHand.TransformDirection(AxisVector(faceAxis)), toHead);
            lookAngle = Vector3.Angle(eye.forward, -toHead);
            want = handShown
                ? handAngle < hideHandAngle && lookAngle < hideLookAngle
                : handAngle < showHandAngle && lookAngle < showLookAngle;
            want |= handPinned;
            if (hideWhileDragging && mode == Mode.Dragging) want = false;
        }
        handShown = want;

        handReveal = Mathf.MoveTowards(handReveal, want ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, revealTime));
        float s = handReveal * handReveal * (3f - 2f * handReveal);   // smoothstep
        hand.gameObject.SetActive(handReveal > 0.001f);
        hand.localScale = Vector3.one * Mathf.Max(0.001f, s);

        if (debugAngles && vr)
        {
            if (debugText == null)
            {
                debugText = MakeText(leftHand, "", 0.008f, new Vector3(0f, -0.04f, 0.02f), Color.white);
                debugText.name = "HandRevealDebug";
            }
            debugText.gameObject.SetActive(true);
            debugText.text = $"axis {faceAxis}  hand {handAngle:F0}°  look {lookAngle:F0}°  " +
                             $"{(handPinned ? "PINNED" : want ? "SHOW" : "hide")}";
            FaceViewer(debugText.transform, viewerCamera.transform);

        }
        else if (debugText != null) debugText.gameObject.SetActive(false);
    }

    static Vector3 AxisVector(HandAxis a) => a switch
    {
        HandAxis.Up => Vector3.up,
        HandAxis.Down => Vector3.down,
        HandAxis.Left => Vector3.left,
        HandAxis.Right => Vector3.right,
        HandAxis.Forward => Vector3.forward,
        _ => Vector3.back,
    };

    IEnumerator BuzzLeft()
    {
        OVRInput.SetControllerVibration(0.5f, 0.4f, OVRInput.Controller.LTouch);
        yield return new WaitForSeconds(0.06f);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
    }

    void UpdateCards()
    {
        goldText.text = $"GOLD  {GoldBank.Gold}";
        foreach (var c in cards)
        {
            var def = towers[c.index];
            bool affordable = GoldBank.Gold >= def.costs[0];
            var col = affordable ? def.color : Color.Lerp(def.color, Color.gray, 0.75f) * 0.6f;
            c.background.material.SetColor("_BaseColor", col);
            c.costText.color = affordable ? GoldColor : new Color(0.6f, 0.6f, 0.6f);
            c.transform.localScale = Vector3.one * (mode == Mode.Dragging && dragIndex == c.index ? 1.12f : 1f);
        }
    }

    // ------------------------------------------------------------------ panel
    void BuildPanel()
    {
        panel = new GameObject("TowerPanel").transform;
        MakeBox(panel, new Vector3(0.13f, 0.115f, 0.004f), new Vector3(0f, 0f, 0.004f), new Color(0.08f, 0.09f, 0.12f));
        panelTitle = MakeText(panel, "", 0.012f, new Vector3(0f, 0.038f, -0.002f), Color.white);
        upgradeButton = MakeButton(panel, new Vector3(0f, 0.004f, -0.004f), new Color(0.16f, 0.45f, 0.24f));
        upgradeButton.onClick = UpgradeSelected;
        sellButton = MakeButton(panel, new Vector3(0f, -0.034f, -0.004f), new Color(0.5f, 0.2f, 0.17f));
        sellButton.onClick = SellSelected;
        panel.gameObject.SetActive(false);
    }

    WorldButton MakeButton(Transform parent, Vector3 localPos, Color color)
    {
        var root = new GameObject("Button").transform;
        root.SetParent(parent, false);
        root.localPosition = localPos;
        var col = root.gameObject.AddComponent<BoxCollider>();
        col.size = new Vector3(0.115f, 0.032f, 0.012f);
        var b = root.gameObject.AddComponent<WorldButton>();
        b.background = MakeBox(root, new Vector3(0.115f, 0.032f, 0.006f), Vector3.zero, color);
        b.normalColor = color;
        b.hoverColor = Color.Lerp(color, Color.white, 0.3f);
        b.label = MakeText(root, "", 0.011f, new Vector3(0f, 0f, -0.004f), Color.white);
        b.Refresh();
        return b;
    }

    // ------------------------------------------------------------------ helpers
    void ShowRing(Vector3 localCenter, float radiusTiles, Color color)
    {
        if (radiusTiles <= 0f)
        {
            ring.gameObject.SetActive(false);
            return;
        }
        ring.gameObject.SetActive(true);
        ring.transform.localPosition = new Vector3(localCenter.x, grid.TopY + 0.04f, localCenter.z);
        const int n = 64;
        ring.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radiusTiles, 0f, Mathf.Sin(a) * radiusTiles));
        }
        ring.widthMultiplier = 0.06f * board.transform.lossyScale.x;
        ring.material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 1f));
    }

    LineRenderer MakeLine(string name, Transform parent, bool worldSpace, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = worldSpace;
        lr.loop = loop;
        lr.positionCount = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = new Material(uiMaterial);
        lr.material.SetColor("_BaseColor", Color.white);
        return lr;
    }

    Renderer MakeBox(Transform parent, Vector3 size, Vector3 localPos, Color color)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = size;
        var r = box.GetComponent<Renderer>();
        r.material = new Material(uiMaterial);
        r.material.SetColor("_BaseColor", color);
        r.shadowCastingMode = ShadowCastingMode.Off;
        return r;
    }

    static TextMeshPro MakeText(Transform parent, string text, float height, Vector3 localPos, Color color)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.fontStyle = FontStyles.Bold;
        t.color = color;
        t.rectTransform.sizeDelta = new Vector2(0.4f, height * 2f);
        // calibrate: font size so that one line is `height` meters tall
        t.fontSize = 1f;
        float h = t.GetPreferredValues("Ag").y;
        t.fontSize = h > 0f ? height / h : height * 10f;
        return t;
    }

    /// <summary>Removes colliders and gameplay scripts; optionally replaces all materials (ghost).</summary>
    static void Strip(GameObject go, Material replace)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            c.enabled = false;
            Destroy(c);
        }
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            if (!(mb is CrystalSpin)) mb.enabled = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (replace == null) continue;
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = replace;
            r.sharedMaterials = mats;
        }
    }

    /// <summary>Scales and moves a model so its bounds fit `size` (meters) centered at localPos in `space`.</summary>
    static void FitInto(Transform model, Transform space, float size, Vector3 localPos, Quaternion localRot)
    {
        model.localRotation = localRot;
        model.localScale = Vector3.one;
        model.localPosition = Vector3.zero;
        var b = LocalBounds(model.gameObject, space);
        float max = Mathf.Max(b.size.x, b.size.y, b.size.z);
        if (max <= 0f) return;
        model.localScale = Vector3.one * (size / max);
        b = LocalBounds(model.gameObject, space);
        model.localPosition += localPos - b.center;
    }

    static Bounds LocalBounds(GameObject go, Transform space)
    {
        bool first = true;
        var result = new Bounds();
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                                    (i & 4) == 0 ? b.min.z : b.max.z);
                var p = space.InverseTransformPoint(c);
                if (first) { result = new Bounds(p, Vector3.zero); first = false; }
                else result.Encapsulate(p);
            }
        }
        return result;
    }

    static void FitCollider(PlacedTower t)
    {
        var b = LocalBounds(t.gameObject, t.transform);
        if (!t.TryGetComponent<BoxCollider>(out var col)) col = t.gameObject.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size;
    }

    IEnumerator FloatText(string text, Vector3 worldPos)
    {
        var holder = new GameObject("FloatText").transform;
        holder.position = worldPos;
        var t = MakeText(holder, text, 0.02f, Vector3.zero, GoldColor);
        float time = 0f;
        while (time < 1.1f)
        {
            time += Time.deltaTime;
            holder.position = worldPos + Vector3.up * (0.07f * time);
            if (viewerCamera != null) FaceViewer(holder, viewerCamera.transform);

            t.alpha = Mathf.Clamp01(1.4f - time);
            yield return null;
        }
        Destroy(holder.gameObject);
    }

    void Buzz(bool ok)
    {
        if (!PointerInput.UsingMouse)
            StartCoroutine(PointerInput.Buzz(ok ? 0.4f : 0.9f, ok ? 0.05f : 0.12f));
    }
}
