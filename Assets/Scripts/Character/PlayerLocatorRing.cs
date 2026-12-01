using UnityEngine;

// 내 캐릭터 발밑에 원형 표시를 깔아 화면에서 내 위치를 바로 찾게 합니다.
// 연결: Tools > Game UI > Setup Player Ring (그림: Assets/Art/CharacterShadows/player-ring.png)
// 위치·크기는 발밑 그림자(CharacterGroundShadow) 기준이라 직업이 바뀌어도 발밑에 맞춰집니다.
[DisallowMultipleComponent, RequireComponent(typeof(CharacterGroundShadow))]
[DefaultExecutionOrder(401)] // 그림자(400) 다음
public sealed class PlayerLocatorRing : MonoBehaviour
{
    [SerializeField] private Sprite ringSprite;
    [SerializeField] private Material ringMaterial;
    [SerializeField] private Color color = new Color(0.35f, 1f, 0.45f, 1f);
    [Tooltip("발밑 그림자 너비 대비 원 너비")]
    [SerializeField, Min(0.1f)] private float widthScale = 1.6f;
    [Tooltip("원 세로/가로 비율 (작을수록 납작한 타원)")]
    [SerializeField, Range(0.2f, 1f)] private float aspect = 0.45f;
    [Tooltip("WorldGround 층 순서. 발밑 그림자(-3)보다 아래, 장애물 그림자(-5)보다 위")]
    [SerializeField] private int sortingOrder = -4;

    private CharacterGroundShadow shadow;
    private PlayerHealth health;
    private SpriteRenderer ring;

    private void Start()
    {
        if (ringSprite == null || ringMaterial == null)
        { Debug.LogError("Player ring: run Tools > Game UI > Setup Player Ring.", this); enabled = false; return; }
        shadow = GetComponent<CharacterGroundShadow>();
        health = GetComponent<PlayerHealth>();
        // 그림자와 같은 이유로 별도 오브젝트: 피격 깜빡임·캐릭터 크기 계산에 끼지 않게
        var go = new GameObject(name + " LocatorRing (Runtime)");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        ring = go.AddComponent<SpriteRenderer>();
        ring.sprite = ringSprite;
        ring.sharedMaterial = ringMaterial;
        Refresh();
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        if (ring == null) return;
        SpriteRenderer body = shadow.Target;
        bool visible = isActiveAndEnabled && body != null && body.enabled && body.gameObject.activeInHierarchy
                       && (health == null || !health.IsDead);
        ring.enabled = visible;
        if (!visible) return;

        Vector3 scale = body.transform.lossyScale;
        Vector2 foot = shadow.FootOffset;
        ring.transform.SetPositionAndRotation(
            body.transform.position + new Vector3(foot.x * Mathf.Abs(scale.x), foot.y * Mathf.Abs(scale.y), 0f),
            Quaternion.identity);
        float width = Mathf.Max(0.01f, shadow.Width * widthScale) * Mathf.Abs(scale.x);
        Vector3 size = ringSprite.bounds.size;
        ring.transform.localScale = new Vector3(width / size.x, width * aspect / size.y, 1f);
        ring.color = color;
        ring.sortingLayerName = "WorldGround";
        ring.sortingOrder = sortingOrder;
    }

    private void OnDisable() { if (ring != null) ring.enabled = false; }
    private void OnDestroy() { if (ring != null) Destroy(ring.gameObject); }
}
