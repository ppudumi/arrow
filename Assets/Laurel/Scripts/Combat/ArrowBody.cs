using System.Collections.Generic;
using UnityEngine;

namespace Laurel
{
    public enum ArrowState { InQuiver, Flying, Delayed, Falling, Grounded, Stuck, Returning, Consumed }
    public enum HitSource { Shot, Thrust, Pull, Discard, Phantom, Hitscan }

    /// <summary>발사 순간에 정해지는 한 번의 비행 정보</summary>
    public class ShotInfo
    {
        public ArrowDef form;          // 이번 비행의 형태 (에코는 복사한 화살, 이카루스↔밀랍은 비행 중 변함)
        public float damage;           // 최종 피해 (화살 피해 + 공격력, 차지 배율 반영)
        public float speedMul = 1f;
        public float speedAdd;
        public int pierce;             // 남은 관통 횟수
        public int bounces;            // 볼링 남은 꺾임
        public int redirects;          // 망령 남은 방향 전환
        public bool isEcho;
        public bool isDashAttack;
        public float launchY;
    }

    /// <summary>
    /// 화살 카드 한 장의 실체. 노드(라운드) 동안 존재하며 화살통에 있을 때는 숨겨진다.
    /// 상태 전환은 이 클래스의 메서드로만 일어나고 허용되지 않은 전환은 위반으로 기록한다.
    /// 물리 엔진 강체 대신 직접 적분 + Linecast 로 충돌을 판정한다(터널링·중복 충돌 방지).
    /// </summary>
    public class ArrowBody : MonoBehaviour
    {
        public ArrowCard Card { get; private set; }
        public ArrowState State { get; private set; } = ArrowState.InQuiver;
        public float StateTime { get; private set; }
        public int FlightSerial { get; private set; }
        public ShotInfo Shot { get; private set; }
        public Vector2 LastDirection { get; private set; } = Vector2.right;
        public Enemy StuckEnemy { get; private set; }
        public string ReturnSource { get; private set; }
        public bool AnyEnemyHitThisFlight { get; private set; }
        public readonly HashSet<Enemy> hitThisFlight = new HashSet<Enemy>();
        public int TotalHitsResolved { get; private set; }

        private PlayerCombat owner;
        private SpriteRenderer sr;
        private TrailRenderer trail;
        private ParticleSystem mythicFirePs;
        private static Material sharedTrailMat;
        private static Material sharedFireParticleMat;

        private static Material GetSharedTrailMat()
        {
            if (sharedTrailMat == null)
                sharedTrailMat = new Material(Shader.Find("Sprites/Default"));
            return sharedTrailMat;
        }

        private static Material GetSharedFireParticleMat()
        {
            if (sharedFireParticleMat == null)
            {
                sharedFireParticleMat = new Material(Shader.Find("Sprites/Default"));
                if (Art.Soft != null && Art.Soft.texture != null)
                    sharedFireParticleMat.mainTexture = Art.Soft.texture;
            }
            return sharedFireParticleMat;
        }
        private Vector2 velocity;
        private float gravity;
        private float traveled, maxRange;
        private Transform stuckTo;
        private Vector2 stuckLocalPos;
        private float stuckLocalAngle;
        private bool stuckRequiresEnemy;
        private System.Func<bool> stuckAliveCheck;
        private Vector2 returnStartOffset;
        private float returnDuration, returnElapsed, returnExponent = 3f;
        private bool returnUseSlerp;
        private float delayTimer;
        private Vector2 delayedDir;
        private float delayedSpeed;
        private int formChanges;
        private float waxPeakY;
        private float oilAccum;
        private float dashGhostTimer;
        private bool inTreeCanopy;
        private float leafEmitTimer;
        private float smokeTimer;
        private readonly HashSet<Enemy> grazed = new HashSet<Enemy>();

        public void Setup(PlayerCombat combat, ArrowCard card)
        {
            owner = combat;
            Card = card;
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = Art.ArrowSprite != null ? Art.ArrowSprite : Art.Diamond;
            sr.sortingOrder = 20;

            trail = gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = GetSharedTrailMat();
            trail.sortingOrder = 19;
            trail.time = 0.16f;
            trail.minVertexDistance = 0.05f;
            trail.startWidth = 0.12f;
            trail.endWidth = 0f;
            trail.numCapVertices = 2;
            trail.emitting = false;

            ApplyLook(card.Def);
            gameObject.name = "Arrow_" + card.Label;
            SetState(ArrowState.InQuiver);
        }

        public string Label => Card.Label;
        public ArrowDef Form => Shot != null ? Shot.form : Card.Def;
        public bool IsOnField => State == ArrowState.Grounded || State == ArrowState.Stuck || State == ArrowState.Falling;

        private void ApplyLook(ArrowDef def)
        {
            sr.color = def.tint;
            float s = Mathf.Lerp(0.85f, 1.25f, Mathf.InverseLerp(0.5f, 1.5f, def.weight));
            bool dash = Shot != null && Shot.isDashAttack;
            bool isMythic = def != null && def.rarity == 4;
            if (Art.ArrowSprite == null) transform.localScale = new Vector3(0.9f * s, 0.25f * s, 1f);
            else transform.localScale = new Vector3(s, s, 1f);
            if (trail != null)
            {
                Color cStart = dash
                    ? new Color(0.25f, 0.85f, 1f, 0.9f)
                    : (isMythic ? new Color(1f, 0.22f, 0.08f, 0.95f) : def.tint);
                if (!dash && !isMythic) cStart.a = 0.85f;
                Color cEnd = isMythic && !dash
                    ? new Color(0.75f, 0.04f, 0.02f, 0f)
                    : new Color(cStart.r, cStart.g, cStart.b, 0f);
                trail.startColor = cStart;
                trail.endColor = cEnd;
                trail.time = isMythic && !dash ? 0.24f : 0.16f;
                trail.widthMultiplier = isMythic && !dash ? 1.6f : 1f;
            }
            if (isMythic && mythicFirePs == null)
            {
                mythicFirePs = AttachMythicFireParticles(transform, 21, 1f);
            }
            if (mythicFirePs != null)
            {
                var em = mythicFirePs.emission;
                em.enabled = isMythic && State != ArrowState.InQuiver && State != ArrowState.Consumed;
            }
        }

        /// <summary>신화 등급 화살용 붉은 화염 파티클을 대상 트랜스폼에 부착한다.</summary>
        public static ParticleSystem AttachMythicFireParticles(Transform parent, int sortingOrder = 21, float scale = 1f)
        {
            var psGo = new GameObject("MythicFireFx");
            psGo.transform.SetParent(parent, false);
            psGo.transform.localPosition = Vector3.zero;

            var ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f * scale, 1.05f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f * scale, 0.28f * scale);
            main.gravityModifier = -0.35f;
            main.maxParticles = 64;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.40f, 0.10f, 0.95f),
                new Color(0.92f, 0.08f, 0.05f, 0.95f)
            );

            var emission = ps.emission;
            emission.rateOverTime = 26f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.14f * scale;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0f),
                    new GradientColorKey(new Color(0.95f, 0.14f, 0.05f), 0.45f),
                    new GradientColorKey(new Color(0.45f, 0.03f, 0.02f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.65f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            col.color = grad;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

            var psr = psGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = GetSharedFireParticleMat();
            psr.sortingOrder = sortingOrder;

            return ps;
        }

        private void SetState(ArrowState s)
        {
            State = s;
            StateTime = 0f;
            if (sr != null) sr.enabled = s != ArrowState.InQuiver && s != ArrowState.Consumed;
            if (trail != null)
            {
                trail.emitting = s == ArrowState.Flying || s == ArrowState.Returning;
                if (s == ArrowState.InQuiver || s == ArrowState.Consumed) trail.Clear();
            }
            if (mythicFirePs != null)
            {
                bool active = s != ArrowState.InQuiver && s != ArrowState.Consumed;
                var em = mythicFirePs.emission;
                em.enabled = active;
                em.rateOverTime = (s == ArrowState.Flying || s == ArrowState.Returning) ? 42f : 18f;
                if (!active) mythicFirePs.Clear();
            }
        }

        // ───────────── 화살통 ↔ 필드 ─────────────

        public void Launch(Vector2 origin, Vector2 dir, float speed, float grav, float range, ShotInfo shot, float delay = 0f)
        {
            if (State != ArrowState.InQuiver) { owner.ReportViolation($"{Label}: {State} 상태에서 발사 시도"); return; }
            transform.position = origin;
            if (trail != null) trail.Clear();
            Shot = shot;
            ApplyLook(shot.form);
            velocity = dir.normalized * speed;
            gravity = grav;
            maxRange = range;
            traveled = 0f;
            LastDirection = dir.normalized;
            BeginFlight();
            shot.launchY = origin.y;
            AlignTo(velocity);
            if (delay > 0f)
            {
                delayTimer = delay;
                delayedDir = dir.normalized;
                delayedSpeed = speed;
                velocity = Vector2.zero;
                SetState(ArrowState.Delayed);
            }
            else SetState(ArrowState.Flying);
        }

        private void BeginFlight()
        {
            FlightSerial++;
            hitThisFlight.Clear();
            grazed.Clear();
            AnyEnemyHitThisFlight = false;
            StuckEnemy = null;
            formChanges = 0;
            oilAccum = 0f;
            dashGhostTimer = 0f;
            inTreeCanopy = false;
            leafEmitTimer = 0f;
            smokeTimer = 0f;
        }

        /// <summary>찌르기·즉발(헤르메스 화살)처럼 날아가지 않고 바로 적중 지점에 놓일 때</summary>
        public void PlaceInstant(Vector2 point, Vector2 dir, ShotInfo shot)
        {
            if (State != ArrowState.InQuiver) { owner.ReportViolation($"{Label}: {State} 상태에서 즉시 배치 시도"); return; }
            transform.position = point;
            Shot = shot;
            ApplyLook(shot.form);
            LastDirection = dir.normalized;
            BeginFlight();
            shot.launchY = point.y;
            AlignTo(dir);
            SetState(ArrowState.Flying);
        }

        public void MarkEnemyHit(Enemy e)
        {
            hitThisFlight.Add(e);
            AnyEnemyHitThisFlight = true;
            TotalHitsResolved++;
        }

        /// <summary>회수 완료. PlayerCombat.TryRecover 만 호출한다.</summary>
        public void EnterQuiver()
        {
            Detach();
            velocity = Vector2.zero;
            Shot = null;
            ApplyLook(Card.Def);
            SetState(ArrowState.InQuiver);
        }

        /// <summary>이번 라운드 동안 소멸</summary>
        public void Consume()
        {
            Detach();
            velocity = Vector2.zero;
            Shot = null;
            SetState(ArrowState.Consumed);
        }

        /// <summary>라운드가 끝나 소멸이 풀릴 때 (화살통 복귀는 PlayerCombat 이 처리)</summary>
        public void RestoreFromConsumed()
        {
            if (State == ArrowState.Consumed) SetState(ArrowState.InQuiver);
        }

        /// <summary>버리기: 화살통에서 꺼내 앞쪽 바닥으로 던진다</summary>
        public void Toss(Vector2 from, Vector2 vel)
        {
            if (State != ArrowState.InQuiver) { owner.ReportViolation($"{Label}: {State} 상태에서 버리기 시도"); return; }
            transform.position = from;
            Shot = null;
            ApplyLook(Card.Def);
            velocity = vel;
            gravity = owner.Tuning.fallGravity;
            SetState(ArrowState.Falling);
        }

        public void StickTo(Enemy enemy, Transform part, Vector2 point)
        {
            if (State != ArrowState.Flying) { owner.ReportViolation($"{Label}: {State} 상태에서 박힘 시도"); return; }
            StuckEnemy = enemy;
            stuckRequiresEnemy = true;
            stuckAliveCheck = null;
            stuckTo = part != null ? part : enemy.transform;
            Vector2 embed = point + LastDirection * 0.15f;
            transform.position = embed;
            stuckLocalPos = stuckTo.InverseTransformPoint(embed);
            stuckLocalAngle = transform.eulerAngles.z - stuckTo.eulerAngles.z;
            enemy.RegisterStuck(this);
            SetState(ArrowState.Stuck);
        }

        public void StickToTransform(Transform targetTransform, Vector2 point, System.Func<bool> aliveCheck = null)
        {
            if (State != ArrowState.Flying) { owner.ReportViolation($"{Label}: {State} 상태에서 박힘 시도"); return; }
            StuckEnemy = null;
            stuckRequiresEnemy = false;
            stuckAliveCheck = aliveCheck;
            stuckTo = targetTransform;
            Vector2 embed = point + LastDirection * 0.15f;
            transform.position = embed;
            stuckLocalPos = stuckTo.InverseTransformPoint(embed);
            stuckLocalAngle = transform.eulerAngles.z - stuckTo.eulerAngles.z;
            SetState(ArrowState.Stuck);
        }

        public void Drop(Vector2 initialVelocity)
        {
            if (State != ArrowState.Flying && State != ArrowState.Stuck && State != ArrowState.Returning && State != ArrowState.Falling && State != ArrowState.Delayed)
            {
                owner.ReportViolation($"{Label}: {State} 상태에서 낙하 시도");
                return;
            }
            Detach();
            velocity = initialVelocity;
            gravity = owner.Tuning.fallGravity;
            SetState(ArrowState.Falling);
        }

        private void LandOnTerrain(Vector2 point, Vector2 normal, bool lodged)
        {
            transform.position = point;
            if (!lodged)
            {
                float tangent = Mathf.Atan2(-normal.x, normal.y) * Mathf.Rad2Deg;
                float facing = velocity.x >= 0f ? 0f : 180f;
                transform.rotation = Quaternion.Euler(0f, 0f, tangent + facing + (facing == 0f ? -12f : 12f));
            }
            velocity = Vector2.zero;
            bool wasFlight = State == ArrowState.Flying;
            SetState(ArrowState.Grounded);
            if (wasFlight) owner.OnFlightEndedOnTerrain(this, point);
        }

        public bool BeginReturn(Vector2 playerPos, float duration, float exponent, string source, bool useSlerp = false)
        {
            if (State != ArrowState.Grounded && State != ArrowState.Stuck && State != ArrowState.Falling) return false;
            Detach();
            returnStartOffset = (Vector2)transform.position - playerPos;
            returnDuration = Mathf.Max(0.01f, duration);
            returnElapsed = 0f;
            returnExponent = Mathf.Max(1f, exponent);
            returnUseSlerp = useSlerp;
            ReturnSource = source;
            SetState(ArrowState.Returning);
            return true;
        }

        public float ReturnProgress => State == ArrowState.Returning ? Mathf.Clamp01(returnElapsed / returnDuration) : 0f;

        private void Detach()
        {
            if (StuckEnemy != null)
            {
                StuckEnemy.UnregisterStuck(this);
                StuckEnemy = null;
            }
            stuckTo = null;
            stuckRequiresEnemy = false;
            stuckAliveCheck = null;
        }

        public void OnEnemyLost()
        {
            if (State == ArrowState.Stuck) Drop(new Vector2(Random.Range(-1.5f, 1.5f), 3f));
        }

        // ───────────── 시뮬레이션 ─────────────

        public void SimulateFixed(float dt)
        {
            StateTime += dt;
            switch (State)
            {
                case ArrowState.Flying: SimulateFlight(dt); break;
                case ArrowState.Falling: SimulateFalling(dt); break;
                case ArrowState.Delayed:
                    delayTimer -= dt;
                    AlignTo(delayedDir);
                    if (delayTimer <= 0f)
                    {
                        velocity = delayedDir * delayedSpeed;
                        SetState(ArrowState.Flying);
                    }
                    break;
            }
        }

        public void SimulateFrame(float dt, Vector2 playerPos)
        {
            if (State == ArrowState.Flying || State == ArrowState.Returning)
            {
                smokeTimer -= dt;
                if (smokeTimer <= 0f)
                {
                    smokeTimer = 0.028f;
                    Vector2 backDir = LastDirection.sqrMagnitude > 0.0001f ? -LastDirection.normalized : Vector2.left;
                    Fx.DirectionalDust((Vector2)transform.position + backDir * 0.12f, backDir, new Color(0.88f, 0.88f, 0.92f, 0.42f), 1, 22f, 1.4f, 0.22f, 0.34f, -0.7f);
                }

                if (leafEmitTimer > 0f) leafEmitTimer -= dt;
                bool insideCanopy = TreeCanopy.ContainsPoint(transform.position);
                if (insideCanopy)
                {
                    if (!inTreeCanopy)
                    {
                        Fx.LeafFlutter(transform.position, LastDirection, 5);
                        leafEmitTimer = 0.045f;
                    }
                    else if (leafEmitTimer <= 0f)
                    {
                        Fx.LeafFlutter(transform.position, LastDirection, 2);
                        leafEmitTimer = 0.045f;
                    }
                }
                inTreeCanopy = insideCanopy;
            }
            switch (State)
            {
                case ArrowState.Stuck:
                    if (stuckTo == null || (stuckRequiresEnemy && (StuckEnemy == null || !StuckEnemy.IsAlive)) || (stuckAliveCheck != null && !stuckAliveCheck())) { OnEnemyLost(); break; }
                    transform.position = stuckTo.TransformPoint(stuckLocalPos);
                    transform.rotation = Quaternion.Euler(0f, 0f, stuckTo.eulerAngles.z + stuckLocalAngle);
                    break;
                case ArrowState.Returning:
                    returnElapsed += dt;
                    float t = Mathf.Clamp01(returnElapsed / returnDuration);
                    Vector2 target = playerPos + Vector2.up * 0.2f;
                    Vector2 newPos;
                    if (returnUseSlerp)
                    {
                        // 고정 등속(선형 t) + Vector3.Slerp 호를 그리며 귀환
                        Vector3 arcCenter = (Vector3)(returnStartOffset * 0.5f) + Vector3.down * Mathf.Max(1.2f, returnStartOffset.magnitude * 0.35f);
                        Vector3 startRel = (Vector3)returnStartOffset - arcCenter;
                        Vector3 endRel = Vector3.zero - arcCenter;
                        newPos = target + (Vector2)(arcCenter + Vector3.Slerp(startRel, endRel, t));
                    }
                    else
                    {
                        float remain = Mathf.Pow(1f - t, returnExponent);
                        newPos = target + returnStartOffset * remain;
                    }
                    Vector2 move = newPos - (Vector2)transform.position;
                    transform.position = newPos;
                    if (move.sqrMagnitude > 0.000001f) AlignTo(move);
                    if (t >= 1f) owner.NotifyReturnArrived(this);
                    break;
            }
        }

        private void SimulateFlight(float dt)
        {
            Vector2 pos = transform.position;
            var form = Shot != null ? Shot.form : Card.Def;

            // 유도(??? 화살)
            if (form.effect == "homing")
            {
                var target = owner.Room != null ? owner.Room.NearestEnemy(pos, form.p2 > 0 ? form.p2 : 10f, hitThisFlight) : null;
                if (target != null)
                {
                    Vector2 want = ((Vector2)target.Center - pos).normalized;
                    float maxTurn = (form.p1 > 0 ? form.p1 : 260f) * dt;
                    float ang = Vector2.SignedAngle(velocity, want);
                    velocity = (Vector2)(Quaternion.Euler(0, 0, Mathf.Clamp(ang, -maxTurn, maxTurn)) * velocity);
                }
            }

            // 이카루스 ↔ 밀랍 (비행 중 변형, 무한 반복 방지로 최대 4회)
            if (Shot != null && formChanges < 4)
            {
                if (form.effect == "icarus" && pos.y > Shot.launchY + (form.p3 > 0 ? form.p3 : 2.5f))
                {
                    var wax = DB.Arrow(form.variantTo);
                    Shot.form = wax;
                    formChanges++;
                    waxPeakY = pos.y;
                    velocity = new Vector2(velocity.x * 0.35f, Mathf.Min(velocity.y, 0f) * 0.2f);
                    gravity = wax.p1 > 0 ? wax.p1 : 2f;
                    ApplyLook(wax);
                    Fx.Burst(pos, wax.tint, 6, 3f, 0.12f);
                    owner.Log($"{Label}: 이카루스 → 녹아내린 밀랍");
                }
                else if (form.effect == "wax" && pos.y < Shot.launchY - 0.5f)
                {
                    var ic = DB.Arrow(form.variantOf);
                    Shot.form = ic;
                    formChanges++;
                    float sx = Mathf.Abs(velocity.x) > 0.01f ? Mathf.Sign(velocity.x) : Mathf.Sign(LastDirection.x);
                    velocity = new Vector2(sx, 0f) * owner.Tuning.arrowSpeed * (ic.p1 > 0 ? ic.p1 : 1.7f);
                    gravity = 0f;
                    traveled = 0f;
                    ApplyLook(ic);
                    owner.Log($"{Label}: 밀랍 → 이카루스");
                }
                if (Shot.form.effect == "wax") waxPeakY = Mathf.Max(waxPeakY, pos.y);
            }

            velocity.y -= gravity * dt;
            Vector2 next = pos + velocity * dt;

            if (Shot != null && Shot.isDashAttack)
            {
                dashGhostTimer -= dt;
                if (dashGhostTimer <= 0f)
                {
                    dashGhostTimer = 0.022f;
                    SpawnDashGhost();
                }
            }

            // 기름 화살: 적에게 맞기 전까지 기름을 남김
            if (form.effect == "oil" && !AnyEnemyHitThisFlight)
            {
                oilAccum += (next - pos).magnitude;
                if (oilAccum >= 1.2f) { oilAccum = 0f; owner.Room?.DropOil(next, form.p1 > 0 ? form.p1 : 10f); }
            }

            // 마찰 화살: 스치는 적에게 피해
            if (form.effect == "friction" && owner.Room != null)
            {
                foreach (var e in owner.Room.Enemies)
                {
                    if (e == null || !e.IsAlive || grazed.Contains(e) || hitThisFlight.Contains(e)) continue;
                    if (e.DistanceFrom(next) <= (form.p2 > 0 ? form.p2 : 0.9f))
                    {
                        grazed.Add(e);
                        e.TakeDamage(form.p1 > 0 ? form.p1 : 5f, "마찰", new Color(0.9f, 0.7f, 0.5f), false, e.ClosestPoint(next));
                    }
                }
            }

            if (owner.CastSegment(pos, next, true, hitThisFlight, out RaycastHit2D hit, out Enemy enemy))
            {
                if (enemy != null)
                {
                    transform.position = hit.point;
                    LastDirection = velocity.normalized;
                    var outcome = owner.OnArrowHitEnemy(this, enemy, hit.collider.transform, hit.point, HitSource.Shot);
                    if (outcome.continueFlight && State == ArrowState.Flying)
                    {
                        if (outcome.newDirection.sqrMagnitude > 0.01f)
                            velocity = outcome.newDirection.normalized * velocity.magnitude;
                        transform.position = hit.point + velocity.normalized * 0.05f;
                        AlignTo(velocity);
                    }
                }
                else
                {
                    var target = hit.collider.GetComponentInParent<ILaserTarget>();
                    if (target != null)
                    {
                        transform.position = hit.point;
                        LastDirection = velocity.normalized;
                        int dmg = Mathf.Max(1, Mathf.RoundToInt(Shot != null ? Shot.damage : Card.Damage));
                        bool isGhost = target is WarlockGhostProjectile;
                        bool isCoin = target is TossCoinProjectile;
                        Vector2 warlockCenter = default;
                        bool hasReflectTarget = target is WarlockGhostProjectile ghost && ghost.TryGetReflectTarget(out warlockCenter);
                        Vector2 coinTarget = default;
                        bool hasCoinTarget = target is TossCoinProjectile coin && coin.TryGetRicochetTarget(out coinTarget);
                        target.TakeLaserHit(dmg, Shot != null && Shot.isDashAttack, hit.point, LastDirection);

                        if (isCoin)
                        {
                            Vector2 newDir = hasCoinTarget ? (coinTarget - hit.point).normalized : LastDirection;
                            if (newDir.sqrMagnitude < 0.001f) newDir = LastDirection;
                            if (Shot != null) Shot.damage *= 1.5f;
                            velocity = newDir * Mathf.Max(velocity.magnitude * 1.25f, 30f);
                            gravity = 0f;
                            traveled = 0f;
                            transform.position = hit.point + newDir * 0.08f;
                            AlignTo(velocity);
                            Fx.Text(hit.point + Vector2.up * 0.45f, "도탄!", new Color(1f, 0.90f, 0.30f), 20);
                        }
                        else if (isGhost)
                        {
                            // 워록 투사체를 맞추면 화살이 멈추지 않고 워록 쪽으로 방향을 틀어 계속 비행
                            Vector2 newDir = hasReflectTarget ? (warlockCenter - hit.point).normalized : LastDirection;
                            if (newDir.sqrMagnitude < 0.001f) newDir = LastDirection;
                            velocity = newDir * Mathf.Max(velocity.magnitude, 24f);
                            gravity = 0f;
                            traveled = 0f;
                            transform.position = hit.point + newDir * 0.08f;
                            AlignTo(velocity);
                            Fx.Burst(hit.point, new Color(0.85f, 0.55f, 1f), 8, 5f, 0.14f, 0.3f);
                        }
                        else
                        {
                            Drop(new Vector2(-LastDirection.x * 2.5f, 5f));
                        }
                    }
                    else
                    {
                        LandOnTerrain(hit.point - velocity.normalized * 0.05f, hit.normal, true);
                    }
                }
                return;
            }

            traveled += (next - pos).magnitude;
            transform.position = next;
            AlignTo(velocity);

            if (gravity <= 0f && traveled >= maxRange) { Drop(velocity * 0.15f); owner.OnFlightEnded(this, next); }
            if (IsOutOfWorldBounds(next)) { transform.position = owner.SafeGroundPoint(); SetState(ArrowState.Grounded); }
        }

        private bool IsOutOfWorldBounds(Vector2 p)
        {
            if (owner != null && owner.Room != null)
            {
                var b = owner.Room.InnerBounds;
                return p.y < b.yMin - 40f || p.x < b.xMin - 40f || p.x > b.xMax + 40f;
            }
            return p.y < -40f || Mathf.Abs(p.x) > 80f;
        }

        /// <summary>밀랍 화살의 높이 비례 피해</summary>
        public float WaxDamage(float baseDamage, ArrowDef wax)
        {
            float fall = Mathf.Max(0f, waxPeakY - transform.position.y);
            float cap = wax.p2 > 0 ? wax.p2 : 36f;
            return Mathf.Min(cap, baseDamage + fall * 2.5f);
        }

        private void SimulateFalling(float dt)
        {
            Vector2 pos = transform.position;
            velocity.y -= gravity * dt;
            velocity.x = Mathf.MoveTowards(velocity.x, 0f, 2f * dt);
            Vector2 next = pos + velocity * dt;
            if (owner.CastSegment(pos, next, false, null, out RaycastHit2D hit, out _))
            {
                LandOnTerrain(hit.point + hit.normal * 0.05f, hit.normal, false);
                return;
            }
            transform.position = next;
            transform.Rotate(0f, 0f, -velocity.x * 40f * dt);
            if (IsOutOfWorldBounds(next))
            {
                transform.position = owner.SafeGroundPoint();
                SetState(ArrowState.Grounded);
            }
        }

        private void AlignTo(Vector2 dir)
        {
            if (dir.sqrMagnitude < 0.0001f) return;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void SpawnDashGhost()
        {
            if (sr == null || sr.sprite == null) return;
            var go = new GameObject("ArrowDashGhost");
            go.transform.position = transform.position;
            go.transform.rotation = transform.rotation;
            go.transform.localScale = transform.localScale;
            var gsr = go.AddComponent<SpriteRenderer>();
            gsr.sprite = sr.sprite;
            gsr.sortingOrder = sr.sortingOrder - 1;
            gsr.color = new Color(0.25f, 0.85f, 1f, 0.75f);
            go.AddComponent<ArrowDashGhost>().Init(gsr, 0.22f);
        }
    }

    /// <summary>대시 공격 화살이 비행 중 남기는 잔상 페이드 아웃</summary>
    public class ArrowDashGhost : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float duration = 0.22f;
        private float elapsed;
        private float startAlpha = 0.6f;

        public void Init(SpriteRenderer renderer, float fadeDuration)
        {
            sr = renderer;
            duration = Mathf.Max(0.02f, fadeDuration);
            startAlpha = sr != null ? sr.color.a : 0.6f;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            if (sr != null)
            {
                Color c = sr.color;
                c.a = startAlpha * (1f - t);
                sr.color = c;
            }
            if (t >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>
    /// 임시 투사체(카드가 아님): 삼살 옆 화살, 거울 화살, 분열체, 파열 파편, 바이러스 8방향, 하데스 재발사.
    /// 화살통에 들어오지 않고, 다른 임시 투사체를 만들지 않는다(무한 복제 방지).
    /// </summary>
    public class Phantom : MonoBehaviour
    {
        public ArrowDef form;
        public float damage;
        public Vector2 velocity;
        public float gravity;
        public float life;
        public float range;
        public int pierce;
        public string label;
        private float traveled;
        private PlayerCombat owner;
        private readonly HashSet<Enemy> hit = new HashSet<Enemy>();

        public static Phantom Spawn(PlayerCombat owner, ArrowDef form, Vector2 pos, Vector2 dir, float speed, float damage, float range, string label, float scale = 0.75f)
        {
            if (owner.Room == null || owner.PhantomCount >= owner.Tuning.phantomCap) return null;
            var go = new GameObject("Phantom_" + label);
            go.transform.SetParent(owner.Room.transform, false);
            go.transform.position = pos;
            var p = go.AddComponent<Phantom>();
            p.owner = owner;
            p.form = form;
            p.damage = damage;
            p.velocity = dir.normalized * speed;
            p.range = range;
            p.life = owner.Tuning.phantomLifetime;
            p.label = label;
            p.pierce = form.effect == "pierce" || form.effect == "ares" ? Mathf.RoundToInt(form.p1) : 0;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Art.ArrowSprite != null ? Art.ArrowSprite : Art.Diamond;
            sr.color = form.tint.WithAlpha(0.75f);
            sr.sortingOrder = 19;
            go.transform.localScale = Art.ArrowSprite != null ? Vector3.one * scale : new Vector3(0.7f * scale, 0.2f * scale, 1f);
            owner.PhantomCount++;
            owner.PhantomsSpawnedTotal++;
            return p;
        }

        private void OnDestroy()
        {
            if (owner != null) owner.PhantomCount--;
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            life -= dt;
            if (life <= 0f) { Destroy(gameObject); return; }
            Vector2 pos = transform.position;
            velocity.y -= gravity * dt;
            Vector2 next = pos + velocity * dt;
            if (owner.CastSegment(pos, next, true, hit, out RaycastHit2D h, out Enemy enemy))
            {
                if (enemy != null)
                {
                    hit.Add(enemy);
                    HitResolver.ResolvePhantom(owner, this, enemy, h.point, velocity.normalized);
                    if (pierce > 0) { pierce--; transform.position = h.point + velocity.normalized * 0.05f; return; }
                }
                Fx.Burst(h.point, form.tint, 3, 2f, 0.08f, 0.25f);
                Destroy(gameObject);
                return;
            }
            traveled += (next - pos).magnitude;
            transform.position = next;
            if (velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg);
            if (range > 0f && traveled >= range) Destroy(gameObject);
        }
    }

    /// <summary>순서가 있는 화살통. 각 화살은 편성된 고정 슬롯(Slots)에 위치하며, 회수 시 자기 슬롯으로 복귀한다.</summary>
    public class ArrowQuiver
    {
        private readonly List<ArrowBody> slots = new List<ArrowBody>();
        private readonly List<ArrowBody> order = new List<ArrowBody>();
        private readonly Dictionary<ArrowBody, int> homeSlot = new Dictionary<ArrowBody, int>();
        private readonly System.Random rng;
        private int cursor;

        public ArrowQuiver(int seed) { rng = new System.Random(seed); }

        public int Count => order.Count;
        public int SlotCount => slots.Count;
        public int Cursor => slots.Count == 0 ? 0 : ((cursor % slots.Count) + slots.Count) % slots.Count;
        public IReadOnlyList<ArrowBody> Order => order;
        public IReadOnlyList<ArrowBody> Slots => slots;
        public bool Contains(ArrowBody a) => order.Contains(a);

        private void RebuildOrder()
        {
            order.Clear();
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] != null) order.Add(slots[i]);
        }

        private int FindNextNonNullSlot(int startIdx, int stepOffset = 0)
        {
            if (slots.Count == 0) return 0;
            for (int k = stepOffset; k < slots.Count + stepOffset; k++)
            {
                int idx = ((startIdx + k) % slots.Count + slots.Count) % slots.Count;
                if (slots[idx] != null) return idx;
            }
            return 0;
        }

        public ArrowBody Peek(int i = 0)
        {
            if (order.Count == 0 || i < 0 || i >= order.Count) return null;
            int idx = Cursor;
            if (slots[idx] == null) idx = FindNextNonNullSlot(idx);
            int seen = 0;
            for (int k = 0; k < slots.Count; k++)
            {
                int p = (idx + k) % slots.Count;
                if (slots[p] == null) continue;
                if (seen == i) return slots[p];
                seen++;
            }
            return null;
        }

        public void InitialAdd(ArrowBody a)
        {
            if (a == null || homeSlot.ContainsKey(a)) return;
            int idx = slots.Count;
            slots.Add(a);
            homeSlot[a] = idx;
            RebuildOrder();
        }

        public ArrowBody TakeNext()
        {
            if (order.Count == 0) return null;
            int idx = Cursor;
            if (slots[idx] == null) idx = FindNextNonNullSlot(idx);
            var a = slots[idx];
            slots[idx] = null;
            RebuildOrder();
            cursor = order.Count > 0 ? FindNextNonNullSlot(idx, 1) : 0;
            return a;
        }

        /// <summary>화살 순서는 그대로 두고 발사할 칸(커서)만 다음 장전된 슬롯으로 민다.</summary>
        public bool AdvanceCursor()
        {
            if (order.Count <= 1) return false;
            cursor = FindNextNonNullSlot(Cursor, 1);
            return true;
        }

        /// <summary>편성 UI에서 재정렬된 카드 순서대로 슬롯과 복귀 위치(homeSlot)를 동기화한다.</summary>
        public void SyncCardOrder(IReadOnlyList<ArrowCard> orderedCards)
        {
            if (orderedCards == null || orderedCards.Count == 0) return;
            var curArrow = slots.Count > 0 ? slots[Cursor] : null;

            // uid -> ArrowBody 매핑 (장전된 슬롯 + 필드 화살 모두)
            var byUid = new Dictionary<int, ArrowBody>();
            foreach (var kv in homeSlot)
                if (kv.Key != null && kv.Key.Card != null) byUid[kv.Key.Card.uid] = kv.Key;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] != null && slots[i].Card != null) byUid[slots[i].Card.uid] = slots[i];

            var newSlots = new List<ArrowBody>(orderedCards.Count);
            var used = new HashSet<ArrowBody>();
            for (int i = 0; i < orderedCards.Count; i++)
            {
                var card = orderedCards[i];
                if (card == null) continue;
                if (byUid.TryGetValue(card.uid, out var body) && used.Add(body))
                {
                    bool isLoaded = slots.Contains(body);
                    int idx = newSlots.Count;
                    newSlots.Add(isLoaded ? body : null);
                    homeSlot[body] = idx;
                }
            }

            // 혹시 목록에 빠진 화살이 있으면 뒤에 보존
            for (int i = 0; i < slots.Count; i++)
            {
                var b = slots[i];
                if (b != null && used.Add(b))
                {
                    homeSlot[b] = newSlots.Count;
                    newSlots.Add(b);
                }
            }

            slots.Clear();
            slots.AddRange(newSlots);
            RebuildOrder();
            if (curArrow != null)
            {
                int newCur = slots.IndexOf(curArrow);
                if (newCur >= 0) cursor = newCur;
            }
            if (order.Count > 0 && (Cursor >= slots.Count || slots[Cursor] == null))
                cursor = FindNextNonNullSlot(0);
        }

        /// <summary>편성 UI에서 드래그 드롭으로 슬롯 위치를 변경할 때 사용한다.</summary>
        public bool MoveSlot(int fromIdx, int toIdx)
        {
            if (fromIdx < 0 || fromIdx >= slots.Count || toIdx < 0 || toIdx >= slots.Count || fromIdx == toIdx)
                return false;
            var curArrow = slots[Cursor];
            var moving = slots[fromIdx];
            slots.RemoveAt(fromIdx);
            slots.Insert(toIdx, moving);
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null) homeSlot[slots[i]] = i;
            }
            // 필드 나가 있는 화살들의 homeSlot 도 이동에 맞춰 보정
            var keys = new List<ArrowBody>(homeSlot.Keys);
            foreach (var k in keys)
            {
                if (slots.Contains(k)) continue;
                int hs = homeSlot[k];
                if (hs == fromIdx) homeSlot[k] = toIdx;
                else if (fromIdx < toIdx && hs > fromIdx && hs <= toIdx) homeSlot[k] = hs - 1;
                else if (fromIdx > toIdx && hs >= toIdx && hs < fromIdx) homeSlot[k] = hs + 1;
            }
            RebuildOrder();
            if (curArrow != null)
            {
                int newCur = slots.IndexOf(curArrow);
                if (newCur >= 0) cursor = newCur;
            }
            return true;
        }

        public bool SendFrontToBack() => AdvanceCursor();

        public bool Remove(ArrowBody a)
        {
            if (a == null) return false;
            int idx = slots.IndexOf(a);
            if (idx < 0) return false;
            slots[idx] = null;
            RebuildOrder();
            if (order.Count == 0) cursor = 0;
            else if (idx == Cursor) cursor = FindNextNonNullSlot(idx, 1);
            return true;
        }

        /// <summary>획득·회수된 화살을 원래 편성된 슬롯 위치로 복귀시킨다.</summary>
        public List<ArrowBody> AddRecoveredBatch(List<ArrowBody> batch)
        {
            bool wasEmpty = order.Count == 0;
            var added = new List<ArrowBody>(batch.Count);
            foreach (var b in batch)
            {
                if (b == null || order.Contains(b) || added.Contains(b)) continue;
                added.Add(b);
                if (homeSlot.TryGetValue(b, out int hs) && hs >= 0 && hs < slots.Count && slots[hs] == null)
                {
                    slots[hs] = b;
                }
                else
                {
                    int emptyIdx = slots.IndexOf(null);
                    if (emptyIdx >= 0)
                    {
                        slots[emptyIdx] = b;
                        if (!homeSlot.ContainsKey(b)) homeSlot[b] = emptyIdx;
                    }
                    else
                    {
                        int newIdx = slots.Count;
                        slots.Add(b);
                        if (!homeSlot.ContainsKey(b)) homeSlot[b] = newIdx;
                    }
                }
            }
            RebuildOrder();
            if (order.Count > 0 && (wasEmpty || slots[Cursor] == null))
                cursor = FindNextNonNullSlot(0);
            return added;
        }

        public bool HasDuplicates()
        {
            var set = new HashSet<ArrowBody>();
            foreach (var a in order) if (!set.Add(a)) return true;
            return false;
        }
    }
}
