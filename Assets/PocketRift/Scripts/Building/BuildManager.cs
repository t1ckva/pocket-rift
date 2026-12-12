using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Строительство башен в MR.
// Карты на левой руке -> курок по карте -> призрак башни на доске -> курок ещё раз = построить.
// Курок по башне - панель "улучшить / продать" (и сбор золота с колодца). Грип или Esc - отмена.
public class BuildManager : MonoBehaviour
{
    [Header("Постройки (порядок карт)")]
    public TowerDef[] towers;

    [Header("Ссылки")]
    public MapPlacement board;
    public BuildGrid grid;
    public MRBoardPlacer placer;
    public Transform rayOrigin;
    public Transform leftHand;
    public Camera viewerCamera;
    public Material uiMaterial;
    public Material ghostMaterial;
    public WaveManager waves;

    [Header("Экономика")]
    public int startGold = 150;
    public float sellRefund = 0.5f;

    [Header("Карты на руке (метры)")]
    public Vector3 handOffset = new Vector3(0f, 0.075f, 0.03f);
    public Vector3 desktopOffset = new Vector3(0f, -0.165f, 0.4f);
    public float cardSpacing = 0.064f;
    public float maxRayDistance = 20f;

    public enum HandAxis { Up, Down, Left, Right, Forward, Back }

    [Header("Показ карт при повороте руки")]
    // какая сторона левого контроллера должна смотреть на лицо
    public HandAxis faceAxis = HandAxis.Up;
    public float showHandAngle = 55f;
    public float hideHandAngle = 70f;
    public float showLookAngle = 35f;
    public float hideLookAngle = 45f;
    public float revealTime = 0.15f;
    public bool hideWhileDragging = true;
    // показывать углы рядом с контроллером (для настройки в очках)
    public bool debugAngles;

    enum Mode { Idle, Dragging, Selected }
    Mode mode = Mode.Idle;

    int dragIndex = -1;
    PlacedTower selected;

    // карты
    Transform hand;
    TextMeshPro goldText;
    TextMeshPro waveText;
    WorldButton waveButton;
    List<BuildCard> cards = new List<BuildCard>();
    bool handShown;
    bool handPinned;
    float handReveal;
    TextMeshPro debugText;

    // призрак башни
    GameObject ghost;
    Material ghostMat;
    Vector2Int ghostCell;
    bool ghostValid;

    LineRenderer ring;
    LineRenderer pointer;

    // панель над башней
    Transform panel;
    TextMeshPro panelTitle;
    WorldButton upgradeButton;
    WorldButton sellButton;
    WorldButton hovered;

    Color validColor = new Color(0.3f, 1f, 0.45f, 0.45f);
    Color invalidColor = new Color(1f, 0.3f, 0.25f, 0.45f);
    Color goldColor = new Color(1f, 0.8f, 0.25f);

    void Start()
    {
        GoldBank.Set(startGold);
        ghostMat = new Material(ghostMaterial);

        CreateHand();
        CreatePanel();

        ring = UIHelpers.MakeLine("RangeRing", board.transform, false, uiMaterial);
        ring.loop = true;
        ring.gameObject.SetActive(false);

        pointer = UIHelpers.MakeLine("BuildPointer", transform, true, uiMaterial);
        pointer.startWidth = 0.004f;
        pointer.endWidth = 0.0015f;
    }

    void Update()
    {
        // пока доску ставят - строить нельзя
        if (placer.IsPlacing || !grid.EnsureReady() ||
            !PointerInput.TryGetRay(rayOrigin, viewerCamera, out Ray ray))
        {
            hand.gameObject.SetActive(false);
            handReveal = 0f;
            CancelAll();
            if (hovered != null) hovered.SetHover(false);
            hovered = null;
            pointer.enabled = false;
            return;
        }

        UpdateHandParent();
        UpdateHandReveal();
        UpdateCards();

        // башню продали или удалили
        if (mode == Mode.Selected && selected == null)
        {
            Deselect();
        }

        RaycastHit hit;
        Collider hitCollider = null;
        Vector3 rayEnd = ray.GetPoint(3f);
        if (Physics.Raycast(ray, out hit, maxRayDistance))
        {
            hitCollider = hit.collider;
            rayEnd = hit.point;
        }

        // подсветка кнопки под лучом
        WorldButton button = null;
        if (hitCollider != null)
        {
            button = hitCollider.GetComponentInParent<WorldButton>();
        }
        if (button != hovered)
        {
            if (hovered != null) hovered.SetHover(false);
            hovered = button;
            if (hovered != null) hovered.SetHover(true);
        }

        if (mode == Mode.Dragging)
        {
            bool onCard = hitCollider != null && hitCollider.GetComponentInParent<BuildCard>() != null;
            if (button == null && !onCard)
            {
                rayEnd = MoveGhost(ray, rayEnd);
            }
            else
            {
                // луч на карте или кнопке - призрак прячем
                ghost.SetActive(false);
                ghostValid = false;
                ring.gameObject.SetActive(false);
            }
        }

        if (mode == Mode.Selected)
        {
            UpdatePanel();
        }

        // луч рисуем только с контроллером
        pointer.enabled = !PointerInput.UsingMouse();
        pointer.SetPosition(0, ray.origin);
        pointer.SetPosition(1, rayEnd);

        if (PointerInput.CancelDown())
        {
            CancelAll();
            return;
        }
        if (PointerInput.SelectDown())
        {
            OnClick(hitCollider);
        }
    }

    void LateUpdate()
    {
        UIHelpers.FaceViewer(hand, viewerCamera.transform);

        if (panel.gameObject.activeSelf && selected != null)
        {
            // панель над башней
            BoxCollider box = selected.GetComponent<BoxCollider>();
            Vector3 top = box.bounds.center + board.transform.up * box.bounds.extents.y;
            panel.position = top + board.transform.up * 0.08f;
            UIHelpers.FaceViewer(panel, viewerCamera.transform);
        }
    }

    void OnClick(Collider hitCollider)
    {
        if (hitCollider == null)
        {
            if (mode == Mode.Dragging) TryBuild();
            else Deselect();
            return;
        }

        BuildCard card = hitCollider.GetComponentInParent<BuildCard>();
        if (card != null)
        {
            BeginDrag(card.index);
            return;
        }

        WorldButton button = hitCollider.GetComponentInParent<WorldButton>();
        if (button != null)
        {
            if (button.interactable) button.onClick();
            else Vibrate(false);
            return;
        }

        if (mode == Mode.Dragging)
        {
            TryBuild();
            return;
        }

        PlacedTower tower = hitCollider.GetComponentInParent<PlacedTower>();
        if (tower != null) Select(tower);
        else Deselect();
    }

    void CancelAll()
    {
        EndDrag();
        Deselect();
    }

    // ---------- постройка ----------

    void BeginDrag(int index)
    {
        TowerDef def = towers[index];
        if (GoldBank.Gold < def.costs[0])
        {
            Vibrate(false);
            return;
        }

        Deselect();
        EndDrag();
        mode = Mode.Dragging;
        dragIndex = index;

        // призрак - копия башни с полупрозрачным материалом
        ghost = Instantiate(def.prefab, board.transform);
        ghost.name = "Ghost_" + def.id;
        UIHelpers.MakeVisualOnly(ghost, ghostMat);
        ghost.transform.localRotation = Quaternion.identity;
        ghost.transform.localScale = Vector3.one;
        ghost.SetActive(false);
        Vibrate(true);
    }

    void EndDrag()
    {
        if (ghost != null)
        {
            Destroy(ghost);
        }
        ghost = null;
        dragIndex = -1;
        if (mode == Mode.Dragging)
        {
            mode = Mode.Idle;
            ring.gameObject.SetActive(false);
        }
    }

    // двигаем призрак по траве, возвращаем конец луча
    Vector3 MoveGhost(Ray ray, Vector3 rayEnd)
    {
        TowerDef def = towers[dragIndex];
        float distance;
        if (!grid.BoardPlane().Raycast(ray, out distance) || distance > maxRayDistance)
        {
            ghost.SetActive(false);
            ring.gameObject.SetActive(false);
            ghostValid = false;
            return rayEnd;
        }

        Vector3 point = ray.GetPoint(distance);
        bool inside = grid.IsInsideField(point);
        ghostCell = grid.FootprintAt(point);
        Vector3 center = grid.FootprintCenter(ghostCell);

        ghost.transform.localPosition = center;
        ghost.SetActive(inside);
        ghostValid = inside && grid.CanBuild(ghostCell) && GoldBank.Gold >= def.costs[0];

        Color color = invalidColor;
        if (ghostValid)
        {
            color = validColor;
        }
        ghostMat.SetColor("_BaseColor", color);

        if (inside) ShowRing(center, def.range[0], color);
        else ring.gameObject.SetActive(false);

        return point;
    }

    void TryBuild()
    {
        if (dragIndex < 0 || !ghostValid || !grid.CanBuild(ghostCell))
        {
            Vibrate(false);
            return;
        }

        TowerDef def = towers[dragIndex];
        if (!GoldBank.TrySpend(def.costs[0]))
        {
            Vibrate(false);
            return;
        }

        GameObject tower = Instantiate(def.prefab, board.transform);
        tower.name = def.id;
        tower.transform.localPosition = grid.FootprintCenter(ghostCell);
        tower.transform.localRotation = Quaternion.identity;
        tower.transform.localScale = Vector3.one;

        PlacedTower placed = tower.AddComponent<PlacedTower>();
        placed.def = def;
        placed.cell = ghostCell;
        placed.spent = def.costs[0];
        FitCollider(placed);

        grid.Occupy(ghostCell, tower);
        Vibrate(true);
        EndDrag();
    }

    // коллайдер по размеру башни, чтобы в неё попадал луч
    void FitCollider(PlacedTower tower)
    {
        Bounds bounds = UIHelpers.GetLocalBounds(tower.gameObject, tower.transform);
        BoxCollider box = tower.GetComponent<BoxCollider>();
        if (box == null)
        {
            box = tower.gameObject.AddComponent<BoxCollider>();
        }
        box.center = bounds.center;
        box.size = bounds.size;
    }

    // ---------- выбор, улучшение, продажа ----------

    void Select(PlacedTower tower)
    {
        selected = tower;
        mode = Mode.Selected;

        // колодец: сразу собираем золото
        GoldWell well = tower.GetComponentInChildren<GoldWell>();
        if (well != null)
        {
            int gold = well.Collect();
            if (gold > 0)
            {
                StartCoroutine(FloatText("+" + gold, well.coinPoint.position));
            }
        }

        panel.gameObject.SetActive(true);
        UpdatePanel();
        ShowRing(tower.transform.localPosition, tower.Range(), Color.white);
        Vibrate(true);
    }

    void Deselect()
    {
        selected = null;
        panel.gameObject.SetActive(false);
        if (mode == Mode.Selected)
        {
            mode = Mode.Idle;
            ring.gameObject.SetActive(false);
        }
    }

    void UpgradeSelected()
    {
        if (selected == null || selected.IsMaxLevel())
        {
            return;
        }

        int cost = selected.NextCost();
        if (!GoldBank.TrySpend(cost))
        {
            Vibrate(false);
            return;
        }

        selected.spent += cost;
        selected.GetComponent<TowerUpgrade>().Upgrade();
        FitCollider(selected);
        ShowRing(selected.transform.localPosition, selected.Range(), Color.white);
        UpdatePanel();
        Vibrate(true);
    }

    void SellSelected()
    {
        if (selected == null)
        {
            return;
        }

        int refund = Refund(selected);
        GoldBank.Add(refund);
        StartCoroutine(FloatText("+" + refund, selected.transform.position));

        grid.Release(selected.cell);
        Destroy(selected.gameObject);
        Deselect();
        Vibrate(true);
    }

    int Refund(PlacedTower tower)
    {
        return Mathf.RoundToInt(tower.spent * sellRefund);
    }

    void UpdatePanel()
    {
        panelTitle.text = selected.def.label + "  LV " + (selected.Level() + 1);

        if (selected.IsMaxLevel())
        {
            upgradeButton.label.text = "MAX LEVEL";
            upgradeButton.SetInteractable(false);
        }
        else
        {
            upgradeButton.label.text = "UPGRADE  " + selected.NextCost();
            upgradeButton.SetInteractable(GoldBank.Gold >= selected.NextCost());
        }

        sellButton.label.text = "SELL  +" + Refund(selected);
    }

    // круг радиуса атаки вокруг башни
    void ShowRing(Vector3 center, float radius, Color color)
    {
        if (radius <= 0f)
        {
            ring.gameObject.SetActive(false);
            return;
        }

        ring.gameObject.SetActive(true);
        ring.transform.localPosition = new Vector3(center.x, grid.topY + 0.04f, center.z);

        int segments = 64;
        ring.positionCount = segments;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }

        ring.widthMultiplier = 0.06f * board.transform.lossyScale.x;
        ring.material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, 1f));
    }

    // ---------- карты на руке ----------

    void CreateHand()
    {
        hand = new GameObject("BuildHand").transform;
        goldText = UIHelpers.MakeText(hand, "", 0.016f, new Vector3(0f, 0.056f, 0f), goldColor);
        waveText = UIHelpers.MakeText(hand, "", 0.011f, new Vector3(0f, 0.076f, 0f), Color.white);

        // кнопка волн под картами
        waveButton = CreateButton(hand, new Vector3(0f, -0.062f, 0f), new Color(0.55f, 0.2f, 0.18f));
        waveButton.onClick = waves.OnWaveButton;

        for (int i = 0; i < towers.Length; i++)
        {
            TowerDef def = towers[i];
            Transform cardRoot = new GameObject("Card_" + def.id).transform;
            cardRoot.SetParent(hand, false);
            float x = (i - (towers.Length - 1) * 0.5f) * cardSpacing;
            cardRoot.localPosition = new Vector3(x, 0f, 0f);

            Renderer background = UIHelpers.MakeBox(cardRoot, new Vector3(0.058f, 0.078f, 0.004f), Vector3.zero, def.color, uiMaterial);

            // маленькая модель башни на карте
            GameObject mini = Instantiate(def.prefab, cardRoot);
            mini.name = "Mini_" + def.id;
            UIHelpers.MakeVisualOnly(mini, null);
            UIHelpers.FitModel(mini.transform, cardRoot, 0.042f, new Vector3(0f, 0.004f, -0.016f), Quaternion.Euler(-25f, 35f, 0f));

            UIHelpers.MakeText(cardRoot, def.label.ToUpper(), 0.0075f, new Vector3(0f, 0.031f, -0.004f), Color.white);
            TextMeshPro costText = UIHelpers.MakeText(cardRoot, def.costs[0].ToString(), 0.014f, new Vector3(0f, -0.029f, -0.004f), goldColor);

            BoxCollider box = cardRoot.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(0.058f, 0.078f, 0.014f);

            BuildCard card = cardRoot.gameObject.AddComponent<BuildCard>();
            card.index = i;
            card.background = background;
            card.costText = costText;
            cards.Add(card);
        }
    }

    // в очках карты на левом контроллере, на ПК - внизу экрана
    void UpdateHandParent()
    {
        Transform parent = leftHand;
        Vector3 offset = handOffset;
        if (!HasLeftHand())
        {
            parent = viewerCamera.transform;
            offset = desktopOffset;
        }

        if (hand.parent != parent)
        {
            hand.SetParent(parent, false);
            hand.localPosition = offset;
        }
    }

    bool HasLeftHand()
    {
        return !PointerInput.UsingMouse() && leftHand != null &&
            PointerInput.IsTracked(OVRInput.Controller.LTouch);
    }

    // карты появляются, когда левый контроллер повёрнут к лицу и игрок смотрит на него
    void UpdateHandReveal()
    {
        bool inHeadset = HasLeftHand();
        bool show = true;
        float handAngle = 0f;
        float lookAngle = 0f;

        if (inHeadset)
        {
            // Y - закрепить карты
            if (OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.LTouch))
            {
                handPinned = !handPinned;
                StartCoroutine(PointerInput.Vibrate(OVRInput.Controller.LTouch, 0.4f, 0.06f));
            }

            Transform eye = viewerCamera.transform;
            Vector3 toHead = eye.position - leftHand.position;
            Vector3 handSide = leftHand.TransformDirection(GetAxis(faceAxis));
            handAngle = Vector3.Angle(handSide, toHead);
            lookAngle = Vector3.Angle(eye.forward, -toHead);

            // показываем и прячем на разных углах, чтобы карты не мигали
            if (handShown)
            {
                show = handAngle < hideHandAngle && lookAngle < hideLookAngle;
            }
            else
            {
                show = handAngle < showHandAngle && lookAngle < showLookAngle;
            }

            if (handPinned) show = true;
            if (hideWhileDragging && mode == Mode.Dragging) show = false;
        }
        handShown = show;

        // плавное появление: масштаб от 0 до 1
        float target = 0f;
        if (show) target = 1f;
        handReveal = Mathf.MoveTowards(handReveal, target, Time.deltaTime / revealTime);
        float scale = Mathf.SmoothStep(0f, 1f, handReveal);
        hand.gameObject.SetActive(handReveal > 0.001f);
        hand.localScale = Vector3.one * Mathf.Max(scale, 0.001f);

        ShowDebugAngles(inHeadset, handAngle, lookAngle, show);
    }

    void ShowDebugAngles(bool inHeadset, float handAngle, float lookAngle, bool show)
    {
        if (!debugAngles || !inHeadset)
        {
            if (debugText != null) debugText.gameObject.SetActive(false);
            return;
        }

        if (debugText == null)
        {
            debugText = UIHelpers.MakeText(leftHand, "", 0.008f, new Vector3(0f, -0.04f, 0.02f), Color.white);
        }

        string state = "hide";
        if (show) state = "SHOW";
        if (handPinned) state = "PINNED";

        debugText.gameObject.SetActive(true);
        debugText.text = "axis " + faceAxis + "  hand " + Mathf.RoundToInt(handAngle) + "  look " + Mathf.RoundToInt(lookAngle) + "  " + state;
        UIHelpers.FaceViewer(debugText.transform, viewerCamera.transform);
    }

    Vector3 GetAxis(HandAxis axis)
    {
        if (axis == HandAxis.Up) return Vector3.up;
        if (axis == HandAxis.Down) return Vector3.down;
        if (axis == HandAxis.Left) return Vector3.left;
        if (axis == HandAxis.Right) return Vector3.right;
        if (axis == HandAxis.Forward) return Vector3.forward;
        return Vector3.back;
    }

    void UpdateCards()
    {
        goldText.text = "GOLD  " + GoldBank.Gold;
        waveText.text = "LIVES " + waves.lives + "    WAVE " + waves.currentWave + "/" + waves.totalWaves;

        // кнопка видна между волнами и после конца игры
        if (waves.gameOver)
        {
            waveButton.gameObject.SetActive(true);
            waveButton.label.text = "RESTART";
        }
        else if (waves.waveRunning)
        {
            waveButton.gameObject.SetActive(false);
        }
        else
        {
            waveButton.gameObject.SetActive(true);
            waveButton.label.text = "NEXT WAVE " + (waves.currentWave + 1);
        }

        foreach (BuildCard card in cards)
        {
            TowerDef def = towers[card.index];
            bool canBuy = GoldBank.Gold >= def.costs[0];

            // не хватает золота - карта серая
            if (canBuy)
            {
                card.background.material.SetColor("_BaseColor", def.color);
                card.costText.color = goldColor;
            }
            else
            {
                card.background.material.SetColor("_BaseColor", Color.Lerp(def.color, Color.gray, 0.75f) * 0.6f);
                card.costText.color = Color.gray;
            }

            // выбранная карта чуть больше
            if (mode == Mode.Dragging && dragIndex == card.index)
            {
                card.transform.localScale = Vector3.one * 1.12f;
            }
            else
            {
                card.transform.localScale = Vector3.one;
            }
        }
    }

    // ---------- панель над башней ----------

    void CreatePanel()
    {
        panel = new GameObject("TowerPanel").transform;
        UIHelpers.MakeBox(panel, new Vector3(0.13f, 0.115f, 0.004f), new Vector3(0f, 0f, 0.004f), new Color(0.08f, 0.09f, 0.12f), uiMaterial);
        panelTitle = UIHelpers.MakeText(panel, "", 0.012f, new Vector3(0f, 0.038f, -0.002f), Color.white);

        upgradeButton = CreateButton(panel, new Vector3(0f, 0.004f, -0.004f), new Color(0.16f, 0.45f, 0.24f));
        upgradeButton.onClick = UpgradeSelected;

        sellButton = CreateButton(panel, new Vector3(0f, -0.034f, -0.004f), new Color(0.5f, 0.2f, 0.17f));
        sellButton.onClick = SellSelected;

        panel.gameObject.SetActive(false);
    }

    WorldButton CreateButton(Transform parent, Vector3 position, Color color)
    {
        Transform buttonRoot = new GameObject("Button").transform;
        buttonRoot.SetParent(parent, false);
        buttonRoot.localPosition = position;

        BoxCollider box = buttonRoot.gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(0.115f, 0.032f, 0.012f);

        WorldButton button = buttonRoot.gameObject.AddComponent<WorldButton>();
        button.background = UIHelpers.MakeBox(buttonRoot, new Vector3(0.115f, 0.032f, 0.006f), Vector3.zero, color, uiMaterial);
        button.normalColor = color;
        button.hoverColor = Color.Lerp(color, Color.white, 0.3f);
        button.label = UIHelpers.MakeText(buttonRoot, "", 0.011f, new Vector3(0f, 0f, -0.004f), Color.white);
        button.UpdateColor();
        return button;
    }

    // всплывающая надпись "+40"
    IEnumerator FloatText(string text, Vector3 position)
    {
        Transform holder = new GameObject("FloatText").transform;
        holder.position = position;
        TextMeshPro tmp = UIHelpers.MakeText(holder, text, 0.02f, Vector3.zero, goldColor);

        float time = 0f;
        while (time < 1.1f)
        {
            time += Time.deltaTime;
            holder.position = position + Vector3.up * (0.07f * time);
            UIHelpers.FaceViewer(holder, viewerCamera.transform);
            tmp.alpha = Mathf.Clamp01(1.4f - time);
            yield return null;
        }

        Destroy(holder.gameObject);
    }

    // короткая вибрация: успех - слабая, ошибка - сильнее
    void Vibrate(bool success)
    {
        if (PointerInput.UsingMouse())
        {
            return;
        }

        if (success)
        {
            StartCoroutine(PointerInput.Vibrate(PointerInput.Hand, 0.4f, 0.05f));
        }
        else
        {
            StartCoroutine(PointerInput.Vibrate(PointerInput.Hand, 0.9f, 0.12f));
        }
    }
}
