using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// バトル中のカード右上に《ブロッカー》《リペア》《高機動》《突破》アイコンを重ねる。
/// カード上部中央に、配備ターンでアタックできない混乱（ぴよぴよ）アイコンを重ねる。
/// カード一覧／デッキ編集には出さない。発動中（有効なとき）だけ出す。
/// 《突破》は拳の上に数値を載せる。
/// </summary>
public static class CardKeywordIconOverlay
{
    public const string RootName = "KeywordIconOverlay";
    public const string CannotAttackRootName = "CannotAttackIconOverlay";

    private const float IconSize = 36f;
    private const float IconSpacing = 2f;

    private static Sprite _shieldSprite;
    private static Sprite _wrenchSprite;
    private static Sprite _wingSprite;
    private static Sprite _fistSprite;
    private static Sprite _confusedChickSprite;

    public static void Hide(GameObject cardObject)
    {
        if (cardObject == null)
        {
            return;
        }

        Transform existing = cardObject.transform.Find(RootName);
        if (existing != null)
        {
            existing.gameObject.SetActive(false);
        }

        Transform cannotAttack = cardObject.transform.Find(CannotAttackRootName);
        if (cannotAttack != null)
        {
            cannotAttack.gameObject.SetActive(false);
        }
    }

    public static void Refresh(GameObject cardObject, CardData data, CardController runtime = null)
    {
        if (cardObject == null)
        {
            return;
        }

        bool hideFace = runtime != null
            && (runtime.IsOnlineOpponentHandPlaceholder || runtime.IsShieldFaceHidden);
        bool showBlocker = !hideFace && ShouldShowBlocker(data, runtime);
        bool showRepair = !hideFace && ShouldShowRepair(data, runtime);
        bool showHighMobility = !hideFace && ShouldShowHighMobility(runtime);
        int breachAmount = hideFace ? 0 : GetActiveBreachAmount(runtime);
        bool showBreach = breachAmount > 0;
        bool showCannotAttack = !hideFace && ShouldShowCannotAttack(runtime);

        Transform existing = cardObject.transform.Find(RootName);
        if (!showBlocker && !showRepair && !showHighMobility && !showBreach)
        {
            if (existing != null)
            {
                existing.gameObject.SetActive(false);
            }

            RefreshCannotAttackBadge(cardObject, showCannotAttack);
            return;
        }

        RectTransform root = existing != null
            ? existing.GetComponent<RectTransform>()
            : CreateRoot(cardObject.transform);
        ApplyRootPlacement(root, IsUnder180RotatedField(cardObject.transform));
        root.gameObject.SetActive(true);

        Image blockerImage = FindChildImage(root, "BlockerIcon");
        Image repairImage = FindChildImage(root, "RepairIcon");
        Image wingImage = FindChildImage(root, "HighMobilityIcon");
        Image breachImage = FindChildImage(root, "BreachIcon");
        if (blockerImage == null)
        {
            blockerImage = CreateIcon(root, "BlockerIcon", GetShieldSprite());
        }

        if (repairImage == null)
        {
            repairImage = CreateIcon(root, "RepairIcon", GetWrenchSprite());
        }

        if (wingImage == null)
        {
            wingImage = CreateIcon(root, "HighMobilityIcon", GetWingSprite());
        }

        if (breachImage == null)
        {
            breachImage = CreateIcon(root, "BreachIcon", GetFistSprite());
        }

        EnsureAmountLabel(breachImage.transform);

        blockerImage.gameObject.SetActive(showBlocker);
        repairImage.gameObject.SetActive(showRepair);
        wingImage.gameObject.SetActive(showHighMobility);
        breachImage.gameObject.SetActive(showBreach);
        if (showBreach)
        {
            SetBreachAmountLabel(breachImage.transform, breachAmount);
        }

        SetIconMaskable(blockerImage, false);
        SetIconMaskable(repairImage, false);
        SetIconMaskable(wingImage, false);
        SetIconMaskable(breachImage, false);

        LayoutIcons(root, showRepair, showBlocker, showBreach, showHighMobility);
        root.SetAsLastSibling();
        RefreshCannotAttackBadge(cardObject, showCannotAttack);
        runtime?.BringShieldFaceCoverToFront();
    }

    /// <summary>
    /// 相手フィールドは 180° 回転している。カードローカル右上は画面左下になるため、
    /// 画面上の右上（プレイヤーが見るカード上端）へアイコンを置く。
    /// Quaternion.Euler(0,0,180) の eulerAngles.z は 0 になることがあるので、
    /// 上方向ベクトルで判定する。
    /// </summary>
    private static bool IsUnder180RotatedField(Transform card)
    {
        Transform t = card != null ? card.parent : null;
        while (t != null)
        {
            Vector3 localUp = t.localRotation * Vector3.up;
            if (localUp.y < -0.5f)
            {
                return true;
            }

            t = t.parent;
        }

        return false;
    }

    private static void ApplyRootPlacement(RectTransform root, bool flippedField)
    {
        if (root == null)
        {
            return;
        }

        if (flippedField)
        {
            // カードローカル左下＝画面右上。ルートを 180° 戻してアイコンは正立させ、
            // ピボットを右上にして回転後もカード内側へ伸ばす。
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.zero;
            root.pivot = Vector2.one;
            root.anchoredPosition = new Vector2(4f, 4f);
            root.localRotation = Quaternion.Euler(0f, 0f, 180f);
            root.localScale = Vector3.one;
            return;
        }

        root.anchorMin = Vector2.one;
        root.anchorMax = Vector2.one;
        root.pivot = Vector2.one;
        root.anchoredPosition = new Vector2(-4f, -4f);
        root.localRotation = Quaternion.identity;
        root.localScale = Vector3.one;
    }

    private static void SetIconMaskable(Image image, bool maskable)
    {
        if (image == null)
        {
            return;
        }

        image.maskable = maskable;
        Image[] nested = image.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < nested.Length; i++)
        {
            if (nested[i] != null)
            {
                nested[i].maskable = maskable;
            }
        }
    }

    private static bool ShouldShowBlocker(CardData data, CardController runtime)
    {
        if (runtime == null)
        {
            return false;
        }

        // 印刷の isBlocker ではなく、今ブロッカーとして有効なときだけ出す（条件付き GD02-076 等）。
        return runtime.HasBlockerAbility || runtime.HasCopiedBlockerUntilEndOfTurn;
    }

    private static bool ShouldShowRepair(CardData data, CardController runtime)
    {
        if (runtime != null)
        {
            if (runtime.Data == null
                || (!runtime.Data.IsUnitLike() && runtime.Data.type != Type.Base))
            {
                return false;
            }

            return runtime.ShouldShowRepairKeywordIcon();
        }

        if (data == null || (!data.IsUnitLike() && data.type != Type.Base))
        {
            return false;
        }

        return data.isRepair && data.repairAmount > 0;
    }

    /// <summary>印刷だけでなく、条件達成・ターン付与で今《高機動》が有効なときだけ。</summary>
    private static bool ShouldShowHighMobility(CardController runtime)
    {
        if (runtime == null || runtime.Data == null || !runtime.Data.IsUnitLike())
        {
            return false;
        }

        return runtime.HasHighMobilityAbility();
    }

    /// <summary>配備ターンでアタックできないとき、カード上部に混乱アイコンを出す。</summary>
    private static bool ShouldShowCannotAttack(CardController runtime)
    {
        return runtime != null && runtime.ShouldShowCannotAttackThisTurnIcon();
    }

    private static void RefreshCannotAttackBadge(GameObject cardObject, bool show)
    {
        if (cardObject == null)
        {
            return;
        }

        Transform existing = cardObject.transform.Find(CannotAttackRootName);
        if (!show)
        {
            if (existing != null)
            {
                existing.gameObject.SetActive(false);
            }

            return;
        }

        RectTransform root = existing != null
            ? existing.GetComponent<RectTransform>()
            : CreateCannotAttackRoot(cardObject.transform);
        ApplyCannotAttackPlacement(root, IsUnder180RotatedField(cardObject.transform));
        root.gameObject.SetActive(true);

        Image icon = FindChildImage(root, "ConfusedChick");
        if (icon == null)
        {
            icon = CreateIcon(root, "ConfusedChick", GetConfusedChickSprite());
            RectTransform iconRt = icon.GetComponent<RectTransform>();
            iconRt.anchorMin = Vector2.zero;
            iconRt.anchorMax = Vector2.one;
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = Vector2.zero;
        }

        icon.gameObject.SetActive(true);
        SetIconMaskable(icon, false);
        root.SetAsLastSibling();
    }

    private static RectTransform CreateCannotAttackRoot(Transform parent)
    {
        GameObject rootGo = new GameObject(
            CannotAttackRootName,
            typeof(RectTransform),
            typeof(CanvasRenderer));
        RectTransform root = rootGo.GetComponent<RectTransform>();
        root.SetParent(parent, false);
        ApplyCannotAttackPlacement(root, IsUnder180RotatedField(parent));
        root.sizeDelta = new Vector2(44f, 44f);
        return root;
    }

    /// <summary>見た目のカード上端中央。相手場の 180° 回転も画面上の上端へ合わせる。</summary>
    private static void ApplyCannotAttackPlacement(RectTransform root, bool flippedField)
    {
        if (root == null)
        {
            return;
        }

        if (flippedField)
        {
            root.anchorMin = new Vector2(0.5f, 0f);
            root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, 4f);
            root.localRotation = Quaternion.identity;
            return;
        }

        root.anchorMin = new Vector2(0.5f, 1f);
        root.anchorMax = new Vector2(0.5f, 1f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = new Vector2(0f, -4f);
        root.localRotation = Quaternion.identity;
    }

    /// <summary>印刷・条件付き・付与を含む、今有効な《突破》量。0 なら非表示。</summary>
    private static int GetActiveBreachAmount(CardController runtime)
    {
        if (runtime == null || runtime.Data == null || !runtime.Data.IsUnitLike())
        {
            return 0;
        }

        return runtime.GetBreachAmount();
    }

    private static RectTransform CreateRoot(Transform parent)
    {
        GameObject rootGo = new GameObject(
            RootName,
            typeof(RectTransform),
            typeof(CanvasRenderer));
        RectTransform root = rootGo.GetComponent<RectTransform>();
        root.SetParent(parent, false);
        ApplyRootPlacement(root, IsUnder180RotatedField(parent));
        return root;
    }

    private static Image CreateIcon(RectTransform parent, string name, Sprite sprite)
    {
        GameObject bgGo = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        RectTransform bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.SetParent(parent, false);
        bgRt.sizeDelta = new Vector2(IconSize, IconSize);

        Image bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.72f);
        bg.raycastTarget = false;
        bg.maskable = false;

        GameObject iconGo = new GameObject(
            "Glyph",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.SetParent(bgRt, false);
        iconRt.anchorMin = Vector2.zero;
        iconRt.anchorMax = Vector2.one;
        iconRt.offsetMin = new Vector2(4f, 4f);
        iconRt.offsetMax = new Vector2(-4f, -4f);

        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = sprite;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.maskable = false;
        icon.color = Color.white;
        return bg;
    }

    private static Image FindChildImage(RectTransform root, string name)
    {
        Transform child = root.Find(name);
        return child != null ? child.GetComponent<Image>() : null;
    }

    private static void LayoutIcons(
        RectTransform root,
        bool showRepair,
        bool showBlocker,
        bool showBreach,
        bool showHighMobility)
    {
        int count = (showRepair ? 1 : 0)
            + (showBlocker ? 1 : 0)
            + (showBreach ? 1 : 0)
            + (showHighMobility ? 1 : 0);
        float width = count * IconSize + Mathf.Max(0, count - 1) * IconSpacing;
        root.sizeDelta = new Vector2(width, IconSize);

        float x = 0f;
        Transform repair = root.Find("RepairIcon");
        Transform blocker = root.Find("BlockerIcon");
        Transform breach = root.Find("BreachIcon");
        Transform wing = root.Find("HighMobilityIcon");
        if (showRepair && repair != null)
        {
            PlaceIcon(repair.GetComponent<RectTransform>(), x);
            x += IconSize + IconSpacing;
        }

        if (showBlocker && blocker != null)
        {
            PlaceIcon(blocker.GetComponent<RectTransform>(), x);
            x += IconSize + IconSpacing;
        }

        if (showBreach && breach != null)
        {
            PlaceIcon(breach.GetComponent<RectTransform>(), x);
            x += IconSize + IconSpacing;
        }

        if (showHighMobility && wing != null)
        {
            PlaceIcon(wing.GetComponent<RectTransform>(), x);
        }
    }

    private static void EnsureAmountLabel(Transform iconRoot)
    {
        if (iconRoot == null || iconRoot.Find("Amount") != null)
        {
            return;
        }

        GameObject go = new GameObject(
            "Amount",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(iconRoot, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.fontStyle = FontStyles.Bold;
        tmp.enableWordWrapping = false;
        tmp.raycastTarget = false;
        tmp.outlineWidth = 0.28f;
        tmp.outlineColor = new Color(0.12f, 0.04f, 0f, 1f);
        GameLocale.ApplyFont(tmp);
    }

    private static void SetBreachAmountLabel(Transform iconRoot, int amount)
    {
        Transform label = iconRoot != null ? iconRoot.Find("Amount") : null;
        TextMeshProUGUI tmp = label != null ? label.GetComponent<TextMeshProUGUI>() : null;
        if (tmp == null)
        {
            return;
        }

        tmp.text = amount.ToString();
        tmp.fontSize = amount >= 10 ? 13f : 16f;
    }

    private static void PlaceIcon(RectTransform rt, float x)
    {
        rt.anchorMin = new Vector2(0f, 0.5f);
        rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(IconSize, IconSize);
    }

    private static Sprite GetShieldSprite()
    {
        if (_shieldSprite == null)
        {
            _shieldSprite = BuildSprite(DrawShield, "KeywordShieldIcon");
        }

        return _shieldSprite;
    }

    private static Sprite GetWrenchSprite()
    {
        if (_wrenchSprite == null)
        {
            _wrenchSprite = BuildSprite(DrawWrench, "KeywordWrenchIcon");
        }

        return _wrenchSprite;
    }

    private static Sprite GetWingSprite()
    {
        if (_wingSprite == null)
        {
            _wingSprite = BuildSprite(DrawAngelWings, "KeywordWingIcon");
        }

        return _wingSprite;
    }

    private static Sprite GetFistSprite()
    {
        if (_fistSprite == null)
        {
            _fistSprite = BuildSprite(DrawFist, "KeywordFistIcon");
        }

        return _fistSprite;
    }

    private static Sprite GetConfusedChickSprite()
    {
        if (_confusedChickSprite == null)
        {
            _confusedChickSprite = BuildSprite(DrawConfusionIcon, "CannotAttackConfusionIcon");
        }

        return _confusedChickSprite;
    }

    /// <summary>頭の上を星が回る混乱アイコン。配備ターン攻撃不可の印。</summary>
    private static void DrawConfusionIcon(Color32[] pixels, int size)
    {
        Clear(pixels);
        float cx = (size - 1) * 0.5f;
        float cy = (size - 1) * 0.5f;
        Color32 ring = new Color32(255, 236, 120, 255);
        Color32 ringEdge = new Color32(90, 55, 8, 255);
        Color32 starFill = new Color32(255, 245, 90, 255);
        Color32 starEdge = new Color32(80, 45, 6, 255);
        Color32 spark = new Color32(255, 255, 230, 255);

        FillRing(pixels, size, cx, cy, 24.5f, 20.6f, ring, ringEdge);

        DrawStar(pixels, size, cx + 16.5f, cy + 10.5f, 11.5f, 5.1f, -8f, starFill, starEdge);
        DrawStar(pixels, size, cx - 15.8f, cy + 7.2f, 9.2f, 4.1f, 22f, starFill, starEdge);
        DrawStar(pixels, size, cx - 2.5f, cy - 17.8f, 8.4f, 3.7f, 48f, starFill, starEdge);
        FillCircle(pixels, size, cx + 18.5f, cy - 14.5f, 2.1f, spark, starEdge);
        FillCircle(pixels, size, cx - 20.5f, cy - 8.5f, 1.6f, spark, starEdge);
    }

    private static void DrawStar(
        Color32[] pixels,
        int size,
        float cx,
        float cy,
        float outerR,
        float innerR,
        float rotationDegrees,
        Color32 fill,
        Color32 edge)
    {
        float rot = rotationDegrees * Mathf.Deg2Rad;
        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - outerR - 2f));
        int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(cx + outerR + 2f));
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - outerR - 2f));
        int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(cy + outerR + 2f));
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist > outerR + 1.4f || dist < 0.001f)
                {
                    continue;
                }

                float ang = Mathf.Atan2(dy, dx) - rot;
                // 5 尖の星。外側と内側を交互に結んだ輪郭までの距離で塗り分ける。
                float sector = Mathf.PI / 5f;
                float a = Mathf.Repeat(ang + Mathf.PI * 0.5f, sector * 2f);
                float t = a <= sector ? a / sector : (2f * sector - a) / sector;
                float radius = Mathf.Lerp(outerR, innerR, t);
                if (dist > radius + 1.15f)
                {
                    continue;
                }

                pixels[y * size + x] = dist > radius - 1.35f ? edge : fill;
            }
        }
    }

    private delegate void PixelPainter(Color32[] pixels, int size);

    private static Sprite BuildSprite(PixelPainter paint, string textureName)
    {
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false)
        {
            name = textureName,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        Color32[] pixels = new Color32[size * size];
        paint(pixels, size);
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            64f);
    }

    private static void DrawShield(Color32[] pixels, int size)
    {
        Clear(pixels);
        Color32 fill = new Color32(230, 235, 245, 255);
        Color32 edge = new Color32(40, 55, 90, 255);
        float cx = (size - 1) * 0.5f;
        float halfW = size * 0.32f;
        float top = size * 0.82f;
        float waist = size * 0.42f;
        float tip = size * 0.14f;

        for (int y = 0; y < size; y++)
        {
            float t;
            float half;
            if (y >= waist)
            {
                t = (y - waist) / Mathf.Max(1f, top - waist);
                if (t < 0f || t > 1f)
                {
                    continue;
                }

                half = halfW;
            }
            else if (y >= tip)
            {
                t = (y - tip) / Mathf.Max(1f, waist - tip);
                half = Mathf.Lerp(0f, halfW, t);
            }
            else
            {
                continue;
            }

            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x - cx);
                if (dx > half + 1.2f)
                {
                    continue;
                }

                pixels[y * size + x] = dx > half - 1.4f ? edge : fill;
            }
        }

        // 中央の縦線で盾らしいシルエットにする
        int mid = Mathf.RoundToInt(cx);
        for (int y = Mathf.RoundToInt(tip + 6f); y < Mathf.RoundToInt(top - 4f); y++)
        {
            SetPixel(pixels, size, mid, y, edge);
        }
    }

    private static void DrawWrench(Color32[] pixels, int size)
    {
        Clear(pixels);
        Color32 fill = new Color32(245, 210, 90, 255);
        Color32 edge = new Color32(90, 60, 10, 255);

        // ハンドル（斜めの太い棒）
        FillCapsule(pixels, size, 14f, 12f, 40f, 38f, 5.2f, fill, edge);
        // 頭部の輪
        FillRing(pixels, size, 46f, 46f, 13f, 6.2f, fill, edge);
        // 口を開けてスパナにする
        FillCircle(pixels, size, 54f, 54f, 7.5f, new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), cutout: true);
    }

    /// <summary>天使の羽（左右一対）。《高機動》用。</summary>
    private static void DrawAngelWings(Color32[] pixels, int size)
    {
        Clear(pixels);
        Color32 fill = new Color32(255, 250, 240, 255);
        Color32 edge = new Color32(200, 165, 70, 255);
        float cx = (size - 1) * 0.5f;
        float cy = (size - 1) * 0.50f;
        DrawOneAngelWing(pixels, size, cx, cy, -1f, fill, edge);
        DrawOneAngelWing(pixels, size, cx, cy, 1f, fill, edge);
    }

    /// <summary>握り拳。《突破》用。数値は TMP で上に載せる。</summary>
    private static void DrawFist(Color32[] pixels, int size)
    {
        Clear(pixels);
        Color32 fill = new Color32(245, 175, 95, 255);
        Color32 edge = new Color32(90, 40, 12, 255);
        Color32 knuckle = new Color32(255, 210, 150, 255);
        float cx = (size - 1) * 0.52f;

        // 手首
        FillCapsule(pixels, size, cx - 1f, 8f, cx - 1f, 18f, 8.5f, fill, edge);
        // 掌
        FillCircle(pixels, size, cx, 26f, 15.5f, fill, edge);
        // 親指（左側）
        FillRotatedEllipse(pixels, size, cx - 14f, 24f, 7.2f, 4.6f, 55f, fill, edge);
        // 指（上に並ぶ4本）
        float[] fingerX = { -9.5f, -3.1f, 3.3f, 9.7f };
        float[] fingerH = { 13.5f, 15.5f, 15.2f, 13.2f };
        for (int i = 0; i < fingerX.Length; i++)
        {
            float fx = cx + fingerX[i];
            FillCapsule(pixels, size, fx, 32f, fx, 32f + fingerH[i], 4.1f, fill, edge);
            FillCircle(pixels, size, fx, 32f + fingerH[i] - 1.2f, 4.3f, knuckle, edge);
        }
    }

    private static void DrawOneAngelWing(
        Color32[] pixels,
        int size,
        float cx,
        float cy,
        float side,
        Color32 fill,
        Color32 edge)
    {
        // 外側の大きな羽＋内側の小さな羽。side は左-1 / 右+1。
        FillRotatedEllipse(pixels, size, cx + side * 11f, cy + 6f, 16.5f, 8.2f, side * 38f, fill, edge);
        FillRotatedEllipse(pixels, size, cx + side * 13f, cy - 2f, 14.5f, 6.6f, side * 18f, fill, edge);
        FillRotatedEllipse(pixels, size, cx + side * 10f, cy - 9f, 11.5f, 5.4f, side * 2f, fill, edge);
    }

    private static void FillRotatedEllipse(
        Color32[] pixels,
        int size,
        float cx,
        float cy,
        float rx,
        float ry,
        float rotationDegrees,
        Color32 fill,
        Color32 edge)
    {
        float rad = rotationDegrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        float rx2 = rx * rx;
        float ry2 = ry * ry;
        if (rx2 < 0.001f || ry2 < 0.001f)
        {
            return;
        }

        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - rx - ry - 1f));
        int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(cx + rx + ry + 1f));
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - rx - ry - 1f));
        int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(cy + rx + ry + 1f));
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float lx = dx * cos + dy * sin;
                float ly = -dx * sin + dy * cos;
                float n = (lx * lx) / rx2 + (ly * ly) / ry2;
                if (n > 1f)
                {
                    continue;
                }

                pixels[y * size + x] = n > 0.78f ? edge : fill;
            }
        }
    }

    private static void Clear(Color32[] pixels)
    {
        Color32 clear = new Color32(0, 0, 0, 0);
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = clear;
        }
    }

    private static void FillCapsule(
        Color32[] pixels,
        int size,
        float x0,
        float y0,
        float x1,
        float y1,
        float radius,
        Color32 fill,
        Color32 edge)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        if (len < 0.001f)
        {
            return;
        }

        dx /= len;
        dy /= len;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x - x0;
                float py = y - y0;
                float t = Mathf.Clamp(px * dx + py * dy, 0f, len);
                float cx = x0 + dx * t;
                float cy = y0 + dy * t;
                float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (dist <= radius)
                {
                    pixels[y * size + x] = dist > radius - 1.5f ? edge : fill;
                }
            }
        }
    }

    private static void FillRing(
        Color32[] pixels,
        int size,
        float cx,
        float cy,
        float outer,
        float inner,
        Color32 fill,
        Color32 edge)
    {
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (dist > outer || dist < inner)
                {
                    continue;
                }

                bool onEdge = dist > outer - 1.6f || dist < inner + 1.6f;
                pixels[y * size + x] = onEdge ? edge : fill;
            }
        }
    }

    private static void FillCircle(
        Color32[] pixels,
        int size,
        float cx,
        float cy,
        float radius,
        Color32 fill,
        Color32 edge,
        bool cutout = false)
    {
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (dist > radius)
                {
                    continue;
                }

                pixels[y * size + x] = cutout
                    ? new Color32(0, 0, 0, 0)
                    : (dist > radius - 1.5f ? edge : fill);
            }
        }
    }

    private static void SetPixel(Color32[] pixels, int size, int x, int y, Color32 color)
    {
        if ((uint)x >= (uint)size || (uint)y >= (uint)size)
        {
            return;
        }

        pixels[y * size + x] = color;
    }
}
