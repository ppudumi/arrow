using UnityEngine;

namespace Laurel
{
    /// <summary>
    /// 1스테이지용 거미 적 (일반 / 대형).
    /// - 플레이어가 근처로 가면 따라간다.
    /// - 벽/천장을 기어 다닐 수 있으며, 닿으면 플레이어에게 접촉 피해를 준다.
    /// - 대형 거미는 일정 시간마다 거미 3마리가 부화하는 알을 낳는다.
    /// </summary>
    public class SpiderEnemy : Enemy
    {
        private static Sprite spiderSprite;

        private Transform visual;
        private SpriteRenderer hpFillSr;
        private float aggroRange = 12f;
        private Vector2 surfaceNormal = Vector2.up;
        private float crawlDir = 1f;
        private bool onSurface = true;
        private float fallSpeedY;
        private float cornerCooldown;
        private float patrolTimer;
        private float legAnim;

        private bool isLarge;
        private float eggInterval = 8.0f;
        private float eggHatchTime = 3.5f;
        private float eggTimer;
        private float savedHpMul = 1f;
        private float savedDmgMul = 1f;

        public void SetupStage1(Room room, float hpMul, float dmgMul, bool elite)
            => SetupStage1(room, "spider", hpMul, dmgMul, elite);

        public void SetupStage1(Room room, string enemyId, float hpMul, float dmgMul, bool elite)
        {
            isLarge = enemyId == "large_spider";
            savedHpMul = hpMul;
            savedDmgMul = dmgMul;

            EnemyDef def = null;
            if (DB.Enemies != null && DB.Enemies.TryGetValue(enemyId, out var dbDef) && dbDef != null)
            {
                def = dbDef;
            }
            if (def == null)
            {
                def = new EnemyDef
                {
                    id = enemyId,
                    name = isLarge ? "대형 거미" : "동굴 거미",
                    ai = enemyId,
                    hp = isLarge ? 46f : 18f,
                    speed = isLarge ? 3.0f : 4.1f,
                    damage = isLarge ? 11f : 7f,
                    w = isLarge ? 1.50f : 0.90f,
                    h = isLarge ? 1.20f : 0.72f,
                    tint = isLarge ? new Color(0.56f, 0.37f, 0.79f, 1f) : new Color(0.75f, 0.62f, 0.92f, 1f),
                    gold = isLarge ? 7 : 3,
                    p1 = isLarge ? 8.0f : 0f,
                    p2 = isLarge ? 3.5f : 0f
                };
            }

            if (isLarge)
            {
                eggInterval = def.p1 > 0f ? def.p1 : 8.0f;
                eggHatchTime = def.p2 > 0f ? def.p2 : 3.5f;
                eggTimer = Random.Range(3.5f, 5.5f);
            }

            Init(room, def, hpMul, dmgMul, elite);
            usesGravity = false; // 벽/천장 기기 위해 자체 표면 흡착 + 낙하 처리
            if (room != null && !room.Enemies.Contains(this))
                room.Enemies.Add(this);
        }

        public void LaunchHop(float vx, float vy)
        {
            onSurface = false;
            fallSpeedY = vy;
            velocity = new Vector2(vx, vy);
        }

        protected override void BuildVisual(Color c, bool elite)
        {
            gameObject.layer = Layers.Enemy;
            Col = gameObject.AddComponent<BoxCollider2D>();
            Col.isTrigger = true;
            Col.size = halfSize * 2f;
            var rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;

            var visGo = new GameObject("Visual");
            visGo.transform.SetParent(transform, false);
            visual = visGo.transform;

            bodySr = visGo.AddComponent<SpriteRenderer>();
            bodySr.sprite = GetSpiderSprite();
            bodySr.color = c;
            bodySr.sortingOrder = 10;
            float sx = (halfSize.x * 2f) / 0.85f;
            float sy = (halfSize.y * 2f) / 0.70f;
            visGo.transform.localScale = new Vector3(sx, sy, 1f);

            if (elite)
            {
                var aura = Art.Quad(transform, "Aura", Art.Soft, new Color(1f, 0.4f, 0.2f, 0.45f), halfSize * 3.2f, 9);
                aura.transform.localPosition = Vector3.zero;
            }

            BuildHpBar();
        }

        private void BuildHpBar()
        {
            var barRoot = new GameObject("HpBar").transform;
            barRoot.SetParent(transform, false);
            barRoot.localPosition = new Vector3(0f, halfSize.y + 0.35f, 0f);
            float w = Mathf.Max(0.9f, halfSize.x * 2f);
            Art.Quad(barRoot, "Bg", Art.Square, new Color(0.08f, 0.08f, 0.08f, 0.85f), new Vector2(w + 0.06f, 0.16f), 14, Vector3.zero);
            hpFillSr = Art.Quad(barRoot, "Fill", Art.Square, new Color(0.92f, 0.25f, 0.25f, 1f), new Vector2(w, 0.11f), 15, Vector3.zero);
        }

        protected override void Think(float dt)
        {
            if (Room != null && !Room.Enemies.Contains(this))
                Room.Enemies.Add(this);

            if (cornerCooldown > 0f) cornerCooldown -= dt;

            if (isLarge)
            {
                eggTimer -= dt;
                if (eggTimer <= 0f)
                {
                    eggTimer = eggInterval;
                    TryLayEgg();
                }
            }

            bool prevStartInColliders = Physics2D.queriesStartInColliders;
            Physics2D.queriesStartInColliders = false;
            try
            {
                ThinkSpider(dt);
            }
            finally
            {
                Physics2D.queriesStartInColliders = prevStartInColliders;
            }
        }

        private void ThinkSpider(float dt)
        {
            var p = Player != null ? Player : (GameRoot.I != null && GameRoot.I.Room != null ? GameRoot.I.Room.Player : null);
            Vector2 pPos = p != null ? (Vector2)p.transform.position + Vector2.up * 0.3f : (Vector2)transform.position;
            float dist = p != null ? Vector2.Distance(Center, pPos) : float.MaxValue;
            bool chasing = p != null && dist <= aggroRange;

            if (!onSurface)
            {
                fallSpeedY -= 26f * dt;
                float airX = chasing ? Mathf.Sign(pPos.x - transform.position.x) * speed * 0.65f : crawlDir * speed * 0.4f;
                velocity = new Vector2(airX, fallSpeedY);

                // 바닥이나 벽에 닿으면 다시 붙는다
                var landHit = Physics2D.Raycast(Center, Vector2.down, halfSize.y + 0.22f, Layers.TerrainMask);
                if (landHit.collider != null && !landHit.collider.isTrigger && fallSpeedY <= 0f)
                {
                    surfaceNormal = landHit.normal.normalized;
                    onSurface = true;
                    fallSpeedY = 0f;
                }
                else
                {
                    var sideHit = Physics2D.Raycast(Center, new Vector2(Mathf.Sign(airX == 0f ? 1f : airX), 0f), halfSize.x + 0.22f, Layers.TerrainMask);
                    if (sideHit.collider != null && !sideHit.collider.isTrigger)
                    {
                        surfaceNormal = sideHit.normal.normalized;
                        onSurface = true;
                        fallSpeedY = 0f;
                    }
                }
                UpdateSpiderVisual(dt);
                return;
            }

            Vector2 tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
            if (chasing)
            {
                Vector2 toPlayer = pPos - (Vector2)transform.position;
                float proj = Vector2.Dot(toPlayer, tangent);
                if (Mathf.Abs(proj) > 0.2f)
                    crawlDir = Mathf.Sign(proj);
            }
            else
            {
                patrolTimer -= dt;
                if (patrolTimer <= 0f)
                {
                    crawlDir = -crawlDir;
                    patrolTimer = Random.Range(1.8f, 3.5f);
                }
            }

            Vector2 moveDir = tangent * crawlDir;
            float moveSpeed = chasing ? speed : speed * 0.55f;

            // 앞쪽 벽 감지 → 벽을 타고 올라감
            if (cornerCooldown <= 0f)
            {
                var wallHit = Physics2D.Raycast(Center, moveDir, halfSize.x + 0.34f, Layers.TerrainMask);
                if (wallHit.collider != null && !wallHit.collider.isTrigger)
                {
                    Vector2 prevNormal = surfaceNormal;
                    surfaceNormal = wallHit.normal.normalized;
                    tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
                    float dot = Vector2.Dot(tangent, prevNormal);
                    crawlDir = Mathf.Abs(dot) > 0.1f ? Mathf.Sign(dot) : crawlDir;
                    moveDir = tangent * crawlDir;
                    cornerCooldown = 0.18f;
                }
            }

            // 현재 표면 유지 검사
            var surfHit = Physics2D.Raycast(Center, -surfaceNormal, halfSize.y + 0.45f, Layers.TerrainMask);
            if (surfHit.collider != null && !surfHit.collider.isTrigger)
            {
                surfaceNormal = surfHit.normal.normalized;
                tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
                moveDir = tangent * crawlDir;
                float targetDist = halfSize.y + 0.04f;
                float pull = Mathf.Clamp((surfHit.distance - targetDist) * 6f, 0f, 3f);
                velocity = moveDir * moveSpeed - surfaceNormal * pull;
            }
            else
            {
                // 모서리 감싸기 시도
                Vector2 cornerOrigin = (Vector2)Center - surfaceNormal * (halfSize.y + 0.18f);
                var wrapHit = Physics2D.Raycast(cornerOrigin, -moveDir, halfSize.x + 0.45f, Layers.TerrainMask);
                if (wrapHit.collider != null && !wrapHit.collider.isTrigger && cornerCooldown <= 0f)
                {
                    Vector2 prevMove = moveDir;
                    surfaceNormal = wrapHit.normal.normalized;
                    tangent = new Vector2(surfaceNormal.y, -surfaceNormal.x);
                    crawlDir = Vector2.Dot(tangent, -prevMove) >= 0f ? 1f : -1f;
                    velocity = tangent * (crawlDir * moveSpeed) - surfaceNormal * 1.5f;
                    cornerCooldown = 0.2f;
                }
                else
                {
                    onSurface = false;
                    fallSpeedY = -1f;
                    velocity = new Vector2(moveDir.x * moveSpeed, fallSpeedY);
                }
            }

            facing = Mathf.Abs(moveDir.x) > 0.15f ? Mathf.Sign(moveDir.x) : crawlDir;
            UpdateSpiderVisual(dt);
        }

        private void TryLayEgg()
        {
            Room targetRoom = Room != null ? Room : (GameRoot.I != null ? GameRoot.I.Room : null);
            if (targetRoom != null)
            {
                int activeEggs = 0;
                for (int i = 0; i < targetRoom.Enemies.Count; i++)
                {
                    if (targetRoom.Enemies[i] is SpiderEggEnemy egg && egg != null && egg.IsAlive)
                        activeEggs++;
                }
                if (activeEggs >= 3) return;
            }

            var go = new GameObject("SpiderEgg");
            go.transform.position = transform.position;
            var eggComp = go.AddComponent<SpiderEggEnemy>();
            eggComp.Setup(targetRoom, eggHatchTime, savedHpMul, savedDmgMul);
            Stage1Controller.Current?.RegisterSpawnedEnemy(eggComp);
            Fx.Burst(transform.position, new Color(0.85f, 0.72f, 1f), 6, 3.2f, 0.14f, 0.3f);
        }

        private void UpdateSpiderVisual(float dt)
        {
            if (visual == null) return;
            Vector2 targetUp = onSurface ? surfaceNormal : Vector2.up;
            Quaternion targetRot = Quaternion.FromToRotation(Vector3.up, targetUp);
            visual.localRotation = Quaternion.Slerp(visual.localRotation, targetRot, Mathf.Clamp01(18f * dt));

            legAnim += dt * (velocity.magnitude * 3.5f);
            float wobble = Mathf.Sin(legAnim) * 0.06f;
            float sx = (halfSize.x * 2f) / 0.85f;
            float sy = (halfSize.y * 2f) / 0.70f;
            visual.localScale = new Vector3(sx * (1f + wobble) * (crawlDir >= 0 ? 1f : -1f), sy * (1f - wobble), 1f);
        }

        public override void TakeDamage(float amount, string label, Color color, bool isArrowHit, Vector2? hitPoint = null, bool singleSlash = false)
        {
            base.TakeDamage(amount, label, color, isArrowHit, hitPoint, singleSlash);
            if (hpFillSr != null && MaxHp > 0f)
            {
                float w = Mathf.Max(0.9f, halfSize.x * 2f);
                float ratio = Mathf.Clamp01(Hp / MaxHp);
                hpFillSr.transform.localScale = new Vector3(w * ratio, 0.11f, 1f);
                hpFillSr.transform.localPosition = new Vector3((w * ratio - w) * 0.5f, 0f, 0f);
            }
        }

        private static Sprite GetSpiderSprite()
        {
            if (spiderSprite != null) return spiderSprite;
            const int w = 24, h = 20;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float bx = (x - 9f) / 5.2f, by = (y - 9.5f) / 4.2f;
                    bool abdomen = bx * bx + by * by <= 1f;
                    float hx = (x - 15.5f) / 3.2f, hy = (y - 8.5f) / 3.0f;
                    bool head = hx * hx + hy * hy <= 1f;

                    bool leg = (y >= 2 && y <= 6) && (x == 5 || x == 9 || x == 13 || x == 17)
                            || (y == 7 && (x == 6 || x == 10 || x == 14 || x == 18))
                            || (y >= 12 && y <= 15 && (x == 6 || x == 10 || x == 14));

                    bool eye = (y == 9 && (x == 16 || x == 17));

                    if (eye) px[y * w + x] = new Color32(255, 65, 65, 255);
                    else if (head || abdomen) px[y * w + x] = new Color32(52, 34, 68, 255);
                    else if (leg) px[y * w + x] = new Color32(34, 22, 46, 255);
                    else px[y * w + x] = new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            spiderSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 24f, 0, SpriteMeshType.FullRect);
            return spiderSprite;
        }
    }

    /// <summary>
    /// 대형 거미가 낳는 알. 부화 시간 전에 파괴하지 못하면 거미 3마리가 부화한다.
    /// </summary>
    public class SpiderEggEnemy : Enemy
    {
        private static Sprite eggSprite;
        private Transform visual;
        private SpriteRenderer hpFillSr;
        private float hatchTimer;
        private float totalHatchTime;
        private float savedHpMul = 1f;
        private float savedDmgMul = 1f;

        public void Setup(Room room, float hatchTime, float hpMul, float dmgMul)
        {
            totalHatchTime = Mathf.Max(1f, hatchTime);
            hatchTimer = totalHatchTime;
            savedHpMul = hpMul;
            savedDmgMul = dmgMul;

            var def = new EnemyDef
            {
                id = "spider_egg",
                name = "거미 알",
                ai = "egg",
                hp = 12f,
                speed = 0f,
                damage = 0f,
                w = 0.72f,
                h = 0.72f,
                tint = new Color(0.90f, 0.82f, 0.98f, 1f),
                gold = 1
            };
            Init(room, def, hpMul, dmgMul, false);
            ContactDamage = 0f;
            usesGravity = true;
            gravity = 28f;
            if (room != null && !room.Enemies.Contains(this))
                room.Enemies.Add(this);
        }

        protected override void BuildVisual(Color c, bool elite)
        {
            gameObject.layer = Layers.Enemy;
            Col = gameObject.AddComponent<BoxCollider2D>();
            Col.isTrigger = true;
            Col.size = halfSize * 2f;
            var rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;

            var visGo = new GameObject("Visual");
            visGo.transform.SetParent(transform, false);
            visual = visGo.transform;

            bodySr = visGo.AddComponent<SpriteRenderer>();
            bodySr.sprite = GetEggSprite();
            bodySr.color = c;
            bodySr.sortingOrder = 10;

            var barRoot = new GameObject("HpBar").transform;
            barRoot.SetParent(transform, false);
            barRoot.localPosition = new Vector3(0f, halfSize.y + 0.28f, 0f);
            float w = 0.75f;
            Art.Quad(barRoot, "Bg", Art.Square, new Color(0.08f, 0.08f, 0.08f, 0.85f), new Vector2(w + 0.06f, 0.14f), 14, Vector3.zero);
            hpFillSr = Art.Quad(barRoot, "Fill", Art.Square, new Color(0.75f, 0.42f, 0.95f, 1f), new Vector2(w, 0.10f), 15, Vector3.zero);
        }

        protected override void Think(float dt)
        {
            if (Room != null && !Room.Enemies.Contains(this))
                Room.Enemies.Add(this);

            hatchTimer -= dt;
            if (visual != null)
            {
                float urgency = 1f - Mathf.Clamp01(hatchTimer / totalHatchTime);
                float pulse = 1f + Mathf.Sin(Time.time * (6f + urgency * 14f)) * (0.06f + urgency * 0.10f);
                visual.localScale = new Vector3(pulse, 2f - pulse, 1f);
            }

            if (hatchTimer <= 0f)
                Hatch();
        }

        private void Hatch()
        {
            if (dead) return;
            dead = true;
            Room targetRoom = Room != null ? Room : (GameRoot.I != null ? GameRoot.I.Room : null);
            if (targetRoom != null) targetRoom.Enemies.Remove(this);

            Vector3 origin = transform.position;
            Fx.Burst(origin, new Color(0.75f, 0.45f, 1f), 12, 5f, 0.15f, 0.35f);
            for (int i = 0; i < 3; i++)
            {
                float offset = (i - 1) * 0.45f;
                var go = new GameObject("SpiderEnemy");
                go.transform.position = origin + new Vector3(offset, 0.15f, 0f);
                var sp = go.AddComponent<SpiderEnemy>();
                sp.SetupStage1(targetRoom, "spider", savedHpMul, savedDmgMul, false);
                sp.LaunchHop(offset * 4.5f, 6.5f + Random.Range(0f, 1.5f));
                Stage1Controller.Current?.RegisterSpawnedEnemy(sp);
            }
            Destroy(gameObject);
        }

        public override void TakeDamage(float amount, string label, Color color, bool isArrowHit, Vector2? hitPoint = null, bool singleSlash = false)
        {
            base.TakeDamage(amount, label, color, isArrowHit, hitPoint, singleSlash);
            if (hpFillSr != null && MaxHp > 0f)
            {
                float w = 0.75f;
                float ratio = Mathf.Clamp01(Hp / MaxHp);
                hpFillSr.transform.localScale = new Vector3(w * ratio, 0.10f, 1f);
                hpFillSr.transform.localPosition = new Vector3((w * ratio - w) * 0.5f, 0f, 0f);
            }
        }

        private static Sprite GetEggSprite()
        {
            if (eggSprite != null) return eggSprite;
            const int w = 16, h = 18;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - 7.5f) / 6.2f;
                    float ny = (y - 8.5f) / 7.2f;
                    float d = nx * nx + ny * ny;
                    if (d > 1f) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    bool vein = (x + y) % 5 == 0 && d > 0.25f;
                    bool border = d > 0.78f;
                    if (border) px[y * w + x] = new Color32(105, 75, 130, 255);
                    else if (vein) px[y * w + x] = new Color32(170, 120, 210, 255);
                    else px[y * w + x] = new Color32(235, 220, 245, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            eggSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 22f, 0, SpriteMeshType.FullRect);
            return eggSprite;
        }
    }
}
