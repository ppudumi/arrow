using UnityEngine;
using UnityEngine.Rendering;

namespace Laurel
{
    public enum PixelRenderMode
    {
        OutlineOnly = 0,
        PlayerAndOutline = 1,
        FullScene = 2
    }

    /// <summary>
    /// URP 호환 픽셀 렌더링 효과 + 화면 우측 상단 드래그 슬라이더.
    /// 씬의 Main Camera 에 부착하고 자식 카메라(PixelRenderCam)를 연결해 사용한다.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class PixelRenderEffect : MonoBehaviour
    {
        public const int MinPixelSize = 1;
        public const int MaxPixelSize = 8;
        public const int MinOutlineThickness = 0;
        public const int MaxOutlineThickness = 4;

        public static bool IsPointerOverPixelSlider { get; private set; }
        public static bool AimAssistEnabled { get; set; } = true;
        public static bool GrayscaleFilterEnabled { get; set; } = false;
        public static int GlobalPixelSize { get; private set; } = 3;
        public static int GlobalOutlineThickness { get; private set; } = 1;
        public static int PlayerOutlineThickness { get; private set; } = 1;
        public static int EnemyOutlineThickness { get; private set; } = 1;
        public static int TerrainOutlineThickness { get; private set; } = 1;
        public static int FxOutlineThickness { get; private set; } = 0;
        public static PixelRenderMode GlobalRenderMode { get; private set; } = PixelRenderMode.FullScene;
        private static bool globalInitialized;

        public static void SetPlayerOutlineThickness(int v) => PlayerOutlineThickness = Mathf.Clamp(v, MinOutlineThickness, MaxOutlineThickness);
        public static void SetEnemyOutlineThickness(int v) => EnemyOutlineThickness = Mathf.Clamp(v, MinOutlineThickness, MaxOutlineThickness);
        public static void SetTerrainOutlineThickness(int v) => TerrainOutlineThickness = Mathf.Clamp(v, MinOutlineThickness, MaxOutlineThickness);
        public static void SetFxOutlineThickness(int v) => FxOutlineThickness = Mathf.Clamp(v, MinOutlineThickness, MaxOutlineThickness);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGlobalState()
        {
            globalInitialized = false;
            IsPointerOverPixelSlider = false;
            PlayerOutlineThickness = 1;
            EnemyOutlineThickness = 1;
            TerrainOutlineThickness = 1;
            FxOutlineThickness = 0;
        }

        [Range(MinPixelSize, MaxPixelSize)]
        public int pixelSize = 3;
        [Range(MinOutlineThickness, MaxOutlineThickness)]
        public int outlineThickness = 1;
        public PixelRenderMode renderMode = PixelRenderMode.FullScene;
        public Camera subCam;

        private const int PlayerOutlineRenderLayer = 31;
        private const int EnemyOutlineRenderLayer = 30;
        public const int FxOverlayRenderLayer = 29;

        private Camera mainCam;
        private Camera charCam;
        private int savedCullingMask;
        private RenderTexture rt;
        private RenderTexture charRt;
        private RenderTexture enemyRt;
        private RenderTexture terrainRt;
        private RenderTexture fxRt;
        private int rtW, rtH;
        private bool draggingPixel;
        private bool draggingOutline;
        private GUIStyle labelStyle;
        private GUIStyle radioLabelStyle;
        private Material outlineMat;
        private Material enemyOutlineMat;
        private Material terrainOutlineMat;
        private Material fxOutlineMat;
        private Material grayscaleMat;
        private RenderTexture grayRt;
        private int grayW, grayH;
        private GameObject cachedPlayerGo;
        private Renderer[] cachedRenderers;
        private int cachedChildCount = -1;

        private void OnDisable()
        {
            RestorePlayerLayers();
        }

        private void Awake()
        {
            mainCam = GetComponent<Camera>();
            if (mainCam == null) { enabled = false; return; }
            savedCullingMask = mainCam.cullingMask;

            if (!globalInitialized)
            {
                GlobalPixelSize = Mathf.Clamp(pixelSize, MinPixelSize, MaxPixelSize);
                GlobalOutlineThickness = Mathf.Clamp(outlineThickness, MinOutlineThickness, MaxOutlineThickness);
                GlobalRenderMode = renderMode;
                globalInitialized = true;
            }
            else
            {
                pixelSize = GlobalPixelSize;
                outlineThickness = GlobalOutlineThickness;
                renderMode = GlobalRenderMode;
            }
        }

        private void LateUpdate()
        {
            if (mainCam == null) return;
            if (subCam == null)
            {
                var existing = transform.Find("PixelRenderCam");
                if (existing != null) subCam = existing.GetComponent<Camera>();
                if (subCam == null)
                {
                    var go = new GameObject("PixelRenderCam");
                    go.transform.SetParent(transform, false);
                    subCam = go.AddComponent<Camera>();
                    subCam.enabled = false;
                }
            }

            if (globalInitialized)
            {
                pixelSize = GlobalPixelSize;
                outlineThickness = GlobalOutlineThickness;
                renderMode = GlobalRenderMode;
            }

            bool needFullSceneRt = renderMode == PixelRenderMode.FullScene && pixelSize > 1;
            bool needGrayRt = !needFullSceneRt && GrayscaleFilterEnabled;
            bool needCharRt = renderMode != PixelRenderMode.FullScene || pixelSize > 1
                || TerrainOutlineThickness > 0 || FxOutlineThickness > 0
                || PlayerOutlineThickness > 0 || EnemyOutlineThickness > 0;
            if (!needGrayRt && grayRt != null) { grayRt.Release(); grayRt = null; }
            if (!needCharRt && !needGrayRt)
            {
                if (subCam.enabled) subCam.enabled = false;
                if (mainCam.cullingMask != savedCullingMask) mainCam.cullingMask = savedCullingMask;
                return;
            }

            int wantW = Mathf.Max(64, Screen.width / pixelSize);
            int wantH = Mathf.Max(36, Screen.height / pixelSize);
            if (!needFullSceneRt && rt != null) { rt.Release(); rt = null; }
            if (needCharRt && (charRt == null || enemyRt == null || terrainRt == null || fxRt == null || rtW != wantW || rtH != wantH || (needFullSceneRt && rt == null)))
            {
                if (rt != null) { rt.Release(); rt = null; }
                if (charRt != null) { charRt.Release(); charRt = null; }
                if (enemyRt != null) { enemyRt.Release(); enemyRt = null; }
                if (terrainRt != null) { terrainRt.Release(); terrainRt = null; }
                if (fxRt != null) { fxRt.Release(); fxRt = null; }
                rtW = wantW;
                rtH = wantH;
                if (needFullSceneRt)
                {
                    rt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.Default)
                    {
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    rt.Create();
                }
                charRt = new RenderTexture(rtW, rtH, 16, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                charRt.Create();
                enemyRt = new RenderTexture(rtW, rtH, 16, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                enemyRt.Create();
                terrainRt = new RenderTexture(rtW, rtH, 16, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                terrainRt.Create();
                fxRt = new RenderTexture(rtW, rtH, 16, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                fxRt.Create();
            }
            if (needGrayRt && (grayRt == null || grayW != Screen.width || grayH != Screen.height))
            {
                if (grayRt != null) grayRt.Release();
                grayW = Screen.width;
                grayH = Screen.height;
                grayRt = new RenderTexture(grayW, grayH, 24, RenderTextureFormat.Default)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                grayRt.Create();
            }

            subCam.orthographic = mainCam.orthographic;
            subCam.orthographicSize = mainCam.orthographicSize;

            if (needFullSceneRt || needGrayRt)
            {
                subCam.backgroundColor = mainCam.backgroundColor;
                subCam.clearFlags = mainCam.clearFlags;
                subCam.cullingMask = renderMode == PixelRenderMode.PlayerAndOutline
                    ? savedCullingMask & ~((1 << PlayerOutlineRenderLayer) | (1 << EnemyOutlineRenderLayer) | (1 << FxOverlayRenderLayer))
                    : savedCullingMask & ~(1 << FxOverlayRenderLayer);
                subCam.targetTexture = needFullSceneRt ? rt : grayRt;
                subCam.enabled = true;
                mainCam.cullingMask = 0;
            }
            else
            {
                if (subCam.enabled) subCam.enabled = false;
                mainCam.cullingMask = renderMode == PixelRenderMode.PlayerAndOutline
                    ? savedCullingMask & ~((1 << PlayerOutlineRenderLayer) | (1 << EnemyOutlineRenderLayer) | (1 << FxOverlayRenderLayer))
                    : savedCullingMask & ~(1 << FxOverlayRenderLayer);
            }

            if (needCharRt) RenderPlayerSilhouette();
        }

        private readonly System.Collections.Generic.List<Enemy> trackedEnemies = new System.Collections.Generic.List<Enemy>();

        private static bool ShouldOutlineRenderer(Renderer r, GameObject rootGo)
        {
            if (r == null || r.gameObject == rootGo) return false;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return false;
            Transform t = r.transform;
            while (t != null && t != rootGo.transform)
            {
                string n = t.name;
                if (n == "HpBar" || n == "Aura") return false;
                t = t.parent;
            }
            return true;
        }

        private void EnsurePlayerRendererCache(GameObject playerGo)
        {
            if (playerGo == null) return;
            int childCount = playerGo.transform.childCount;
            if (cachedPlayerGo == playerGo && cachedRenderers != null && cachedChildCount == childCount) return;
            cachedPlayerGo = playerGo;
            cachedChildCount = childCount;
            cachedRenderers = playerGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                var r = cachedRenderers[i];
                if (ShouldOutlineRenderer(r, playerGo))
                    r.gameObject.layer = PlayerOutlineRenderLayer;
            }
        }

        private void EnsureEnemyOutlineLayers()
        {
            var room = GameRoot.I != null ? GameRoot.I.Room : null;
            if (room == null) return;
            var enemies = room.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e == null || !e.IsAlive) continue;
                if (!trackedEnemies.Contains(e)) trackedEnemies.Add(e);
                var renderers = e.GetComponentsInChildren<Renderer>(true);
                for (int j = 0; j < renderers.Length; j++)
                {
                    var r = renderers[j];
                    if (ShouldOutlineRenderer(r, e.gameObject) && r.gameObject.layer != EnemyOutlineRenderLayer)
                        r.gameObject.layer = EnemyOutlineRenderLayer;
                }
            }
            for (int i = trackedEnemies.Count - 1; i >= 0; i--)
            {
                var e = trackedEnemies[i];
                if (e == null || !e.IsAlive) trackedEnemies.RemoveAt(i);
            }
        }

        private void RestorePlayerLayers()
        {
            if (cachedRenderers != null)
            {
                for (int i = 0; i < cachedRenderers.Length; i++)
                {
                    var r = cachedRenderers[i];
                    if (r != null && r.gameObject != cachedPlayerGo && r.gameObject.layer == PlayerOutlineRenderLayer)
                        r.gameObject.layer = 0;
                }
            }
            for (int i = 0; i < trackedEnemies.Count; i++)
            {
                var e = trackedEnemies[i];
                if (e == null) continue;
                var renderers = e.GetComponentsInChildren<Renderer>(true);
                for (int j = 0; j < renderers.Length; j++)
                {
                    var r = renderers[j];
                    if (r != null && r.gameObject != e.gameObject && r.gameObject.layer == EnemyOutlineRenderLayer)
                        r.gameObject.layer = 0;
                }
            }
            trackedEnemies.Clear();
            cachedRenderers = null;
            cachedPlayerGo = null;
            cachedChildCount = -1;
        }

        private void RenderPlayerSilhouette()
        {
            var playerGo = GameRoot.I != null ? GameRoot.I.PlayerGO : null;
            bool hasPlayer = playerGo != null && playerGo.activeInHierarchy;
            if (charRt == null) return;

            if (charCam == null)
            {
                var go = new GameObject("PixelCharCam");
                go.transform.SetParent(subCam.transform, false);
                charCam = go.AddComponent<Camera>();
                charCam.enabled = false;
            }
            charCam.orthographic = mainCam.orthographic;
            charCam.orthographicSize = mainCam.orthographicSize;
            charCam.clearFlags = CameraClearFlags.SolidColor;
            charCam.backgroundColor = new Color(0f, 0f, 0f, 0f);

            if (hasPlayer) EnsurePlayerRendererCache(playerGo);
            charCam.cullingMask = 1 << PlayerOutlineRenderLayer;
            charCam.targetTexture = charRt;
            charCam.Render();

            EnsureEnemyOutlineLayers();
            if (enemyRt != null && trackedEnemies.Count > 0)
            {
                charCam.cullingMask = 1 << EnemyOutlineRenderLayer;
                charCam.targetTexture = enemyRt;
                charCam.Render();
            }

            if (terrainRt != null && TerrainOutlineThickness > 0)
            {
                charCam.cullingMask = Layers.TerrainMask;
                charCam.targetTexture = terrainRt;
                charCam.Render();
            }

            if (fxRt != null)
            {
                charCam.cullingMask = 1 << FxOverlayRenderLayer;
                charCam.targetTexture = fxRt;
                charCam.Render();
            }
        }

        private bool TryGetPlayerScreenRect(out Rect guiRect, out Rect uvRect)
        {
            guiRect = default;
            uvRect = default;
            if (mainCam == null || cachedRenderers == null || cachedRenderers.Length == 0) return false;

            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                var r = cachedRenderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!hasBounds) { combined = r.bounds; hasBounds = true; }
                else combined.Encapsulate(r.bounds);
            }
            if (!hasBounds) return false;

            Vector3 sMin = mainCam.WorldToScreenPoint(new Vector3(combined.min.x, combined.min.y, combined.center.z));
            Vector3 sMax = mainCam.WorldToScreenPoint(new Vector3(combined.max.x, combined.max.y, combined.center.z));
            if (sMin.z < 0f && sMax.z < 0f) return false;

            float pad = (outlineThickness + 2) * Mathf.Max(1, pixelSize) + 28f;
            float x0 = Mathf.Clamp(Mathf.Min(sMin.x, sMax.x) - pad, 0f, Screen.width);
            float x1 = Mathf.Clamp(Mathf.Max(sMin.x, sMax.x) + pad, 0f, Screen.width);
            float y0 = Mathf.Clamp(Mathf.Min(sMin.y, sMax.y) - pad, 0f, Screen.height);
            float y1 = Mathf.Clamp(Mathf.Max(sMin.y, sMax.y) + pad, 0f, Screen.height);

            float w = x1 - x0;
            float h = y1 - y0;
            if (w <= 1f || h <= 1f) return false;

            guiRect = new Rect(x0, Screen.height - y1, w, h);
            uvRect = new Rect(x0 / Screen.width, y0 / Screen.height, w / Screen.width, h / Screen.height);
            return true;
        }

        private void OnGUI()
        {
            GUI.depth = 100;

            bool drawFullScene = renderMode == PixelRenderMode.FullScene && pixelSize > 1 && rt != null;
            bool drawGrayScene = !drawFullScene && GrayscaleFilterEnabled && grayRt != null;
            bool drawCharOverlay = (renderMode != PixelRenderMode.FullScene || pixelSize > 1
                || TerrainOutlineThickness > 0 || FxOutlineThickness > 0
                || PlayerOutlineThickness > 0 || EnemyOutlineThickness > 0)
                && charRt != null && GameRoot.I != null
                && ((GameRoot.I.PlayerGO != null && GameRoot.I.PlayerGO.activeInHierarchy) || trackedEnemies.Count > 0);

            if (Event.current.type == EventType.Repaint)
            {
                if (drawFullScene || drawGrayScene)
                {
                    var sceneTex = drawFullScene ? rt : grayRt;
                    if (GrayscaleFilterEnabled)
                    {
                        if (grayscaleMat == null)
                        {
                            var gsh = Resources.Load<Shader>("LaurelFx/GrayscaleFilter") ?? Shader.Find("Laurel/GrayscaleFilter");
                            if (gsh != null) grayscaleMat = new Material(gsh);
                        }
                        if (grayscaleMat != null)
                            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), sceneTex, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, grayscaleMat);
                        else
                            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), sceneTex, ScaleMode.StretchToFill, false);
                    }
                    else
                    {
                        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), sceneTex, ScaleMode.StretchToFill, false);
                    }
                }

                if (drawCharOverlay)
                {
                    bool outlineOnlyPass = renderMode == PixelRenderMode.OutlineOnly || (renderMode == PixelRenderMode.FullScene && pixelSize <= 1);
                    if (terrainRt != null && TerrainOutlineThickness > 0)
                    {
                        if (terrainOutlineMat == null)
                        {
                            var sh = Resources.Load<Shader>("LaurelFx/PixelOutline") ?? Shader.Find("Laurel/PixelOutline");
                            if (sh != null) terrainOutlineMat = new Material(sh);
                        }
                        if (terrainOutlineMat != null)
                        {
                            terrainOutlineMat.SetColor("_OutlineColor", Color.black);
                            terrainOutlineMat.SetFloat("_Thickness", TerrainOutlineThickness);
                            terrainOutlineMat.SetFloat("_OutlineOnly", 1f);
                            terrainOutlineMat.SetFloat("_Grayscale", GrayscaleFilterEnabled ? 1f : 0f);
                            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), terrainRt, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, terrainOutlineMat);
                        }
                    }

                    if (outlineMat == null)
                    {
                        var sh = Resources.Load<Shader>("LaurelFx/PixelOutline") ?? Shader.Find("Laurel/PixelOutline");
                        if (sh != null) outlineMat = new Material(sh);
                    }
                    if (outlineMat != null && GameRoot.I.PlayerGO != null && GameRoot.I.PlayerGO.activeInHierarchy && (!outlineOnlyPass || PlayerOutlineThickness > 0))
                    {
                        outlineMat.SetColor("_OutlineColor", Color.black);
                        outlineMat.SetFloat("_Thickness", PlayerOutlineThickness);
                        outlineMat.SetFloat("_OutlineOnly", outlineOnlyPass ? 1f : 0f);
                        outlineMat.SetFloat("_Grayscale", GrayscaleFilterEnabled ? 1f : 0f);
                        Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), charRt, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, outlineMat);
                    }

                    if (enemyRt != null && trackedEnemies.Count > 0 && (!outlineOnlyPass || EnemyOutlineThickness > 0))
                    {
                        if (enemyOutlineMat == null)
                        {
                            var sh = Resources.Load<Shader>("LaurelFx/PixelOutline") ?? Shader.Find("Laurel/PixelOutline");
                            if (sh != null) enemyOutlineMat = new Material(sh);
                        }
                        if (enemyOutlineMat != null)
                        {
                            enemyOutlineMat.SetColor("_OutlineColor", Color.white);
                            enemyOutlineMat.SetFloat("_Thickness", EnemyOutlineThickness);
                            enemyOutlineMat.SetFloat("_OutlineOnly", outlineOnlyPass ? 1f : 0f);
                            enemyOutlineMat.SetFloat("_Grayscale", GrayscaleFilterEnabled ? 1f : 0f);
                            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), enemyRt, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, enemyOutlineMat);
                        }
                    }

                    if (fxRt != null)
                    {
                        if (FxOutlineThickness > 0)
                        {
                            if (fxOutlineMat == null)
                            {
                                var sh = Resources.Load<Shader>("LaurelFx/PixelOutline") ?? Shader.Find("Laurel/PixelOutline");
                                if (sh != null) fxOutlineMat = new Material(sh);
                            }
                            if (fxOutlineMat != null)
                            {
                                fxOutlineMat.SetColor("_OutlineColor", Color.black);
                                fxOutlineMat.SetFloat("_Thickness", FxOutlineThickness);
                                fxOutlineMat.SetFloat("_OutlineOnly", 0f);
                                fxOutlineMat.SetFloat("_Grayscale", GrayscaleFilterEnabled ? 1f : 0f);
                                Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), fxRt, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, fxOutlineMat);
                            }
                        }
                        else
                        {
                            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), fxRt, ScaleMode.StretchToFill, true);
                        }
                    }
                }
            }

            if (GameRoot.I == null || (!GameRoot.I.InArcheryTest && !GameRoot.I.InStage1 && GameRoot.I.State != GameState.Lobby))
            {
                IsPointerOverPixelSlider = false;
                draggingPixel = false;
                draggingOutline = false;
                return;
            }

            const float VW = 1920f, VH = 1080f;
            float scale = Mathf.Min(Screen.width / VW, Screen.height / VH);
            if (scale <= 0.001f) return;

            Matrix4x4 prev = GUI.matrix;
            float ox = (Screen.width - VW * scale) * 0.5f;
            float oy = (Screen.height - VH * scale) * 0.5f;
            GUI.matrix = Matrix4x4.TRS(new Vector3(ox, oy, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

            var panel = new Rect(VW - 296f, 24f, 272f, 294f);
            GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.9f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = new Color(0.85f, 0.68f, 0.3f, 0.95f);
            GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (labelStyle == null)
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            if (radioLabelStyle == null)
                radioLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleLeft };

            string pixelTxt = pixelSize <= 1 ? "픽셀 크기  원본 (1x)" : $"픽셀 크기  {pixelSize}x";
            int nextPixel = DrawIntSlider(panel.x, panel.y + 6f, panel.width, pixelTxt, pixelSize, MinPixelSize, MaxPixelSize, ref draggingPixel);
            if (nextPixel != pixelSize)
            {
                pixelSize = nextPixel;
                GlobalPixelSize = nextPixel;
            }

            string outlineTxt = outlineThickness <= 0 ? "윤곽 두께  끔 (0px)" : $"윤곽 두께  {outlineThickness}px";
            int nextOutline = DrawIntSlider(panel.x, panel.y + 68f, panel.width, outlineTxt, outlineThickness, MinOutlineThickness, MaxOutlineThickness, ref draggingOutline);
            if (nextOutline != outlineThickness)
            {
                outlineThickness = nextOutline;
                GlobalOutlineThickness = nextOutline;
                PlayerOutlineThickness = nextOutline;
                EnemyOutlineThickness = nextOutline;
                TerrainOutlineThickness = nextOutline;
            }

            GUI.color = new Color(0.32f, 0.28f, 0.22f, 0.8f);
            GUI.DrawTexture(new Rect(panel.x + 12f, panel.y + 126f, panel.width - 24f, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            DrawRadioOption(panel.x, panel.y + 132f, panel.width, "플레이어의 윤곽선만", PixelRenderMode.OutlineOnly);
            DrawRadioOption(panel.x, panel.y + 160f, panel.width, "플레이어 + 윤곽선", PixelRenderMode.PlayerAndOutline);
            DrawRadioOption(panel.x, panel.y + 188f, panel.width, "기존 상태 유지", PixelRenderMode.FullScene);

            GUI.color = new Color(0.32f, 0.28f, 0.22f, 0.8f);
            GUI.DrawTexture(new Rect(panel.x + 12f, panel.y + 220f, panel.width - 24f, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            AimAssistEnabled = DrawCheckboxToggle(panel.x, panel.y + 226f, panel.width, "에임 어시스트", AimAssistEnabled);
            GrayscaleFilterEnabled = DrawCheckboxToggle(panel.x, panel.y + 256f, panel.width, "흑백 필터", GrayscaleFilterEnabled);

            Vector2 mp = Event.current.mousePosition;
            IsPointerOverPixelSlider = panel.Contains(mp) || draggingPixel || draggingOutline;
            GUI.matrix = prev;
        }

        private void DrawRadioOption(float x, float y, float width, string labelText, PixelRenderMode option)
        {
            var row = new Rect(x + 12f, y, width - 24f, 26f);
            bool selected = renderMode == option;

            var outer = new Rect(row.x + 2f, row.y + 5f, 16f, 16f);
            GUI.color = selected ? new Color(0.85f, 0.68f, 0.3f, 1f) : new Color(0.45f, 0.42f, 0.38f, 1f);
            GUI.DrawTexture(outer, Texture2D.whiteTexture);

            var innerBg = new Rect(outer.x + 2f, outer.y + 2f, 12f, 12f);
            GUI.color = new Color(0.12f, 0.1f, 0.09f, 1f);
            GUI.DrawTexture(innerBg, Texture2D.whiteTexture);

            if (selected)
            {
                var dot = new Rect(outer.x + 4f, outer.y + 4f, 8f, 8f);
                GUI.color = new Color(0.45f, 0.92f, 0.65f, 1f);
                GUI.DrawTexture(dot, Texture2D.whiteTexture);
            }

            radioLabelStyle.normal.textColor = selected ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.72f, 0.66f);
            GUI.color = Color.white;
            GUI.Label(new Rect(row.x + 26f, row.y, row.width - 26f, row.height), labelText, radioLabelStyle);

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
            {
                renderMode = option;
                GlobalRenderMode = option;
                e.Use();
            }
        }

        private bool DrawCheckboxToggle(float x, float y, float width, string labelText, bool current)
        {
            var row = new Rect(x + 12f, y, width - 24f, 28f);

            var box = new Rect(row.x + 2f, row.y + 6f, 16f, 16f);
            GUI.color = current ? new Color(0.85f, 0.68f, 0.3f, 1f) : new Color(0.45f, 0.42f, 0.38f, 1f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = new Color(0.12f, 0.1f, 0.09f, 1f);
            GUI.DrawTexture(new Rect(box.x + 2f, box.y + 2f, 12f, 12f), Texture2D.whiteTexture);
            if (current)
            {
                GUI.color = new Color(0.45f, 0.92f, 0.65f, 1f);
                GUI.DrawTexture(new Rect(box.x + 4f, box.y + 4f, 8f, 8f), Texture2D.whiteTexture);
            }

            radioLabelStyle.normal.textColor = current ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.72f, 0.66f);
            GUI.color = Color.white;
            GUI.Label(new Rect(row.x + 26f, row.y, row.width - 70f, row.height), labelText, radioLabelStyle);

            radioLabelStyle.normal.textColor = current ? new Color(0.45f, 0.92f, 0.65f) : new Color(0.85f, 0.45f, 0.42f);
            GUI.Label(new Rect(row.xMax - 42f, row.y, 42f, row.height), current ? "ON" : "OFF", radioLabelStyle);

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
            {
                current = !current;
                e.Use();
            }
            return current;
        }

        private int DrawIntSlider(float x, float y, float width, string labelText, int value, int minVal, int maxVal, ref bool isDragging)
        {
            labelStyle.normal.textColor = new Color(1f, 0.93f, 0.78f);
            GUI.Label(new Rect(x + 12f, y, width - 24f, 24f), labelText, labelStyle);

            var track = new Rect(x + 14f, y + 36f, width - 28f, 8f);
            GUI.color = new Color(0.22f, 0.2f, 0.18f, 1f);
            GUI.DrawTexture(track, Texture2D.whiteTexture);

            float ratio = (value - minVal) / (float)Mathf.Max(1, maxVal - minVal);
            GUI.color = new Color(0.45f, 0.92f, 0.65f, 1f);
            GUI.DrawTexture(new Rect(track.x, track.y, track.width * ratio, track.height), Texture2D.whiteTexture);

            float knobX = track.x + track.width * ratio;
            GUI.color = new Color(1f, 0.9f, 0.45f, 1f);
            GUI.DrawTexture(new Rect(knobX - 7f, track.y - 6f, 14f, 20f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            Event e = Event.current;
            Vector2 mp = e.mousePosition;
            var hitArea = new Rect(track.x - 10f, track.y - 12f, track.width + 20f, 32f);
            if (e.type == EventType.MouseDown && e.button == 0 && hitArea.Contains(mp))
            {
                isDragging = true;
                value = SnapIntFromMouse(mp.x, track, minVal, maxVal);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && isDragging)
            {
                value = SnapIntFromMouse(mp.x, track, minVal, maxVal);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && isDragging)
            {
                isDragging = false;
                e.Use();
            }
            return value;
        }

        private static int SnapIntFromMouse(float mouseX, Rect track, int minVal, int maxVal)
        {
            float t = Mathf.Clamp01((mouseX - track.x) / Mathf.Max(1f, track.width));
            return Mathf.RoundToInt(Mathf.Lerp(minVal, maxVal, t));
        }

        private void OnDestroy()
        {
            IsPointerOverPixelSlider = false;
            if (mainCam != null) mainCam.cullingMask = savedCullingMask;
            if (rt != null) { rt.Release(); Destroy(rt); }
            if (charRt != null) { charRt.Release(); Destroy(charRt); }
            if (outlineMat != null) Destroy(outlineMat);
        }
    }
}
