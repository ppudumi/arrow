using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Laurel
{
    /// <summary>떠오르는 숫자, 파편, 번개·범위 표시 같은 임시 연출. 모두 수명이 있고 자동 정리된다.</summary>
    public class Fx : MonoBehaviour
    {
        public static Fx I { get; private set; }

        public class FloatText
        {
            public Vector3 pos;
            public string text;
            public Color color;
            public float life, maxLife;
            public int size;
        }

        private class Particle
        {
            public SpriteRenderer sr;
            public Vector2 vel;
            public float life, maxLife, gravity, startScale;
        }

        private class TimedLine
        {
            public LineRenderer lr;
            public float life, maxLife;
            public Color color;
        }

        public readonly List<FloatText> texts = new List<FloatText>();
        private readonly List<Particle> particles = new List<Particle>();
        private readonly Stack<SpriteRenderer> particlePool = new Stack<SpriteRenderer>();
        private readonly List<TimedLine> lines = new List<TimedLine>();
        private readonly Stack<LineRenderer> linePool = new Stack<LineRenderer>();

        private void Awake() { I = this; }

        public static void Text(Vector3 pos, string text, Color color, int size = 26, float life = 0.9f)
        {
            if (I == null) return;
            if (I.texts.Count > 80) I.texts.RemoveAt(0);
            I.texts.Add(new FloatText { pos = pos + new Vector3(Random.Range(-0.2f, 0.2f), 0.2f, 0), text = text, color = color, life = life, maxLife = life, size = size });
        }

        public static void Burst(Vector2 pos, Color color, int count, float speed = 6f, float size = 0.18f, float life = 0.45f, float gravity = 12f)
        {
            if (I == null) return;
            for (int i = 0; i < count; i++)
            {
                if (I.particles.Count > 400) break;
                var sr = I.particlePool.Count > 0 ? I.particlePool.Pop() : MakeParticle();
                sr.sprite = Art.Square;
                sr.gameObject.SetActive(true);
                sr.transform.position = pos;
                sr.color = color;
                float s = size * Random.Range(0.6f, 1.3f);
                sr.transform.localScale = new Vector3(s, s, 1f);
                var dir = Random.insideUnitCircle.normalized * speed * Random.Range(0.3f, 1f);
                I.particles.Add(new Particle { sr = sr, vel = dir, life = life, maxLife = life, gravity = gravity, startScale = s });
            }
        }

        /// <summary>지정 방향(dir) 부채꼴로 흩어지는 먼지 파티클을 생성합니다.</summary>
        private static Sprite leafSprite;
        private static readonly Color[] OliveLeafColors =
        {
            new Color(0.56f, 0.66f, 0.55f, 1f),
            new Color(0.36f, 0.46f, 0.34f, 1f),
            new Color(0.77f, 0.83f, 0.74f, 1f),
            new Color(0.22f, 0.31f, 0.20f, 1f)
        };

        /// <summary>화살이 나뭇잎을 스칠 때 화살 위치에서 올리브 나뭇잎이 흩날리며 떨어진다.</summary>
        public static void LeafFlutter(Vector2 pos, Vector2 arrowDir, int count = 4)
        {
            if (I == null) return;
            if (leafSprite == null)
            {
                const int w = 8, h = 5;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float nx = (x - 3.5f) / 3.5f;
                        float ny = (y - 2.0f) / 2.0f;
                        bool inside = (nx * nx * 0.75f + ny * ny) <= 1f;
                        px[y * w + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                    }
                tex.SetPixels32(px);
                tex.Apply();
                leafSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 24f, 0, SpriteMeshType.FullRect);
            }

            Vector2 dir = arrowDir.sqrMagnitude > 0.0001f ? arrowDir.normalized : Vector2.right;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("LeafFx");
                go.transform.position = (Vector3)(pos + Random.insideUnitCircle * 0.16f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = leafSprite;
                sr.color = OliveLeafColors[Random.Range(0, OliveLeafColors.Length)];
                sr.sortingOrder = 18;
                float scale = Random.Range(0.75f, 1.25f);
                go.transform.localScale = new Vector3(scale, scale, 1f);

                Vector2 perp = new Vector2(-dir.y, dir.x);
                Vector2 v = dir * Random.Range(0.8f, 2.6f) + perp * Random.Range(-2.4f, 2.4f) + Vector2.up * Random.Range(0.5f, 1.8f);
                go.AddComponent<LeafFlutterAnim>().Init(sr, v, Random.Range(0.65f, 1.15f));
            }
        }

        private class LeafFlutterAnim : MonoBehaviour
        {
            private SpriteRenderer sr;
            private Vector2 vel;
            private float life, maxLife, phase, spin;

            public void Init(SpriteRenderer r, Vector2 v, float duration)
            {
                sr = r;
                vel = v;
                maxLife = duration;
                life = duration;
                phase = Random.Range(0f, Mathf.PI * 2f);
                spin = Random.Range(-320f, 320f);
            }

            private void Update()
            {
                float dt = Time.deltaTime;
                life -= dt;
                if (life <= 0f || sr == null) { Destroy(gameObject); return; }

                vel.x *= Mathf.Exp(-2.2f * dt);
                vel.y = Mathf.Max(-2.2f, vel.y - 4.8f * dt);
                float sway = Mathf.Sin(Time.time * 7.5f + phase) * 1.3f;
                transform.position += new Vector3((vel.x + sway) * dt, vel.y * dt, 0f);
                transform.Rotate(0f, 0f, spin * dt);

                float alpha = Mathf.Clamp01(life / (maxLife * 0.35f));
                var c = sr.color;
                c.a = alpha;
                sr.color = c;
            }
        }

        public static void DirectionalDust(Vector2 pos, Vector2 dir, Color color, int count = 8, float spreadDeg = 44f, float speed = 4.6f, float size = 0.24f, float life = 0.34f, float gravity = -0.8f)
        {
            if (I == null) return;
            Vector2 baseDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.left;
            float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;
            for (int i = 0; i < count; i++)
            {
                if (I.particles.Count > 400) break;
                var sr = I.particlePool.Count > 0 ? I.particlePool.Pop() : MakeParticle();
                sr.sprite = Art.Square;
                sr.gameObject.SetActive(true);
                sr.transform.position = pos + Random.insideUnitCircle * 0.14f;
                sr.color = color;
                float s = size * Random.Range(0.65f, 1.35f);
                sr.transform.localScale = new Vector3(s, s, 1f);
                float ang = (baseAngle + Random.Range(-spreadDeg, spreadDeg)) * Mathf.Deg2Rad;
                Vector2 v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (speed * Random.Range(0.45f, 1.15f));
                I.particles.Add(new Particle { sr = sr, vel = v, life = life * Random.Range(0.75f, 1.15f), maxLife = life, gravity = gravity, startScale = s });
            }
        }

        /// <summary>피격 시 큼직하고 번쩍이는 섬광·파동과 함께 연기를 피워 올린다.</summary>
        public static void HitFlashAndSmoke(Vector2 pos, Color accentColor, bool singleSlash = false)
        {
            if (I == null) return;
            // 1. 큼직한 번쩍임 (밝은 코어 섬광 + 아레스식 양끝 뾰족 X자 / 데메테르 일자 참격)
            Burst(pos, new Color(1f, 0.98f, 0.86f, 1f), 18, 14f, 0.52f, 0.24f, 3.5f);

            float ang = Random.Range(-0.22f, 0.22f);
            if (singleSlash)
            {
                float sign = Random.value < 0.5f ? 1f : -1f;
                Vector2 d = new Vector2(Mathf.Cos(ang + sign * 0.785398f), Mathf.Sin(ang + sign * 0.785398f));
                SpawnTaperedSlashLine(pos, d, 3.6f, 0.85f, 0.22f, Color.white, new Color(0.35f, 1f, 0.62f, 0f), 65);
            }
            else
            {
                Vector2 d1 = new Vector2(Mathf.Cos(ang + 0.785398f), Mathf.Sin(ang + 0.785398f));
                Vector2 d2 = new Vector2(Mathf.Cos(ang - 0.785398f), Mathf.Sin(ang - 0.785398f));
                SpawnTaperedSlashLine(pos, d1, 2.6f, 0.68f, 0.18f, new Color(1f, 0.98f, 0.85f, 0.95f), new Color(accentColor.r, accentColor.g, accentColor.b, 0f), 65);
                SpawnTaperedSlashLine(pos, d2, 2.6f, 0.56f, 0.18f, new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f), new Color(accentColor.r, accentColor.g, accentColor.b, 0f), 65);
            }

            // 2. 피격 연기
            DirectionalDust(pos, Vector2.up, new Color(0.84f, 0.84f, 0.88f, 0.62f), 12, 120f, 5.5f, 0.48f, 0.55f, -1.5f);
        }

        /// <summary>더미 등 피격 시 피격 지점 반대 방향으로 원형 핏방울 파티클을 낭자하게 튀긴다.</summary>
        public static void BloodSplatter(Vector2 hitPos, Vector2 enemyCenter, int count = 44)
        {
            if (I == null) return;
            Vector2 away = enemyCenter - hitPos;
            Vector2 baseDir = away.sqrMagnitude > 0.0004f ? away.normalized : Vector2.right;
            float baseAngle = Mathf.Atan2(baseDir.y, baseDir.x) * Mathf.Rad2Deg;

            for (int i = 0; i < count; i++)
            {
                if (I.particles.Count > 520) break;
                var sr = I.particlePool.Count > 0 ? I.particlePool.Pop() : MakeParticle();
                sr.sprite = Art.Circle;
                sr.gameObject.SetActive(true);
                sr.transform.position = hitPos + Random.insideUnitCircle * 0.14f;

                float tone = Random.value;
                sr.color = tone < 0.45f
                    ? new Color(0.92f, 0.08f, 0.10f, 1f)
                    : (tone < 0.82f ? new Color(0.68f, 0.03f, 0.06f, 1f) : new Color(0.42f, 0.02f, 0.04f, 0.95f));

                float s = Random.Range(0.24f, 0.62f);
                sr.transform.localScale = Vector3.one * s;

                float ang = (baseAngle + Random.Range(-55f, 55f)) * Mathf.Deg2Rad;
                float spd = Random.Range(6.5f, 16.5f);
                Vector2 v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd + Vector2.up * Random.Range(1.2f, 3.8f);
                float life = Random.Range(0.35f, 0.72f);
                I.particles.Add(new Particle { sr = sr, vel = v, life = life, maxLife = life, gravity = 16f, startScale = s });
            }
        }

        private static void SpawnTaperedSlashLine(Vector2 center, Vector2 dir, float halfLen, float startWidth, float duration, Color startColor, Color endColor, int order)
        {
            Vector2 d = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            var go = new GameObject("HitTaperedSlash") { layer = PixelRenderEffect.FxOverlayRenderLayer };
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 3;
            lr.SetPosition(0, (Vector3)(center - d * halfLen));
            lr.SetPosition(1, (Vector3)center);
            lr.SetPosition(2, (Vector3)(center + d * halfLen));
            lr.numCapVertices = 0;
            lr.widthCurve = TaperedLineCurve;
            lr.widthMultiplier = startWidth;
            lr.sharedMaterial = GetSharedLineMat();
            lr.sortingOrder = order;
            lr.startColor = startColor;
            lr.endColor = startColor;
            go.AddComponent<TaperedSlashAnim>().Init(startWidth, duration, startColor, endColor);
        }

        private class TaperedSlashAnim : MonoBehaviour
        {
            private LineRenderer lr;
            private float elapsed, duration, startWidth;
            private Color startColor, endColor;

            public void Init(float w, float dur, Color s, Color e)
            {
                startWidth = w; duration = Mathf.Max(0.02f, dur); startColor = s; endColor = e;
            }

            private void Awake() => lr = GetComponent<LineRenderer>();

            private void Update()
            {
                if (lr == null) { Destroy(gameObject); return; }
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                Color c = Color.Lerp(startColor, endColor, u);
                lr.startColor = c;
                lr.endColor = c;
                lr.widthMultiplier = Mathf.Lerp(startWidth, 0.02f, u);
                if (u >= 1f) Destroy(gameObject);
            }
        }

        public static float HitstopDuration { get; private set; } = 0.30f;
        public static void SetHitstopDuration(float sec) => HitstopDuration = Mathf.Clamp(Mathf.Round(sec * 20f) / 20f, 0f, 1.0f);

        private static float hitstopUntil;
        private static bool hitstopActive;

        /// <summary>타격감용 히트스톱(역경직): Time.timeScale 을 잠깐 0으로 멈췄다가 복원한다.</summary>
        public static void Hitstop(float? durationOverride = null)
        {
            float duration = durationOverride ?? HitstopDuration;
            if (I == null || duration <= 0f) return;
            if (GameRoot.I != null && (GameRoot.I.Paused || GameRoot.I.StatusOpen)) return;
            float targetEnd = Time.unscaledTime + duration;
            if (targetEnd > hitstopUntil) hitstopUntil = targetEnd;
            if (!hitstopActive) I.StartCoroutine(HitstopRoutine());
        }

        private static System.Collections.IEnumerator HitstopRoutine()
        {
            hitstopActive = true;
            Time.timeScale = 0f;
            while (Time.unscaledTime < hitstopUntil)
            {
                if (GameRoot.I != null && (GameRoot.I.Paused || GameRoot.I.StatusOpen))
                {
                    hitstopActive = false;
                    yield break;
                }
                yield return null;
            }
            bool shouldPause = GameRoot.I != null && (GameRoot.I.Paused || GameRoot.I.StatusOpen);
            Time.timeScale = shouldPause ? 0f : 1f;
            hitstopActive = false;
        }

        public const float KillStrikeRedPhase = 0.08f;
        public const float KillStrikeBlackFadePhase = 0.12f;

        /// <summary>피격으로 적이 사망했을 때 맞은 방향으로 굵은 하얀 직선(0.2초 만에 빨개진 뒤 까매지며 소멸)을 생성한다.</summary>
        public static void KillStrikeLine(Vector2 center, Vector2 dir)
        {
            if (I == null) return;
            SpawnStrikeLine(center, dir, 40f, 40f, 0.26f, 0.22f, 0.03f, Color.white);
        }

        /// <summary>아레스 뽑기: 뽑는 지점에 번쩍임과 X자 빨간 살해 이펙트(처치 직선과 동일 지속시간)를 생성한다.</summary>
        public static void AresPullSlashAndFlash(Vector2 pos)
        {
            if (I == null) return;
            // 뽑을 때 번쩍임
            Burst(pos, new Color(1f, 0.96f, 0.88f, 1f), 16, 11f, 0.36f, 0.22f, 3f);
            Burst(pos, new Color(1f, 0.22f, 0.16f, 0.95f), 12, 8.5f, 0.28f, 0.26f, 5f);
            WaveRing(pos, 2.1f, 0.20f, new Color(1f, 0.35f, 0.25f, 0.95f));
            CameraRig.Shake(0.16f);

            // X자 살해 이펙트 (하얀색 -> 빨간색 -> 검은색으로 변하며 소멸)
            float tilt = Random.Range(-0.14f, 0.14f);
            Vector2 d1 = new Vector2(Mathf.Cos(0.785398f + tilt), Mathf.Sin(0.785398f + tilt));
            Vector2 d2 = new Vector2(Mathf.Cos(-0.785398f + tilt), Mathf.Sin(-0.785398f + tilt));
            SpawnStrikeLine(pos, d1, 4.6f, 4.6f, 1.15f, 0.88f, 0.10f, Color.white, true);
            SpawnStrikeLine(pos, d2, 4.6f, 4.6f, 1.15f, 0.88f, 0.10f, Color.white, true);
        }

        private static readonly AnimationCurve TaperedLineCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 3.2f),
            new Keyframe(0.5f, 1f, 0f, 0f),
            new Keyframe(1f, 0f, -3.2f, 0f)
        );

        private static void SpawnStrikeLine(Vector2 center, Vector2 dir, float backLen, float frontLen, float w0, float w1, float w2, Color startColor, bool tapered = false)
        {
            Vector2 d = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            var go = new GameObject("KillStrikeLine") { layer = PixelRenderEffect.FxOverlayRenderLayer };
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            if (tapered)
            {
                lr.positionCount = 3;
                lr.SetPosition(0, (Vector3)(center - d * backLen));
                lr.SetPosition(1, (Vector3)center);
                lr.SetPosition(2, (Vector3)(center + d * frontLen));
                lr.numCapVertices = 0;
                lr.widthCurve = TaperedLineCurve;
                lr.widthMultiplier = w0;
            }
            else
            {
                lr.positionCount = 2;
                lr.SetPosition(0, (Vector3)(center - d * backLen));
                lr.SetPosition(1, (Vector3)(center + d * frontLen));
                lr.numCapVertices = 2;
                lr.startWidth = w0;
                lr.endWidth = w0;
            }
            lr.sharedMaterial = GetSharedLineMat();
            lr.sortingOrder = 70;
            lr.startColor = startColor;
            lr.endColor = startColor;
            go.AddComponent<KillStrikeLineAnim>().Init(w0, w1, w2, startColor, tapered);
        }

        private class KillStrikeLineAnim : MonoBehaviour
        {
            private LineRenderer lr;
            private float elapsed;
            private float w0 = 0.26f, w1 = 0.22f, w2 = 0.03f;
            private Color startColor = Color.white;
            private bool tapered;

            public void Init(float width0, float width1, float width2, Color start, bool isTapered)
            {
                w0 = width0; w1 = width1; w2 = width2; startColor = start; tapered = isTapered;
            }

            private void Awake() => lr = GetComponent<LineRenderer>();

            private void Update()
            {
                if (lr == null) { Destroy(gameObject); return; }
                elapsed += Time.deltaTime;
                Color c;
                float w;
                if (elapsed <= KillStrikeRedPhase)
                {
                    float u = elapsed / KillStrikeRedPhase;
                    c = Color.Lerp(startColor, new Color(0.95f, 0.08f, 0.08f, 1f), u);
                    w = Mathf.Lerp(w0, w1, u);
                }
                else
                {
                    float u = Mathf.Clamp01((elapsed - KillStrikeRedPhase) / KillStrikeBlackFadePhase);
                    c = Color.Lerp(new Color(0.95f, 0.08f, 0.08f, 1f), new Color(0.02f, 0.01f, 0.01f, 0f), u);
                    w = Mathf.Lerp(w1, w2, u);
                    if (u >= 1f) { Destroy(gameObject); return; }
                }
                lr.startColor = c;
                lr.endColor = c;
                if (tapered)
                {
                    lr.widthMultiplier = w;
                }
                else
                {
                    lr.startWidth = w;
                    lr.endWidth = w;
                }
            }
        }

        private static SpriteRenderer MakeParticle()
        {
            var sr = Art.Quad(I.transform, "p", Art.Square, Color.white, Vector2.one * 0.2f, 60);
            sr.gameObject.layer = PixelRenderEffect.FxOverlayRenderLayer;
            return sr;
        }

        /// <summary>점들을 잇는 선을 잠시 보여준다</summary>
        public static void Polyline(IList<Vector3> pts, Color color, float width, float life, int order = 55)
        {
            if (I == null || pts.Count < 2) return;
            var lr = I.linePool.Count > 0 ? I.linePool.Pop() : Art.Line(I.transform, "fxline", color, width, order);
            lr.gameObject.layer = PixelRenderEffect.FxOverlayRenderLayer;
            lr.gameObject.SetActive(true);
            lr.startWidth = lr.endWidth = width;
            lr.sortingOrder = order;
            lr.positionCount = pts.Count;
            for (int i = 0; i < pts.Count; i++) lr.SetPosition(i, pts[i]);
            lr.startColor = lr.endColor = color;
            I.lines.Add(new TimedLine { lr = lr, life = life, maxLife = life, color = color });
        }

        public static void Lightning(Vector2 a, Vector2 b, Color color, float width, float life)
        {
            var pts = new List<Vector3>();
            int seg = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(a, b) * 2f), 3, 24);
            Vector2 n = Vector2.Perpendicular((b - a).normalized);
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg;
                Vector2 p = Vector2.Lerp(a, b, t);
                if (i > 0 && i < seg) p += n * Random.Range(-0.3f, 0.3f);
                pts.Add(new Vector3(p.x, p.y, -0.2f));
            }
            Polyline(pts, color, width, life, 70);
        }

        public static void Circle(Vector2 c, float r, Color color, float width, float life)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2f;
                pts.Add(new Vector3(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r, -0.1f));
            }
            Polyline(pts, color, width, life);
        }

        private static Material sharedLineMat;
        public static Material GetSharedLineMat() => sharedLineMat != null ? sharedLineMat : (sharedLineMat = new Material(Shader.Find("Sprites/Default")));

        /// <summary>중심에서 바깥으로 퍼지며 사라지는 원형 파동 이펙트를 생성합니다.</summary>
        public static void WaveRing(Vector2 center, float scaleMul = 1f, float duration = 0.45f, Color? color = null)
        {
            var go = new GameObject("WaveRing");
            go.transform.position = new Vector3(center.x, center.y, 0f);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 40;
            lr.positionCount = segs;
            lr.sharedMaterial = GetSharedLineMat();
            lr.sortingOrder = 35;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
            }
            go.AddComponent<WaveRingFade>().Init(lr, scaleMul, duration, color ?? new Color(0.75f, 1f, 1f, 1f));
        }

        /// <summary>데메테르 수확 낫 베기: demeter-slash 이미지를 사용해 초승달 참격 이펙트를 생성합니다.</summary>
        public static void ScytheSlash(Vector2 origin, Vector2 dir, float radius, float angleDeg, float duration = 0.24f)
        {
            var go = new GameObject("DemeterScytheSlash");
            go.transform.position = new Vector3(origin.x, origin.y, -0.15f);
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            go.transform.rotation = Quaternion.Euler(0f, 0f, baseAngle);
            go.AddComponent<ScytheSlashFx>().Init(radius, dir.x < 0f, duration);
        }

        /// <summary>적 처치 시 연출용 골드/경험치 오브를 흩뿌리고 플레이어에게 흡수시킨다.</summary>
        public static void SpawnDropOrbs(Vector2 pos, int gold, int exp)
        {
            SpawnOrbBatch(pos, gold, isExp: false, new Color(1f, 0.85f, 0.25f, 1f), 0.26f);
            SpawnOrbBatch(pos, exp, isExp: true, new Color(0.35f, 0.95f, 1f, 1f), 0.22f);
        }

        /// <summary>데드셀 스타일 테스트용 투척 폭탄을 생성합니다.</summary>
        public static void SpawnBomb(Room room, Vector2 pos, Vector2 velocity, float damage, float radius)
        {
            var go = new GameObject("TestBomb");
            go.layer = Layers.Enemy;
            go.transform.position = new Vector3(pos.x, pos.y, -0.1f);
            Art.Quad(go.transform, "Body", Art.Square, new Color(0.24f, 0.04f, 0.06f, 1f), new Vector2(0.75f, 0.52f), 25);
            Art.Quad(go.transform, "Core", Art.Square, new Color(0.95f, 0.18f, 0.14f, 1f), new Vector2(0.22f, 0.14f), 26, new Vector3(0.22f, 0.12f, 0f));
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.45f, 1.25f);
            go.AddComponent<TestBombProjectile>().Init(room, velocity, damage, radius);
        }

        /// <summary>토스 코인: 공중에 던져 화살로 맞추면 가장 가까운 적(또는 다른 코인)으로 도탄시킨다.</summary>
        public static void SpawnTossCoin(Room room, Vector2 pos, Vector2 velocity)
        {
            var go = new GameObject("TossCoin");
            go.layer = Layers.Enemy;
            go.transform.position = new Vector3(pos.x, pos.y, -0.1f);
            Art.Quad(go.transform, "Rim", Art.Circle, new Color(0.95f, 0.72f, 0.14f, 1f), new Vector2(0.46f, 0.46f), 25);
            Art.Quad(go.transform, "Face", Art.Circle, new Color(1f, 0.92f, 0.42f, 1f), new Vector2(0.32f, 0.32f), 26);
            Art.Quad(go.transform, "Glow", Art.Soft, new Color(1f, 0.90f, 0.35f, 0.55f), new Vector2(0.95f, 0.95f), 24);
            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.65f;
            go.AddComponent<TossCoinProjectile>().Init(room, velocity);
        }

        private static void SpawnOrbBatch(Vector2 pos, int total, bool isExp, Color color, float size)
        {
            if (total <= 0) return;
            int count = Mathf.Clamp(total / 6 + 1, 1, 5);
            int per = Mathf.Max(1, total / count);
            int rest = total;
            for (int i = 0; i < count && rest > 0; i++)
            {
                int val = i == count - 1 ? rest : Mathf.Min(per, rest);
                rest -= val;
                var go = new GameObject(isExp ? "ExpOrb" : "GoldOrb");
                go.transform.position = new Vector3(pos.x, pos.y, -0.1f);
                Art.Quad(go.transform, "c", Art.Circle, color, Vector2.one * size, 22);
                go.AddComponent<PresentationDropOrb>().Init(val, isExp, new Vector2(Random.Range(-3.2f, 3.2f), Random.Range(4.5f, 8.5f)));
            }
        }

        public static void Sector(Vector2 o, Vector2 dir, float r, float angle, Color color, float width, float life)
        {
            var pts = new List<Vector3> { o };
            float baseA = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            for (int i = 0; i <= 20; i++)
            {
                float a = (baseA - angle * 0.5f + angle * i / 20f) * Mathf.Deg2Rad;
                pts.Add(new Vector3(o.x + Mathf.Cos(a) * r, o.y + Mathf.Sin(a) * r, -0.1f));
            }
            pts.Add(o);
            Polyline(pts, color, width, life);
        }

        public static void Box(Vector2 center, Vector2 size, float angle, Color color, float width, float life)
        {
            var q = Quaternion.Euler(0, 0, angle);
            Vector2 hx = q * new Vector3(size.x * 0.5f, 0), hy = q * new Vector3(0, size.y * 0.5f);
            var pts = new List<Vector3>
            {
                center - hx - hy, center + hx - hy, center + hx + hy, center - hx + hy, center - hx - hy
            };
            Polyline(pts, color, width, life);
        }

        public void ClearAll()
        {
            texts.Clear();
            foreach (var p in particles) { p.sr.gameObject.SetActive(false); particlePool.Push(p.sr); }
            particles.Clear();
            foreach (var l in lines) { l.lr.gameObject.SetActive(false); linePool.Push(l.lr); }
            lines.Clear();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = texts.Count - 1; i >= 0; i--)
            {
                var t = texts[i];
                t.life -= dt;
                t.pos += Vector3.up * dt * 1.4f;
                if (t.life <= 0f) texts.RemoveAt(i);
            }
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                p.life -= dt;
                p.vel.y -= p.gravity * dt;
                p.sr.transform.position += (Vector3)(p.vel * dt);
                float k = Mathf.Clamp01(p.life / p.maxLife);
                p.sr.transform.localScale = Vector3.one * p.startScale * k;
                if (p.life <= 0f)
                {
                    p.sr.gameObject.SetActive(false);
                    particlePool.Push(p.sr);
                    particles.RemoveAt(i);
                }
            }
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var l = lines[i];
                l.life -= dt;
                float k = Mathf.Clamp01(l.life / l.maxLife);
                l.lr.startColor = l.lr.endColor = l.color.WithAlpha(l.color.a * k);
                if (l.life <= 0f)
                {
                    l.lr.gameObject.SetActive(false);
                    linePool.Push(l.lr);
                    lines.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>플레이어를 따라가되 방(정사각형 맵) 경계를 넘지 않는 카메라. 흔들림 지원.</summary>
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig I { get; private set; }
        public Camera Cam { get; private set; }
        public Transform target;
        public Rect bounds = new Rect(-11, -11, 22, 22);
        public bool followY = true;
        /// <summary>보스처럼 함께 비춰야 하는 대상. 플레이어와의 사이를 비춘다.</summary>
        public Transform focus2;
        public float focus2Weight = 0.4f;

        [Header("플레이 카메라 (Inspector 에서 조정)")]
        [Tooltip("튜토리얼·전투방·로비의 줌 = 화면 세로 절반 (월드 유닛). 클수록 넓게 보이고 캐릭터가 작아진다. 0 이면 balance.json 의 world.cameraSize. 보스전은 world.bossCameraSize")]
        public float playSize = 10f;
        [Tooltip("플레이어보다 이만큼 위를 비춘다. 위쪽 발판이 먼저 보이게 (이전 1.2)")]
        public float lookUp = 2f;
        [Tooltip("달리는 방향 앞쪽을 미리 비추는 최대 거리 (방이 화면보다 넓을 때만 효과)")]
        public float lookAhead = 2.5f;
        [Tooltip("빠르게 떨어질 때 아래쪽 착지점을 미리 비추는 거리")]
        public float fallLookDown = 2.5f;
        [Tooltip("이 속도(유닛/초)보다 빨리 떨어지면 아래를 비추기 시작")]
        public float fallSpeedThreshold = 8f;
        [Tooltip("앞·아래 미리보기가 바뀌는 빠르기 (클수록 즉각)")]
        public float lookSmoothing = 10f;
        [Tooltip("카메라가 플레이어를 따라가는 속도 (낮을수록 부드럽고 클수록 빠름)")]
        public float followSmoothing = 10f;
        [Tooltip("플레이어 기준 커서 방향으로 카메라가 즉시 이동하는 최대 거리 (월드 유닛)")]
        public float cursorLookAhead = 1.4f;
        [Tooltip("커서가 플레이어에서 이 거리 이상 떨어지면 최대 cursorLookAhead 적용")]
        public float cursorLookRange = 12f;
        [Tooltip("커서 상하(Y) 방향 추적 비율 (0=가로만, 1=가로와 동일)")]
        [Range(0f, 1f)] public float cursorLookVerticalWeight = 1f;

        /// <summary>일반 방에 쓸 줌</summary>
        public float PlaySize => playSize > 0f ? playSize : DB.Balance.world.cameraSize;

        private float shake;
        private Vector3 basePos;
        private Vector3 playerFollowPos;
        private Vector2 look;
        private Rigidbody2D targetBody;
        private float normalOrthoSize = 7f;
        private const float MinZoomOrtho = 4f;
        private const float MaxZoomOrtho = 18f;
        private bool roomLocked;
        private Vector2 roomLockCenter;
        private float roomLockOrthoSize;

        private void Awake() => Init();

        /// <summary>씬에 미리 붙어 있으면 GameRoot.Awake 가 먼저 돌 수 있어, GameRoot 가 직접 불러 준다.</summary>
        public void Init()
        {
            if (I == this && Cam != null) return;
            I = this;
            Cam = GetComponent<Camera>();
            basePos = transform.position;
            playerFollowPos = transform.position;
        }

        public void Setup(Rect worldBounds, float orthoSize, Color bg)
        {
            bounds = worldBounds;
            normalOrthoSize = orthoSize;
            roomLocked = false;
            Cam.orthographicSize = orthoSize;
            Cam.backgroundColor = bg;
            SnapToTarget();
        }

        public void SetRoomLock(Vector2 center, float orthoSize)
        {
            roomLocked = true;
            roomLockCenter = center;
            roomLockOrthoSize = orthoSize;
        }

        public void ClearRoomLock()
        {
            roomLocked = false;
        }

        public void SnapToTarget()
        {
            look = Vector2.zero;
            playerFollowPos = target != null ? target.position + Vector3.up * lookUp : (Vector3)bounds.center;
            basePos = Clamp(playerFollowPos);
            transform.position = basePos;
        }

        public static void Shake(float amount)
        {
            if (I != null) I.shake = Mathf.Max(I.shake, amount);
        }

        private Vector3 Clamp(Vector3 want)
        {
            float h = Cam.orthographicSize, w = h * Cam.aspect;
            float x = bounds.width <= w * 2f ? bounds.center.x : Mathf.Clamp(want.x, bounds.xMin + w, bounds.xMax - w);
            float y = bounds.height <= h * 2f ? bounds.center.y : Mathf.Clamp(want.y, bounds.yMin + h, bounds.yMax - h);
            if (!followY) y = bounds.center.y;
            return new Vector3(x, y, -10f);
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
#if ENABLE_INPUT_SYSTEM
            var g = GameRoot.I;
            bool allowWheelZoom = g == null || (!g.Paused && !g.StatusOpen && (g.State == GameState.Node || g.State == GameState.Lobby || g.State == GameState.Tutorial || g.State == GameState.ArcheryTest));
            if (allowWheelZoom && !roomLocked && Mouse.current != null)
            {
                float scrollY = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float step = Mathf.Sign(scrollY) * 0.9f;
                    normalOrthoSize = Mathf.Clamp(normalOrthoSize - step, MinZoomOrtho, MaxZoomOrtho);
                }
            }
#endif
            if (roomLocked)
            {
                if (Cam != null) Cam.orthographicSize = Mathf.Lerp(Cam.orthographicSize, roomLockOrthoSize, 1f - Mathf.Exp(-8f * dt));
                basePos = Vector3.Lerp(basePos, new Vector3(roomLockCenter.x, roomLockCenter.y, -10f), 1f - Mathf.Exp(-8f * dt));
                playerFollowPos = basePos;
            }
            else
            {
                if (Cam != null) Cam.orthographicSize = Mathf.Lerp(Cam.orthographicSize, normalOrthoSize, 1f - Mathf.Exp(-8f * dt));
                float currentOrtho = Cam != null ? Cam.orthographicSize : normalOrthoSize;
                float baseOrtho = PlaySize;
                // 확대(줌인)할수록 오프셋 가중치를 줄여 플레이어가 화면 중앙에 가까워지게 한다.
                float zoomOffsetWeight = baseOrtho > MinZoomOrtho
                    ? Mathf.Clamp01((currentOrtho - MinZoomOrtho) / (baseOrtho - MinZoomOrtho))
                    : 1f;
                // 1) 플레이어 이동·낙하 미리보기 + 부드러운 플레이어 추적
                Vector2 lookWant = Vector2.zero;
                Vector3 cursorOffset = Vector3.zero;
                if (target != null)
                {
                    if (targetBody == null || targetBody.transform != target) targetBody = target.GetComponent<Rigidbody2D>();
                    if (targetBody != null)
                    {
                        Vector2 v = targetBody.linearVelocity;
                        lookWant.x = Mathf.Clamp(v.x / 10f, -1f, 1f) * lookAhead;
                        if (v.y < -fallSpeedThreshold) lookWant.y = -fallLookDown;
                    }
                    // 2) 마우스 커서 오프셋은 항상 즉각 반영
                    if (Cam != null && cursorLookAhead > 0f)
                    {
                        Vector2 mouseScreen = GetMouseScreenPos();
                        Vector3 cursorWorld = Cam.ScreenToWorldPoint(new Vector3(mouseScreen.x, mouseScreen.y, Mathf.Abs(Cam.transform.position.z - target.position.z)));
                        Vector2 toCursor = (Vector2)(cursorWorld - target.position);
                        float dist = toCursor.magnitude;
                        if (dist > 0.01f)
                        {
                            float t = Mathf.Clamp01(dist / Mathf.Max(0.1f, cursorLookRange));
                            Vector2 dir = toCursor / dist;
                            cursorOffset = new Vector3(dir.x, dir.y * cursorLookVerticalWeight, 0f) * (cursorLookAhead * t * zoomOffsetWeight);
                        }
                    }
                }
                look = Vector2.Lerp(look, lookWant, 1f - Mathf.Exp(-lookSmoothing * dt));
                Vector3 wantPlayer = target != null
                    ? target.position + Vector3.up * (lookUp * zoomOffsetWeight) + (Vector3)(look * zoomOffsetWeight)
                    : (Vector3)bounds.center;
                if (focus2 != null && target != null) wantPlayer = Vector3.Lerp(wantPlayer, focus2.position, focus2Weight * zoomOffsetWeight);
                playerFollowPos = Vector3.Lerp(playerFollowPos, wantPlayer, 1f - Mathf.Exp(-followSmoothing * dt));
                basePos = Clamp(playerFollowPos + cursorOffset);
            }
            Vector3 off = Vector3.zero;
            if (shake > 0f)
            {
                off = (Vector3)Random.insideUnitCircle * shake;
                shake = Mathf.Max(0f, shake - dt * 2.5f);
            }
            Vector3 finalPos = new Vector3(basePos.x, basePos.y, -10f) + off;
            if (Cam != null && Screen.height > 0)
            {
                int pxSize = Mathf.Max(1, PixelRenderEffect.GlobalPixelSize);
                int pxH = Mathf.Max(36, Screen.height / pxSize);
                float unitPerPx = (2f * Cam.orthographicSize) / pxH;
                if (unitPerPx > 0.00001f)
                {
                    finalPos.x = Mathf.Round(finalPos.x / unitPerPx) * unitPerPx;
                    finalPos.y = Mathf.Round(finalPos.y / unitPerPx) * unitPerPx;
                }
            }
            transform.position = finalPos;
        }

        private static Vector2 GetMouseScreenPos()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }
    }

    /// <summary>중심에서 바깥으로 퍼져나가는 원형 파동 이펙트</summary>
    public class WaveRingFade : MonoBehaviour
    {
        private LineRenderer lr;
        private Color baseColor = new Color(0.75f, 1f, 1f, 1f);
        private float elapsed;
        private float duration = 0.45f;
        private float maxRadius = 3.8f;

        public void Init(LineRenderer renderer, float scaleMul, float life, Color color)
        {
            lr = renderer;
            baseColor = color;
            maxRadius = 3.8f * scaleMul;
            duration = Mathf.Max(0.05f, life);
            transform.localScale = Vector3.one * 0.35f;
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            float r = Mathf.Lerp(0.35f, maxRadius, ease);
            transform.localScale = new Vector3(r, r, 1f);
            if (lr != null)
            {
                float w = Mathf.Lerp(0.14f, 0.01f, t);
                lr.startWidth = w;
                lr.endWidth = w;
                Color c = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * (1f - t));
                lr.startColor = c;
                lr.endColor = c;
            }
            if (t >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>데메테르 수확 낫 횡 베기 이펙트 (Resources/LaurelFx/demeter-melee-slash 사용)</summary>
    public class ScytheSlashFx : MonoBehaviour
    {
        public const string ResourcePath = "LaurelFx/demeter-melee-slash";
        private static Sprite cachedSprite;

        private SpriteRenderer sr;
        private float duration;
        private float elapsed;
        private float baseZ;
        private float targetScale;

        public static Sprite LoadSprite()
        {
            if (cachedSprite != null) return cachedSprite;
            var tex = Resources.Load<Texture2D>(ResourcePath);
            if (tex == null)
            {
                tex = Resources.Load<Texture2D>("LaurelFx/demeter-slash");
                if (tex == null)
                {
                    Debug.LogWarning("[Laurel] 데메테르 참격 이펙트 리소스가 없습니다: " + ResourcePath);
                    return null;
                }
            }
            cachedSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.22f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return cachedSprite;
        }

        public void Init(float radius, bool flipY, float life)
        {
            duration = Mathf.Max(0.08f, life);
            baseZ = transform.eulerAngles.z;

            var sp = LoadSprite();
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = 36;
            sr.flipY = flipY;
            sr.color = Color.white;

            float spriteWidthUnits = sp != null ? sp.rect.width / sp.pixelsPerUnit : 5.12f;
            targetScale = (radius * 2.4f) / Mathf.Max(0.1f, spriteWidthUnits);
            transform.localScale = new Vector3(targetScale, targetScale, 1f);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            if (sr != null)
            {
                float bright = t < 0.25f ? 1f : Mathf.Lerp(1f, 0.15f, (t - 0.25f) / 0.75f);
                float alpha = t < 0.2f ? 1f : 1f - ((t - 0.2f) / 0.8f);
                sr.color = new Color(bright, bright, bright, alpha);
            }

            if (t >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>적 처치 시 튀어 올랐다가 플레이어에게 흡수되며 연출용 골드/경험치 수치만 올리는 오브</summary>
    public class PresentationDropOrb : MonoBehaviour
    {
        private int amount;
        private bool isExp;
        private Vector2 vel;
        private float elapsed;

        public void Init(int value, bool exp, Vector2 initialVel)
        {
            amount = value;
            isExp = exp;
            vel = initialVel;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            if (elapsed < 0.36f)
            {
                vel.y -= 22f * dt;
                transform.position += (Vector3)(vel * dt);
                return;
            }

            var root = GameRoot.I;
            if (root == null || root.PlayerGO == null)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 target = root.PlayerGO.transform.position + Vector3.up * 0.45f;
            Vector3 to = target - transform.position;
            float dist = to.magnitude;
            float speed = Mathf.Min(26f, 10f + (elapsed - 0.36f) * 28f);
            if (dist <= Mathf.Max(0.42f, speed * dt))
            {
                if (isExp) root.AddPresentationExp(amount);
                else
                {
                    root.AddPresentationGold(amount);
                    Sfx.Play("coin", 0.35f);
                }
                Destroy(gameObject);
                return;
            }
            transform.position += (to / dist) * (speed * dt);
        }
    }

    /// <summary>데드셀 스타일 투척 폭탄: 포물선으로 날아가 지형에 튕기고, 화살 피격 시 즉시 또는 3초 후 광역 폭발한다.</summary>
    public class TestBombProjectile : MonoBehaviour, ILaserTarget
    {
        private Room room;
        private Vector2 vel;
        private float damage;
        private float radius;
        private float fuse = 3f;
        private float sparkTimer;
        private bool exploded;

        public void Init(Room r, Vector2 initialVel, float dmg, float rad)
        {
            room = r;
            vel = initialVel;
            damage = dmg;
            radius = rad;
        }

        public void TakeLaserHit(int hitDamage, bool critical, Vector2 point, Vector2 dir)
        {
            Explode();
        }

        private void Update()
        {
            if (exploded) return;
            float dt = Time.deltaTime;
            fuse -= dt;

            vel.y -= 28f * dt;
            Vector2 pos = transform.position;
            Vector2 step = vel * dt;
            float dist = step.magnitude;

            if (dist > 0.0001f)
            {
                Vector2 dir = step / dist;
                // 적 직격 체크 (자기 자신 콜라이더 제외)
                var enemyHit = Physics2D.CircleCast(pos, 0.28f, dir, dist, Layers.EnemyMask);
                if (enemyHit.collider != null && enemyHit.collider.gameObject != gameObject && enemyHit.collider.GetComponentInParent<Enemy>() is Enemy e && e.IsAlive)
                {
                    transform.position = enemyHit.point;
                    Explode();
                    return;
                }

                // 지형 바운스 체크
                var wallHit = Physics2D.CircleCast(pos, 0.26f, dir, dist, Layers.TerrainMask);
                if (wallHit.collider != null && !wallHit.collider.isTrigger)
                {
                    pos = wallHit.point + wallHit.normal * 0.26f;
                    if (Mathf.Abs(wallHit.normal.x) > 0.5f) vel.x = -vel.x * 0.55f;
                    if (Mathf.Abs(wallHit.normal.y) > 0.5f) vel.y = -vel.y * 0.45f;
                    vel.x *= 0.82f;
                }
                else
                {
                    pos += step;
                }
            }

            transform.position = new Vector3(pos.x, pos.y, -0.1f);
            transform.Rotate(0f, 0f, -vel.x * 45f * dt);

            sparkTimer -= dt;
            if (sparkTimer <= 0f)
            {
                sparkTimer = 0.05f;
                Fx.Burst(pos, new Color(1f, 0.35f, 0.15f), 2, 2.5f, 0.12f, 0.22f, 4f);
            }

            if (fuse <= 0f) Explode();
        }

        private void Explode()
        {
            if (exploded) return;
            exploded = true;
            Vector2 center = transform.position;

            if (room != null)
            {
                room.Explode(center, radius, damage, null, new Color(1f, 0.38f, 0.14f), "폭탄");
                foreach (var e in new List<Enemy>(room.Enemies))
                {
                    if (e != null && e.IsAlive && e.DistanceFrom(center) <= radius)
                        e.Status?.ApplyBurn(4f, 2f); // 0.5초당 1 피해 (burnDps=2 * 0.5s)
                }
            }
            else
            {
                Fx.Burst(center, new Color(1f, 0.38f, 0.14f), 24, 10f, 0.24f, 0.45f, 2f);
                Sfx.Play("bomb_boom", 0.78f);
                foreach (var e in Object.FindObjectsByType<Enemy>(FindObjectsSortMode.None))
                {
                    if (e != null && e.IsAlive && e.DistanceFrom(center) <= radius)
                    {
                        e.TakeDamage(damage, "폭탄", new Color(1f, 0.38f, 0.14f), false, e.ClosestPoint(center));
                        e.Status?.ApplyBurn(4f, 2f);
                    }
                }
            }

            Fx.WaveRing(center, 1.45f, 0.34f, new Color(1f, 0.55f, 0.2f, 1f));
            Fx.Burst(center, new Color(1f, 0.85f, 0.28f), 16, 11f, 0.2f, 0.38f, 6f);
            CameraRig.Shake(0.28f);
            Destroy(gameObject);
        }
    }

    /// <summary>토스 코인 투사체: 포물선 회전 비행 후 화살/레이저에 맞으면 가장 가까운 적이나 다른 코인으로 도탄시킨다.</summary>
    public class TossCoinProjectile : MonoBehaviour, ILaserTarget
    {
        private Room room;
        private Vector2 vel;
        private float life = 2.6f;
        private float spin;
        private bool consumed;

        public void Init(Room r, Vector2 initialVel)
        {
            room = r;
            vel = initialVel;
        }

        public bool TryGetRicochetTarget(out Vector2 targetPos)
        {
            Vector2 p = transform.position;
            TossCoinProjectile bestCoin = null;
            float bestCoinDist = float.MaxValue;
            foreach (var c in Object.FindObjectsByType<TossCoinProjectile>(FindObjectsSortMode.None))
            {
                if (c == null || c == this || c.consumed) continue;
                float d = Vector2.Distance(p, c.transform.position);
                if (d < bestCoinDist && d <= 22f)
                {
                    bestCoinDist = d;
                    bestCoin = c;
                }
            }
            if (bestCoin != null)
            {
                targetPos = bestCoin.transform.position;
                return true;
            }

            if (room != null)
            {
                var nearest = room.NearestEnemy(p, 24f, null);
                if (nearest != null)
                {
                    targetPos = nearest.Center;
                    return true;
                }
            }
            targetPos = default;
            return false;
        }

        public void TakeLaserHit(int hitDamage, bool critical, Vector2 point, Vector2 dir)
        {
            if (consumed) return;
            consumed = true;
            Vector2 p = transform.position;
            Fx.Burst(p, new Color(1f, 0.90f, 0.30f), 14, 7.5f, 0.16f, 0.32f, 4f);
            Fx.WaveRing(p, 0.95f, 0.22f, new Color(1f, 0.92f, 0.42f, 0.95f));
            Sfx.Play("coin", 0.9f, 1.55f);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (consumed) return;
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }

            vel.y -= 20f * dt;
            Vector2 pos = transform.position;
            Vector2 step = vel * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f)
            {
                var wallHit = Physics2D.CircleCast(pos, 0.18f, step / dist, dist, Layers.TerrainMask);
                if (wallHit.collider != null && !wallHit.collider.isTrigger)
                {
                    if (wallHit.normal.y > 0.5f && Mathf.Abs(vel.y) < 3.5f)
                    {
                        Destroy(gameObject);
                        return;
                    }
                    pos = wallHit.point + wallHit.normal * 0.18f;
                    if (Mathf.Abs(wallHit.normal.x) > 0.5f) vel.x = -vel.x * 0.6f;
                    if (Mathf.Abs(wallHit.normal.y) > 0.5f) vel.y = -vel.y * 0.45f;
                }
                else
                {
                    pos += step;
                }
            }

            transform.position = new Vector3(pos.x, pos.y, -0.1f);
            spin += dt * 16f;
            float flip = Mathf.Lerp(0.25f, 1f, Mathf.Abs(Mathf.Cos(spin)));
            transform.localScale = new Vector3(1f, flip, 1f);
        }
    }
}
