using System.Collections.Generic;
using UnityEngine;

namespace Laurel
{
    /// <summary>
    /// [임시 결정] UI 는 빠른 반복을 위해 IMGUI(1920×1080 기준 비율 스케일)로 그린다. 한글은 OS 폰트를 동적으로 사용.
    /// </summary>
    public partial class GameUI : MonoBehaviour
    {
        private GameRoot G => GameRoot.I;
        private Font font;
        private GUIStyle label, small, title, header, button, bigButton, box, center, tiny, rich;
        private Texture2D white;
        private Texture2D statusPanelTex, statusCardTex, pausePanelTex, lobbyBarTex;
        private float scale = 1f;
        private float VW => Screen.width / scale;
        private const float VH = 1080f;
        private bool showDeck;
        /// <summary>
        /// 적 체력 표시(머리 위 체력바, 화면 위 보스 체력 패널) 여부. 사용자 지시로 꺼 둠: 적 체력은 플레이어 화면에 보이지 않는다.
        /// 체력 데이터·피해 계산·페이즈 전환·사망 처리, 플레이어 체력 HUD, 타격 피해 숫자는 영향 없음. 다시 보이게 하려면 true.
        /// </summary>
        public const bool ShowEnemyHealth = false;

        private static readonly string[] FontCandidates = { "Apple SD Gothic Neo", "AppleSDGothicNeo-Regular", "AppleGothic", "Malgun Gothic", "맑은 고딕", "NanumGothic", "Noto Sans CJK KR", "Noto Sans KR", "Arial Unicode MS" };

        private void Init()
        {
            if (label != null) return;
            try
            {
                var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
                foreach (var c in FontCandidates) if (installed.Contains(c)) { font = Font.CreateDynamicFontFromOSFont(c, 24); break; }
                if (font == null) font = Font.CreateDynamicFontFromOSFont(FontCandidates, 24);
            }
            catch { font = null; }
            white = Texture2D.whiteTexture;
            statusPanelTex = Resources.Load<Texture2D>("LaurelUI/status_panel_bg");
            statusCardTex = Resources.Load<Texture2D>("LaurelUI/status_card_frame");
            pausePanelTex = Resources.Load<Texture2D>("LaurelUI/pause_panel_bg");
            lobbyBarTex = Resources.Load<Texture2D>("LaurelUI/lobby_bar_bg");
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 22, richText = true, wordWrap = true };
            label.normal.textColor = new Color(0.95f, 0.93f, 0.88f);
            small = new GUIStyle(label) { fontSize = 18 };
            tiny = new GUIStyle(label) { fontSize = 15 };
            rich = new GUIStyle(label) { fontSize = 20 };
            title = new GUIStyle(label) { fontSize = 76, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            header = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 22, richText = true, wordWrap = true, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(12, 12, 6, 6) };
            bigButton = new GUIStyle(button) { fontSize = 32, fontStyle = FontStyle.Bold };
            box = new GUIStyle(GUI.skin.box);
        }

        // ───────────── 그리기 도구 ─────────────

        private void Rect(Rect r, Color c) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old; }

        private void Panel(Rect r, float alpha = 0.88f)
        {
            Rect(r, new Color(0.06f, 0.06f, 0.09f, alpha));
            Rect(new Rect(r.x, r.y, r.width, 2), new Color(1f, 0.85f, 0.45f, 0.5f));
        }

        private void Line(Vector2 a, Vector2 b, Color c, float w)
        {
            var m = GUI.matrix;
            Vector2 d = b - a;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            // 해상도 스케일 행렬 위에 이동·회전을 곱한다 (RotateAroundPivot 은 스케일과 섞이면 어긋남)
            GUI.matrix = m * Matrix4x4.TRS(new Vector3(a.x, a.y, 0f), Quaternion.Euler(0f, 0f, ang), Vector3.one);
            Rect(new Rect(0f, -w * 0.5f, d.magnitude, w), c);
            GUI.matrix = m;
        }

        private void Bar(Rect r, float t, Color fg, Color bg)
        {
            Rect(r, bg);
            Rect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), fg);
        }

        private bool Btn(Rect r, string text, bool enabled = true, GUIStyle st = null)
        {
            bool old = GUI.enabled;
            GUI.enabled = enabled;
            bool c = GUI.Button(r, text, st ?? button);
            GUI.enabled = old;
            if (c) Sfx.Play("ui", 0.5f);
            return c;
        }

        private bool TextBtn(Rect r, string text, int fontSize = 34)
        {
            bool hover = Event.current != null && r.Contains(Event.current.mousePosition);
            var st = new GUIStyle(GUIStyle.none)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
            Color col = hover ? new Color(0.98f, 0.85f, 0.45f) : new Color(0.92f, 0.89f, 0.82f);
            st.normal.textColor = col;
            st.hover.textColor = new Color(0.98f, 0.85f, 0.45f);
            st.active.textColor = Color.white;
            bool c = GUI.Button(r, hover ? $"▶  {text}  ◀" : text, st);
            if (c) Sfx.Play("ui", 0.5f);
            return c;
        }

        private void Text(Rect r, string t, GUIStyle st = null, Color? color = null)
        {
            var s = st ?? label;
            if (color.HasValue) { var old = s.normal.textColor; s.normal.textColor = color.Value; GUI.Label(r, t, s); s.normal.textColor = old; }
            else GUI.Label(r, t, s);
        }

        private Vector2 WorldToGui(Vector3 w)
        {
            var cam = Camera.main;
            if (cam == null) return Vector2.zero;
            var sp = cam.WorldToScreenPoint(w);
            return new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        // ───────────── 메인 ─────────────

        private void OnGUI()
        {
            if (G == null) return;
            Init();
            scale = Screen.height / VH;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            if (G.State != GameState.Reward) rewardWasOpen = false;
            switch (G.State)
            {
                case GameState.Title: DrawTitle(); break;
                case GameState.Tutorial:
                case GameState.Node:
                    DrawWorldOverlay();
                    DrawUnifiedCombatHud();
                    break;
                case GameState.Map: DrawMap(); break;
                case GameState.Reward: DrawWorldOverlay(); DrawReward(); break;
                case GameState.Shop: DrawWorldOverlay(); DrawShop(); break;
                case GameState.Rest: DrawWorldOverlay(); DrawRest(); break;
                case GameState.Result: DrawResult(); break;
                case GameState.Death: DrawDeath(); break;
                case GameState.Lobby: DrawWorldOverlay(); DrawLobby(); break; // 로비는 중앙 메뉴·안내만 (HUD 패널·화살통 없음)
                case GameState.NectarTree: DrawNectarTree(); break;
                case GameState.ArcherySelect: DrawArcherySelect(); break;
                case GameState.Records: DrawRecords(); break;
                case GameState.Story: DrawStoryBackdrop(); DrawStory(); break;
                case GameState.ArcheryTest:
                    DrawWorldOverlay();
                    DrawUnifiedCombatHud();
                    DrawArcheryTestBar();
                    break;
            }
            if (G.StatusOpen && !G.Paused) DrawPlayerStatusPanel();
            if (G.Paused) DrawPause();
            DrawToast();
            if (GameRoot.IsBlitzMode) Text(new Rect(VW - 210, VH - 34, 115, 30), "<b>BLITZ</b>", small, new Color(0.45f, 0.92f, 1f));
            if (G.DevMode) Text(new Rect(VW - 90, VH - 34, 80, 30), "<b>DEV</b>", small, new Color(1f, 0.4f, 0.4f));
        }

        private void DrawStoryBackdrop()
        {
            var back = G.StoryReturnState;
            if (back == GameState.Node || back == GameState.Tutorial) { DrawWorldOverlay(); DrawUnifiedCombatHud(); }
            else if (back == GameState.Lobby) DrawWorldOverlay();
            else if (back == GameState.Map) DrawMap();
            else Rect(new Rect(0, 0, VW, VH), new Color(0.05f, 0.05f, 0.08f, 1f));
        }

        // ───────────── 타이틀 ─────────────

        private void DrawTitle()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.06f, 0.025f, 0.03f));
            DrawHellfireBottomEffect();

            // 타이틀 로고 뒤 은은한 불꽃·금빛 후광
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 2.1f);
            Rect(new Rect(VW * 0.5f - 360f, 155f, 720f, 180f), new Color(0.85f, 0.30f, 0.05f, 0.08f * pulse));
            Rect(new Rect(VW * 0.5f - 260f, 175f, 520f, 140f), new Color(1.0f, 0.65f, 0.18f, 0.07f * pulse));

            if (G.titleSprite != null && G.titleSprite.texture != null)
            {
                var tex = G.titleSprite.texture;
                Rect tr = G.titleSprite.textureRect;
                Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
                float logoW = 680f;
                float logoH = logoW * (tr.height / Mathf.Max(1f, tr.width));
                GUI.DrawTextureWithTexCoords(new Rect(VW * 0.5f - logoW * 0.5f, 170f, logoW, logoH), tex, uv);
            }
            Text(new Rect(0, 355, VW, 50), "월계수가 된 님프와 저주받은 궁술의 신", center, new Color(0.95f, 0.84f, 0.66f));
            float bx = VW * 0.5f - 200;
            if (G.ConfirmNewGame)
            {
                var cr = new Rect(bx - 60, 440, 520, 270);
                if (pausePanelTex != null) GUI.DrawTexture(cr, pausePanelTex, ScaleMode.StretchToFill);
                else Panel(cr);
                Text(new Rect(cr.x + 40, cr.y + 42, cr.width - 80, 110), "저장된 진행(넥타르·강화·스킬)이 모두 지워집니다.\n새 게임을 시작할까요?", center);
                if (StatusBtn(new Rect(cr.x + 50, cr.y + 168, 195, 58), "새로 시작")) { G.ConfirmNewGame = false; G.NewGame(); }
                if (StatusBtn(new Rect(cr.x + 275, cr.y + 168, 195, 58), "취소")) G.ConfirmNewGame = false;
                return;
            }
            float y = 450;
            if (G.CanContinue)
            {
                if (TextBtn(new Rect(bx, y, 400, 64), "이어하기 (로비)", 36)) G.Continue();
                y += 78;
            }
            if (TextBtn(new Rect(bx, y, 400, 64), "새 게임", 36))
            {
                if (SaveStore.Exists() && G.Profile.tutorialDone) G.ConfirmNewGame = true; else G.NewGame();
            }
            y += 78;
            if (TextBtn(new Rect(bx, y, 400, 60), "시연용 블리츠 (로비)", 32)) G.StartBlitz();
            y += 74;
            if (TextBtn(new Rect(bx, y, 400, 60), "아처리 테스트", 32)) G.OpenArcheryTest();
            y += 74;
            if (TextBtn(new Rect(bx, y, 400, 56), "종료", 30)) Application.Quit();
            Text(new Rect(20, VH - 80, VW - 40, 70), $"저장 위치: {SaveStore.FilePath}" + (SaveStore.LastLoadSource == "backup" ? "  (백업에서 복구됨)" : ""), tiny, new Color(0.88f, 0.8f, 0.68f, 0.85f));
            Text(new Rect(VW - 520, VH - 50, 500, 40), "조작: A/D 이동 · Space 점프 · Shift 대쉬 · 좌클릭 발사 · R 회수 · 우클릭/Q 버리기 · Esc 일시정지", tiny, new Color(0.92f, 0.84f, 0.72f, 0.9f));
        }

        // ───────────── 대화 ─────────────

        // 대사창(DrawStory)·안내 메시지(DrawToast)는 GameUI.Dialogue.cs (양피지 공용 대화창)

        // ───────────── 월드 오버레이 (적 체력바·피해 숫자) ─────────────

        private void DrawWorldOverlay()
        {
            var room = G.Room;
            bool isDemeter = G.Combat != null && G.Combat.Retriever is DemeterHarvest;
            if (room != null)
            {
                foreach (var e in room.Enemies)
                {
                    if (e == null || !e.IsAlive) continue;
                    if (!e.IsBoss)
                    {
                        var p = WorldToGui(e.Center + Vector3.up * (e.HalfSize.y + 0.45f));
                        if (ShowEnemyHealth) Bar(new Rect(p.x - 36, p.y, 72, 7), e.Hp / Mathf.Max(1f, e.MaxHp), e.IsElite ? new Color(1f, 0.5f, 0.2f) : new Color(0.9f, 0.25f, 0.25f), new Color(0, 0, 0, 0.6f));
                        string badges = e.Status.Badges();
                        if (e.IsElite || badges.Length > 0) Text(new Rect(p.x - 120, p.y - 26, 240, 24), (e.IsElite ? "<b>정예</b> " : "") + badges, new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.9f, 0.7f));
                        if (!isDemeter && e.StuckArrows.Count > 0) Text(new Rect(p.x + 38, p.y - 8, 60, 24), "↘" + e.StuckArrows.Count, tiny, new Color(0.8f, 0.9f, 1f));
                    }

                    if (isDemeter && e.StuckArrows.Count > 0)
                    {
                        int stacks = e.StuckArrows.Count;
                        var sp = WorldToGui(e.Center + Vector3.up * (e.HalfSize.y + 0.78f));
                        var stackStyle = new GUIStyle(label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                        string stackTxt = $"×{stacks}";
                        Text(new Rect(sp.x - 50 + 2, sp.y - 28 + 2, 100, 26), stackTxt, stackStyle, new Color(0f, 0f, 0f, 0.8f));
                        Text(new Rect(sp.x - 50, sp.y - 28, 100, 26), stackTxt, stackStyle, new Color(0.53f, 1f, 0.75f, 1f));

                        int shown = Mathf.Min(stacks, 8);
                        float pipW = 8f, pipH = 5f, gap = 2f;
                        float totalW = shown * pipW + (shown - 1) * gap;
                        float startX = sp.x - totalW * 0.5f;
                        float pipY = sp.y - 2f;
                        Rect(new Rect(startX - 2f, pipY - 2f, totalW + 4f, pipH + 4f), new Color(0.04f, 0.14f, 0.09f, 0.78f));
                        for (int i = 0; i < shown; i++)
                        {
                            Color pipCol = (i % 2 == 0) ? new Color(0.53f, 1f, 0.75f, 1f) : new Color(0.14f, 0.79f, 0.47f, 1f);
                            Rect(new Rect(startX + i * (pipW + gap), pipY, pipW, pipH), pipCol);
                        }
                    }
                }
            }
            if (G.Combat != null && G.Combat.Active && G.Avatar != null)
            {
                var p = WorldToGui(G.Combat.PlayerCenter + new Vector2(0f, 1.35f));
                int cur = G.Combat.Quiver.Count;
                int total = G.Combat.MaxQuiverCapacity;
                var st = new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                Color c = cur > 0 ? new Color(1f, 0.94f, 0.72f) : new Color(1f, 0.45f, 0.35f);
                string txt = $"{cur}/{total}";
                Text(new Rect(p.x - 60 + 2, p.y - 16 + 2, 120, 32), txt, st, new Color(0, 0, 0, 0.75f));
                Text(new Rect(p.x - 60, p.y - 16, 120, 32), txt, st, c);

                if (G.Combat.Launcher != null && G.Combat.Launcher.IsCharging)
                {
                    var gp = WorldToGui(G.Combat.PlayerCenter + new Vector2(0f, 1.72f));
                    float prog = G.Combat.Launcher.ChargeProgress;
                    Color fill = Color.Lerp(new Color(1f, 0.85f, 0.3f), new Color(0.45f, 1f, 0.9f), prog);
                    Bar(new Rect(gp.x - 42, gp.y - 5, 84, 10), prog, fill, new Color(0f, 0f, 0f, 0.65f));
                }
                else if (G.Combat.Retriever is DemeterHarvest dm && dm.IsCharging)
                {
                    var gp = WorldToGui(G.Combat.PlayerCenter + new Vector2(0f, 1.72f));
                    float prog = dm.ChargeProgress;
                    Color fill = Color.Lerp(new Color(0.45f, 0.95f, 0.4f), new Color(1f, 0.92f, 0.35f), prog);
                    Bar(new Rect(gp.x - 42, gp.y - 5, 84, 10), prog, fill, new Color(0f, 0f, 0f, 0.65f));
                }
            }
            if (Fx.I != null)
            {
                foreach (var t in Fx.I.texts)
                {
                    var p = WorldToGui(t.pos);
                    var st = new GUIStyle(label) { fontSize = t.size, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                    float a = Mathf.Clamp01(t.life / t.maxLife * 1.5f);
                    Text(new Rect(p.x - 150 + 2, p.y - 20 + 2, 300, 40), t.text, st, new Color(0, 0, 0, a * 0.7f));
                    Text(new Rect(p.x - 150, p.y - 20, 300, 40), t.text, st, t.color.WithAlpha(a));
                }
            }
        }

        // ───────────── HUD ─────────────

        // 로비 전용이던 예전 HUD(DrawHud)는 삭제: 로비는 메뉴·안내만, 전투는 GameUI.CombatHud.cs

        // 하단 화살통 HUD(DrawQuiver)는 GameUI.Quiver.cs

        private void DrawDeckStrip(RunState run)
        {
            var r = new Rect(VW * 0.5f - 500, VH - 70, 1000, 50);
            Panel(r, 0.7f);
            Text(new Rect(r.x + 14, r.y + 10, 970, 30), $"덱 {run.deck.Count}장 · " + DeckSummary(run), tiny);
        }

        private static string DeckSummary(RunState run)
        {
            var counts = new Dictionary<string, int>();
            foreach (var c in run.deck) { var n = c.Def.name; counts[n] = counts.TryGetValue(n, out var v) ? v + 1 : 1; }
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add($"{kv.Key}×{kv.Value}");
            return string.Join(", ", parts);
        }

        // ───────────── 튜토리얼 ─────────────

        // ───────────── 지도 ─────────────

        // 노드 선택 맵(DrawMap·MapLayout)은 GameUI.Map.cs

        // ───────────── 보상 ─────────────

        private bool rewardWasOpen;
        private float rewardGlowTimer;
        private Texture2D goldCoinTex;
        private readonly List<CoinParticle> coinParticles = new List<CoinParticle>();

        private struct CoinParticle
        {
            public Vector2 pos;
            public Vector2 vel;
            public float size;
            public float spin;
            public float spinSpeed;
            public float life;
            public float maxLife;
        }

        private void SpawnRewardCoinBurst(Vector2 origin)
        {
            if (goldCoinTex == null)
            {
                goldCoinTex = Resources.Load<Texture2D>("LaurelUI/gold_coin");
                if (goldCoinTex != null) goldCoinTex.filterMode = FilterMode.Point;
            }
            coinParticles.Clear();
            for (int i = 0; i < 36; i++)
            {
                float ang = UnityEngine.Random.Range(-Mathf.PI * 0.92f, -Mathf.PI * 0.08f);
                float spd = UnityEngine.Random.Range(420f, 1020f);
                float maxLife = UnityEngine.Random.Range(0.85f, 1.35f);
                coinParticles.Add(new CoinParticle
                {
                    pos = origin + new Vector2(UnityEngine.Random.Range(-220f, 220f), UnityEngine.Random.Range(-60f, 60f)),
                    vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd - UnityEngine.Random.Range(80f, 240f)),
                    size = UnityEngine.Random.Range(58f, 92f),
                    spin = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    spinSpeed = UnityEngine.Random.Range(9f, 18f),
                    life = maxLife,
                    maxLife = maxLife
                });
            }
        }

        private void UpdateAndDrawCoinParticles()
        {
            if (coinParticles.Count == 0 || goldCoinTex == null) return;
            bool repaint = Event.current.type == EventType.Repaint;
            float dt = repaint ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
            var prev = GUI.color;

            for (int i = coinParticles.Count - 1; i >= 0; i--)
            {
                var p = coinParticles[i];
                if (repaint)
                {
                    p.life -= dt;
                    if (p.life <= 0f)
                    {
                        coinParticles.RemoveAt(i);
                        continue;
                    }
                    p.vel.y += 1280f * dt;
                    p.pos += p.vel * dt;
                    p.spin += p.spinSpeed * dt;
                    coinParticles[i] = p;
                }

                float alpha = Mathf.Clamp01(p.life / (p.maxLife * 0.35f));
                float w = Mathf.Max(p.size * 0.18f, p.size * Mathf.Abs(Mathf.Cos(p.spin)));
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(new Rect(p.pos.x - w * 0.5f, p.pos.y - p.size * 0.5f, w, p.size), goldCoinTex, ScaleMode.StretchToFill);
            }
            GUI.color = prev;
        }

        private void DrawReward()
        {
            var rw = G.Reward;
            if (rw == null) return;
            var r = new Rect(VW * 0.5f - 700, 40, 1400, 1000);
            if (!rewardWasOpen)
            {
                rewardWasOpen = true;
                rewardGlowTimer = 0.75f;
                if (rw.arrows != null && rw.arrows.Count > 0)
                    SpawnRewardCoinBurst(r.center);
            }
            if (Event.current.type == EventType.Repaint && rewardGlowTimer > 0f)
                rewardGlowTimer = Mathf.Max(0f, rewardGlowTimer - Time.unscaledDeltaTime);

            Rect(new Rect(0, 0, VW, VH), new Color(0, 0, 0, 0.72f));
            // 세로형 화살 카드가 들어가도록 패널을 위아래로 넓게 쓴다

            if (rewardGlowTimer > 0f && Art.Soft != null && Art.Soft.texture != null)
            {
                float u = 1f - (rewardGlowTimer / 0.75f);
                float ease = 1f - (1f - u) * (1f - u);
                float fade = 1f - u;
                var prev = GUI.color;
                // 패널 뒤로 퍼지는 황금빛 후광
                float hw = Mathf.Lerp(900f, 2200f, ease);
                float hh = Mathf.Lerp(700f, 1550f, ease);
                GUI.color = new Color(1f, 0.84f, 0.25f, 0.85f * fade);
                GUI.DrawTexture(new Rect(r.center.x - hw * 0.5f, r.center.y - hh * 0.5f, hw, hh), Art.Soft.texture, ScaleMode.StretchToFill);
                GUI.color = prev;
            }

            bool hasArrows = rw.arrows != null && rw.arrows.Count > 0;
            if (!hasArrows)
            {
                if (statusPanelTex != null) GUI.DrawTexture(r, statusPanelTex, ScaleMode.StretchToFill);
                else Panel(r, 0.95f);
            }

            // 동전 파티클 버스트는 화살 보상 카드 뒤에서 터지도록 카드 전에 그린다
            UpdateAndDrawCoinParticles();

            if (rewardGlowTimer > 0f && Art.Soft != null && Art.Soft.texture != null)
            {
                float u = 1f - (rewardGlowTimer / 0.75f);
                float fade2 = Mathf.Pow(1f - u, 1.8f);
                var prev = GUI.color;
                // 열릴 때 화면을 감싸는 황금빛 플래시 & 상단 광채
                Rect(new Rect(0, 0, VW, VH), new Color(1f, 0.90f, 0.42f, 0.28f * fade2));
                float bw = Mathf.Lerp(600f, 1700f, u);
                float bh = Mathf.Lerp(420f, 1150f, u);
                GUI.color = new Color(1f, 0.94f, 0.58f, 0.55f * fade2);
                GUI.DrawTexture(new Rect(r.center.x - bw * 0.5f, r.center.y - bh * 0.5f, bw, bh), Art.Soft.texture, ScaleMode.StretchToFill);
                GUI.color = prev;
            }

            float padX = 56f, padTop = 48f, padBottom = 52f;
            Text(new Rect(r.x + padX, r.y + padTop, 1000, 48), $"<b><color=#F5D27A>{rw.title}</color></b>", header);
            string earned = "";
            if (rw.gold > 0) earned += $"골드 +{rw.gold}   ";
            if (rw.nectar > 0) earned += $"넥타르 +{rw.nectar} (저장됨)";
            float y = r.y + padTop + 56f;
            if (!string.IsNullOrEmpty(earned))
            {
                Text(new Rect(r.x + padX, y, 1000, 30), earned, small, new Color(1f, 0.85f, 0.5f));
                y += 38f;
            }
            else
            {
                y += 12f;
            }

            if (rw.relics.Count > 0)
            {
                Text(new Rect(r.x + padX, y, 900, 34), rw.relicTaken ? "<color=#888888>유물 선택 완료</color>" : "<b><color=#F5D27A>유물 하나를 고르세요</color></b>", small);
                if (!rw.relicTaken && rw.title.StartsWith("보상방") && StatusBtn(new Rect(r.xMax - padX - 250, y - 4, 250, 40), $"대신 골드 {rw.skipGold}")) G.TakeRewardGold();
                y += 42f;
                float cardW = 416f, cardGap = 20f;
                for (int i = 0; i < rw.relics.Count; i++)
                {
                    var rd = rw.relics[i];
                    var cell = new Rect(r.x + padX + i * (cardW + cardGap), y, cardW, 184f);
                    if (statusCardTex != null) { var oc = GUI.color; GUI.color = new Color(0.92f, 0.9f, 0.88f, 0.96f); GUI.DrawTexture(cell, statusCardTex, ScaleMode.StretchToFill); GUI.color = oc; }
                    else Rect(cell, new Color(0.13f, 0.12f, 0.16f));
                    Rect(new Rect(cell.x + 14, cell.y + 10, cell.width - 28, 4), DB.RarityColors[rd.rarity]);
                    Text(new Rect(cell.x + 18, cell.y + 18, cell.width - 36, 30), $"<b>{rd.name}</b>  <color=#{Hex(DB.RarityColors[rd.rarity])}>{rd.grade}</color>", small);
                    Text(new Rect(cell.x + 18, cell.y + 52, cell.width - 36, 76), rd.desc, tiny);
                    if (StatusBtn(new Rect(cell.x + 18, cell.y + 132, 160, 38), "가져가기", !rw.relicTaken)) G.TakeRewardRelic(rd);
                }
                y += 196f;
            }
            if (rw.arrows.Count > 0)
            {
                bool full = G.InStage1
                    ? (G.Combat == null || !G.Combat.HasQuiverSpace)
                    : (G.Run.NonRelicCardCount >= DB.Balance.player.quiverMax);
                Text(new Rect(r.x + padX, y, 1288, 34), rw.arrowTaken ? "<color=#888888>화살 선택 완료</color>" : (full ? "<color=#FF9080>화살통이 가득 차 더 받을 수 없습니다</color>" : "<b><color=#F5D27A>화살 하나를 고르세요</color></b> <color=#AAAAAA>(덱 = 화살통에 1장 추가)</color>"), small);
                y += 40;
                y += 52;
                cardZoom = rw.relics.Count > 0 ? 4 : 5;
                float cx = CardRowStart(r.center.x, rw.arrows.Count, 48f);
                for (int i = 0; i < rw.arrows.Count; i++) DrawArrowCard(new Vector2(cx + i * (CardSize.x + 48f), y), rw.arrows[i], rw.arrowTaken || full ? null : "가져가기", () => G.TakeRewardArrow(rw.arrows[i]));
                y += CardSize.y + CardButtonH + 16f;
                cardZoom = 4;
            }
            bool nothingTaken = !rw.arrowTaken && (rw.relics.Count == 0 || !rw.relicTaken) && rw.skipGold > 0;
            if (StatusBtn(new Rect(r.xMax - padX - 280, r.yMax - padBottom - 56, 280, 56), nothingTaken ? $"건너뛰기 (골드 +{rw.skipGold})" : (G.InStage1 ? "닫기" : "지도로"))) G.FinishReward();
        }

        // ───────────── 화살 선택 카드 ─────────────

        private static readonly Color CardGold = new Color32(244, 230, 186, 255);
        private static readonly Color CardText = new Color32(230, 220, 203, 255);
        private static readonly Color CardShadow = new Color32(12, 7, 6, 230);

        /// <summary>카드 아트 확대 배율 (1080p 기준 화면 픽셀). 상점처럼 카드가 많은 화면은 4, 보상 화면은 5.</summary>
        private int cardZoom = 4;
        /// <summary>카드 아트 1픽셀이 차지하는 GUI 단위. 화면 픽셀로 정수배가 되게 맞춰 픽셀이 흐려지거나 뭉개지지 않게 한다.</summary>
        private float CardPixel => Mathf.Max(1f, Mathf.Round(cardZoom * scale)) / scale;
        private Vector2 CardSize => new Vector2(ArrowCardArt.Width, ArrowCardArt.Height) * CardPixel;
        private const float CardButtonH = 44f;

        private float Snap(float v) => Mathf.Round(v * scale) / scale;

        private Rect ArtRect(Rect card, RectInt a)
        {
            float p = CardPixel;
            return new Rect(card.x + a.x * p, card.y + a.y * p, a.width * p, a.height * p);
        }

        private void ShadowText(Rect r, string t, GUIStyle st, Color color)
        {
            float o = Mathf.Max(1f, CardPixel * 0.5f);
            Text(new Rect(r.x + o, r.y + o, r.width, r.height), t, st, CardShadow);
            Text(r, t, st, color);
        }

        /// <summary>현재 덱(화살통)에 들어 있는 같은 화살 수</summary>
        private int OwnedCount(ArrowDef d)
        {
            var run = G.Run;
            if (run == null) return 0;
            int n = 0;
            foreach (var c in run.deck) if (c.baseCode == d.code) n++;
            return n;
        }

        private static Texture2D s_cardAuraTex;

        private static Texture2D EnsureCardAuraTex()
        {
            if (s_cardAuraTex != null) return s_cardAuraTex;
            const int w = 96, h = 144;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            // 카드 본체 영역(내부 u:0.18~0.82, v:0.14~0.86)에서 바깥으로 부드럽게 퍼지는 사각 아우라
            const float halfInnerX = 0.32f;
            const float halfInnerY = 0.36f;
            const float maxDistX = 0.50f - halfInnerX;
            const float maxDistY = 0.50f - halfInnerY;
            for (int y = 0; y < h; y++)
            {
                float ny = Mathf.Abs((y + 0.5f) / h - 0.5f);
                float dy = Mathf.Max(0f, (ny - halfInnerY) / maxDistY);
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs((x + 0.5f) / w - 0.5f);
                    float dx = Mathf.Max(0f, (nx - halfInnerX) / maxDistX);
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - d, 1.55f);
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * w + x] = new Color32(255, 255, 255, ab);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_cardAuraTex = tex;
            return s_cardAuraTex;
        }

        /// <summary>
        /// 금색 장식 테두리의 세로형 화살 카드. 위: 화살 이름 / 가운데: 능력 설명 / 아래: 보유 수량.
        /// 카드 전체 또는 아래 버튼을 눌러 선택한다.
        /// </summary>
        private void DrawArrowCard(Vector2 pos, ArrowDef d, string buttonText, System.Func<bool> onClick, string price = null)
        {
            var size = CardSize;
            var card = new Rect(Snap(pos.x), Snap(pos.y), size.x, size.y);
            bool selectable = buttonText != null;
            bool hover = selectable && card.Contains(Event.current.mousePosition);
            if (hover) card.y -= CardPixel * 2f; // 살짝 떠오름

            var oldColor = GUI.color;
            var auraTex = EnsureCardAuraTex();
            if (auraTex != null)
            {
                Color rCol = DB.RarityColors[Mathf.Clamp(d.rarity, 0, DB.RarityColors.Length - 1)];
                float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * (2.4f + d.rarity * 0.6f));
                float selMul = selectable ? 1f : 0.45f;
                float padX = size.x * (hover ? 0.24f : 0.19f);
                float padY = size.y * (hover ? 0.17f : 0.14f);

                // 바깥쪽으로 넓게 퍼지는 등급별 빛 아우라
                float outerAlpha = Mathf.Clamp01((0.62f + d.rarity * 0.10f) * selMul * pulse + (hover ? 0.22f : 0f));
                GUI.color = new Color(rCol.r, rCol.g, rCol.b, outerAlpha);
                GUI.DrawTexture(new Rect(card.x - padX, card.y - padY, size.x + padX * 2f, size.y + padY * 2f), auraTex, ScaleMode.StretchToFill);

                // 카드 테두리 바로 바깥쪽 밝은 빛 림
                float rimAlpha = Mathf.Clamp01((0.46f + d.rarity * 0.10f + (hover ? 0.25f : 0f)) * selMul * pulse);
                Color rimCol = Color.Lerp(rCol, Color.white, 0.30f);
                GUI.color = new Color(rimCol.r, rimCol.g, rimCol.b, rimAlpha);
                GUI.DrawTexture(new Rect(card.x - padX * 0.55f, card.y - padY * 0.55f, size.x + padX * 1.10f, size.y + padY * 1.10f), auraTex, ScaleMode.StretchToFill);
            }
            GUI.color = selectable ? oldColor : new Color(0.72f, 0.7f, 0.68f, 1f);
            GUI.DrawTexture(card, ArrowCardArt.Frame);
            // 윗 장식 화살촉 보석 = 화살 고유색
            var gc = GUI.color;
            GUI.color = new Color(d.tint.r, d.tint.g, d.tint.b, 1f) * gc;
            GUI.DrawTexture(ArtRect(card, ArrowCardArt.GemArea), ArrowCardArt.Gem);
            GUI.color = gc;

            // 위: 이름 (길면 줄여서 한 줄에)
            var nameRect = ArtRect(card, ArrowCardArt.NameArea);
            var nameStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(CardPixel * 6f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            while (nameStyle.fontSize > 14 && nameStyle.CalcSize(new GUIContent(d.name)).x > nameRect.width) nameStyle.fontSize--;
            ShadowText(nameRect, d.name, nameStyle, CardGold);

            // 가운데: 능력 설명 + 수치
            var desc = ArtRect(card, ArrowCardArt.DescArea);
            float pad = CardPixel * 1.5f;
            var inner = new Rect(desc.x + pad, desc.y + pad, desc.width - pad * 2f, desc.height - pad * 2f);
            string ability = string.IsNullOrEmpty(d.special) || d.special == "없음" ? "특수 능력 없음" : d.special;
            var descStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(CardPixel * 4.25f), alignment = TextAnchor.UpperCenter, wordWrap = true };
            var statStyle = new GUIStyle(tiny) { fontSize = Mathf.RoundToInt(CardPixel * 3.25f), alignment = TextAnchor.LowerCenter, wordWrap = true };
            float statH = CardPixel * 9f;
            while (descStyle.fontSize > 12 && descStyle.CalcHeight(new GUIContent(ability), inner.width) > inner.height - statH) descStyle.fontSize--;
            ShadowText(new Rect(inner.x, inner.y, inner.width, inner.height - statH), ability, descStyle, CardText);
            string stats = $"<color=#{Hex(DB.RarityColors[d.rarity])}>{d.grade}</color> · 피해 {d.DamageLabel}{(d.damageFilled ? "*" : "")}\n활시위 {d.draw:0.##}초{(d.drawFilled ? "*" : "")} · 무게 {d.weight:0.##}{(d.weightFilled ? "*" : "")}";
            Text(new Rect(inner.x, inner.yMax - statH, inner.width, statH), stats, statStyle, new Color(0.78f, 0.66f, 0.45f));

            // 아래: 수량 (현재 화살통에 있는 같은 화살 수)
            var countRect = ArtRect(card, ArrowCardArt.CountArea);
            int owned = OwnedCount(d);
            var countStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(CardPixel * 7.5f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            string countText = $"× {owned}";
            float countW = countStyle.CalcSize(new GUIContent(countText)).x;
            var capStyle = new GUIStyle(tiny) { fontSize = 14, alignment = TextAnchor.MiddleRight, wordWrap = false };
            Text(new Rect(countRect.x, countRect.y + 2f, countRect.width * 0.5f - countW * 0.5f - 6f, countRect.height), "보유", capStyle, new Color32(184, 154, 102, 255));
            ShadowText(countRect, countText, countStyle, CardGold);
            GUI.color = oldColor;

            // 카드 아래: 가격·선택 버튼
            var below = new Rect(card.x, Snap(pos.y) + size.y + 8f, size.x, CardButtonH);
            if (price != null) Text(new Rect(below.x, below.y - 2f, below.width, 22f), price, new GUIStyle(small) { fontSize = 17, alignment = TextAnchor.UpperCenter }, new Color(1f, 0.85f, 0.3f));
            if (selectable)
            {
                var btnRect = price != null ? new Rect(below.x + 20f, below.y + 20f, below.width - 40f, CardButtonH - 6f) : new Rect(below.x + 20f, below.y, below.width - 40f, CardButtonH);
                bool clicked = Btn(btnRect, buttonText);
                if (!clicked && GUI.Button(card, GUIContent.none, GUIStyle.none)) { clicked = true; Sfx.Play("ui", 0.5f); }
                if (clicked) onClick();
            }
        }

        /// <summary>카드 n장을 가로 가운데 정렬로 놓을 때 첫 카드의 x</summary>
        private float CardRowStart(float centerX, int n, float gap) => centerX - (n * CardSize.x + (n - 1) * gap) * 0.5f;

        // ───────────── 상점 ─────────────

        private void DrawShop()
        {
            var r = new Rect(VW * 0.5f - 900, 40, 1800, 1000);
            Panel(r, 0.95f);
            var run = G.Run;
            Text(new Rect(r.x + 30, r.y + 18, 900, 50), "<b>상점 — 떠돌이 대장장이 헤파이스토스의 제자</b>", header);
            Text(new Rect(r.x + 30, r.y + 70, 900, 30), $"골드 <b>{run.gold}</b>   넥타르 <b>{G.Profile.nectar}</b>   덱 {run.deck.Count}장   체력 {G.Avatar.Hp:0}/{G.Avatar.MaxHp:0}", small, new Color(1f, 0.85f, 0.5f));
            if (G.ShopRemoveMode) { DrawRemoveList(r); return; }
            float y = r.y + 112;
            int i = 0, arrowOffers = 0;
            foreach (var o in G.ShopOffers) if (o.kind == "arrow") arrowOffers++;
            float ax = CardRowStart(r.center.x, arrowOffers, 36f);
            foreach (var o in G.ShopOffers)
            {
                if (o.kind != "arrow") continue;
                DrawArrowCard(new Vector2(ax + i * (CardSize.x + 36f), y + 8f), DB.Arrow(o.arrowCode), o.sold ? null : "구매", () => G.Buy(o), o.sold ? "판매됨" : $"{o.price} G");
                i++;
            }
            y += CardSize.y + CardButtonH + 30f;
            i = 0;
            foreach (var o in G.ShopOffers)
            {
                if (o.kind != "relic") continue;
                var rd = DB.Relics[o.relicId];
                var cell = new Rect(r.x + 30 + i * 450, y, 430, 170);
                Rect(cell, new Color(0.13f, 0.12f, 0.16f));
                Rect(new Rect(cell.x, cell.y, cell.width, 5), DB.RarityColors[rd.rarity]);
                Text(new Rect(cell.x + 14, cell.y + 12, 400, 30), $"<b>{rd.name}</b>  <color=#{Hex(DB.RarityColors[rd.rarity])}>{rd.grade}</color>", small);
                Text(new Rect(cell.x + 14, cell.y + 46, 400, 80), rd.desc, tiny);
                Text(new Rect(cell.x + 280, cell.y + 124, 140, 36), o.sold ? "판매됨" : $"{o.price} G", small, new Color(1f, 0.85f, 0.3f));
                if (!o.sold && Btn(new Rect(cell.x + 14, cell.y + 124, 140, 38), "구매", run.gold >= o.price)) G.Buy(o);
                i++;
            }
            // 소모품·서비스
            float sx = r.x + 30 + 3 * 450;
            foreach (var o in G.ShopOffers)
            {
                if (o.kind != "heal" && o.kind != "ambrosia") continue;
                string desc = o.kind == "heal" ? $"체력 {DB.Balance.economy.healPotionAmount} 회복" : $"이번 도전 최대 체력 +{DB.Balance.economy.ambrosiaMaxHp}";
                if (Btn(new Rect(sx, y, 360, 78), $"{o.Title} — {o.price} G\n<size=16>{desc}{(o.sold ? " (판매됨)" : "")}</size>", !o.sold && run.gold >= o.price)) G.Buy(o);
                y += 88;
            }
            int rc = Loot.RemoveCost(run);
            if (Btn(new Rect(sx, y, 360, 78), $"화살 제거 — {(rc == 0 ? "무료(첫 회)" : rc + " G")}\n<size=16>덱에서 화살 1장 빼기</size>", run.gold >= rc && run.NonRelicCardCount > 1)) G.ShopRemoveMode = true;

            float by = r.y + r.height - 80;
            if (Btn(new Rect(r.x + 30, by, 300, 56), $"리롤 ({G.RerollGoldCost} G)", run.gold >= G.RerollGoldCost)) G.RerollShop(false);
            if (Btn(new Rect(r.x + 350, by, 300, 56), $"리롤 (넥타르 {DB.Balance.economy.rerollNectar})", G.Profile.nectar >= DB.Balance.economy.rerollNectar)) G.RerollShop(true);
            if (Btn(new Rect(r.x + r.width - 330, by - 4, 300, 60), G.InStage1 ? "닫기" : "지도로", true, bigButton))
            {
                if (G.InStage1) G.CloseStage1Shop();
                else G.LeaveNode();
            }
        }

        private void DrawRemoveList(Rect r)
        {
            var run = G.Run;
            Text(new Rect(r.x + 30, r.y + 110, 1200, 34), $"<b>제거할 화살을 고르세요</b> (비용 {Loot.RemoveCost(run)} G, 유물로 받은 조약돌은 제외)", small);
            float x = r.x + 30, y = r.y + 160;
            foreach (var c in new List<ArrowCard>(run.deck))
            {
                if (c.fromRelic) continue;
                if (Btn(new Rect(x, y, 260, 56), $"{c.Def.name}\n<size=14>피해 {c.Damage:0.#}</size>")) { G.RemoveCard(c); return; }
                x += 270;
                if (x > r.xMax - 280) { x = r.x + 30; y += 64; }
            }
            if (Btn(new Rect(r.x + r.width - 330, r.y + r.height - 84, 300, 60), "취소")) G.ShopRemoveMode = false;
        }

        // ───────────── 샘 ─────────────

        private void DrawRest()
        {
            var r = new Rect(VW * 0.5f - 450, 260, 900, 420);
            Panel(r, 0.95f);
            Text(new Rect(r.x + 30, r.y + 20, 800, 50), "<b>샘 — 카스탈리아의 샘물</b>", header);
            Text(new Rect(r.x + 30, r.y + 80, 840, 60), $"맑은 샘물이 솟는다. 한 가지를 고르세요.   체력 {G.Avatar.Hp:0}/{G.Avatar.MaxHp:0}", label);
            if (Btn(new Rect(r.x + 30, r.y + 160, 400, 110), $"샘물을 마신다\n<size=18>체력 {DB.Balance.economy.restHealRatio * 100:0}% 회복</size>", !G.RestUsed)) G.RestHeal();
            if (Btn(new Rect(r.x + 470, r.y + 160, 400, 110), "명상한다\n<size=18>이번 도전 최대 체력 +6</size>", !G.RestUsed)) G.RestMeditate();
            if (Btn(new Rect(r.x + r.width - 330, r.y + r.height - 80, 300, 60), "지도로", true, bigButton)) G.LeaveNode();
        }

        // ───────────── 결과·사망 ─────────────

        private void DrawResult()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.08f, 0.07f, 0.04f));
            Text(new Rect(0, 160, VW, 100), "<color=#F5D27A>3스테이지 클리어</color>", title);
            Text(new Rect(0, 280, VW, 60), "현재 개발 범위(1~3스테이지)의 끝입니다. 이야기는 다음 장에서 이어집니다.", center);
            var p = G.Profile;
            Text(new Rect(VW * 0.5f - 400, 380, 800, 260),
                $"이번 도전에서 얻은 넥타르: <b>{G.LastRunNectar}</b>\n보유 넥타르: <b>{p.nectar}</b>\n총 클리어: {p.clears}회 · 총 도전: {p.runs}회 · 사망: {p.deaths}회\n\n보스 처치로 해금된 스킬은 로비의 넥타르 강화에서 구매할 수 있습니다.", center);
            if (Btn(new Rect(VW * 0.5f - 200, 720, 400, 80), "로비로 돌아가기", true, bigButton)) G.GoLobby();
        }

        private void DrawDeath()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.09f, 0.025f, 0.03f));
            DrawHellfireBottomEffect();
            Text(new Rect(0, 180, VW, 100), "<color=#E06060>아폴론이 쓰러졌다</color>", title);
            Text(new Rect(0, 300, VW, 50), $"원인: {G.LastDeathCause} · {G.LastRunStage}스테이지", center);
            Text(new Rect(VW * 0.5f - 520, 380, 1040, 250),
                "<b>초기화</b>: 돈 · 화살 · 유물 · 도전 중 얻은 능력치와 일시 효과\n" +
                $"<b>유지</b>: 넥타르 <b>{G.Profile.nectar}</b> (이번 도전 +{G.LastRunNectar}) · 넥타르 강화 · 보스 해금 자격 · 구매한 스킬\n\n다음 도전은 1스테이지 처음부터 시작합니다.", center);
            if (Btn(new Rect(VW * 0.5f - 200, 700, 400, 80), "로비로", true, bigButton)) G.GoLobby();
        }

        private void DrawHellfireBottomEffect()
        {
            float t = Time.unscaledTime;
            float pulse = 0.88f + 0.12f * Mathf.Sin(t * 3.1f);

            // 1. 하단 전체를 덮는 다층 지옥불 열기 그라데이션
            const int glowLayers = 14;
            float glowMaxH = 340f;
            for (int i = 0; i < glowLayers; i++)
            {
                float u = i / (float)(glowLayers - 1); // 0=위쪽, 1=맨 아래
                float layerY = VH - glowMaxH * (1f - u);
                float layerH = glowMaxH / glowLayers + 2f;
                float a = Mathf.Pow(u, 1.85f) * 0.58f * pulse;
                Color c = Color.Lerp(new Color(0.55f, 0.06f, 0.02f, a), new Color(0.96f, 0.34f, 0.04f, a), u * u);
                Rect(new Rect(0f, layerY, VW, layerH), c);
            }

            // 2. 화면 하단 전체에서 일렁이며 솟아오르는 픽셀 불길 기둥
            const int cols = 56;
            float colW = VW / cols;
            for (int i = 0; i < cols; i++)
            {
                float seed = (i * 1.37f) % 6.28318f;
                float wave1 = Mathf.Sin(t * 4.4f + seed * 1.9f);
                float wave2 = Mathf.Sin(t * 7.3f - seed * 2.7f);
                float h = (78f + 46f * (0.5f + 0.5f * wave1) + 24f * (0.5f + 0.5f * wave2)) * pulse;
                float x = i * colW + wave2 * 4f;

                // 바깥 붉은 불길
                Rect(new Rect(x - 2f, VH - h, colW + 4f, h), new Color(0.82f, 0.14f, 0.03f, 0.42f));
                // 중간 주황 불길
                float midH = h * (0.58f + 0.14f * wave1);
                Rect(new Rect(x + 2f, VH - midH, Mathf.Max(4f, colW - 4f), midH), new Color(0.98f, 0.42f, 0.06f, 0.52f));
                // 하단 황금빛 열기 코어
                float coreH = h * (0.28f + 0.08f * wave2);
                Rect(new Rect(x + 5f, VH - coreH, Mathf.Max(2f, colW - 10f), coreH), new Color(1f, 0.78f, 0.22f, 0.58f));
            }

            // 3. 위로 치솟는 아지랑이 열기 줄기
            for (int i = 0; i < 24; i++)
            {
                float phase = (i * 0.417f) % 1f;
                float speed = 0.18f + (i % 4) * 0.045f;
                float prog = (t * speed + phase) % 1f;
                float baseX = ((i * 193 + 47) % (int)VW);
                float sway = Mathf.Sin(t * 2.8f + i * 1.7f) * 26f;
                float y = VH - prog * 420f;
                float alpha = (1f - prog) * 0.09f;
                Rect(new Rect(baseX + sway, y, 22f + (i % 3) * 14f, 70f), new Color(1f, 0.45f, 0.12f, alpha));
            }

            // 4. 하단 전체에서 날아오르는 불티(불꽃 입자)
            const int sparks = 68;
            for (int i = 0; i < sparks; i++)
            {
                float speed = 0.24f + (i % 7) * 0.055f;
                float offset = (i * 0.137f) % 1f;
                float prog = (t * speed + offset) % 1f;
                float baseX = ((i * 131 + 29) % (int)VW);
                float drift = Mathf.Sin(t * (2.2f + (i % 5) * 0.4f) + i) * 32f;
                float sy = VH + 8f - prog * (340f + (i % 5) * 55f);
                float size = Mathf.Lerp(7f + (i % 3) * 2f, 2f, prog);
                float alpha = Mathf.Sin(prog * Mathf.PI) * 0.95f;
                Color sparkCol = prog < 0.35f
                    ? new Color(1f, 0.88f, 0.35f, alpha)
                    : Color.Lerp(new Color(1f, 0.45f, 0.08f, alpha), new Color(0.75f, 0.12f, 0.04f, alpha), (prog - 0.35f) / 0.65f);
                Rect(new Rect(baseX + drift, sy, size, size), sparkCol);
            }
        }

        // ───────────── 로비 ─────────────

        private void DrawLobby()
        {
            float y = 22f;
            var r = new Rect(VW * 0.5f - 640f, y, 1280f, 104f);
            if (lobbyBarTex != null) GUI.DrawTexture(r, lobbyBarTex, ScaleMode.StretchToFill);
            else Panel(r, 0.9f);

            float padX = 44f, btnY = r.y + 22f, btnH = 60f, bw = 283f, gap = 20f;
            float x = r.x + padX;
            if (StatusBtn(new Rect(x, btnY, bw, btnH), "출정 (1스테이지)")) { G.StartRun(); return; }
            x += bw + gap;
            if (StatusBtn(new Rect(x, btnY, bw, btnH), $"넥타르 강화 ({G.Profile.nectar})")) G.OpenPanel(GameState.NectarTree);
            x += bw + gap;
            if (StatusBtn(new Rect(x, btnY, bw, btnH), "기록")) G.OpenPanel(GameState.Records);
            x += bw + gap;
            if (StatusBtn(new Rect(x, btnY, bw, btnH), "타이틀로")) G.GoTitle();

            Text(new Rect(r.x, r.yMax + 6f, r.width, 32f), "로비 수련장: 오른쪽 허수아비에게 고른 궁술 조합을 시험해 볼 수 있습니다.", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter }, new Color(0.92f, 0.88f, 0.76f));

            if (G.Combat != null && G.Combat.Active)
            {
                InitHudArt();
                EnsureHudStyles();
                DrawTopLeftOwnedArrows(G.Combat, HudX, 34f);
                DrawBottomLeftDropHud();
            }
        }

        private void DrawNectarTree()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.09f, 0.07f, 0.05f));
            var p = G.Profile;
            Text(new Rect(50, 24, 1200, 56), $"<b>넥타르 강화 — 개미굴</b>   <color=#C59BFF>◆ 넥타르 {p.nectar}</color>", header);
            Text(new Rect(50, 80, 1400, 30), "영구 강화입니다. 사망해도 유지됩니다. 유니크 스킬은 해당 보스를 쓰러뜨린 뒤에만 넥타르로 구매할 수 있습니다.", small, new Color(0.8f, 0.75f, 0.65f));
            var area = new Rect(60, 130, VW - 640, VH - 180);
            Rect(area, new Color(0.16f, 0.12f, 0.08f, 0.9f));
            // 흙 질감
            for (int i = 0; i < 40; i++)
            {
                float rx = area.x + (i * 97 % (int)area.width), ry = area.y + (i * 53 % (int)area.height);
                Rect(new Rect(rx, ry, 6 + i % 5, 4 + i % 3), new Color(0.25f, 0.18f, 0.1f, 0.6f));
            }
            Vector2 P(NectarNodeDef n) => new Vector2(area.x + 40 + n.x / 100f * (area.width - 80), area.y + 40 + n.y / 100f * (area.height - 80));
            // 굴(연결 통로)
            foreach (var n in DB.NectarNodes)
                foreach (var req in n.requires)
                    if (DB.NectarById.TryGetValue(req, out var rn))
                    {
                        bool open = p.Level(req) > 0;
                        Line(P(rn), P(n), open ? new Color(0.55f, 0.4f, 0.22f) : new Color(0.3f, 0.22f, 0.14f), 22);
                        Line(P(rn), P(n), open ? new Color(0.85f, 0.65f, 0.3f, 0.6f) : new Color(0.2f, 0.15f, 0.1f), 6);
                    }
            foreach (var n in DB.NectarNodes)
            {
                var c = P(n);
                var st = NectarShop.StateOf(p, n, out _);
                int lv = p.Level(n.id);
                Color col;
                string tag;
                switch (st)
                {
                    case NectarNodeState.Maxed: col = new Color(1f, 0.8f, 0.3f); tag = n.kind == "skill" ? "보유" : "MAX"; break;
                    case NectarNodeState.Available: col = new Color(0.45f, 0.9f, 0.5f); tag = $"{NectarShop.NextCost(p, n)}"; break;
                    case NectarNodeState.TooExpensive: col = new Color(0.55f, 0.6f, 0.45f); tag = $"{NectarShop.NextCost(p, n)}"; break;
                    case NectarNodeState.BossLocked: col = new Color(0.6f, 0.3f, 0.35f); tag = "보스"; break;
                    default: col = new Color(0.35f, 0.32f, 0.3f); tag = "잠김"; break;
                }
                float rad = n.kind == "skill" ? 48 : 38;
                bool sel = G.SelectedNectarNode == n;
                if (sel) Rect(new Rect(c.x - rad - 6, c.y - rad - 6, rad * 2 + 12, rad * 2 + 12), Color.white);
                Rect(new Rect(c.x - rad, c.y - rad, rad * 2, rad * 2), col);
                if (n.kind == "skill") Rect(new Rect(c.x - rad, c.y - rad, rad * 2, 6), new Color(0.9f, 0.5f, 1f));
                Text(new Rect(c.x - 90, c.y - rad - 30, 180, 28), n.name, new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter, fontSize = 15, wordWrap = false }, Color.white);
                Text(new Rect(c.x - rad, c.y - 14, rad * 2, 28), $"<b>{tag}</b>", new GUIStyle(small) { alignment = TextAnchor.MiddleCenter }, Color.black);
                if (n.MaxLevel > 1) Text(new Rect(c.x - rad, c.y + 10, rad * 2, 24), $"{lv}/{n.MaxLevel}", new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter }, new Color(0, 0, 0, 0.8f));
                if (GUI.Button(new Rect(c.x - rad, c.y - rad, rad * 2, rad * 2), GUIContent.none, GUIStyle.none)) { G.SelectedNectarNode = n; Sfx.Play("ui", 0.4f); }
            }
            // 상세
            var d = new Rect(VW - 560, 130, 520, VH - 180);
            Panel(d);
            var selN = G.SelectedNectarNode;
            if (selN == null) Text(new Rect(d.x + 20, d.y + 20, 480, 400), "노드를 눌러 자세히 보세요.\n\n<color=#7FE07F>초록</color> 구매 가능\n<color=#9AA080>올리브</color> 넥타르 부족\n<color=#A04C58>붉은색</color> 보스 처치 필요\n<color=#666666>회색</color> 선행 강화 필요\n<color=#FFD050>금색</color> 보유 / 최대\n\n보라색 띠가 있는 큰 노드는 유니크 스킬입니다.", label);
            else
            {
                var st = NectarShop.StateOf(p, selN, out string reason);
                int lv = p.Level(selN.id);
                Text(new Rect(d.x + 20, d.y + 18, 480, 40), $"<b>{selN.name}</b>", header);
                string kind = selN.kind == "skill" ? "유니크 스킬" : selN.kind == "launch" ? "발사 궁술 해금" : selN.kind == "retrieval" ? "회수 궁술 해금" : "능력치";
                Text(new Rect(d.x + 20, d.y + 64, 480, 30), $"{kind} · 레벨 {lv}/{selN.MaxLevel}", small, new Color(0.8f, 0.8f, 0.8f));
                Text(new Rect(d.x + 20, d.y + 100, 480, 120), selN.desc, label);
                string cond = selN.bossUnlock > 0 ? $"구매 조건: {selN.bossUnlock}스테이지 보스 처치 " + (p.BossDefeated(selN.bossUnlock) ? "<color=#7FE07F>(달성 — 구매 자격 있음)</color>" : "<color=#E07070>(미달성)</color>") : "";
                if (selN.requires.Count > 0) cond += (cond.Length > 0 ? "\n" : "") + "선행: " + string.Join(", ", selN.requires.ConvertAll(x => DB.NectarById[x].name));
                Text(new Rect(d.x + 20, d.y + 230, 480, 90), cond, small);
                string costs = "가격: " + string.Join(" → ", System.Array.ConvertAll(selN.cost, x => x.ToString()));
                Text(new Rect(d.x + 20, d.y + 320, 480, 30), costs, small, new Color(0.8f, 0.7f, 1f));
                Text(new Rect(d.x + 20, d.y + 360, 480, 60), reason, small, st == NectarNodeState.Available ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.7f, 0.6f));
                if (Btn(new Rect(d.x + 20, d.y + 430, 480, 70), st == NectarNodeState.Maxed ? "구매 완료" : $"넥타르 {NectarShop.NextCost(p, selN)} 로 구매", st == NectarNodeState.Available, bigButton)) G.BuyNectarNode(selN);
            }
            if (Btn(new Rect(d.x + 20, d.yMax - 80, 480, 60), "닫기 (Esc)")) G.ClosePanel();
        }

        private void DrawArcherySelect()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.06f, 0.07f, 0.1f, 0.97f));
            var p = G.Profile;
            Text(new Rect(60, 30, 1400, 56), "<b>궁술 선택</b>  <color=#AAAAAA>발사 1종 + 회수 1종 — 모든 조합 가능 (5 × 6 = 30)</color>", header);
            Text(new Rect(60, 90, 1400, 30), G.InArcheryTest
                ? "궁술 테스트 씬: 모든 궁술이 열려 있습니다. 고르면 화살이 화살통으로 돌아오고 바로 적용됩니다. 세이브에는 기록되지 않습니다."
                : "잠긴 궁술은 넥타르 강화(개미굴 오른쪽 가지)에서 해금합니다. 선택은 저장되고 다음 출정에 적용됩니다.", small, new Color(0.8f, 0.8f, 0.8f));
            float y = 150;
            Text(new Rect(60, y, 600, 40), "<b>발사 궁술</b>", small);
            foreach (var s in StyleNames.AllLaunch)
            {
                y += 70;
                bool unlocked = p.StyleUnlocked("launch", s.ToString());
                bool sel = p.launch == s.ToString();
                if (Btn(new Rect(60, y, 360, 60), (sel ? "▶ " : "") + StyleNames.Launch(s) + (unlocked ? "" : "  <color=#E07070>잠김</color>"), unlocked)) G.SelectLaunch(s);
                Text(new Rect(440, y + 4, 520, 60), StyleNames.LaunchDesc(s), tiny);
            }
            y = 150;
            Text(new Rect(1000, y, 600, 40), "<b>회수 궁술</b>", small);
            foreach (var s in StyleNames.AllRetrieval)
            {
                y += 70;
                bool unlocked = p.StyleUnlocked("retrieval", s.ToString());
                bool sel = p.retrieval == s.ToString();
                if (Btn(new Rect(1000, y, 360, 60), (sel ? "▶ " : "") + StyleNames.Retrieval(s) + (unlocked ? "" : "  <color=#E07070>잠김</color>"), unlocked)) G.SelectRetrieval(s);
                Text(new Rect(1380, y + 4, Mathf.Max(300, VW - 1420), 60), StyleNames.RetrievalDesc(s), tiny);
            }
            int l = 0, rr = 0;
            foreach (var s in StyleNames.AllLaunch) if (p.StyleUnlocked("launch", s.ToString())) l++;
            foreach (var s in StyleNames.AllRetrieval) if (p.StyleUnlocked("retrieval", s.ToString())) rr++;
            Text(new Rect(60, 700, 1200, 40), $"사용 가능한 조합: {l} × {rr} = <b>{l * rr}</b> / 30", small);
            if (Btn(new Rect(60, VH - 120, 360, 70), "닫기 (Esc)", true, bigButton)) G.ClosePanel();
            if (G.InArcheryTest && Btn(new Rect(440, VH - 120, 300, 70), "타이틀로", true, bigButton)) G.GoTitle();
        }

        /// <summary>궁술 테스트 씬 화면: 왼쪽 위 '궁술 선택' 버튼(현재 조합 표시) 하나만</summary>
        private void DrawArcheryTestBar()
        {
            var p = G.Profile;
            StyleNames.TryParseLaunch(p.launch, out var l);
            StyleNames.TryParseRetrieval(p.retrieval, out var r);
            // 밝은 숲 배경 위에서도 읽히도록 불투명한 어두운 패널 + 밝은 글자, 그 위에 투명 버튼
            var r0 = new Rect(VW * 0.5f - 320f, 20f, 640f, 64f);
            bool hover = r0.Contains(Event.current.mousePosition);
            // 불투명 + 선형 보정 (반투명이면 Linear 공간 합성에서 회색으로 바래 밝은 하늘 배경에서 안 읽힘)
            Rect(r0, ScreenColor(hover ? new Color(0.2f, 0.15f, 0.1f, 1f) : new Color(0.1f, 0.075f, 0.06f, 1f)));
            Rect(new Rect(r0.x, r0.y, r0.width, 3), ScreenColor(new Color(0.85f, 0.68f, 0.3f, 1f)));
            Text(new Rect(r0.x + 18, r0.y, r0.width - 24, r0.height), $"<b>궁술 선택</b> <size=17>(Esc / Tab)</size>   <size=19>{StyleNames.Launch(l)} · {StyleNames.Retrieval(r)}</size>",
                new GUIStyle(label) { alignment = TextAnchor.MiddleLeft, wordWrap = false }, ScreenColor(new Color(1f, 0.93f, 0.78f, 1f)));
            if (GUI.Button(r0, GUIContent.none, GUIStyle.none)) { Sfx.Play("ui", 0.5f); G.OpenPanel(GameState.ArcherySelect); }
        }

        private void DrawRecords()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0.06f, 0.06f, 0.08f, 0.97f));
            var p = G.Profile;
            Text(new Rect(60, 30, 1200, 56), "<b>기록</b>", header);
            string bosses = p.bossesDefeated.Count == 0 ? "없음" : string.Join(", ", p.bossesDefeated.ConvertAll(s => $"{s}스테이지 ({DB.Bosses[DB.Stage(s).boss].name})"));
            Text(new Rect(60, 110, 1400, 600),
                $"도전 {p.runs}회 · 사망 {p.deaths}회 · 3스테이지 클리어 {p.clears}회 · 최고 도달 {p.bestStage}스테이지 · 처치 {p.kills}\n" +
                $"넥타르: 보유 {p.nectar} · 누적 획득 {p.nectarEarnedTotal} · 사용 {p.nectarSpentTotal}\n" +
                $"보스 처치(스킬 구매 자격): {bosses}\n" +
                $"구매한 유니크 스킬: {(p.HasSkill("doubleJump") ? "더블점프 " : "")}{(p.HasSkill("dash") ? "대쉬 " : "")}{(p.HasSkill("tripleJump") ? "에로스의 날개" : "")}\n\n" +
                $"저장 파일: {SaveStore.FilePath}\n마지막 저장: {p.lastSavedUtc}\n" + (SaveStore.LastError != null ? $"<color=#FF8080>{SaveStore.LastError}</color>" : ""), label);
            if (Btn(new Rect(60, VH - 120, 360, 70), "닫기 (Esc)", true, bigButton)) G.ClosePanel();
            if (G.InArcheryTest && Btn(new Rect(440, VH - 120, 300, 70), "타이틀로", true, bigButton)) G.GoTitle();
        }

        // ───────────── 일시정지·토스트 ─────────────

        private void DrawPause()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0, 0, 0, 0.72f));
            var r = new Rect(VW * 0.5f - 440, 210, 880, 640);
            if (pausePanelTex != null) GUI.DrawTexture(r, pausePanelTex, ScaleMode.StretchToFill);
            else Panel(r, 0.96f);

            float padX = 56f, padTop = 44f;
            Text(new Rect(r.x + padX, r.y + padTop, r.width - padX * 2, 48), "<b><color=#F5D27A>일시정지</color></b>", new GUIStyle(header) { alignment = TextAnchor.MiddleCenter });

            var infoRect = new Rect(r.x + padX, r.y + padTop + 58f, r.width - padX * 2, 230f);
            if (statusCardTex != null) { var oc = GUI.color; GUI.color = new Color(0.92f, 0.9f, 0.88f, 0.96f); GUI.DrawTexture(infoRect, statusCardTex, ScaleMode.StretchToFill); GUI.color = oc; }
            else Panel(infoRect, 0.75f);
            Text(new Rect(infoRect.x + 28, infoRect.y + 22, infoRect.width - 56, infoRect.height - 44),
                "<b><color=#F5D27A>조작 안내</color></b>\n" +
                "A / D 이동 · Space 점프 (보유 시 공중 Space 더블점프) · Shift 대쉬 (보유 시)\n" +
                "좌클릭 발사 (궁술에 따라 연사·충전·찌르기) · R 회수 궁술 · 우클릭 / Q 버리기\n" +
                "마우스 조준 · Esc 일시정지\n\n" +
                "<color=#B8AE9A>개발자 모드 F12 (F9 넥타르, F10 방 정리, F11 보스 해금)</color>", small);

            float bx = r.center.x - 200f, by = infoRect.yMax + 24f;
            if (StatusBtn(new Rect(bx, by, 400, 62), "계속하기")) G.SetPaused(false);
            if (G.InStage1)
            {
                if (StatusBtn(new Rect(bx, by + 76, 400, 56), "1스테이지 다시 시작")) G.AbandonRun();
                return;
            }
            bool inRun = G.Run != null && !G.Run.isTutorial;
            if (G.State != GameState.Lobby && StatusBtn(new Rect(bx, by + 76, 400, 56), inRun ? "도전 포기 (사망 처리 → 로비)" : "튜토리얼 그만두기 (타이틀)")) G.AbandonRun();
            if (StatusBtn(new Rect(bx, by + 146, 400, 56), "타이틀로" + (inRun ? " (도전 포기)" : ""))) { if (inRun) G.AbandonRun(); G.GoTitle(); }
        }

        // ───────────── 플레이어 상태창 & 화살 슬롯 (Tab) ─────────────

        private bool StatusBtn(Rect r, string txt, bool enabled = true)
        {
            if (statusCardTex == null) return Btn(r, txt, enabled);
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            var old = GUI.color;
            GUI.color = !enabled ? new Color(0.5f, 0.48f, 0.45f, 0.8f) : (hover ? new Color(1.18f, 1.12f, 0.96f, 1f) : new Color(0.95f, 0.92f, 0.86f, 1f));
            GUI.DrawTexture(r, statusCardTex, ScaleMode.StretchToFill);
            GUI.color = old;
            var st = new GUIStyle(center)
            {
                font = font,
                fontSize = r.height >= 40f ? 20 : 15,
                fontStyle = FontStyle.Bold,
                richText = true
            };
            st.normal.textColor = enabled ? (hover ? new Color(1f, 0.94f, 0.72f) : new Color(0.96f, 0.88f, 0.68f)) : new Color(0.55f, 0.52f, 0.48f);
            GUI.Label(r, txt, st);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void DrawPlayerStatusPanel()
        {
            Rect(new Rect(0, 0, VW, VH), new Color(0, 0, 0, 0.72f));
            var r = new Rect(VW * 0.5f - 650, 100, 1300, 860);
            if (statusPanelTex != null) GUI.DrawTexture(r, statusPanelTex, ScaleMode.StretchToFill);
            else Panel(r, 0.96f);

            float padX = 56f, padTop = 48f, padBottom = 52f;
            Text(new Rect(r.x + padX, r.y + padTop, 700, 44), "<b><color=#F5D27A>플레이어 상태창 & 화살 슬롯</color></b>", header);
            if (StatusBtn(new Rect(r.xMax - padX - 154, r.y + padTop, 154, 44), "닫기 (Tab)")) { G.SetStatusOpen(false); return; }

            var run = G.Run ?? G.PracticeRun;
            var av = G.Avatar;

            // 왼쪽: 플레이어 상태 (너비 20% 축소: 392 -> 314)
            var left = new Rect(r.x + padX, r.y + padTop + 60f, 314f, r.height - padTop - padBottom - 60f);
            if (statusCardTex != null) { var oc = GUI.color; GUI.color = new Color(0.92f, 0.9f, 0.88f, 0.96f); GUI.DrawTexture(left, statusCardTex, ScaleMode.StretchToFill); GUI.color = oc; }
            else Panel(left, 0.75f);
            float ly = left.y + 24f;
            Text(new Rect(left.x + 22f, ly, left.width - 44f, 32f), "<b><color=#F5D27A>능력치 & 장비</color></b>", small);
            ly += 38f;

            if (av != null)
            {
                var st = av.Stats;
                string statText =
                    $"체력: <b>{av.Hp:0} / {av.MaxHp:0}</b>\n" +
                    $"공격력: <b>{st.attack:0.#}</b>   방어력: <b>{st.defense:0.#}</b>\n" +
                    $"공격속도: <b>+{st.attackSpeedBonus * 100f:0}%</b>\n" +
                    $"이동속도: <b>{st.moveMul * 100f:0}%</b>\n" +
                    $"점프: <b>{st.MaxJumps}단</b>   대쉬: <b>{(st.dash ? "해금" : "잠김")}</b>\n" +
                    $"재생: <b>{(st.regenPer5s > 0 ? $"+{st.regenPer5s:0.#}/5초" : "없음")}</b>\n" +
                    $"부활: <b>{(st.revive && (run == null || !run.reviveUsed) ? "가능" : "없음")}</b>";
                Text(new Rect(left.x + 22f, ly, left.width - 44f, 224f), statText, small);
                ly += 226f;
            }

            if (run != null)
            {
                string gearText =
                    $"발사 궁술: <b>{StyleNames.Launch(run.launch)}</b>\n" +
                    $"회수 방식: <b>{StyleNames.Retrieval(run.retrieval)}</b>\n" +
                    $"화살통: <b>{QuiverStats.Name(run.quiver)}</b> ({QuiverStats.ArrowCount(run.quiver)}발)\n" +
                    $"골드: <color=#F2C84B><b>{run.gold} G</b></color>  넥타르: <color=#C6A6FF><b>{G.Profile.nectar}</b></color>";
                Text(new Rect(left.x + 22f, ly, left.width - 44f, 126f), gearText, small);
            }

            // 오른쪽: 화살 슬롯 & 분해
            var right = new Rect(left.xMax + 20, left.y, r.xMax - padX - (left.xMax + 20), left.height);
            if (statusCardTex != null) { var oc = GUI.color; GUI.color = new Color(0.92f, 0.9f, 0.88f, 0.96f); GUI.DrawTexture(right, statusCardTex, ScaleMode.StretchToFill); GUI.color = oc; }
            else Panel(right, 0.75f);
            if (run == null)
            {
                Text(new Rect(right.x + 28, right.y + 26, 400, 34), "화살 슬롯 정보 없음", small);
                return;
            }

            int cap = G.Combat != null && G.Combat.Active ? G.Combat.MaxQuiverCapacity : QuiverStats.ArrowCount(run.quiver);
            Text(new Rect(right.x + 28, right.y + 24, right.width - 56, 34),
                $"<b><color=#F5D27A>화살 편성 ({run.deck.Count} / {cap})</color></b>  <color=#BBBBBB>— 드래그로 순서 변경 · 휠로 가로 이동</color>", small);

            // 화살 목록 (화살통 고정 슬롯 순서 우선, 나머지 필드 화살 포함)
            var ordered = new List<ArrowCard>();
            var seen = new HashSet<int>();
            if (G.Combat != null && G.Combat.Active && G.Combat.Quiver != null)
            {
                foreach (var b in G.Combat.Quiver.Slots)
                {
                    if (b != null && b.Card != null && seen.Add(b.Card.uid)) ordered.Add(b.Card);
                }
            }
            for (int i = 0; i < run.deck.Count; i++)
            {
                var c = run.deck[i];
                if (c != null && seen.Add(c.uid)) ordered.Add(c);
            }

            var stripRect = new Rect(right.x + 24f, right.y + 62f, right.width - 48f, 326f);
            const float arrowSlotW = 64f, gap = 6f, detailW = 204f;
            float cellH = 290f;
            if (selectedArrowIdx >= ordered.Count) selectedArrowIdx = -1;

            float SlotWidth(int idx, float dW) => arrowSlotW + dW;
            var ev = Event.current;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            bool doAnim = ev != null && ev.type == EventType.Repaint;

            float[] curDetailW = new float[ordered.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                int uid = ordered[i].uid;
                float targetDW = (i == selectedArrowIdx) ? detailW : 0f;
                if (!arrowDetailAnimW.TryGetValue(uid, out float dw)) dw = targetDW;
                if (doAnim)
                {
                    dw = Mathf.Lerp(dw, targetDW, 1f - Mathf.Exp(-14f * dt));
                    if (Mathf.Abs(dw - targetDW) < 0.5f) dw = targetDW;
                    arrowDetailAnimW[uid] = dw;
                }
                curDetailW[i] = dw;
            }

            float BaseSlotX(int idx)
            {
                float sx = 0f;
                for (int k = 0; k < idx; k++) sx += SlotWidth(k, curDetailW[k]) + gap;
                return sx;
            }

            float totalW = 0f;
            for (int k = 0; k < ordered.Count; k++) totalW += SlotWidth(k, curDetailW[k]) + (k > 0 ? gap : 0f);
            float maxScroll = Mathf.Max(0f, totalW - stripRect.width);
            statusArrowScrollX = Mathf.Clamp(statusArrowScrollX, 0f, maxScroll);

            if (dragControlId == 0) dragControlId = GUIUtility.GetControlID(FocusType.Passive);
            if (ev != null && ev.type == EventType.ScrollWheel && stripRect.Contains(ev.mousePosition) && maxScroll > 0f)
            {
                statusArrowScrollX = Mathf.Clamp(statusArrowScrollX + ev.delta.y * 48f, 0f, maxScroll);
                ev.Use();
            }

            Vector2 localMouse = ev != null ? ev.mousePosition - new Vector2(stripRect.x, stripRect.y) : new Vector2(-9999f, -9999f);
            if (ev != null && ev.type == EventType.MouseDrag && dragArrowIdx >= 0 && GUIUtility.hotControl == dragControlId)
            {
                if (Vector2.Distance(localMouse, dragStartMouse) > 8f)
                    isDraggingArrow = true;
                ev.Use();
            }

            int dropIdx = -1;
            if (isDraggingArrow && ordered.Count > 0)
            {
                float mx = localMouse.x + statusArrowScrollX;
                float bestDist = float.MaxValue;
                for (int k = 0; k < ordered.Count; k++)
                {
                    float center = BaseSlotX(k) + SlotWidth(k, curDetailW[k]) * 0.5f;
                    float dist = Mathf.Abs(mx - center);
                    if (dist < bestDist) { bestDist = dist; dropIdx = k; }
                }
            }

            // 드래그 중일 때의 시각적 슬롯 순서 계산 (옆 화살이 밀리도록)
            var visOrder = new List<int>(ordered.Count);
            for (int k = 0; k < ordered.Count; k++) visOrder.Add(k);
            if (isDraggingArrow && dragArrowIdx >= 0 && dropIdx >= 0 && dragArrowIdx < ordered.Count && dropIdx < ordered.Count && dropIdx != dragArrowIdx)
            {
                int moving = visOrder[dragArrowIdx];
                visOrder.RemoveAt(dragArrowIdx);
                visOrder.Insert(dropIdx, moving);
            }

            float[] targetSlotX = new float[ordered.Count];
            float accumX = 0f;
            for (int v = 0; v < visOrder.Count; v++)
            {
                int idx = visOrder[v];
                targetSlotX[idx] = accumX;
                accumX += SlotWidth(idx, curDetailW[idx]) + gap;
            }

            float[] curSlotX = new float[ordered.Count];
            for (int i = 0; i < ordered.Count; i++)
            {
                int uid = ordered[i].uid;
                float tx = targetSlotX[i];
                if (!arrowAnimX.TryGetValue(uid, out float ax)) ax = tx;
                if (doAnim)
                {
                    if (isDraggingArrow && i == dragArrowIdx)
                        ax = localMouse.x + statusArrowScrollX - arrowSlotW * 0.5f;
                    else
                    {
                        ax = Mathf.Lerp(ax, tx, 1f - Mathf.Exp(-16f * dt));
                        if (Mathf.Abs(ax - tx) < 0.5f) ax = tx;
                    }
                    arrowAnimX[uid] = ax;
                }
                curSlotX[i] = ax;
            }

            GUI.BeginGroup(stripRect);
            bool canDismantleAny = !run.isTutorial && run.NonRelicCardCount > 1;
            float cardY = 12f;

            if (slotArrowTex == null)
            {
                slotArrowTex = Resources.Load<Texture2D>("LaurelUI/slot_arrow");
                if (slotArrowTex != null) slotArrowTex.filterMode = FilterMode.Point;
            }

            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < ordered.Count; i++)
            {
                bool isDraggedCard = isDraggingArrow && i == dragArrowIdx;
                if ((pass == 0 && isDraggedCard) || (pass == 1 && !isDraggedCard)) continue;

                float cx = curSlotX[i] - statusArrowScrollX;
                float cyOffset = isDraggedCard ? -6f : 0f;
                var c = ordered[i];
                var arrowRect = new Rect(cx, cardY + cyOffset, arrowSlotW, cellH);
                bool isSelected = i == selectedArrowIdx;

                if (pass == 0 && ev != null && ev.type == EventType.MouseDown && ev.button == 0 && arrowRect.Contains(localMouse))
                {
                    dragArrowIdx = i;
                    dragStartMouse = localMouse;
                    isDraggingArrow = false;
                    GUIUtility.hotControl = dragControlId;
                    ev.Use();
                }

                float fullW = SlotWidth(i, curDetailW[i]);
                bool visible = cx + fullW >= -10f && cx <= stripRect.width + 10f;
                if (!visible) continue;

                var prevCol = GUI.color;

                // 선택된 화살 강조 테두리
                if (isSelected)
                    Rect(new Rect(arrowRect.x + 4f, arrowRect.y + 4f, arrowRect.width - 8f, arrowRect.height - 24f), new Color(1f, 0.86f, 0.25f, 0.16f));

                // 등급별 시트(일반~영웅 32x7, 신화 48x15)에서 몸체 막대만 동적으로 늘려 세로 배치
                const float pxScale = 4f;
                const float ah = 260f;
                float ay = arrowRect.y + 4f;
                DrawArrowSheetSprite(c.baseCode, new Vector2(arrowRect.center.x, ay + ah * 0.5f), ah, pxScale, isDraggedCard ? 0.94f : GUI.color.a);

                // 번호는 화살 아래쪽(깃털 밑)에 겹치지 않게 표시
                string numTag = c.testNumber > 0 ? $"#{c.testNumber}" : $"#{i + 1}";
                var numSt = new GUIStyle(tiny) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
                OutlinedText(new Rect(arrowRect.x, ay + ah + 2f, arrowRect.width, 22f), numTag, numSt, isSelected ? new Color(1f, 0.90f, 0.35f) : new Color(0.92f, 0.86f, 0.72f));
                GUI.color = prevCol;

                // 화살 클릭 시 오른쪽에 부드럽게 펼쳐지는 정보 & 분해 버튼 패널
                if (curDetailW[i] > 14f)
                {
                    float panelW = curDetailW[i] - 10f;
                    var clipRect = new Rect(cx + arrowSlotW + 4f, cardY + 18f, panelW, cellH - 46f);
                    GUI.BeginGroup(clipRect);
                    var detailRect = new Rect(0f, 0f, detailW - 10f, clipRect.height);
                    if (statusCardTex != null) GUI.DrawTexture(detailRect, statusCardTex, ScaleMode.StretchToFill);
                    else Panel(detailRect, 0.92f);
                    Rect(new Rect(detailRect.x + 12f, detailRect.y + 10f, detailRect.width - 24f, 4f), DB.RarityColors[Mathf.Clamp(c.Def.rarity, 0, DB.RarityColors.Length - 1)]);

                    Text(new Rect(detailRect.x + 14f, detailRect.y + 18f, detailRect.width - 28f, 28f), $"<b>{c.Def.name}</b>", small);
                    Text(new Rect(detailRect.x + 14f, detailRect.y + 48f, detailRect.width - 28f, 42f), $"피해 {c.Damage:0.#}  <color=#AAAAAA>({c.Def.grade})</color>", tiny);
                    if (!string.IsNullOrEmpty(c.Def.special) && c.Def.special != "없음")
                        Text(new Rect(detailRect.x + 14f, detailRect.y + 88f, detailRect.width - 28f, detailRect.height - 138f), $"<color=#CCCCCC>{c.Def.special}</color>", tiny);

                    int gold = GameRoot.ArrowDismantleGold(c);
                    bool canDismantle = canDismantleAny && !c.fromRelic && gold > 0;
                    string btnLabel = c.fromRelic ? "유물 화살" : (run.isTutorial ? "튜토리얼" : (run.NonRelicCardCount <= 1 ? "마지막 화살" : $"분해 (+{gold} G)"));
                    var btnRect = new Rect(detailRect.x + 14f, detailRect.yMax - 42f, detailRect.width - 28f, 30f);
                    if (!isDraggingArrow && isSelected && StatusBtn(btnRect, btnLabel, canDismantle))
                    {
                        GUI.EndGroup();
                        GUI.EndGroup();
                        selectedArrowIdx = -1;
                        G.DismantleArrow(c);
                        return;
                    }
                    GUI.EndGroup();
                }
            }

            // 가로 스크롤 바
            if (maxScroll > 0f)
            {
                float barY = stripRect.height - 10f;
                Rect(new Rect(0f, barY, stripRect.width, 6f), new Color(0.12f, 0.1f, 0.08f, 0.8f));
                float thumbW = Mathf.Max(48f, stripRect.width * (stripRect.width / totalW));
                float thumbX = (stripRect.width - thumbW) * (statusArrowScrollX / maxScroll);
                Rect(new Rect(thumbX, barY, thumbW, 6f), new Color(0.92f, 0.76f, 0.35f, 0.9f));
            }
            GUI.EndGroup();

            if (ev != null && ev.type == EventType.MouseUp && ev.button == 0 && dragArrowIdx >= 0)
            {
                if (GUIUtility.hotControl == dragControlId) GUIUtility.hotControl = 0;
                if (isDraggingArrow && dropIdx >= 0 && dropIdx != dragArrowIdx && dragArrowIdx < ordered.Count)
                {
                    var movingCard = ordered[dragArrowIdx];
                    ordered.RemoveAt(dragArrowIdx);
                    ordered.Insert(dropIdx, movingCard);

                    // 런 덱 / 화살통 순서 동기화
                    run.deck.Clear();
                    run.deck.AddRange(ordered);
                    run.quiverOrder.Clear();
                    for (int k = 0; k < ordered.Count; k++) run.quiverOrder.Add(ordered[k].uid);

                    // 실시간 전투 화살통 슬롯 순서도 함께 동기화 (좌상단 UI 즉시 반영)
                    if (G.Combat != null && G.Combat.Active && G.Combat.Quiver != null)
                        G.Combat.Quiver.SyncCardOrder(ordered);

                    if (selectedArrowIdx == dragArrowIdx) selectedArrowIdx = dropIdx;
                }
                else if (!isDraggingArrow)
                {
                    selectedArrowIdx = (selectedArrowIdx == dragArrowIdx) ? -1 : dragArrowIdx;
                }
                dragArrowIdx = -1;
                isDraggingArrow = false;
                ev.Use();
            }

            // 화살 편성 아래: 보유 유물 영역
            float relicY = stripRect.yMax + 14f;
            float relicAreaH = right.yMax - 20f - relicY;
            if (relicAreaH > 50f)
            {
                Rect(new Rect(right.x + 24f, relicY - 6f, right.width - 48f, 1f), new Color(0.55f, 0.46f, 0.30f, 0.55f));
                Text(new Rect(right.x + 28f, relicY, right.width - 56f, 28f), $"<b><color=#F5D27A>보유 유물 ({run.relics.Count})</color></b>", small);
                float ry = relicY + 34f;
                if (run.relics.Count == 0)
                {
                    Text(new Rect(right.x + 28f, ry, right.width - 56f, 26f), "<color=#999999>보유한 유물이 없습니다</color>", tiny);
                }
                else
                {
                    const int rCols = 2;
                    float rCellW = (right.width - 56f - 16f) / rCols;
                    float rCellH = 52f;
                    int idx = 0;
                    foreach (var id in run.relics)
                    {
                        if (!DB.Relics.TryGetValue(id, out var rd)) continue;
                        int rc = idx % rCols;
                        int rr = idx / rCols;
                        float rx = right.x + 28f + rc * (rCellW + 16f);
                        float cy = ry + rr * (rCellH + 6f);
                        if (cy + rCellH > right.yMax - 16f) break;
                        string hex = Hex(DB.RarityColors[Mathf.Clamp(rd.rarity, 0, DB.RarityColors.Length - 1)]);
                        Text(new Rect(rx, cy, rCellW, rCellH), $"<color=#{hex}>◆ {rd.name}</color>\n<size=13><color=#BBBBBB>{rd.desc}</color></size>", tiny);
                        idx++;
                    }
                }
            }
        }

        private Texture2D stdArrowSheetTex;
        private Texture2D mythicArrowSheetTex;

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

        private void DrawArrowSheetSprite(int arrowCode, Vector2 center, float totalHeight, float pxScale, float alpha)
        {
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

            int lookupCode = arrowCode <= 0 ? 1 : arrowCode;
            int mIdx = System.Array.IndexOf(MythicSheetCodes, lookupCode);
            bool isMythic = mIdx >= 0 && mythicArrowSheetTex != null;

            Texture2D tex;
            int col, row, cols, cellW, cellH, tipPx, shaftStartPx, shaftEndPx, fletchPx;
            if (isMythic)
            {
                tex = mythicArrowSheetTex;
                cols = 3; cellW = 15; cellH = 48;
                col = mIdx % cols; row = mIdx / cols;
                tipPx = 18; shaftStartPx = 18; shaftEndPx = 36; fletchPx = 11;
            }
            else
            {
                tex = stdArrowSheetTex;
                if (tex == null) return;
                int sIdx = System.Array.IndexOf(StdSheetCodes, lookupCode);
                if (sIdx < 0) sIdx = 0;
                cols = 7; cellW = 7; cellH = 32;
                col = sIdx % cols; row = sIdx / cols;
                tipPx = 9; shaftStartPx = 12; shaftEndPx = 22; fletchPx = 8;
            }

            float tw = tex.width;
            float th = tex.height;
            float uCell = (col * cellW) / tw;
            float uw = cellW / tw;
            float vTop = 1f - (row * cellH) / th;
            float vBot = 1f - ((row + 1) * cellH) / th;

            float tipH = tipPx * pxScale;
            float fletchH = fletchPx * pxScale;
            float shaftH = Mathf.Max(pxScale, totalHeight - tipH - fletchH);
            float drawW = cellW * pxScale;
            float xLeft = center.x - drawW * 0.5f;
            float yTop = center.y - totalHeight * 0.5f;

            var prevCol = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            // 1) 화살촉 (상단)
            GUI.DrawTextureWithTexCoords(
                new Rect(xLeft, yTop, drawW, tipH),
                tex,
                new Rect(uCell, vTop - tipPx / th, uw, tipPx / th));

            // 2) 몸체 막대 (중앙 -> 동적 연장)
            GUI.DrawTextureWithTexCoords(
                new Rect(xLeft, yTop + tipH, drawW, shaftH),
                tex,
                new Rect(uCell, vTop - shaftEndPx / th, uw, (shaftEndPx - shaftStartPx) / th));

            // 3) 깃털 (하단)
            GUI.DrawTextureWithTexCoords(
                new Rect(xLeft, yTop + tipH + shaftH, drawW, fletchH),
                tex,
                new Rect(uCell, vBot, uw, fletchPx / th));

            GUI.color = prevCol;
        }

        private Texture2D slotArrowTex;
        private float statusArrowScrollX;
        private int selectedArrowIdx = -1;
        private int dragArrowIdx = -1;
        private int dragControlId;
        private Vector2 dragStartMouse;
        private bool isDraggingArrow;
        private readonly Dictionary<int, float> arrowAnimX = new Dictionary<int, float>();
        private readonly Dictionary<int, float> arrowDetailAnimW = new Dictionary<int, float>();
    }
}
