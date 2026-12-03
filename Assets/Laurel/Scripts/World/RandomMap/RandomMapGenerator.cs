using UnityEngine;
using UnityEngine.Tilemaps;

namespace Laurel
{
    /// <summary>
    /// 랜덤 맵 씬(RandomMap_Test)의 생성기. 씬이 열릴 때마다(Start) 시드를 정해 RandomMapAlgorithm 으로 맵을 만들고
    /// 기존 32px Rule Tile 로 Tilemap 을 칠한 뒤, 플레이어·복귀 포탈·카메라·배경을 배치한다.
    /// - 시드: 포탈이 넘겨 준 시드(PortalTravel.PendingSeed) → 없으면 설정의 고정 시드 또는 새 시드
    /// - 다시 만들 때(Regenerate) 이전 타일·생성 오브젝트를 모두 지운다. 씬을 떠나면 씬과 함께 사라진다
    /// - 카메라: 기존 CameraRig 로 플레이어를 따라가고 맵 범위 밖은 비추지 않는다
    /// </summary>
    [DefaultExecutionOrder(100)] // CameraRig(카메라 이동) 다음에 배경 위치를 맞춘다
    public class RandomMapGenerator : MonoBehaviour
    {
        public RandomMapSettings settings;
        public bool autoGenerateOnStart = true;
        public Tilemap tilemap;
        public TileBase terrainTile;
        [Header("뒤쪽 장식 타일맵 (발판과 땅 사이 채움)")]
        public Tilemap backTilemap;
        public TileBase[] backFillTiles;
        public int backTilemapSortingOrder = -5;
        [Header("원경 배경 데코 (pjs/back_deco: [0]산1, [1]구름1, [2]구름2, [3]산2, [4]먼 숲)")]
        public Sprite[] backBackdropSprites;
        [Tooltip("씬에 있는 플레이어 (ProceduralCharacter 프리팹 인스턴스). 비우면 씬에서 찾는다")]
        public Transform player;
        public ScenePortal returnPortal;
        [Tooltip("비워 두면 Main Camera 에 실행 중에 붙인다. CameraRig 는 Fx.cs 안에 있어(파일명≠클래스명) 씬에 저장되지 않으므로 본편 GameRoot 처럼 런타임에 붙인다")]
        public CameraRig cameraRig;
        [Tooltip("튜토리얼 보스맵과 같은 크기 (화면 세로 절반, 유닛). 플레이어 키 ≈ 화면의 4.6%")]
        public float cameraSize = 10.5f;
        [Tooltip("맵 위쪽 보이지 않는 천장 (플레이어가 화면 밖으로 날아가지 않게)")]
        public BoxCollider2D ceiling;

        [Header("배경 (1스테이지 배경, 카메라를 일부 따라가는 원경)")]
        public Transform backdropRoot;
        public SpriteRenderer backdropImage, skyFill, groundFill, skyBlend, groundBlend;
        [Range(0f, 1f)] public float parallax = 0.8f;
        public float skyFade = 1.5f, groundFade = 2f;
        [Range(0.2f, 1f)] public float backdropDarkness = 0.56f;
        [Range(0.2f, 1f)] public float parallaxDarkness = 0.54f;

        [Header("화면 밖 채움 (Rule Tile 가장자리가 보이지 않게 맵 바깥까지 지형을 이어 그린다)")]
        public int outsidePadding = 6;

        [Header("결과 (읽기 전용)")]
        public int lastSeed;
        public int generationCount;
        public RandomMapData Data { get; private set; }

        private float backdropWidth;
        private readonly SpriteRenderer[] cloudLayers = new SpriteRenderer[4];
        private static readonly string[] CloudLayerPaths =
        {
            "LaurelMap/SkyLayers/sky_0_backdrop",
            "LaurelMap/SkyLayers/sky_1_cloud_far",
            "LaurelMap/SkyLayers/sky_2_cloud_mid",
            "LaurelMap/SkyLayers/sky_3_cloud_near",
        };
        private static readonly float[] CloudParallaxOffsets = { 0.08f, 0.03f, -0.04f, -0.11f };
        private static readonly float[] CloudLayerScales = { 1.00f, 1.04f, 1.09f, 1.15f };
        private float baseBackdropScale = 1f;
        private Vector2 baseBackdropPivotOff;

        private void Start()
        {
            if (!autoGenerateOnStart) return;
            if (player == null)
            {
                var c = FindAnyObjectByType<Procedural2D.ProceduralCharacterController>();
                if (c != null) player = c.transform;
            }
            if (cameraRig == null)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    cameraRig = cam.GetComponent<CameraRig>();
                    if (cameraRig == null) cameraRig = cam.gameObject.AddComponent<CameraRig>();
                }
            }
            int seed;
            if (PortalTravel.PendingSeed.HasValue) { seed = PortalTravel.PendingSeed.Value; PortalTravel.PendingSeed = null; }
            else seed = settings != null && settings.useFixedSeed ? settings.fixedSeed : PortalTravel.NewSeed();
            Generate(seed);
        }

        [ContextMenu("새 시드로 다시 생성 (Play 중)")]
        private void RegenerateNewSeed() { if (Application.isPlaying) Generate(PortalTravel.NewSeed()); }

        [ContextMenu("같은 시드로 다시 생성 (Play 중)")]
        private void RegenerateSameSeed() { if (Application.isPlaying) Generate(lastSeed); }

        /// <summary>상점 노드용: 랜덤 지형과 양쪽 벽 타일맵 없이 평지 바닥만 만든다.</summary>
        public void GenerateFlatShop(int width = 36, int height = 16)
        {
            Clear();
            generationCount++;
            const int floorY = 2;

            var d = new RandomMapData { width = width, height = height, solid = new bool[width, height] };
            for (int x = 0; x < width; x++)
                for (int y = 0; y < floorY; y++)
                    d.solid[x, y] = true;

            d.spawn = new Vector2Int(2, floorY);
            d.portal = new Vector2Int(width - 3, floorY);
            Data = d;
            PaintFlatFloor(d, floorY);

            ScenePortal.PlaceAtPortal(player, new Vector2(d.spawn.x + 0.5f, d.spawn.y));
            if (player != null)
            {
                var ctrl = player.GetComponent<Procedural2D.ProceduralCharacterController>();
                if (ctrl != null) ctrl.inputEnabled = true;
            }
            if (ceiling != null)
            {
                ceiling.transform.position = new Vector3(d.width * 0.5f, d.height + 1f, 0f);
                ceiling.size = new Vector2(d.width + 20f, 2f);
            }
            LayoutBackdrop();
        }

        private void PaintFlatFloor(RandomMapData d, int floorY)
        {
            if (tilemap == null || terrainTile == null) return;
            int pad = Mathf.Max(2, outsidePadding);
            var positions = new System.Collections.Generic.List<Vector3Int>();
            for (int x = -pad; x < d.width + pad; x++)
                for (int y = -pad; y < floorY; y++)
                    positions.Add(new Vector3Int(x, y, 0));

            var tiles = new TileBase[positions.Count];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = terrainTile;
            tilemap.SetTiles(positions.ToArray(), tiles);
            tilemap.RefreshAllTiles();
        }

        /// <summary>이전 맵을 지우고 seed 로 새 맵을 만든다</summary>
        public void Generate(int seed)
        {
            Clear();
            lastSeed = seed;
            generationCount++;
            var d = RandomMapAlgorithm.Generate(settings, seed);
            Data = d;
            Paint(d);
            PaintBackBetweenPlatformsAndGround(d, seed);
            SpawnDecors(d, seed);
            SpawnBackDecors(d, seed);

            // 플레이어: 시작 칸 위 (벽·지형 안이 아님을 알고리즘이 보장)
            ScenePortal.PlaceAtPortal(player, new Vector2(d.spawn.x + 0.5f, d.spawn.y));
            if (player != null)
            {
                var ctrl = player.GetComponent<Procedural2D.ProceduralCharacterController>();
                if (ctrl != null) ctrl.inputEnabled = true;
            }
            // 복귀 포탈: 시작 지점과 서로 오갈 수 있는 가장 먼 평지
            if (returnPortal != null)
            {
                bool ok = d.portal.x >= 0;
                returnPortal.gameObject.SetActive(ok);
                if (ok) returnPortal.transform.position = new Vector3(d.portal.x + 0.5f, d.portal.y, 0f);
                else Debug.LogWarning($"[RandomMap] 시드 {seed}: 복귀 포탈 자리를 찾지 못했습니다. 시작 지점 옆에 둡니다.");
                if (!ok) { returnPortal.gameObject.SetActive(true); returnPortal.transform.position = new Vector3(d.spawn.x + 3.5f, d.spawn.y, 0f); }
            }

            var bounds = new Rect(0f, 0f, d.width, d.height);
            if (ceiling != null)
            {
                ceiling.transform.position = new Vector3(d.width * 0.5f, d.height + 1f, 0f);
                ceiling.size = new Vector2(d.width + 20f, 2f);
            }
            if (cameraRig != null)
            {
                cameraRig.Init();
                cameraRig.target = player;
                cameraRig.followY = true;
                cameraRig.playSize = cameraSize;
                cameraRig.Setup(bounds, cameraSize, skyFill != null ? skyFill.color : Color.gray);
            }
            LayoutBackdrop();
            EnsureTileOutlineMaterial();
            Debug.Log($"[RandomMap] 생성 #{generationCount} 시드 {seed} (사용 시드 {d.usedSeed}, 시도 {d.attempts}) 크기 {d.width}×{d.height} 발판 {d.platforms.Count} (도달 불가로 제거 {d.removedPlatforms}) 시작 {d.spawn} 포탈 {d.portal}");
        }

        public static bool TileOutlineEnabled { get; private set; } = true;
        public static int TileOutlineThickness { get; private set; } = 1;
        public static float TileOutlineAlpha { get; private set; } = 1f;
        private static Material s_tileOutlineMat;

        private static void SyncTileOutlineGlobals()
        {
            Shader.SetGlobalFloat("_LaurelTileOutline", TileOutlineEnabled ? 1f : 0f);
            Shader.SetGlobalFloat("_LaurelTileOutlineThickness", TileOutlineThickness);
            Shader.SetGlobalFloat("_LaurelTileOutlineAlpha", TileOutlineAlpha);
        }

        public static void SetTileOutlineEnabled(bool enabled)
        {
            TileOutlineEnabled = enabled;
            SyncTileOutlineGlobals();
        }

        public static void SetTileOutlineThickness(int thickness)
        {
            TileOutlineThickness = Mathf.Clamp(thickness, 1, 3);
            SyncTileOutlineGlobals();
        }

        public static void SetTileOutlineAlpha(float alpha)
        {
            TileOutlineAlpha = Mathf.Clamp(alpha, 0.2f, 1f);
            SyncTileOutlineGlobals();
        }

        private void EnsureTileOutlineMaterial()
        {
            SyncTileOutlineGlobals();
            if (tilemap == null) return;
            var tr = tilemap.GetComponent<TilemapRenderer>();
            if (tr == null) return;
            if (s_tileOutlineMat == null)
            {
                var sh = Shader.Find("Laurel/TilemapOutline");
                if (sh == null) sh = Resources.Load<Shader>("LaurelFx/TilemapOutline");
                if (sh == null) return;
                s_tileOutlineMat = new Material(sh);
            }
            if (tr.sharedMaterial != s_tileOutlineMat)
                tr.sharedMaterial = s_tileOutlineMat;
        }

        /// <summary>이전에 만든 타일·데이터를 지운다</summary>
        public void Clear()
        {
            if (tilemap != null) tilemap.ClearAllTiles();
            if (backTilemap != null) backTilemap.ClearAllTiles();
            ClearDecors();
            ClearBackDecors();
            Data = null;
        }

        private void EnsureBackTilemap()
        {
            if (backTilemap != null) return;
            var gridGo = new GameObject("BackGrid");
            var grid = gridGo.AddComponent<Grid>();
            if (tilemap != null && tilemap.layoutGrid != null)
            {
                grid.cellSize = tilemap.layoutGrid.cellSize;
                grid.cellGap = tilemap.layoutGrid.cellGap;
                grid.cellLayout = tilemap.layoutGrid.cellLayout;
                gridGo.transform.position = tilemap.layoutGrid.transform.position + new Vector3(0f, grid.cellSize.y * 0.5f, 0f);
            }
            else
            {
                gridGo.transform.position = new Vector3(0f, 0.5f, 0f);
            }

            var tmGo = new GameObject("Back_Tilemap");
            tmGo.transform.SetParent(gridGo.transform, false);
            backTilemap = tmGo.AddComponent<Tilemap>();
            var tr = tmGo.AddComponent<TilemapRenderer>();
            tr.sortingOrder = backTilemapSortingOrder;
            var mainTr = tilemap != null ? tilemap.GetComponent<TilemapRenderer>() : null;
            if (mainTr != null)
            {
                tr.sharedMaterial = mainTr.sharedMaterial;
                tr.sortingLayerID = mainTr.sortingLayerID;
            }
        }

        private void PaintBackBetweenPlatformsAndGround(RandomMapData d, int seed)
        {
            if (d == null || d.platforms == null || d.platforms.Count == 0) return;
            if (backFillTiles == null || backFillTiles.Length == 0) return;
            EnsureBackTilemap();
            if (backTilemap == null) return;

            var rng = new System.Random(seed ^ 0x72A13B);
            var positions = new System.Collections.Generic.List<Vector3Int>();
            var tiles = new System.Collections.Generic.List<TileBase>();
            var visited = new System.Collections.Generic.HashSet<Vector3Int>();

            EnsureBackEdgeTiles();

            for (int i = 0; i < d.platforms.Count; i++)
            {
                var r = d.platforms[i];
                for (int x = r.xMin + 1; x < r.xMax - 1; x++)
                {
                    if (x < 0 || x >= d.width) continue;
                    bool hitSolidBelow = false;
                    for (int y = r.yMin; y >= 0; y--)
                    {
                        var cell = new Vector3Int(x, y, 0);
                        if (visited.Add(cell))
                        {
                            var t = backFillTiles[rng.Next(backFillTiles.Length)];
                            if (t != null)
                            {
                                positions.Add(cell);
                                tiles.Add(t);
                            }
                        }
                        if (hitSolidBelow) break;
                        if (y < r.yMin && d.solid[x, y]) hitSolidBelow = true; // 땅 속으로 1칸 더 내려 채움
                    }
                }

                // 좌우 모서리 구불구불한 흙 직각삼각형 보강 (+0.5칸 올라간 그리드 기준, 발판 아래/땅 위와 이음매 없이 연결)
                AddEdgeCorner(d, r.xMin, r.yMin - 1, true, true, backEdgeTopLeft, visited, positions, tiles);
                AddEdgeCorner(d, r.xMax - 1, r.yMin - 1, false, true, backEdgeTopRight, visited, positions, tiles);
                AddBottomEdgeCorner(d, r.xMin, r.yMin - 1, backEdgeBottomLeft, visited, positions, tiles);
                AddBottomEdgeCorner(d, r.xMax - 1, r.yMin - 1, backEdgeBottomRight, visited, positions, tiles);
            }

            if (positions.Count > 0)
            {
                backTilemap.SetTiles(positions.ToArray(), tiles.ToArray());
                backTilemap.RefreshAllTiles();
            }
        }

        private static TileBase backEdgeTopLeft, backEdgeTopRight, backEdgeBottomLeft, backEdgeBottomRight;

        private static void EnsureBackEdgeTiles()
        {
            if (backEdgeTopLeft != null) return;
            backEdgeTopLeft     = CreateWavyTriangleTile(true, true, 101);
            backEdgeTopRight    = CreateWavyTriangleTile(false, true, 202);
            backEdgeBottomLeft  = CreateWavyTriangleTile(true, false, 303);
            backEdgeBottomRight = CreateWavyTriangleTile(false, false, 404);
        }

        private static TileBase CreateWavyTriangleTile(bool leftEdge, bool topCorner, int seed)
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[s * s];
            var cDark = new Color32(16, 14, 0, 255);
            var cSpeck = new Color32(51, 39, 15, 255);
            var cRimDark = new Color32(91, 68, 48, 255);
            var cRimLight = new Color32(116, 86, 64, 255);
            var rng = new System.Random(seed);

            for (int y = 0; y < s; y++)
            {
                float ny = (y + 0.5f) / s;
                // 끝단(ny=0,1)에서는 0으로 수렴해 인접 타일과 분리되지 않게 연결
                float taper = Mathf.Sin(ny * Mathf.PI);
                float wave = (Mathf.Sin(ny * Mathf.PI * 3.0f + seed) * 0.06f + Mathf.Sin(ny * Mathf.PI * 6.0f) * 0.03f) * taper;
                for (int x = 0; x < s; x++)
                {
                    float nx = (x + 0.5f) / s;
                    // 바깥쪽 끝부분(0~0.16)은 잘라내어 타일이 옆으로 뾰족하게 삐져나오지 않게 함
                    float baseThresh = topCorner ? (1f - ny * 0.84f) : (0.16f + ny * 0.84f);
                    float thresh = Mathf.Clamp01(baseThresh + wave);
                    float distIn = leftEdge ? (nx - thresh) : ((1f - thresh) - nx);

                    if (distIn < 0f)
                    {
                        px[y * s + x] = new Color32(0, 0, 0, 0);
                    }
                    else if (distIn < 0.09f)
                    {
                        px[y * s + x] = rng.Next(3) == 0 ? cRimLight : cRimDark;
                    }
                    else if (distIn < 0.18f)
                    {
                        px[y * s + x] = rng.Next(2) == 0 ? cRimDark : cSpeck;
                    }
                    else
                    {
                        px[y * s + x] = rng.Next(18) == 0 ? cSpeck : cDark;
                    }
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            var spr = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.sprite = spr;
            tile.colliderType = Tile.ColliderType.None;
            return tile;
        }

        private static void AddEdgeCorner(RandomMapData d, int x, int y, bool _1, bool _2, TileBase tile,
            System.Collections.Generic.HashSet<Vector3Int> visited,
            System.Collections.Generic.List<Vector3Int> positions,
            System.Collections.Generic.List<TileBase> tiles)
        {
            if (x < 0 || x >= d.width || y < 0 || y >= d.height || d.solid[x, y] || tile == null) return;
            var cell = new Vector3Int(x, y, 0);
            if (!visited.Add(cell)) return;
            positions.Add(cell);
            tiles.Add(tile);
        }

        private static void AddBottomEdgeCorner(RandomMapData d, int x, int startY, TileBase tile,
            System.Collections.Generic.HashSet<Vector3Int> visited,
            System.Collections.Generic.List<Vector3Int> positions,
            System.Collections.Generic.List<TileBase> tiles)
        {
            if (x < 0 || x >= d.width || tile == null) return;
            for (int y = startY; y >= 1; y--)
            {
                if (d.solid[x, y - 1] && !d.solid[x, y])
                {
                    if (y == startY) return; // 높이 1칸 간격이면 위쪽 코너와 겹치므로 생략
                    int targetY = Mathf.Max(0, y - 1); // 한 타일 낮춰서 +0.5 오프셋 기준 땅에 자연스럽게 묻히게 함
                    var cell = new Vector3Int(x, targetY, 0);
                    if (visited.Add(cell))
                    {
                        positions.Add(cell);
                        tiles.Add(tile);
                    }
                    return;
                }
                if (d.solid[x, y]) return;
            }
        }

        private Transform decorRoot;
        private static readonly System.Collections.Generic.Dictionary<string, Sprite> decorSpriteCache = new System.Collections.Generic.Dictionary<string, Sprite>();

        private void ClearDecors()
        {
            if (decorRoot != null)
            {
                Destroy(decorRoot.gameObject);
                decorRoot = null;
            }
        }

        private static Sprite LoadDecorSprite(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (decorSpriteCache.TryGetValue(resourcePath, out var cached) && cached != null) return cached;
            var spr = Resources.Load<Sprite>(resourcePath);
            if (spr == null)
            {
                var tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    tex.filterMode = FilterMode.Point;
                    spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 100f, 0, SpriteMeshType.FullRect);
                }
            }
            if (spr != null) decorSpriteCache[resourcePath] = spr;
            return spr;
        }

        private void SpawnDecors(RandomMapData d, int seed)
        {
            ClearDecors();
            DB.EnsureLoaded();
            if (d == null || DB.Decors == null || DB.Decors.Count == 0) return;

            var goRoot = new GameObject("MapDecors");
            goRoot.transform.SetParent(transform, false);
            decorRoot = goRoot.transform;

            var rng = new System.Random(seed ^ 0x51F2A9);
            int wall = settings != null ? settings.wallThickness : 2;
            var placed = new System.Collections.Generic.List<Vector2>();
            var candidates = new System.Collections.Generic.List<DecorDef>();

            for (int y = 1; y < d.height - 1; y++)
            {
                for (int x = wall + 1; x < d.width - wall - 1; x++)
                {
                    if (!d.solid[x, y - 1] || d.solid[x, y] || d.solid[x, y + 1]) continue;
                    if (Mathf.Abs(x - d.spawn.x) <= 2.5f && Mathf.Abs(y - d.spawn.y) <= 2f) continue;
                    if (d.portal.x >= 0 && Mathf.Abs(x - d.portal.x) <= 2.5f && Mathf.Abs(y - d.portal.y) <= 2f) continue;

                    // 연속 평지 폭 계산
                    int left = 0, right = 0;
                    while (x - left - 1 >= wall && d.solid[x - left - 1, y - 1] && !d.solid[x - left - 1, y]) left++;
                    while (x + right + 1 < d.width - wall && d.solid[x + right + 1, y - 1] && !d.solid[x + right + 1, y]) right++;
                    int flatSpan = 1 + left + right;
                    if (left < 1 || right < 1) continue; // 절벽 끝 1칸은 건너뜀

                    if (rng.NextDouble() > 0.40) continue;

                    candidates.Clear();
                    float totalWeight = 0f;
                    for (int i = 0; i < DB.Decors.Count; i++)
                    {
                        var def = DB.Decors[i];
                        if (def == null || def.weight <= 0f) continue;
                        if (flatSpan < def.minFlatWidth) continue;

                        bool tooClose = false;
                        for (int p = 0; p < placed.Count; p++)
                        {
                            if (Mathf.Abs(placed[p].x - (x + 0.5f)) < def.minSpacing && Mathf.Abs(placed[p].y - y) < 3.5f)
                            {
                                tooClose = true;
                                break;
                            }
                        }
                        if (tooClose) continue;
                        candidates.Add(def);
                        totalWeight += def.weight;
                    }
                    if (candidates.Count == 0 || totalWeight <= 0f) continue;

                    double roll = rng.NextDouble() * totalWeight;
                    DecorDef chosen = candidates[candidates.Count - 1];
                    float acc = 0f;
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        acc += candidates[i].weight;
                        if (roll <= acc) { chosen = candidates[i]; break; }
                    }

                    var spr = LoadDecorSprite(chosen.resourcePath);
                    if (spr == null) continue;

                    var prop = new GameObject($"Deco_{chosen.id}");
                    prop.transform.SetParent(decorRoot, false);
                    float scale = chosen.worldHeight > 0f && spr.bounds.size.y > 0.001f ? chosen.worldHeight / spr.bounds.size.y : 1f;
                    float bottomOffset = -spr.bounds.min.y * scale;
                    prop.transform.localScale = new Vector3(scale, scale, 1f);
                    prop.transform.position = new Vector3(x + 0.5f, y + bottomOffset - 0.34f, 0f);

                    var sr = prop.AddComponent<SpriteRenderer>();
                    sr.sprite = spr;
                    var mainTr = tilemap != null ? tilemap.GetComponent<TilemapRenderer>() : null;
                    if (mainTr != null) sr.sortingLayerID = mainTr.sortingLayerID;
                    sr.sortingOrder = mainTr != null ? Mathf.Min(chosen.sortingOrder, mainTr.sortingOrder - 1) : chosen.sortingOrder;
                    if (chosen.allowFlipX && rng.Next(2) == 0) sr.flipX = true;

                    if (chosen.id == "olive_tree" || chosen.id == "cypress_tree" || chosen.id.StartsWith("olive_shrub"))
                    {
                        var canopy = prop.AddComponent<TreeCanopy>();
                        float w = spr.bounds.size.x * scale;
                        float h = spr.bounds.size.y * scale;
                        float bottomY = prop.transform.position.y - bottomOffset;
                        if (chosen.id == "olive_tree")
                            canopy.worldBounds = new Bounds(new Vector3(prop.transform.position.x, bottomY + h * 0.64f, 0f), new Vector3(w * 0.78f, h * 0.66f, 2f));
                        else if (chosen.id == "cypress_tree")
                            canopy.worldBounds = new Bounds(new Vector3(prop.transform.position.x, bottomY + h * 0.58f, 0f), new Vector3(w * 0.72f, h * 0.78f, 2f));
                        else
                            canopy.worldBounds = new Bounds(new Vector3(prop.transform.position.x, bottomY + h * 0.52f, 0f), new Vector3(w * 0.85f, h * 0.85f, 2f));
                    }

                    placed.Add(new Vector2(x + 0.5f, y));
                }
            }
        }

        private void Paint(RandomMapData d)
        {
            if (tilemap == null || terrainTile == null) return;
            int pad = Mathf.Max(2, outsidePadding);
            int W = d.width, H = d.height;
            var positions = new System.Collections.Generic.List<Vector3Int>();
            for (int x = -pad; x < W + pad; x++)
                for (int y = -pad; y < H + pad; y++)
                {
                    bool solid;
                    if (y < 0) solid = true;                                  // 바닥 아래
                    else if (x < 0 || x >= W) solid = true;                   // 외벽 바깥
                    else if (y >= H) solid = x < settings.wallThickness || x >= W - settings.wallThickness; // 외벽은 위로 더 이어 그림
                    else solid = d.solid[x, y];
                    if (solid) positions.Add(new Vector3Int(x, y, 0));
                }
            var tiles = new TileBase[positions.Count];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = terrainTile;
            tilemap.SetTiles(positions.ToArray(), tiles);
            tilemap.RefreshAllTiles();
            var tc = tilemap.GetComponent<TilemapCollider2D>();
            if (tc != null) tc.ProcessTilemapChanges();
            var cc = tilemap.GetComponent<CompositeCollider2D>();
            if (cc != null) cc.GenerateGeometry();
        }

        // ── 배경: 카메라를 parallax 만큼 따라가는 1스테이지 배경. 화면이 맵 끝까지 가도 이미지가 끊기지 않을 폭으로 늘린다 ──

        /// <summary>상점 룸처럼 타일맵은 쓰지 않고 배경·패럴랙스 기준 크기만 설정한다.</summary>
        public void PrepareShopBackdrop(int width = 36, int height = 16)
        {
            Data = new RandomMapData
            {
                width = width,
                height = height,
                spawn = new Vector2Int(2, 2),
                portal = new Vector2Int(width - 3, 2)
            };
            LayoutBackdrop();
        }

        public void LayoutBackdrop()
        {
            if (backdropRoot == null || backdropImage == null || backdropImage.sprite == null || Data == null) return;
            var cam = cameraRig != null ? cameraRig.Cam : Camera.main;
            float halfH = cameraSize, halfW = cameraSize * Mathf.Max(32f / 9f, cam != null ? cam.aspect : 1.78f);
            // 카메라 중심 이동 범위 (맵 중심 기준) × (1 - parallax) + 화면 절반 = 이미지가 덮어야 하는 반폭
            float travelX = Mathf.Max(0f, Data.width * 0.5f - halfW);
            backdropWidth = 2f * (travelX * (1f - parallax) + halfW) + 4f;
            var s = backdropImage.sprite;
            float spriteW = s.rect.width / s.pixelsPerUnit;
            float scale = backdropWidth / spriteW;
            float h = s.rect.height / s.pixelsPerUnit * scale;
            backdropImage.transform.localScale = new Vector3(scale, scale, 1f);
            Vector2 pivotOff = (s.pivot - s.rect.size * 0.5f) / s.pixelsPerUnit * scale;
            backdropImage.transform.localPosition = new Vector3(pivotOff.x, pivotOff.y, 0f);
            baseBackdropScale = scale;
            baseBackdropPivotOff = pivotOff;
            EnsureCloudParallaxLayers(s);
            Color dimCol = new Color(backdropDarkness * 0.96f, backdropDarkness * 0.98f, backdropDarkness * 1.04f, 1f);
            backdropImage.color = dimCol;
            for (int i = 0; i < cloudLayers.Length; i++)
                if (cloudLayers[i] != null) cloudLayers[i].color = dimCol;
            if (skyFill != null) skyFill.color = new Color(skyFill.color.r * dimCol.r, skyFill.color.g * dimCol.g, skyFill.color.b * dimCol.b, skyFill.color.a);
            if (groundFill != null) groundFill.color = new Color(groundFill.color.r * dimCol.r, groundFill.color.g * dimCol.g, groundFill.color.b * dimCol.b, groundFill.color.a);
            const float far = 400f;
            Fill(skyFill, new Vector2(0f, h * 0.5f + far * 0.5f - 0.01f), new Vector2(far, far));
            Fill(groundFill, new Vector2(0f, -h * 0.5f - far * 0.5f + 0.01f), new Vector2(far, far));
            float sf = Mathf.Clamp(skyFade, 0f, h * 0.5f), gf = Mathf.Clamp(groundFade, 0f, h * 0.5f);
            if (skyBlend != null) { if (skyFill != null) skyBlend.color = skyFill.color; Fill(skyBlend, new Vector2(0f, h * 0.5f - sf * 0.5f), new Vector2(backdropWidth + 0.02f, sf)); }
            if (groundBlend != null) { groundBlend.flipY = true; if (groundFill != null) groundBlend.color = groundFill.color; Fill(groundBlend, new Vector2(0f, -h * 0.5f + gf * 0.5f), new Vector2(backdropWidth + 0.02f, gf)); }
            UpdateBackdrop();
        }

        private static void Fill(SpriteRenderer r, Vector2 localCenter, Vector2 size)
        {
            if (r == null || r.sprite == null) return;
            var s = r.sprite;
            float sw = s.rect.width / s.pixelsPerUnit, sh = s.rect.height / s.pixelsPerUnit;
            r.transform.localScale = new Vector3(size.x / sw, size.y / sh, 1f);
            Vector2 pivotOff = (s.pivot - s.rect.size * 0.5f) / s.pixelsPerUnit;
            r.transform.localPosition = new Vector3(localCenter.x + pivotOff.x * size.x / sw, localCenter.y + pivotOff.y * size.y / sh, 0f);
        }

        private void EnsureCloudParallaxLayers(Sprite baseSprite)
        {
            if (backdropImage == null || baseSprite == null) return;
            bool loadedAny = false;
            for (int i = 0; i < cloudLayers.Length; i++)
            {
                if (cloudLayers[i] == null)
                {
                    var tex = Resources.Load<Texture2D>(CloudLayerPaths[i]);
                    if (tex == null) continue;
                    tex.filterMode = FilterMode.Bilinear;
                    var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), baseSprite.pixelsPerUnit);
                    var go = new GameObject($"SkyCloudLayer_{i}");
                    go.transform.SetParent(backdropRoot, false);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = sp;
                    sr.sortingLayerID = backdropImage.sortingLayerID;
                    sr.sortingOrder = backdropImage.sortingOrder + i;
                    cloudLayers[i] = sr;
                }
                if (cloudLayers[i] != null)
                {
                    loadedAny = true;
                    float ls = baseBackdropScale * CloudLayerScales[i];
                    cloudLayers[i].transform.localScale = new Vector3(ls, ls, 1f);
                }
            }
            if (loadedAny) backdropImage.enabled = false;
        }

        private void UpdateBackdrop()
        {
            if (backdropRoot == null || Data == null) return;
            var cam = cameraRig != null ? cameraRig.transform : (Camera.main != null ? Camera.main.transform : null);
            Vector2 center = new Vector2(Data.width * 0.5f, cameraSize + 1f); // 지면 근처가 이미지 아래쪽에 오도록
            Vector2 camPos = cam != null ? (Vector2)cam.position : center;
            Vector2 delta = camPos - center;
            Vector2 p = center + delta * parallax;
            backdropRoot.position = new Vector3(p.x, p.y, 5f);

            for (int i = 0; i < cloudLayers.Length; i++)
            {
                var sr = cloudLayers[i];
                if (sr == null) continue;
                Vector2 layerOff = delta * CloudParallaxOffsets[i];
                sr.transform.localPosition = new Vector3(baseBackdropPivotOff.x + layerOff.x, baseBackdropPivotOff.y + layerOff.y * 0.6f, 0f);
            }

            for (int i = 0; i < backDecorItems.Count; i++)
            {
                var item = backDecorItems[i];
                if (item.tf == null) continue;
                item.tf.position = new Vector3(
                    item.basePos.x + delta.x * item.parallaxX,
                    item.basePos.y + delta.y * item.parallaxY,
                    item.basePos.z);
            }
        }

        private struct BackDecorItem
        {
            public Transform tf;
            public Vector3 basePos;
            public float parallaxX;
            public float parallaxY;
        }

        private Transform backDecorRoot;
        private readonly System.Collections.Generic.List<BackDecorItem> backDecorItems = new System.Collections.Generic.List<BackDecorItem>();

        private void ClearBackDecors()
        {
            backDecorItems.Clear();
            if (backDecorRoot != null)
            {
                Destroy(backDecorRoot.gameObject);
                backDecorRoot = null;
            }
        }

        private void SpawnBackDecors(RandomMapData d, int seed)
        {
            ClearBackDecors();
            if (d == null || backBackdropSprites == null || backBackdropSprites.Length == 0) return;

            var goRoot = new GameObject("BackDecors");
            goRoot.transform.SetParent(transform, false);
            backDecorRoot = goRoot.transform;

            // 지면 평균/최소 높이 계산 (산·먼 숲·원경 나무가 가장 낮은 지면 아래로 뿌리를 내려 공중에 뜨지 않게)
            float groundSum = 0f;
            float minGroundY = d.height;
            int groundSamples = 0;
            int wall = settings != null ? settings.wallThickness : 2;
            for (int x = wall; x < d.width - wall; x++)
            {
                for (int y = d.height - 1; y >= 1; y--)
                {
                    if (d.solid[x, y - 1] && !d.solid[x, y])
                    {
                        groundSum += y;
                        if (y < minGroundY) minGroundY = y;
                        groundSamples++;
                        break;
                    }
                }
            }
            float baseGroundY = groundSamples > 0 ? groundSum / groundSamples : 4f;
            if (groundSamples == 0) minGroundY = baseGroundY;
            var rng = new System.Random(seed ^ 0x2B94D1);

            // 1) 원경 산 ([0], [3]) — 가장 앞쪽 구름(0.69)과 비슷한 약한 패럴랙스, 크기 랜덤 확대
            int[] mtIdx = { 0, 3 };
            float mx = -14f + (float)rng.NextDouble() * 5f;
            while (mx < d.width + 14f)
            {
                int idx = mtIdx[rng.Next(mtIdx.Length)];
                var spr = idx < backBackdropSprites.Length ? backBackdropSprites[idx] : null;
                if (spr != null)
                {
                    float scale = 1.45f + (float)rng.NextDouble() * 0.90f;
                    float my = Mathf.Max(0f, minGroundY - 2.4f) - (float)rng.NextDouble() * 0.8f;
                    AddBackDecorPiece(spr, $"BackMountain_{idx}", mx, my, scale, -18, 0.69f, 0.35f, rng.Next(2) == 0, new Color(1f, 1f, 1f, 0.94f));
                }
                mx += 12f + (float)rng.NextDouble() * 8f;
            }

            // 3) 먼 숲 ([4]) — 좌/우 화면 끝부분에만 배치해 잘린 단면이 화면 안에 드러나지 않게 한다
            var forestSpr = backBackdropSprites.Length > 4 ? backBackdropSprites[4] : null;
            if (forestSpr != null)
            {
                var cam = cameraRig != null ? cameraRig.Cam : Camera.main;
                float halfW = cameraSize * (cam != null ? cam.aspect : 1.78f);
                float mapHalfW = d.width * 0.5f;
                float fParallaxX = 0.36f;
                float fScale = 0.85f;
                float fWidth = forestSpr.bounds.size.x * fScale;
                float fy = Mathf.Min(minGroundY - 2.8f, 0.2f);

                // 왼쪽 끝: 카메라가 가장 왼쪽에 있을 때도 스프라이트 왼쪽 잘린 면이 화면 밖(<= 0)에 위치
                float leftDelta = Mathf.Min(0f, halfW - mapHalfW);
                float leftBaseX = -leftDelta * fParallaxX - 2.0f;
                AddBackDecorPiece(forestSpr, "BackForest_Left", leftBaseX, fy, fScale, -14, fParallaxX, 0.16f, false, Color.white);

                // 오른쪽 끝: flipX=true로 잘린 면이 오른쪽 바깥(>= d.width)에 위치하고 안쪽으로 완만히 내려옴
                float rightDelta = Mathf.Max(0f, mapHalfW - halfW);
                float rightBaseX = d.width - fWidth - rightDelta * fParallaxX + 2.0f;
                AddBackDecorPiece(forestSpr, "BackForest_Right", rightBaseX, fy, fScale, -14, fParallaxX, 0.16f, true, Color.white);
            }

            // 3.5) 원경 그리스 대리석 유적 (신전 열주·부서진 기둥) — 산 3색 팔레트, 스케일 1 고정, 산(-18)과 원경 나무(-8) 사이 패럴랙스
            string[] ruinPaths = { "LaurelDeco/bg_temple_ruins", "LaurelDeco/bg_marble_column", "LaurelDeco/bg_curved_colonnade" };
            Color ruinBgTint = Color.white;
            float rx = 2f + (float)rng.NextDouble() * 8f;
            while (rx < d.width - 2f)
            {
                int ri = rng.Next(ruinPaths.Length);
                var rspr = LoadDecorSprite(ruinPaths[ri]);
                if (rspr != null)
                {
                    float ry = Mathf.Max(0f, minGroundY - 2.2f) - (float)rng.NextDouble() * 0.6f;
                    AddBackDecorPiece(rspr, $"BackRuin_{ri}", rx, ry, 1f, -12, 0.38f, 0.17f, rng.Next(2) == 0, ruinBgTint);
                }
                rx += 24f + (float)rng.NextDouble() * 14f;
            }

            // 4) 원경 나무 (올리브·사이프러스 몇 그루) — 타일맵 뒤(sortingOrder -8)에 뿌리를 가리고 크기 확대·저채도/저명도
            string[] treePaths = { "LaurelDeco/olive_tree_3color", "LaurelDeco/cypress_tree" };
            float[] treeTargetH = { 9.2f, 10.4f };
            Color treeBgTint = new Color(0.70f, 0.71f, 0.64f, 1f);
            float tx = 4f + (float)rng.NextDouble() * 6f;
            while (tx < d.width - 4f)
            {
                int ti = rng.Next(treePaths.Length);
                var tspr = LoadDecorSprite(treePaths[ti]);
                if (tspr != null)
                {
                    float tScale = (treeTargetH[ti] * (0.95f + (float)rng.NextDouble() * 0.25f)) / Mathf.Max(0.001f, tspr.bounds.size.y);
                    float ty = Mathf.Max(0f, minGroundY - 0.85f) - (float)rng.NextDouble() * 0.25f;
                    AddBackDecorPiece(tspr, $"BackTree_{ti}", tx, ty, tScale, -8, 0.22f, 0.10f, rng.Next(2) == 0, treeBgTint);
                }
                tx += 12f + (float)rng.NextDouble() * 9f;
            }
        }

        private void AddBackDecorPiece(Sprite spr, string objName, float x, float bottomY, float scale, int sortingOrder, float px, float py, bool flipX, Color tint)
        {
            var prop = new GameObject(objName);
            prop.transform.SetParent(backDecorRoot, false);
            float bottomOffset = -spr.bounds.min.y * scale;
            Vector3 basePos = new Vector3(x, bottomY + bottomOffset, 0f);
            prop.transform.localScale = new Vector3(scale, scale, 1f);
            prop.transform.position = basePos;

            var sr = prop.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            sr.sortingOrder = sortingOrder;
            sr.color = new Color(tint.r * parallaxDarkness * 0.95f, tint.g * parallaxDarkness * 0.97f, tint.b * parallaxDarkness * 1.04f, tint.a);
            sr.flipX = flipX;

            backDecorItems.Add(new BackDecorItem
            {
                tf = prop.transform,
                basePos = basePos,
                parallaxX = px,
                parallaxY = py
            });
        }

        private void LateUpdate() => UpdateBackdrop();
    }

    /// <summary>화살이 나무 수관 영역을 통과할 때 나뭇잎 파티클을 발생시키기 위한 경계 컴포넌트.</summary>
    public class TreeCanopy : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<TreeCanopy> Active = new System.Collections.Generic.List<TreeCanopy>();
        public Bounds worldBounds;

        private void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        public static bool ContainsPoint(Vector2 p)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                var c = Active[i];
                if (c != null && c.worldBounds.Contains(new Vector3(p.x, p.y, c.worldBounds.center.z)))
                    return true;
            }
            return false;
        }
    }
}
