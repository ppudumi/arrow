using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Laurel
{
    /// <summary>
    /// 궁술 테스트 씬 왼쪽 무기고 방의 진열대(보조무기 · 화살통 · 화살 · 유물 받침대), 안전지대, 바닥 화살 마우스 오버 UI 관리.
    /// - 플레이어는 보조무기 1개, 화살통 1개만 장착 가능하며 다른 도구를 선택하면 기존 도구는 진열장으로 돌아간다.
    /// - 화살 진열대(기본 · 독 · 폭탄)는 화살통에 한 자리 이상 여유가 있어야 획득 가능하다.
    /// - 바닥에 떨어진 화살에 마우스를 올리면 [F] 획득 / [G] 분해 UI가 뜬다.
    /// - 왼쪽 방에 들어오면 모든 적(허수아비 제외)과 바닥 드랍 보상을 제거하고, 방에 있는 동안 적이 플레이어를 보지 못한다.
    /// </summary>
    public class ArcheryArmoryDisplays : MonoBehaviour
    {
        private const float SafeRoomMaxX = -27.5f;
        private const float InteractRange = 1.45f;
        private const float HoverRange = 0.85f;
        private const float GroundArrowPlayerRange = 2.8f;

        private enum PedestalKind { Retrieval, Quiver, Launch, ActiveItem, Arrow, EmptyRelic }

        private class Pedestal
        {
            public PedestalKind kind;
            public RetrievalStyle retrieval;
            public QuiverType quiver;
            public LaunchStyle launch;
            public ActiveItemType activeItem;
            public int arrowCode;
            public Vector3 worldPos;
            public SpriteRenderer iconSr;
            public SpriteRenderer baseSr;
            public float baseY;
        }

        private Room room;
        private bool lobbyMode;
        private readonly List<Pedestal> pedestals = new List<Pedestal>();
        private Pedestal nearestAvailable;
        private bool wasInSafeRoom;
        private GUIStyle promptTitleStyle, promptSubStyle, promptDescStyle, promptHintStyle;
        private Texture2D parchmentTex;
        private static Sprite arrowDisplaySprite;
        private static Sprite bowDisplaySprite;
        private static Sprite bombDisplaySprite;
        private static Sprite coinDisplaySprite;
        private static Texture2D stdArrowSheetTex;
        private static Texture2D mythicArrowSheetTex;
        private static readonly Dictionary<int, Sprite> arrowSheetSpriteCache = new Dictionary<int, Sprite>();

        private static readonly int[] StdSheetCodes =
        {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46,
            47, 48, 49, 50, 51, 52, 53, 55, 56, 57
        };

        private static readonly int[] MythicSheetCodes =
        {
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 54
        };

        public static Sprite GetArrowSheetSprite(int arrowCode)
        {
            int lookupCode = arrowCode <= 0 ? 1 : arrowCode;
            if (arrowSheetSpriteCache.TryGetValue(lookupCode, out var cached) && cached != null)
                return cached;

            if (stdArrowSheetTex == null)
            {
                stdArrowSheetTex = Resources.Load<Texture2D>("LaurelUI/arrows_standard_sheet_vert");
                if (stdArrowSheetTex != null) stdArrowSheetTex.filterMode = FilterMode.Point;
            }
            if (mythicArrowSheetTex == null)
            {
                mythicArrowSheetTex = Resources.Load<Texture2D>("LaurelUI/arrows_mythic_sheet_vert");
                if (mythicArrowSheetTex != null) mythicArrowSheetTex.filterMode = FilterMode.Point;
            }

            int mIdx = System.Array.IndexOf(MythicSheetCodes, lookupCode);
            bool isMythic = mIdx >= 0 && mythicArrowSheetTex != null;

            Texture2D tex;
            int col, row, cellW, cellH;
            float ppu;
            if (isMythic)
            {
                tex = mythicArrowSheetTex;
                const int cols = 3;
                cellW = 15; cellH = 48; ppu = 36f;
                col = mIdx % cols;
                row = mIdx / cols;
            }
            else
            {
                tex = stdArrowSheetTex;
                if (tex == null) return null;
                int sIdx = System.Array.IndexOf(StdSheetCodes, lookupCode);
                if (sIdx < 0) sIdx = 0;
                const int cols = 7;
                cellW = 7; cellH = 32; ppu = 28f;
                col = sIdx % cols;
                row = sIdx / cols;
            }

            float rx = col * cellW;
            float ry = tex.height - (row + 1) * cellH;
            if (rx < 0f || ry < 0f || rx + cellW > tex.width || ry + cellH > tex.height)
                return null;

            var sprite = Sprite.Create(tex, new Rect(rx, ry, cellW, cellH), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
            arrowSheetSpriteCache[lookupCode] = sprite;
            return sprite;
        }

        public static void SpawnInScene(Room room)
        {
            if (room == null) return;
            var go = new GameObject("ArcheryArmoryDisplays");
            go.transform.SetParent(room.transform, false);
            var mgr = go.AddComponent<ArcheryArmoryDisplays>();
            mgr.Init(room, false);
        }

        /// <summary>로비 씬용: 화살통 3종, 회수 방식(보조무기), 발사 방식(2층) 진열대를 배치한다.</summary>
        public static void SpawnLobbyInScene(Room room)
        {
            if (room == null) return;
            var go = new GameObject("LobbyArmoryDisplays");
            go.transform.SetParent(room.transform, false);
            var mgr = go.AddComponent<ArcheryArmoryDisplays>();
            mgr.Init(room, true);
        }

        public static string RetrievalResourcePath(RetrievalStyle s)
        {
            switch (s)
            {
                case RetrievalStyle.Orpheus: return "LaurelFx/orpheus-lyre";
                case RetrievalStyle.Ares: return "LaurelFx/retrieval-ares";
                case RetrievalStyle.Demeter: return "LaurelFx/retrieval-demeter";
                case RetrievalStyle.Hades: return "LaurelFx/retrieval-hades";
                case RetrievalStyle.Zeus: return "LaurelFx/retrieval-zeus";
                default: return "LaurelFx/retrieval-basic";
            }
        }

        public static string RetrievalShortName(RetrievalStyle s)
        {
            switch (s)
            {
                case RetrievalStyle.Orpheus: return "오르페우스";
                case RetrievalStyle.Ares: return "아레스";
                case RetrievalStyle.Demeter: return "데메테르";
                case RetrievalStyle.Hades: return "하데스";
                case RetrievalStyle.Zeus: return "제우스";
                default: return "기본";
            }
        }

        private static Sprite LoadIconSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            if (tex == null) return null;
            tex.filterMode = FilterMode.Point;
            float ppu = Mathf.Max(64f, Mathf.Max(tex.width, tex.height) * 1.15f);
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        }

        private static string LaunchResourcePath(LaunchStyle s)
        {
            switch (s)
            {
                case LaunchStyle.Hermes: return "LaurelFx/launch-hermes";
                case LaunchStyle.Athena: return "LaurelFx/launch-athena";
                case LaunchStyle.Odysseus: return "LaurelFx/launch-odysseus";
                case LaunchStyle.Ares: return "LaurelFx/launch-ares";
                default: return "LaurelFx/launch-apollo";
            }
        }

        private static Color LaunchTint(LaunchStyle s)
        {
            switch (s)
            {
                case LaunchStyle.Hermes: return new Color(0.45f, 0.90f, 1.00f, 1f);
                case LaunchStyle.Athena: return new Color(0.72f, 0.82f, 1.00f, 1f);
                case LaunchStyle.Odysseus: return new Color(0.95f, 0.68f, 0.35f, 1f);
                case LaunchStyle.Ares: return new Color(1.00f, 0.35f, 0.30f, 1f);
                default: return new Color(1.00f, 0.84f, 0.28f, 1f);
            }
        }

        private static Sprite GetBowDisplaySprite()
        {
            if (bowDisplaySprite != null) return bowDisplaySprite;
            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dy = (y - 11.5f) / 9.5f;
                    float bowX = 6f + 9f * (1f - dy * dy);
                    bool bow = Mathf.Abs(dy) <= 1f && Mathf.Abs(x - bowX) <= 1.25f;
                    bool stringLine = Mathf.Abs(dy) <= 0.92f && Mathf.Abs(x - 6f) <= 0.6f;
                    bool arrowShaft = Mathf.Abs(y - 11.5f) <= 0.7f && x >= 6 && x <= 20;
                    bool arrowTip = x >= 19 && x <= 22 && Mathf.Abs(y - 11.5f) <= (23 - x) * 0.65f;
                    if (bow || arrowTip) px[y * size + x] = new Color32(255, 255, 255, 255);
                    else if (arrowShaft) px[y * size + x] = new Color32(235, 225, 200, 255);
                    else if (stringLine) px[y * size + x] = new Color32(210, 210, 210, 210);
                    else px[y * size + x] = new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            bowDisplaySprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 28f, 0, SpriteMeshType.FullRect);
            return bowDisplaySprite;
        }

        private static Sprite GetBombDisplaySprite()
        {
            if (bombDisplaySprite != null) return bombDisplaySprite;
            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 11.5f, dy = y - 10.0f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool body = dist <= 7.2f;
                    bool rim = dist <= 8.2f && !body;
                    bool highlight = (x == 8 || x == 9) && (y == 12 || y == 13);
                    bool fuse = x >= 11 && x <= 14 && y >= 17 && y <= 19;
                    bool spark = (x >= 14 && x <= 16 && y >= 19 && y <= 21);
                    if (spark) px[y * size + x] = new Color32(255, 85, 45, 255);
                    else if (fuse) px[y * size + x] = new Color32(210, 175, 120, 255);
                    else if (highlight) px[y * size + x] = new Color32(140, 60, 68, 255);
                    else if (body) px[y * size + x] = new Color32(68, 16, 22, 255);
                    else if (rim) px[y * size + x] = new Color32(25, 10, 12, 255);
                    else px[y * size + x] = new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            bombDisplaySprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 26f, 0, SpriteMeshType.FullRect);
            return bombDisplaySprite;
        }

        private static Sprite GetCoinDisplaySprite()
        {
            if (coinDisplaySprite != null) return coinDisplaySprite;
            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - 11.5f) / 7.5f, dy = (y - 11.5f) / 8.5f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool glint = (x == 9 && y >= 9 && y <= 14);
                    if (glint && dist <= 0.85f) px[y * size + x] = new Color32(255, 252, 210, 255);
                    else if (dist <= 0.72f) px[y * size + x] = new Color32(255, 224, 82, 255);
                    else if (dist <= 0.92f) px[y * size + x] = new Color32(218, 155, 32, 255);
                    else if (dist <= 1.04f) px[y * size + x] = new Color32(72, 46, 12, 255);
                    else px[y * size + x] = new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            coinDisplaySprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 26f, 0, SpriteMeshType.FullRect);
            return coinDisplaySprite;
        }

        private static Sprite GetArrowDisplaySprite()
        {
            if (arrowDisplaySprite != null) return arrowDisplaySprite;
            var tex = new Texture2D(36, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[36 * 8];
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 36; x++)
                {
                    bool body = y >= 2 && y <= 5 && x >= 1 && x <= 28;
                    bool tip = x >= 27 && x <= 34 && Mathf.Abs(y - 3.5f) <= (35 - x) * 0.45f;
                    bool fletch = x <= 5 && (y == 1 || y == 6);
                    px[y * 36 + x] = (body || tip || fletch) ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            arrowDisplaySprite = Sprite.Create(tex, new Rect(0, 0, 36, 8), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            return arrowDisplaySprite;
        }

        private static Transform FindAnchor(params string[] names)
        {
            foreach (var n in names)
            {
                var go = GameObject.Find(n);
                if (go != null) return go.transform;
            }
            return null;
        }

        private void Init(Room r, bool isLobby)
        {
            room = r;
            lobbyMode = isLobby;

            if (isLobby)
            {
                var subAnchor = FindAnchor("sub_weapon_pos", "보조무기위치", "보조무기 위치");
                Vector3 subOrigin = subAnchor != null ? subAnchor.position : new Vector3(r.InnerBounds.xMin + 8.0f, r.InnerBounds.yMin, 0f);
                SpawnRetrievalRack(subOrigin);

                var quiverAnchor = FindAnchor("quiver_pos", "화살통 위치", "화살통위치");
                Vector3 quiverOrigin = quiverAnchor != null ? quiverAnchor.position : new Vector3(r.InnerBounds.xMin + 1.8f, r.InnerBounds.yMin, 0f);
                SpawnQuiverRack(quiverOrigin);

                var launchAnchor = FindAnchor("launch_pos", "발사방식 위치", "발사방식위치", "주무기위치", "주무기 위치");
                Vector3 launchOrigin = launchAnchor != null ? launchAnchor.position : new Vector3(-3.4f, 0.8f, 0f);
                SpawnLaunchRack(launchOrigin);

                var itemAnchor = FindAnchor("item_pos", "아이템 위치", "아이템위치");
                Vector3 itemOrigin = itemAnchor != null ? itemAnchor.position : new Vector3(launchOrigin.x + StyleNames.AllLaunch.Length * 1.70f + 1.2f, launchOrigin.y, 0f);
                SpawnItemRack(itemOrigin);
                return;
            }

            SpawnRetrievalRack(new Vector3(-88f, -7.91f, 0f));
            SpawnQuiverRack(new Vector3(-96f, -7.91f, 0f));
            SpawnItemRack(new Vector3(-78f, -7.91f, 0f));
            SpawnArrowRack(new Vector3(-98f, 3.66f, 0f));

            if (CameraRig.I != null)
            {
                var b = CameraRig.I.bounds;
                float xMin = Mathf.Min(b.xMin, -102f);
                float xMax = Mathf.Max(b.xMax, 29.5f);
                float yMin = Mathf.Min(b.yMin, -16f);
                float yMax = Mathf.Max(b.yMax, 24f);
                CameraRig.I.bounds = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            }
        }

        private void SpawnRetrievalRack(Vector3 origin)
        {
            var all = StyleNames.AllRetrieval;
            float spacing = 1.65f;
            for (int i = 0; i < all.Length; i++)
            {
                var pos = new Vector3(origin.x + i * spacing, origin.y, 0f);
                CreatePedestal(PedestalKind.Retrieval, all[i], QuiverType.Basic, 0, pos, LoadIconSprite(RetrievalResourcePath(all[i])), Color.white);
            }
        }

        private void SpawnQuiverRack(Vector3 origin)
        {
            var all = QuiverStats.All;
            float spacing = 1.85f;
            for (int i = 0; i < all.Length; i++)
            {
                var pos = new Vector3(origin.x + i * spacing, origin.y, 0f);
                CreatePedestal(PedestalKind.Quiver, RetrievalStyle.Basic, all[i], 0, pos, LoadIconSprite(QuiverStats.ResourcePath(all[i])), Color.white);
            }
        }

        private void SpawnLaunchRack(Vector3 origin)
        {
            var all = StyleNames.AllLaunch;
            float spacing = 1.70f;
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                var pos = new Vector3(origin.x + i * spacing, origin.y, 0f);
                var sprite = LoadIconSprite(LaunchResourcePath(s));
                Color tint = sprite != null ? Color.white : LaunchTint(s);
                if (sprite == null) sprite = GetBowDisplaySprite();
                CreatePedestal(PedestalKind.Launch, RetrievalStyle.Basic, QuiverType.Basic, 0, pos, sprite, tint, s);
            }
        }

        private void SpawnItemRack(Vector3 origin)
        {
            var items = new[] { ActiveItemType.Bomb, ActiveItemType.TossCoin };
            const float spacing = 1.75f;
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var pos = new Vector3(origin.x + i * spacing, origin.y, 0f);
                var sprite = item == ActiveItemType.Bomb ? GetBombDisplaySprite() : GetCoinDisplaySprite();
                CreatePedestal(PedestalKind.ActiveItem, RetrievalStyle.Basic, QuiverType.Basic, 0, pos, sprite, Color.white, LaunchStyle.Apollo, item);
            }
        }

        private void SpawnArrowRack(Vector3 origin)
        {
            var arrows = new List<ArrowDef>();
            foreach (var kv in DB.Arrows)
            {
                if (kv.Value != null && kv.Value.variantOf < 0)
                    arrows.Add(kv.Value);
            }
            arrows.Sort((a, b) => a.code.CompareTo(b.code));

            const float startX = -98f;
            const float maxX = -42f;
            const float spacing = 1.75f;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((maxX - startX) / spacing) + 1);
            float[] rowOffsetsY = { 0f, 6f, 13f };

            for (int i = 0; i < arrows.Count; i++)
            {
                var def = arrows[i];
                int row = i / perRow;
                int col = i % perRow;
                float yOff = row < rowOffsetsY.Length ? rowOffsetsY[row] : row * 6f;
                var pos = new Vector3(startX + col * spacing, origin.y + yOff, 0f);
                var sprite = GetArrowSheetSprite(def.code);
                Color tint = sprite != null ? Color.white : ((def.code == 0 || def.code == 1) ? new Color(0.92f, 0.87f, 0.75f, 1f) : def.tint);
                if (sprite == null) sprite = GetArrowDisplaySprite();
                CreatePedestal(PedestalKind.Arrow, RetrievalStyle.Basic, QuiverType.Basic, def.code, pos, sprite, tint);
            }
        }

        private void SpawnRelicPedestals(Vector3 origin, int count)
        {
            float spacing = 1.65f;
            for (int i = 0; i < count; i++)
            {
                var pos = new Vector3(origin.x + i * spacing, origin.y, 0f);
                CreatePedestal(PedestalKind.EmptyRelic, RetrievalStyle.Basic, QuiverType.Basic, 0, pos, null, Color.white);
            }
        }

        private void CreatePedestal(PedestalKind kind, RetrievalStyle rStyle, QuiverType qType, int arrowCode, Vector3 pos, Sprite sprite, Color tint, LaunchStyle lStyle = LaunchStyle.Apollo, ActiveItemType iType = ActiveItemType.None)
        {
            var go = new GameObject($"Display_{kind}_{rStyle}_{qType}_{lStyle}_{arrowCode}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(pos.x, pos.y, -0.04f);

            SpriteRenderer iconSr = null;
            if (sprite != null)
            {
                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(go.transform, false);
                iconGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                if (kind == PedestalKind.Arrow) iconGo.transform.localRotation = Quaternion.Euler(0f, 0f, -35f);
                iconSr = iconGo.AddComponent<SpriteRenderer>();
                iconSr.sprite = sprite;
                iconSr.color = tint;
                iconSr.sortingOrder = 12;

                if (kind == PedestalKind.Arrow)
                {
                    var def = DB.Arrow(arrowCode);
                    if (def != null && def.rarity == 4)
                    {
                        var glowGo = new GameObject("MythicGlow");
                        glowGo.transform.SetParent(iconGo.transform, false);
                        glowGo.transform.localScale = Vector3.one * 1.4f;
                        var glowSr = glowGo.AddComponent<SpriteRenderer>();
                        glowSr.sprite = Art.Soft;
                        glowSr.color = new Color(1f, 0.22f, 0.08f, 0.42f);
                        glowSr.sortingOrder = 11;

                        ArrowBody.AttachMythicFireParticles(iconGo.transform, 13, 0.9f);
                    }
                }
            }

            pedestals.Add(new Pedestal
            {
                kind = kind,
                retrieval = rStyle,
                quiver = qType,
                launch = lStyle,
                activeItem = iType,
                arrowCode = arrowCode,
                worldPos = pos,
                iconSr = iconSr,
                baseSr = null,
                baseY = 0.85f
            });
        }

        private bool IsEquipped(Pedestal p)
        {
            var g = GameRoot.I;
            if (g == null) return false;
            if (p.kind == PedestalKind.Quiver) return g.CurrentQuiver == p.quiver;
            if (p.kind == PedestalKind.Retrieval) return g.Combat != null && g.Combat.RetrievalType == p.retrieval;
            if (p.kind == PedestalKind.Launch) return g.Combat != null && g.Combat.LaunchType == p.launch;
            if (p.kind == PedestalKind.ActiveItem) return g.CurrentActiveItem == p.activeItem;
            return false;
        }

        private void Update()
        {
            var g = GameRoot.I;
            if (g == null || room == null || room.Player == null) return;

            Vector2 playerPos = room.Player.transform.position;

            if (!lobbyMode)
            {
                // 안전 방 판정: 왼쪽 방에 있으면 적에게 보이지 않으며, 진입 시 적·바닥 보상 모두 제거
                bool inSafeRoom = playerPos.x < SafeRoomMaxX;
                room.IsPlayerHidden = inSafeRoom;
                if (inSafeRoom && !wasInSafeRoom)
                {
                    room.ClearEnemiesAndDrops();
                }
                wasInSafeRoom = inSafeRoom;
            }

            // 진열대 아이콘 상태 및 가장 가까운 선택 가능 진열대 탐색
            nearestAvailable = null;
            float bestDist = InteractRange;
            float t = Time.time;

            for (int i = 0; i < pedestals.Count; i++)
            {
                var p = pedestals[i];
                if (p.kind == PedestalKind.EmptyRelic) continue;

                bool equipped = IsEquipped(p);
                if (p.iconSr != null)
                {
                    p.iconSr.enabled = !equipped;
                    if (!equipped)
                    {
                        float bob = Mathf.Sin(t * 2.8f + i * 0.9f) * 0.08f;
                        p.iconSr.transform.localPosition = new Vector3(0f, p.baseY + bob, 0f);
                    }
                }
                if (p.baseSr != null)
                {
                    p.baseSr.color = equipped ? new Color(0.18f, 0.16f, 0.16f, 0.65f) : new Color(0.32f, 0.25f, 0.19f, 0.95f);
                }

                if (!equipped)
                {
                    float d = Vector2.Distance(playerPos + Vector2.up * 0.6f, (Vector2)p.worldPos + Vector2.up * 0.6f);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearestAvailable = p;
                    }
                }
            }

#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            bool canInteract = g.State == GameState.ArcheryTest || g.State == GameState.Lobby;
            if (k != null && canInteract && nearestAvailable != null && k.fKey.wasPressedThisFrame)
            {
                EquipPedestal(nearestAvailable);
            }
#endif
        }

        private void EquipPedestal(Pedestal p)
        {
            var g = GameRoot.I;
            if (g == null) return;
            if (p.kind == PedestalKind.Quiver)
            {
                g.SelectQuiver(p.quiver);
                g.ShowToast($"{QuiverStats.Name(p.quiver)} 장착 ({QuiverStats.Desc(p.quiver)})");
            }
            else if (p.kind == PedestalKind.Retrieval)
            {
                if (lobbyMode && g.Profile != null && !g.Profile.StyleUnlocked("retrieval", p.retrieval.ToString()))
                {
                    Sfx.Play("empty");
                    g.ShowToast($"{StyleNames.Retrieval(p.retrieval)} — 넥타르 강화에서 해금하세요");
                    return;
                }
                g.SelectRetrieval(p.retrieval);
                g.ShowToast($"{StyleNames.Retrieval(p.retrieval)} 장착");
            }
            else if (p.kind == PedestalKind.Launch)
            {
                if (lobbyMode && g.Profile != null && !g.Profile.StyleUnlocked("launch", p.launch.ToString()))
                {
                    Sfx.Play("empty");
                    g.ShowToast($"{StyleNames.Launch(p.launch)} — 넥타르 강화에서 해금하세요");
                    return;
                }
                g.SelectLaunch(p.launch);
                g.ShowToast($"{StyleNames.Launch(p.launch)} 장착");
            }
            else if (p.kind == PedestalKind.ActiveItem)
            {
                g.SelectActiveItem(p.activeItem);
                string itemName = p.activeItem == ActiveItemType.Bomb ? "폭탄" : "토스 코인";
                g.ShowToast($"{itemName} 장착 ([E] 키로 사용)");
            }
            else if (p.kind == PedestalKind.Arrow)
            {
                if (g.Combat == null || !g.Combat.HasQuiverSpace)
                {
                    Sfx.Play("empty");
                    g.ShowToast("화살통이 가득 찼습니다 (Tab 상태창에서 분해 가능)");
                    return;
                }
                g.Combat.AddNewArrow(p.arrowCode);
                g.ShowToast($"{DB.Arrow(p.arrowCode).name} 획득");
            }
            Fx.Burst(p.worldPos + Vector3.up * 0.85f, new Color(1f, 0.88f, 0.45f), 10, 4.5f, 0.15f, 0.35f);
            Sfx.Play("buy", 0.65f, 1.05f);
        }

        private void OnGUI()
        {
            if (GameRoot.I == null || (GameRoot.I.State != GameState.ArcheryTest && GameRoot.I.State != GameState.Lobby)) return;
            var cam = Camera.main;
            if (cam == null) return;

            if (promptTitleStyle == null)
            {
                promptTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                promptSubStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                promptDescStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperCenter, wordWrap = true };
                promptHintStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }
            if (parchmentTex == null)
                parchmentTex = Resources.Load<Texture2D>("LaurelUI/shop_parchment");

            if (nearestAvailable == null) return;
            Vector3 screen = cam.WorldToScreenPoint(nearestAvailable.worldPos + Vector3.up * 1.85f);
            if (screen.z < 0f) return;

            {
                string title;
                string sub;
                string desc;
                string hint;
                bool available = true;

                if (nearestAvailable.kind == PedestalKind.Quiver)
                {
                    title = QuiverStats.Name(nearestAvailable.quiver);
                    sub = "화살통";
                    desc = QuiverStats.Desc(nearestAvailable.quiver);
                    hint = "[F] 선택";
                }
                else if (nearestAvailable.kind == PedestalKind.Retrieval)
                {
                    bool unlocked = !lobbyMode || GameRoot.I.Profile == null || GameRoot.I.Profile.StyleUnlocked("retrieval", nearestAvailable.retrieval.ToString());
                    available = unlocked;
                    title = StyleNames.Retrieval(nearestAvailable.retrieval);
                    sub = unlocked ? "회수 방식" : "잠김";
                    desc = unlocked ? StyleNames.RetrievalDesc(nearestAvailable.retrieval) : "로비 넥타르 강화에서 해금할 수 있습니다";
                    hint = unlocked ? "[F] 선택" : "해금 필요";
                }
                else if (nearestAvailable.kind == PedestalKind.Launch)
                {
                    bool unlocked = !lobbyMode || GameRoot.I.Profile == null || GameRoot.I.Profile.StyleUnlocked("launch", nearestAvailable.launch.ToString());
                    available = unlocked;
                    title = StyleNames.Launch(nearestAvailable.launch);
                    sub = unlocked ? "발사 방식" : "잠김";
                    desc = unlocked ? StyleNames.LaunchDesc(nearestAvailable.launch) : "로비 넥타르 강화에서 해금할 수 있습니다";
                    hint = unlocked ? "[F] 선택" : "해금 필요";
                }
                else if (nearestAvailable.kind == PedestalKind.ActiveItem)
                {
                    bool isBomb = nearestAvailable.activeItem == ActiveItemType.Bomb;
                    title = isBomb ? "폭탄" : "토스 코인";
                    sub = "사용 아이템 [E]";
                    desc = isBomb
                        ? "E키로 폭탄을 던집니다. 화살로 맞추거나 3초 후 광역 폭발(60 피해 + 화염)을 일으킵니다."
                        : "E키로 동전을 공중에 던집니다. 화살로 맞추면 가장 가까운 적에게 고위력(1.5배)으로 도탄됩니다.";
                    hint = "[F] 선택";
                }
                else
                {
                    var d = DB.Arrow(nearestAvailable.arrowCode);
                    bool canTake = GameRoot.I.Combat != null && GameRoot.I.Combat.HasQuiverSpace;
                    available = canTake;
                    title = d.name;
                    sub = $"[{d.grade}] 피해 {d.DamageLabel}";
                    desc = d.code == 5 ? "적중 시 0.3초마다 3회 독 피해" : (d.code == 12 ? "쏘고 터지면 사라짐 (회수 불가)" : (string.IsNullOrEmpty(d.special) ? "특수 효과 없음" : d.special));
                    hint = canTake ? "[F] 획득" : "화살통 가득 참";
                }

                const float pw = 250f;
                const float ph = 310f;
                float px = Mathf.Clamp(screen.x - pw * 0.5f, 12f, Screen.width - pw - 12f);
                float py = Mathf.Clamp((Screen.height - screen.y) - ph, 12f, Screen.height - ph - 12f);

                var oldCol = GUI.color;
                GUI.color = Color.white;
                if (parchmentTex != null)
                {
                    GUI.DrawTexture(new Rect(px, py, pw, ph), parchmentTex, ScaleMode.StretchToFill);
                }
                else
                {
                    GUI.color = new Color(0.90f, 0.82f, 0.64f, 0.96f);
                    GUI.DrawTexture(new Rect(px, py, pw, ph), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }

                float tx = px + 38f;
                float tw = pw - 76f;

                promptTitleStyle.normal.textColor = new Color(0.18f, 0.11f, 0.05f);
                GUI.Label(new Rect(tx, py + 58f, tw, 36f), title, promptTitleStyle);

                promptSubStyle.normal.textColor = available ? new Color(0.55f, 0.33f, 0.04f) : new Color(0.65f, 0.16f, 0.13f);
                GUI.Label(new Rect(tx, py + 94f, tw, 24f), sub, promptSubStyle);

                GUI.color = new Color(0.35f, 0.23f, 0.12f, 0.45f);
                GUI.DrawTexture(new Rect(tx + 8f, py + 123f, tw - 16f, 2f), Texture2D.whiteTexture);
                GUI.color = Color.white;

                promptDescStyle.normal.textColor = new Color(0.24f, 0.16f, 0.09f);
                GUI.Label(new Rect(tx, py + 132f, tw, 110f), desc, promptDescStyle);

                promptHintStyle.normal.textColor = available ? new Color(0.28f, 0.16f, 0.05f) : new Color(0.65f, 0.16f, 0.13f);
                GUI.Label(new Rect(tx, py + ph - 56f, tw, 28f), hint, promptHintStyle);

                GUI.color = oldCol;
            }
        }
    }
}
