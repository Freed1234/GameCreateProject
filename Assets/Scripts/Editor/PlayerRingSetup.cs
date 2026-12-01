#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 플레이어 발밑 원형 표시(PlayerLocatorRing)를 만들고 연결합니다. 여러 번 실행해도 결과가 같습니다.
// player-ring.png가 이미 있으면 덮어쓰지 않으므로, 그림을 바꾸려면 PNG만 교체하면 됩니다.
public static class PlayerRingSetup
{
    const string Root = "Assets/Art/CharacterShadows";
    const string RingPath = Root + "/player-ring.png";
    const string MaterialPath = Root + "/GroundShadow.mat";
    const int Size = 128;

    [MenuItem("Tools/Game UI/Setup Player Ring")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Play 모드를 종료해주세요.");
        Scene scene = SceneManager.GetActiveScene();
        var players = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerHealth>(true)).ToArray();
        if (players.Length != 1) throw new InvalidOperationException("Player가 하나 있는 게임 씬을 여세요.");
        var player = players[0].gameObject;
        if (player.GetComponent<CharacterGroundShadow>() == null)
            throw new InvalidOperationException("Tools > Game UI > Setup Character Shadows를 먼저 실행해주세요.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null) throw new InvalidOperationException(MaterialPath + "가 없습니다. Setup Character Shadows를 먼저 실행해주세요.");

        Directory.CreateDirectory(Root);
        if (!File.Exists(RingPath))
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dx = (x + .5f) / Size * 2f - 1f, dy = (y + .5f) / Size * 2f - 1f;
                    pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(RingAlpha(Mathf.Sqrt(dx * dx + dy * dy)) * 255f));
                }
            texture.SetPixels32(pixels); texture.Apply();
            File.WriteAllBytes(RingPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.Refresh();
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(RingPath);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = Size; importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed; importer.mipmapEnabled = false; importer.alphaIsTransparency = true;
        var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings); settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings); importer.SaveAndReimport();
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RingPath);

        var ring = player.GetComponent<PlayerLocatorRing>();
        if (ring == null) ring = Undo.AddComponent<PlayerLocatorRing>(player);
        var so = new SerializedObject(ring);
        so.FindProperty("ringSprite").objectReferenceValue = sprite;
        so.FindProperty("ringMaterial").objectReferenceValue = material;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(ring);
        EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
        Debug.Log("PLAYER_RING_OK: 플레이어에 원형 표시를 연결했습니다. 씬을 저장해주세요.");
    }

    // r: 중심 0 ~ 바깥 경계 1. 테두리는 불투명, 안쪽은 옅게, 경계는 약 1.5px 부드럽게.
    // (Mathf.SmoothStep은 from/to 보간이라 0~1 구간으로 바꾼 t를 넣어야 함)
    public static float RingAlpha(float r)
    {
        const float rim = .12f, fill = .25f, edge = 1.5f / (Size * .5f);
        float outer = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - edge, 1f, r));
        float inRim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - rim - edge, 1f - rim, r));
        return Mathf.Lerp(fill, 1f, inRim) * outer;
    }
}
#endif
