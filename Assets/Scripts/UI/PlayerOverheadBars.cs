using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 내 캐릭터 머리 위에 체력바(숫자는 바 안), 그 바로 아래에 대쉬바(칸 나눔)를 띄웁니다. 브롤스타즈풍 둥근 바.
//   - 체력이 낮아지면 초록 → 노랑 → 빨강, 깎인 만큼 흰 잔상이 잠깐 남았다 줄어듦
//   - 대쉬 칸은 충전 중이면 옅게 차오르고, 다 차는 순간 하얗게 반짝임
// 게임 씬(GameSession이 있는 씬)에서 자동으로 생깁니다. 표시만 하고 게임 규칙은 안 바꿈.
// 기존 HUD(왼쪽 위 체력, SHIFT 슬롯)는 그대로 둡니다.
[DisallowMultipleComponent]
public class PlayerOverheadBars : MonoBehaviour
{
    [Header("크기 (1920x1080 기준 픽셀)")]
    [SerializeField] private Vector2 hpSize = new Vector2(90f, 12f);
    [SerializeField, Min(1f)] private float dashHeight = 6f;
    [SerializeField, Min(0f)] private float dashGap = 0f;      // 체력바와 대쉬바 사이 (0 = 바로 붙음)
    [SerializeField, Min(0f)] private float dashDivider = 1f;  // 대쉬 칸 사이 구분선 두께
    [SerializeField, Min(0f)] private float dashRadius = 3f;   // 대쉬바 바깥 모서리 반지름 (칸은 절반)
    [SerializeField, Min(0f)] private float borderSize = 2f;   // 검은 테두리 두께
    [SerializeField, Range(8, 40)] private int numberSize = 14;
    [Tooltip("머리 위로 띄우는 간격 (월드 유닛)")]
    [SerializeField, Min(0f)] private float headGap = 0.08f;

    [Header("체력 색 (비율 50% 이상 → 25% → 0%)")]
    [SerializeField] private Color hpHighColor = new Color(0.3f, 0.9f, 0.35f);
    [SerializeField] private Color hpMidColor = new Color(1f, 0.85f, 0.2f);
    [SerializeField] private Color hpLowColor = new Color(0.95f, 0.25f, 0.2f);
    [SerializeField] private Color trailColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("맞은 뒤 흰 잔상이 그대로 머무는 시간(초)")]
    [SerializeField, Min(0f)] private float trailDelay = 0.1f;
    [Tooltip("흰 잔상이 줄어드는 속도 (초당, 전체 바 대비 비율)")]
    [SerializeField, Min(0.01f)] private float trailSpeed = 3f;

    [Header("대쉬 색")]
    [SerializeField] private Color dashColor = new Color(1f, 0.55f, 0.15f);
    [SerializeField] private Color dashChargingColor = new Color(1f, 0.55f, 0.15f, 0.45f);
    [Tooltip("칸이 다 찼을 때 하얗게 반짝이는 시간(초)")]
    [SerializeField, Min(0.01f)] private float flashSeconds = 0.25f;

    [Header("바탕")]
    [SerializeField] private Color borderColor = new Color(0f, 0f, 0f, 0.85f);
    [SerializeField] private Color backColor = new Color(0.15f, 0.15f, 0.18f, 0.9f);

    [Tooltip("비워두면 맑은 고딕 등 PC 기본 폰트")]
    [SerializeField] private Font font;

    // ───────── 자동 설치 (MobHealthBars와 같은 방식) ─────────
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        EnsureInstalled();
    }

    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => EnsureInstalled();

    private static void EnsureInstalled()
    {
        if (FindAnyObjectByType<GameSession>() == null) return;
        if (FindAnyObjectByType<PlayerOverheadBars>() != null) return;
        new GameObject("PlayerOverheadBars (auto)").AddComponent<PlayerOverheadBars>();
    }

    // 둥근 모서리 텍스처: 반지름 = Corner(px). Sliced Image로 늘려도 모서리 모양 유지
    private const int TexSize = 32, Corner = 12;

    private class DashCell { public RectTransform clip; public Image fill; public float flash; }

    private GameObject canvasObject;
    private RectTransform canvasRect, root, hpClip, trailClip, dashFrame;
    private Image hpFill;
    private Text number;
    private Font runtimeFont;
    private Texture2D roundTexture;
    private Sprite roundSprite;
    private readonly List<DashCell> cells = new List<DashCell>();
    private PlayerHealth player;
    private PlayerMovement movement;
    private SpriteRenderer body;
    private int shownHp = int.MinValue, lastCharges = -1;
    private float trailRatio = 1f, trailWait;

    private void Awake()
    {
        if (font == null)
        {
            runtimeFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 32);
            font = runtimeFont;
        }
        BuildRoundSprite();

        canvasObject = new GameObject("PlayerOverheadCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 6; // 데미지 숫자(7)·HUD(10) 아래 → 일시정지/Tab 창이 덮음
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = (RectTransform)canvasObject.transform;

        // root 기준점 = 머리 위 한 점. 아래에서부터 대쉬바 → 체력바 순서로 쌓음
        root = NewRect("PlayerBars", canvasRect, new Vector2(0.5f, 0f));
        root.sizeDelta = Vector2.zero;

        // 체력바: 테두리 → 바탕 → 흰 잔상(잘라내기) → 채움(잘라내기) → 숫자
        float hpBottom = dashHeight + borderSize * 2f + dashGap;
        RectTransform frame = NewRect("HpBorder", root, new Vector2(0.5f, 0f));
        frame.sizeDelta = hpSize + Vector2.one * borderSize * 2f;
        frame.anchoredPosition = new Vector2(0f, hpBottom);
        Rounded(frame, borderColor, frame.sizeDelta.y * 0.5f); // 체력바는 캡슐 모양
        RectTransform track = NewRect("HpBack", frame, new Vector2(0.5f, 0.5f));
        track.sizeDelta = hpSize;
        Rounded(track, backColor, hpSize.y * 0.5f);
        trailClip = Clip("HpTrail", track, hpSize, hpSize.y * 0.5f, out Image trail);
        trail.color = trailColor;
        hpClip = Clip("HpFill", track, hpSize, hpSize.y * 0.5f, out hpFill);

        // 숫자: 테두리 위쪽 선 정가운데에 걸침 (세로 중심 = 위쪽 테두리). 마지막에 붙여 바 위에 그려짐
        var numberRect = new GameObject("HpNumber", typeof(RectTransform)).GetComponent<RectTransform>();
        numberRect.SetParent(frame, false);
        numberRect.anchorMin = numberRect.anchorMax = new Vector2(0.5f, 1f);
        numberRect.pivot = new Vector2(0.5f, 0.5f);
        numberRect.sizeDelta = new Vector2(hpSize.x, numberSize + 6f);
        numberRect.anchoredPosition = Vector2.zero;
        number = numberRect.gameObject.AddComponent<Text>();
        number.font = font;
        number.fontSize = numberSize;
        number.fontStyle = FontStyle.Bold;
        number.alignment = TextAnchor.MiddleCenter;
        number.color = Color.white;
        number.raycastTarget = false;
        number.horizontalOverflow = HorizontalWrapMode.Overflow;
        number.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = numberRect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        root.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (!FindPlayer() || player.IsDead) { Show(false); return; }
        Camera cam = GameCamera.Get();
        if (cam == null) cam = Camera.main;
        if (cam == null) { Show(false); return; }

        // 머리 높이: 스프라이트 캔버스 위쪽 끝 (모션 프레임마다 캔버스 크기가 같아 흔들리지 않음)
        Vector3 head = body.transform.position;
        if (body.sprite != null) head.y += body.sprite.bounds.max.y * Mathf.Abs(body.transform.lossyScale.y);
        head.y += headGap;
        Vector3 screen = cam.WorldToScreenPoint(head);
        if (screen.z < 0f) { Show(false); return; }
        Show(true);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
        root.anchoredPosition = local + new Vector2(0f, canvasRect.rect.height * 0.5f); // root 앵커가 화면 아래 가운데

        UpdateHealth();
        UpdateDash();
    }

    private void UpdateHealth()
    {
        int max = Mathf.Max(1, player.MaxHealth), hp = Mathf.Clamp(player.CurrentHealth, 0, max);
        float ratio = (float)hp / max;
        if (hp != shownHp)
        {
            if (shownHp == int.MinValue) trailRatio = ratio;               // 처음엔 잔상 없음
            else if (hp < shownHp) trailWait = trailDelay;                 // 맞음 → 잔상 잠깐 유지
            shownHp = hp;
            number.text = hp.ToString();
        }
        // 흰 잔상: 회복이면 바로 맞추고, 줄었으면 잠깐 기다렸다 따라 내려옴 (게임 시간 기준)
        if (trailRatio <= ratio) trailRatio = ratio;
        else if (trailWait > 0f) trailWait -= Time.deltaTime;
        else trailRatio = Mathf.MoveTowards(trailRatio, ratio, trailSpeed * Time.deltaTime);

        hpClip.sizeDelta = new Vector2(hpSize.x * ratio, hpSize.y);
        trailClip.sizeDelta = new Vector2(hpSize.x * trailRatio, hpSize.y);
        hpFill.color = ratio >= 0.5f ? hpHighColor
            : ratio >= 0.25f ? Color.Lerp(hpMidColor, hpHighColor, (ratio - 0.25f) / 0.25f)
            : Color.Lerp(hpLowColor, hpMidColor, ratio / 0.25f);
    }

    private void UpdateDash()
    {
        if (movement == null) { if (cells.Count > 0) BuildDash(0); return; }
        int max = movement.MaxDashCharges;
        if (cells.Count != max) BuildDash(max);
        int charges = movement.DashCharges;
        // 칸이 늘어난 순간 → 새로 찬 칸 반짝임 (처음 한 번은 제외)
        if (lastCharges >= 0)
            for (int i = lastCharges; i < charges && i < cells.Count; i++) cells[i].flash = flashSeconds;
        lastCharges = charges;

        float progress = Mathf.Clamp01(1f - movement.DashRechargeRemaining / movement.DashRechargeDuration);
        float width = CellWidth(max);
        for (int i = 0; i < cells.Count; i++)
        {
            DashCell c = cells[i];
            float fill = i < charges ? 1f : i == charges ? progress : 0f;
            c.clip.sizeDelta = new Vector2(width * fill, dashHeight);
            Color color = i < charges ? dashColor : dashChargingColor;
            if (c.flash > 0f)
            {
                c.flash -= Time.deltaTime;
                color = Color.Lerp(dashColor, Color.white, Mathf.Clamp01(c.flash / flashSeconds));
            }
            c.fill.color = color;
        }
    }

    // 대쉬바: 체력바 테두리와 같은 너비의 테두리 하나 안에 칸들을 빈틈없이 붙임 (칸 사이는 얇은 구분선만)
    private float CellWidth(int count) => count <= 0 ? 0f : Mathf.Max(0f, (hpSize.x - dashDivider * (count - 1)) / count);

    private void BuildDash(int count)
    {
        if (dashFrame != null) Destroy(dashFrame.gameObject);
        cells.Clear();
        if (count <= 0) return;
        dashFrame = NewRect("DashBorder", root, new Vector2(0.5f, 0f));
        dashFrame.sizeDelta = new Vector2(hpSize.x, dashHeight) + Vector2.one * borderSize * 2f;
        Rounded(dashFrame, borderColor, dashRadius);
        float width = CellWidth(count), cellRadius = dashRadius * 0.5f;
        for (int i = 0; i < count; i++)
        {
            RectTransform back = NewRect("Dash" + i, dashFrame, new Vector2(0f, 0.5f));
            back.sizeDelta = new Vector2(width, dashHeight);
            back.anchoredPosition = new Vector2(borderSize + i * (width + dashDivider), 0f);
            Rounded(back, backColor, cellRadius);
            RectTransform clip = Clip("Fill", back, back.sizeDelta, cellRadius, out Image fill);
            cells.Add(new DashCell { clip = clip, fill = fill });
        }
    }

    private bool FindPlayer()
    {
        if (player == null)
        {
            player = GameSession.Instance != null ? GameSession.Instance.Player : null;
            if (player == null) return false;
            movement = player.GetComponent<PlayerMovement>();
            body = player.GetComponent<SpriteRenderer>();
        }
        return body != null && player.isActiveAndEnabled;
    }

    private void Show(bool visible)
    {
        if (root != null && root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
    }

    // 왼쪽 끝 기준으로 너비만 바뀌는 잘라내기 상자 + 그 안에 항상 전체 너비로 그려지는 둥근 바
    // → 체력이 아주 적어도 모서리가 찌그러지지 않음
    private RectTransform Clip(string name, RectTransform parent, Vector2 size, float radius, out Image bar)
    {
        RectTransform clip = NewRect(name, parent, new Vector2(0f, 0.5f));
        clip.sizeDelta = size;
        clip.gameObject.AddComponent<RectMask2D>();
        RectTransform inner = NewRect("Bar", clip, new Vector2(0f, 0.5f));
        inner.sizeDelta = size;
        bar = Rounded(inner, Color.white, radius);
        return clip;
    }

    // pivot = anchor 같은 점에 붙는 RectTransform (부모의 그 점 기준으로 위치 지정)
    private static RectTransform NewRect(string name, Transform parent, Vector2 pivot)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = pivot;
        return rect;
    }

    // 모서리 반지름(캔버스 픽셀)을 지정한 둥근 Sliced 이미지. 반지름 = 높이/2 이면 캡슐 모양
    private Image Rounded(RectTransform rect, Color color, float radius)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = roundSprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = Corner / Mathf.Max(0.5f, radius); // 캔버스 100 PPU 기준: 모서리 = Corner / 배율
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private void BuildRoundSprite()
    {
        roundTexture = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "OverheadBarRound" };
        var pixels = new Color32[TexSize * TexSize];
        float half = TexSize * 0.5f;
        for (int y = 0; y < TexSize; y++)
            for (int x = 0; x < TexSize; x++)
            {
                // 둥근 사각형까지의 거리(px): 안쪽 음수, 바깥 양수 → 경계 1px만 반투명
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - (half - Corner), 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - (half - Corner), 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - Corner;
                pixels[y * TexSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - d) * 255f));
            }
        roundTexture.SetPixels32(pixels);
        roundTexture.Apply(false, true);
        roundSprite = Sprite.Create(roundTexture, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(Corner, Corner, Corner, Corner));
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
        if (runtimeFont != null) Destroy(runtimeFont);
        if (roundSprite != null) Destroy(roundSprite);
        if (roundTexture != null) Destroy(roundTexture);
    }
}
