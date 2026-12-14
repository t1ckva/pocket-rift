using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
    TextMeshPro waveText;
    WorldButton waveButton;
    List<BuildCard> cards = new List<BuildCard>();
    bool handShown;
    bool handPinned;
    float handReveal;
    TextMeshPro debugText;

    TextMeshProUGUI goldText;
    TextMeshProUGUI livesText;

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
            panel.position = top + board.transform.up * 0.17f;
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

    // Плашка счётчика встроена в панель левого контроллера.
    TextMeshProUGUI CreateCounter(string name, string texture, Vector3 position, Color color, bool hasIcon)
    {
        GameObject root = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        RectTransform counter = (RectTransform)root.transform;
        counter.SetParent(hand, false);
        counter.localPosition = position;
        counter.localScale = Vector3.one * 0.00029f;
        counter.sizeDelta = new Vector2(336f, 112f);
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        RawImage badge = new GameObject("Badge", typeof(RectTransform)).AddComponent<RawImage>();
        badge.transform.SetParent(counter, false);
        badge.rectTransform.sizeDelta = counter.sizeDelta;
        badge.texture = Resources.Load<Texture2D>(texture);
        badge.raycastTarget = false;

        TextMeshProUGUI amount = new GameObject("Amount", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        amount.transform.SetParent(counter, false);
        amount.rectTransform.sizeDelta = new Vector2(hasIcon ? 214f : 310f, 82f);
        amount.rectTransform.anchoredPosition = new Vector2(hasIcon ? -49f : 0f, 0f);
        amount.alignment = TextAlignmentOptions.Center;
        amount.fontStyle = FontStyles.Bold;
        amount.color = color;
        amount.enableAutoSizing = true;
        amount.fontSizeMin = 20f;
        amount.fontSizeMax = 66f;
        amount.textWrappingMode = TextWrappingModes.NoWrap;
        amount.raycastTarget = false;
        return amount;
    }

    // ---------- карты на руке ----------

    void CreateHand()
    {
        hand = new GameObject("BuildHand").transform;
        Shader gloss = Resources.Load<Shader>("PocketRiftGloss");
        goldText = CreateCounter("GoldCounter", "PocketRiftGoldBadge", new Vector3(-0.054f, 0.069f, 0f), goldColor, true);
        livesText = CreateCounter("LivesCounter", "PocketRiftLivesBadge", new Vector3(0.054f, 0.069f, 0f), Color.white, true);
        waveText = UIHelpers.MakeText(hand, "", 0.013f, new Vector3(0f, 0.099f, 0f), Color.white);
        waveText.outlineWidth = 0.18f;

        // кнопка волн под картами
        waveButton = CreateButton(hand, new Vector3(0f, -0.079f, 0f), new Color(0.06f, 0.44f, 0.50f), gloss: gloss);
        waveButton.onClick = waves.OnWaveButton;

        for (int i = 0; i < towers.Length; i++)
        {
            TowerDef def = towers[i];
            Transform cardRoot = new GameObject("Card_" + def.id).transform;
            cardRoot.SetParent(hand, false);
            float x = (i - (towers.Length - 1) * 0.5f) * Mathf.Max(0.078f, cardSpacing);
            cardRoot.localPosition = new Vector3(x, 0f, 0f);

            SolidProfile.RoundedPanel(cardRoot, "CardDepth", new Vector3(0f, -0.002f, 0.003f),
                new Vector2(0.071f, 0.099f), 0.012f, 0.008f, uiMaterial, new Color(0.055f, 0.05f, 0.10f));
            Renderer frame = SolidProfile.RoundedPanel(cardRoot, "EnamelFrame", Vector3.zero,
                new Vector2(0.069f, 0.098f), 0.011f, 0.006f, uiMaterial, def.color, gloss);
            Renderer background = SolidProfile.RoundedPanel(cardRoot, "GlossyFace", new Vector3(0f, 0f, -0.004f),
                new Vector2(0.061f, 0.090f), 0.008f, 0.002f, uiMaterial, def.color * 0.42f, gloss);
            Color plaque = new Color(0.10f, 0.082f, 0.19f);
            SolidProfile.RoundedPanel(cardRoot, "NamePlate", new Vector3(0f, 0.035f, -0.006f),
                new Vector2(0.056f, 0.016f), 0.005f, 0.002f, uiMaterial, plaque);
            SolidProfile.RoundedPanel(cardRoot, "PricePlate", new Vector3(0f, -0.033f, -0.006f),
                new Vector2(0.051f, 0.021f), 0.006f, 0.002f, uiMaterial, plaque);

            // маленькая модель башни на карте
            GameObject mini = Instantiate(def.prefab, cardRoot);
            mini.name = "Mini_" + def.id;
            UIHelpers.MakeVisualOnly(mini, null);
            UIHelpers.FitModel(mini.transform, cardRoot, 0.053f, new Vector3(0f, 0.004f, -0.032f), Quaternion.Euler(-19f, 30f, 0f));

            UIHelpers.MakeText(cardRoot, def.label.ToUpperInvariant(), 0.009f, new Vector3(0f, 0.035f, -0.008f), Color.white);
            TextMeshPro costText = UIHelpers.MakeText(cardRoot, def.costs[0].ToString(), 0.022f, new Vector3(0f, -0.033f, -0.008f), goldColor);

            BoxCollider box = cardRoot.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(0.069f, 0.098f, 0.050f);
            box.center = new Vector3(0f, 0f, -0.019f);

            BuildCard card = cardRoot.gameObject.AddComponent<BuildCard>();
            card.index = i;
            card.background = background;
            card.frame = frame;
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
        goldText.SetText("{0}", GoldBank.Gold);
        livesText.SetText("{0}/{1}", waves.lives, waves.startLives);
        waveText.SetText("WAVE {0}/{1}", waves.currentWave, waves.totalWaves);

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
            waveButton.label.text = waves.currentWave == 0 ? "START WAVE" : "NEXT WAVE " + (waves.currentWave + 1);
        }

        foreach (BuildCard card in cards)
        {
            TowerDef def = towers[card.index];
            bool canBuy = GoldBank.Gold >= def.costs[0];

            bool chosen = mode == Mode.Dragging && dragIndex == card.index;
            Color accent = canBuy ? def.color : Color.Lerp(def.color, Color.gray, 0.75f);
            card.frame.sharedMaterial.SetColor("_BaseColor", chosen ? goldColor : accent);
            card.background.sharedMaterial.SetColor("_BaseColor", accent * (canBuy ? 0.42f : 0.31f));
            card.costText.color = canBuy ? goldColor : new Color(0.82f, 0.79f, 0.76f);
            card.transform.localScale = Vector3.one * (chosen ? 1.07f : 1f);
        }
    }

    // ---------- панель над башней ----------

    void CreatePanel()
    {
        panel = new GameObject("TowerPanel").transform;
        UIHelpers.MakeBox(panel, new Vector3(0.223f, 0.188f, 0.005f), new Vector3(0f, 0f, 0.004f), new Color(0.08f, 0.09f, 0.12f), uiMaterial);
        panelTitle = UIHelpers.MakeText(panel, "", 0.019f, new Vector3(0f, 0.064f, -0.002f), Color.white);

        upgradeButton = CreateButton(panel, new Vector3(0f, 0.008f, -0.004f), new Color(0.13f, 0.47f, 0.25f), 1.65f);
        upgradeButton.onClick = UpgradeSelected;

        sellButton = CreateButton(panel, new Vector3(0f, -0.052f, -0.004f), new Color(0.56f, 0.2f, 0.19f), 1.65f);
        sellButton.onClick = SellSelected;

        panel.gameObject.SetActive(false);
    }

    WorldButton CreateButton(Transform parent, Vector3 position, Color color, float scale = 1f, Shader gloss = null)
    {
        Transform buttonRoot = new GameObject("Button").transform;
        buttonRoot.SetParent(parent, false);
        buttonRoot.localPosition = position;
        buttonRoot.localScale = Vector3.one * scale;

        BoxCollider box = buttonRoot.gameObject.AddComponent<BoxCollider>();
        WorldButton button = buttonRoot.gameObject.AddComponent<WorldButton>();
        if (gloss != null)
        {
            box.size = new Vector3(0.151f, 0.041f, 0.016f);
            SolidProfile.RoundedPanel(buttonRoot, "WaveButtonBase", new Vector3(0f, -0.002f, 0.002f),
                new Vector2(0.154f, 0.042f), 0.013f, 0.009f, uiMaterial, new Color(0.032f, 0.10f, 0.14f));
            SolidProfile.RoundedPanel(buttonRoot, "WaveButtonRim", Vector3.zero,
                new Vector2(0.151f, 0.040f), 0.012f, 0.006f, uiMaterial, new Color(0.53f, 0.74f, 0.66f), gloss);
            button.background = SolidProfile.RoundedPanel(buttonRoot, "WaveButtonGloss", new Vector3(0f, 0f, -0.004f),
                new Vector2(0.143f, 0.033f), 0.009f, 0.002f, uiMaterial, color, gloss);
        }
        else
        {
            box.size = new Vector3(0.115f, 0.032f, 0.012f);
            button.background = UIHelpers.MakeBox(buttonRoot, new Vector3(0.115f, 0.032f, 0.006f), Vector3.zero, color, uiMaterial);
        }
        button.normalColor = color;
        button.hoverColor = Color.Lerp(color, Color.white, 0.3f);
        button.label = UIHelpers.MakeText(buttonRoot, "", gloss != null ? 0.014f : 0.011f,
            new Vector3(0f, 0f, gloss != null ? -0.007f : -0.004f), Color.white);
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
