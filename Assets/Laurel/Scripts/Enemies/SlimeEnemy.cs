using UnityEngine;

namespace Laurel
{
    /// <summary>
    /// 1스테이지용 슬라임 적 (일반 / 대형).
    /// - 플레이어가 가까이 오면 짧은 예비 동작 후 근접 타격한다.
    /// - 이동 중 벽이나 턱에 막히면 점프해서 넘어간다.
    /// - 대형 슬라임은 죽으면 일반 슬라임으로 분열한다.
    /// </summary>
    public class SlimeEnemy : Enemy
    {
        private static Sprite slimeSprite;

        private Transform visual;
        private SpriteRenderer hpFillSr;
        private float attackRange = 1.65f;
        private float aggroRange = 11f;
        private float jumpSpeed = 13.5f;
        private float attackCd;
        private float attackWindup;
        private bool attacking;
        private float hopCd;
        private float patrolTimer;

        private bool isLarge;
        private int splitCount;
        private float savedHpMul = 1f;
        private float savedDmgMul = 1f;

        public void SetupStage1(Room room, float hpMul, float dmgMul, bool elite)
            => SetupStage1(room, "slime", hpMul, dmgMul, elite);

        public void SetupStage1(Room room, string enemyId, float hpMul, float dmgMul, bool elite)
        {
            isLarge = enemyId == "large_slime";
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
                    name = isLarge ? "대형 슬라임" : "슬라임",
                    ai = enemyId,
                    hp = isLarge ? 54f : 24f,
                    speed = isLarge ? 2.0f : 2.7f,
                    damage = isLarge ? 12f : 8f,
                    w = isLarge ? 1.65f : 0.95f,
                    h = isLarge ? 1.35f : 0.78f,
                    tint = isLarge ? new Color(0.27f, 0.77f, 0.32f, 1f) : new Color(0.45f, 0.92f, 0.42f, 1f),
                    gold = isLarge ? 7 : 3,
                    p1 = isLarge ? 3f : 0f
                };
            }

            splitCount = isLarge ? Mathf.Max(2, def.p1 > 0f ? Mathf.RoundToInt(def.p1) : 3) : 0;
            attackRange = isLarge ? 2.05f : 1.65f;

            Init(room, def, hpMul, dmgMul, elite);
            ContactDamage = 0f; // 가까이 가서 직접 때리는 방식
            usesGravity = true;
            gravity = 30f;
            if (room != null && !room.Enemies.Contains(this))
                room.Enemies.Add(this);
        }

        public void LaunchSplitHop(float vx, float vy)
        {
            velocity = new Vector2(vx, vy);
            hopCd = 0.45f;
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
            bodySr.sprite = GetSlimeSprite();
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

            if (attackCd > 0f) attackCd -= dt;
            if (hopCd > 0f) hopCd -= dt;

            var p = Player != null ? Player : (GameRoot.I != null && GameRoot.I.Room != null ? GameRoot.I.Room.Player : null);
            Vector2 pPos = p != null ? (Vector2)p.transform.position + Vector2.up * 0.3f : (Vector2)transform.position;
            float dist = p != null ? Vector2.Distance(Center, pPos) : float.MaxValue;

            if (attacking)
            {
                velocity.x = Mathf.MoveTowards(velocity.x, 0f, 25f * dt);
                attackWindup -= dt;
                if (visual != null)
                {
                    float baseSy = (halfSize.y * 2f) / 0.70f;
                    float baseSx = (halfSize.x * 2f) / 0.85f;
                    visual.localScale = new Vector3(baseSx * 1.2f * (facing >= 0 ? 1f : -1f), baseSy * 0.75f, 1f);
                }
                if (attackWindup <= 0f)
                {
                    attacking = false;
                    attackCd = isLarge ? 1.3f : 1.15f;
                    if (p != null && Vector2.Distance(Center, pPos) <= attackRange + 0.55f)
                    {
                        p.Hurt(Damage, DisplayName);
                    }
                    velocity.x = facing * 4.5f;
                    velocity.y = 4.8f;
                    Fx.Burst(Center + Vector3.right * (facing * 0.45f), new Color(0.55f, 1f, 0.45f), 6, 4f, 0.12f, 0.25f);
                }
                return;
            }

            if (p != null && dist <= attackRange && attackCd <= 0f)
            {
                facing = pPos.x >= transform.position.x ? 1f : -1f;
                attacking = true;
                attackWindup = isLarge ? 0.42f : 0.34f;
                return;
            }

            bool chasing = p != null && dist <= aggroRange;
            if (chasing)
            {
                float dx = pPos.x - transform.position.x;
                if (Mathf.Abs(dx) > 0.2f) facing = Mathf.Sign(dx);
                velocity.x = Mathf.MoveTowards(velocity.x, facing * speed, 18f * dt);
            }
            else
            {
                patrolTimer -= dt;
                if (patrolTimer <= 0f)
                {
                    facing = -facing;
                    patrolTimer = Random.Range(1.4f, 2.8f);
                }
                velocity.x = Mathf.MoveTowards(velocity.x, facing * speed * 0.55f, 12f * dt);
            }

            // 벽에 막히면 점프
            bool wallAhead = Physics2D.Raycast((Vector2)transform.position + new Vector2(0f, -halfSize.y * 0.25f),
                new Vector2(facing, 0f), halfSize.x + 0.38f, Layers.TerrainMask).collider != null;
            if ((hitWall || wallAhead) && grounded)
            {
                velocity.y = jumpSpeed;
                hopCd = 0.45f;
            }
            else if (grounded && Mathf.Abs(velocity.x) > 0.6f && hopCd <= 0f)
            {
                velocity.y = 5.2f;
                hopCd = 0.58f;
            }

            if (visual != null)
            {
                float baseSx = (halfSize.x * 2f) / 0.85f;
                float baseSy = (halfSize.y * 2f) / 0.70f;
                float stretch = grounded ? 1f : Mathf.Clamp(1f + velocity.y * 0.02f, 0.85f, 1.22f);
                visual.localScale = new Vector3(baseSx * (2f - stretch) * (facing >= 0 ? 1f : -1f), baseSy * stretch, 1f);
            }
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

        protected override void Die()
        {
            if (dead) return;
            if (isLarge && splitCount > 0)
            {
                Room targetRoom = Room != null ? Room : (GameRoot.I != null ? GameRoot.I.Room : null);
                Vector3 origin = transform.position;
                Fx.Burst(origin, new Color(0.45f, 0.95f, 0.42f), 14, 5.5f, 0.18f, 0.4f);
                for (int i = 0; i < splitCount; i++)
                {
                    float offsetRatio = splitCount == 1 ? 0f : (i / (float)(splitCount - 1) - 0.5f) * 2f;
                    var go = new GameObject("SlimeEnemy");
                    go.transform.position = origin + new Vector3(offsetRatio * 0.55f, 0.15f, 0f);
                    var child = go.AddComponent<SlimeEnemy>();
                    child.SetupStage1(targetRoom, "slime", savedHpMul, savedDmgMul, false);
                    child.LaunchSplitHop(offsetRatio * 4.5f, 7.5f + Random.Range(0f, 2f));
                    Stage1Controller.Current?.RegisterSpawnedEnemy(child);
                }
            }
            base.Die();
        }

        private static Sprite GetSlimeSprite()
        {
            if (slimeSprite != null) return slimeSprite;
            const int w = 24, h = 20;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - 11.5f) / 10.5f;
                    float ny = (y - 1.5f) / 15.5f;
                    bool inside = y >= 1 && (nx * nx + ny * ny * 0.92f) <= 1f && y <= 17;
                    if (!inside)
                    {
                        px[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    bool border = (nx * nx + ny * ny * 0.92f) > 0.78f || y == 1;
                    bool eye = (y >= 6 && y <= 9) && ((x >= 13 && x <= 14) || (x >= 17 && x <= 18));
                    bool shine = (x >= 6 && x <= 8 && y >= 11 && y <= 13);
                    if (eye) px[y * w + x] = new Color32(20, 35, 20, 255);
                    else if (shine) px[y * w + x] = new Color32(220, 255, 220, 240);
                    else if (border) px[y * w + x] = new Color32(55, 130, 55, 245);
                    else px[y * w + x] = new Color32(130, 235, 120, 230);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            slimeSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 24f, 0, SpriteMeshType.FullRect);
            return slimeSprite;
        }
    }
}
