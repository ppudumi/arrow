using System.Collections.Generic;
using UnityEngine;

namespace Laurel
{
    /// <summary>
    /// 회수 궁술 공통. 모든 회수 유형은 바닥(지형)에 떨어진 화살 근처에 가면 자동으로 줍는다.
    /// 화살통에 넣는 일은 반드시 PlayerCombat.TryRecover 를 거친다(중복 회수 방지).
    /// </summary>
    public abstract class RetrievalBehaviour
    {
        protected readonly PlayerCombat combat;
        protected ArcheryTuning Cfg => combat.Tuning;
        protected readonly List<ArrowBody> scratch = new List<ArrowBody>();

        protected RetrievalBehaviour(PlayerCombat c) { combat = c; }
        public abstract RetrievalStyle Style { get; }
        public virtual bool ArrowsStickToEnemies => true;
        public virtual float CooldownRemaining => 0f;
        /// <summary>기본 대시공격(화살 강화 발사) 사용 여부. 데메테르 등 전용 대시공격을 쓰는 보조무기는 false.</summary>
        public virtual bool UsesArrowDashAttack => true;

        /// <summary>대시 중 공격 입력 처리. 데메테르를 제외한 보조 회수 방식은 기존 화살 대시공격을 수행한다.</summary>
        public virtual void HandleDashAttack(ref CombatInput input, bool isDashing, bool inputEnabled)
        {
            if (isDashing && inputEnabled && combat.Quiver != null && combat.Quiver.Count > 0 && input.fireDown)
                input.fireUp = true;
        }

        public virtual void Tick(CombatInput input, float dt) { AutoPickup(); }

        /// <summary>라운드가 끝나거나 회수 방식이 바뀌어 이 객체를 버릴 때 (이펙트 등 정리)</summary>
        public virtual void Dispose() { }

        protected void AutoPickup()
        {
            if (combat.Quiver != null && combat.Quiver.Count >= combat.MaxQuiverCapacity) return;
            Vector2 p = combat.PlayerCenter;
            float r = Cfg.autoPickupRadius;
            foreach (var a in combat.Bodies)
            {
                if (a.State != ArrowState.Grounded) continue;
                if (Vector2.Distance(a.transform.position, p) <= r) combat.TryRecover(a, "줍기");
            }
        }

        protected int PullAllFieldArrows(float speed, float exponent, string source, bool useSlerp = false)
        {
            int started = 0;
            Vector2 target = combat.PlayerCenter + Vector2.up * 0.2f;
            foreach (var a in combat.Bodies)
            {
                if (!a.IsOnField) continue;
                float dist = Vector2.Distance(a.transform.position, target);
                float dur = Mathf.Max(0.05f, dist / Mathf.Max(1f, speed));
                if (a.BeginReturn(combat.PlayerCenter, dur, exponent, source, useSlerp)) started++;
            }
            return started;
        }

        public abstract string StatusText();

        protected int CountReturning(string source)
        {
            int n = 0;
            foreach (var a in combat.Bodies) if (a.State == ArrowState.Returning && a.ReturnSource == source) n++;
            return n;
        }

        public static RetrievalBehaviour Create(RetrievalStyle s, PlayerCombat c)
        {
            switch (s)
            {
                case RetrievalStyle.Orpheus: return new OrpheusCall(c);
                case RetrievalStyle.Ares: return new AresPull(c);
                case RetrievalStyle.Demeter: return new DemeterHarvest(c);
                case RetrievalStyle.Hades: return new HadesSummon(c);
                case RetrievalStyle.Zeus: return new ZeusStorm(c);
                default: return new BasicPickup(c);
            }
        }
    }

    /// <summary>기본 — 줍기: 화살이 적에게 박히지 않고 바닥에 떨어진다. 가까이 가면 자동으로 줍는다.</summary>
    public class BasicPickup : RetrievalBehaviour
    {
        public BasicPickup(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Basic;
        public override bool ArrowsStickToEnemies => false;
        public override string StatusText() => "바닥의 화살 가까이 가서 줍기";
    }

    /// <summary>오르페우스 — 부르기: R을 누르고 있는 동안 필드의 모든 화살이 고정된 빠른 속도로 Slerp 호를 그리며 돌아온다.</summary>
    public class OrpheusCall : RetrievalBehaviour
    {
        public const string Source = "부르기";
        public const float FixedReturnSpeed = 28f;
        public bool Holding { get; private set; }
        public OrpheusCall(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Orpheus;

        public override void Tick(CombatInput input, float dt)
        {
            base.Tick(input, dt);
            if (lyre == null) lyre = OrpheusLyreFx.Create(LyreAnchor);

            Holding = input.recallDown || input.recallHeld;
            if (input.recallDown)
            {
                int started = 0;
                foreach (var a in combat.Bodies)
                {
                    if (!a.IsOnField) continue;
                    float dist = Vector2.Distance(a.transform.position, combat.PlayerCenter + Vector2.up * 0.2f);
                    float dur = Mathf.Max(0.05f, dist / FixedReturnSpeed);
                    if (a.BeginReturn(combat.PlayerCenter, dur, 1f, Source, useSlerp: true)) started++;
                }
                if (started > 0)
                {
                    combat.Log($"부르기: {started}발 귀환 시작");
                    Sfx.Play("recall", 0.5f);
                    Vector2 emitPos = lyre != null ? (Vector2)lyre.transform.position : combat.PlayerCenter;
                    lyre?.TriggerPulse();
                    Fx.WaveRing(emitPos, 1f, 0.45f);
                    Fx.WaveRing(emitPos, 0.65f, 0.35f);
                    Fx.Burst(emitPos, new Color(1f, 0.88f, 0.45f), 8, 4.5f, 0.12f, 0.32f, 0f);
                }
            }

            // 부르기 이펙트: 부르기로 돌아오는 화살이 있는 동안 현악기 위치에 표시
            if (CountReturning(Source) > 0)
            {
                if (fx == null) fx = RecallFx.Create(() => lyre != null ? (Vector2)lyre.transform.position : combat.PlayerCenter);
                if (fx != null) fx.Pulse();
            }
            else if (fx != null) fx.Hide();
        }

        private Vector2 LyreAnchor()
        {
            float facing = combat.Aim != null && !combat.Aim.IsFacingRight ? -1f : 1f;
            return combat.PlayerCenter + new Vector2(-facing * 0.72f, 1.05f);
        }

        private RecallFx fx;
        private OrpheusLyreFx lyre;
        /// <summary>검증용: 지금 이펙트가 보이는지</summary>
        public bool FxVisible => fx != null && fx.Visible;

        public override void Dispose()
        {
            if (fx != null) Object.Destroy(fx.gameObject);
            fx = null;
            if (lyre != null) Object.Destroy(lyre.gameObject);
            lyre = null;
        }

        public override string StatusText() => $"R 누르기: 부르기 (귀환 중 {CountReturning(Source)}발)";
    }

    /// <summary>아레스 — 뽑기: 우클릭 시 마우스와 가장 가까운 멈춰있는(박힌/떨어진) 화살로 즉시 돌진해 주변 화살을 모두 회수한다.</summary>
    public class AresPull : RetrievalBehaviour
    {
        private const float DashDuration = 0.045f;
        private const float ColliderClearance = 0.06f;
        private const float AreaPullRadius = 4.2f;
        private static readonly Color AresGhostColor = new Color(1f, 0.16f, 0.14f, 0.82f);
        private static readonly Color TargetLineColor = new Color(0.95f, 0.22f, 0.20f, 0.30f);

        private bool dashing;
        private ArrowBody targetArrow;
        private Vector2 dashStartPos;
        private Vector2 dashTargetPos;
        private Vector2 dashStopPos;
        private float dashTimer;
        private LineRenderer targetLine;
        private Collider2D playerCollider;
        private bool savedColliderEnabled = true;
        private readonly Collider2D[] overlapHits = new Collider2D[8];

        public int PulledTotal { get; private set; }
        public int RetriggerTotal { get; private set; }
        public AresPull(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Ares;

        public override void Dispose()
        {
            EndDash();
            if (targetLine != null)
            {
                Object.Destroy(targetLine.gameObject);
                targetLine = null;
            }
        }

        public override void Tick(CombatInput input, float dt)
        {
            base.Tick(input, dt);

            if (dashing)
            {
                UpdateTargetLine(true, dashTargetPos);
                StepDash(dt);
                return;
            }

            ArrowBody best = FindClosestStoppedArrowToMouse(input.aimWorld);
            UpdateTargetLine(best != null, best != null ? (Vector2)best.transform.position : Vector2.zero);

            if (input.recallDown && best != null)
            {
                StartDashToArrow(best);
            }
        }

        private void UpdateTargetLine(bool show, Vector2 targetPos)
        {
            if (!show)
            {
                if (targetLine != null && targetLine.enabled) targetLine.enabled = false;
                return;
            }
            if (targetLine == null)
            {
                var go = new GameObject("AresTargetLine");
                targetLine = go.AddComponent<LineRenderer>();
                targetLine.useWorldSpace = true;
                targetLine.positionCount = 2;
                targetLine.sharedMaterial = Fx.GetSharedLineMat();
                targetLine.sortingOrder = 18;
                targetLine.startWidth = 0.045f;
                targetLine.endWidth = 0.045f;
                targetLine.startColor = TargetLineColor;
                targetLine.endColor = TargetLineColor;
            }
            targetLine.enabled = true;
            targetLine.SetPosition(0, (Vector3)combat.PlayerCenter);
            targetLine.SetPosition(1, (Vector3)targetPos);
        }

        private ArrowBody FindClosestStoppedArrowToMouse(Vector2 mouseWorld)
        {
            ArrowBody best = null;
            float bestDist = float.MaxValue;
            foreach (var a in combat.Bodies)
            {
                if (a == null) continue;
                if (a.State != ArrowState.Stuck && a.State != ArrowState.Grounded) continue;
                float d = Vector2.Distance(a.transform.position, mouseWorld);
                if (d < bestDist) { bestDist = d; best = a; }
            }
            return best;
        }

        private Vector2 ComputeSafeStopPos(Vector2 startPos, Vector2 goalPos)
        {
            var rb = combat.Avatar != null ? combat.Avatar.Body : null;
            var col = combat.Avatar != null ? combat.Avatar.GetComponent<Collider2D>() : null;
            if (rb == null || col == null) return goalPos;

            Vector2 size = col.bounds.size * 0.9f;
            Vector2 delta = goalPos - startPos;
            Vector2 backDir = delta.sqrMagnitude > 0.0001f ? -delta.normalized : Vector2.up;

            // 경로상의 발판/구조물은 모두 통과하고, 도착 지점(goalPos) 자체가 고체 벽/바닥 내부일 때만 최소한으로 밀어낸다.
            for (int step = 0; step <= 8; step++)
            {
                Vector2 probe = goalPos + backDir * (step * 0.18f);
                if (!OverlapsSolid(probe, size, rb)) return probe;
                if (step > 0)
                {
                    Vector2 probeUp = goalPos + Vector2.up * (step * 0.18f);
                    if (!OverlapsSolid(probeUp, size, rb)) return probeUp;
                }
            }
            return goalPos;
        }

        private bool OverlapsSolid(Vector2 center, Vector2 size, Rigidbody2D rb)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            int n = Physics2D.OverlapBox(center, size, 0f, filter, overlapHits);
            for (int i = 0; i < n; i++)
            {
                var c = overlapHits[i];
                if (c == null || c.isTrigger) continue;
                if (c.attachedRigidbody == rb || c.transform.IsChildOf(rb.transform)) continue;
                return true;
            }
            return false;
        }

        private void StartDashToArrow(ArrowBody arrow)
        {
            targetArrow = arrow;
            dashStartPos = combat.PlayerCenter;
            dashTargetPos = arrow.transform.position;
            dashStopPos = ComputeSafeStopPos(dashStartPos, dashTargetPos);
            dashTimer = 0f;
            dashing = true;

            playerCollider = combat.Avatar != null ? combat.Avatar.GetComponent<Collider2D>() : null;
            if (playerCollider != null)
            {
                savedColliderEnabled = playerCollider.enabled;
                playerCollider.enabled = false;
            }

            var ctrl = combat.Avatar != null ? combat.Avatar.Controller : null;
            if (ctrl != null)
            {
                ctrl.SetExternalDash(true);
                SpawnAfterimagesAlongPath(ctrl, dashStartPos, dashStopPos);
            }
            Sfx.Play("aresDash", 0.7f, 1.05f);
        }

        private void SpawnAfterimagesAlongPath(Procedural2D.ProceduralCharacterController ctrl, Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float dist = delta.magnitude;
            int count = Mathf.Clamp(Mathf.CeilToInt(dist / 0.9f), 2, 8);

            Quaternion? rot = null;
            float? facingSign = null;
            if (dist > 0.05f)
            {
                Vector2 dir = delta / dist;
                float sign = dir.x >= 0f ? 1f : -1f;
                float angle = Mathf.Atan2(dir.y, Mathf.Abs(dir.x)) * Mathf.Rad2Deg * sign;
                rot = Quaternion.Euler(0f, 0f, angle);
                if (Mathf.Abs(dir.x) > 0.05f) facingSign = sign;
            }

            var tr = ctrl.transform;
            Vector3 origPos = tr.position;
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count;
                Vector2 p = Vector2.Lerp(from, to, u);
                tr.position = new Vector3(p.x, p.y, origPos.z);
                ctrl.SpawnGhostTrail(AresGhostColor, rot, facingSign);
            }
            tr.position = origPos;
        }

        private void StepDash(float dt)
        {
            dashTimer += dt;
            float u = Mathf.Clamp01(dashTimer / DashDuration);
            Vector2 p = Vector2.Lerp(dashStartPos, dashStopPos, u);

            var rb = combat.Avatar != null ? combat.Avatar.Body : null;
            if (rb != null)
            {
                rb.position = p;
                rb.linearVelocity = Vector2.zero;
            }
            if (combat.Avatar != null)
            {
                var tr = combat.Avatar.transform;
                tr.position = new Vector3(p.x, p.y, tr.position.z);
            }

            if (u >= 1f)
            {
                Vector2 pullCenter = dashTargetPos;
                EndDash();
                PullNearbyArrowsAt(pullCenter);
            }
        }

        private void EndDash()
        {
            if (!dashing) return;
            dashing = false;
            if (playerCollider != null)
            {
                playerCollider.enabled = savedColliderEnabled;
                playerCollider = null;
            }
            var ctrl = combat.Avatar != null ? combat.Avatar.Controller : null;
            if (ctrl != null) ctrl.SetExternalDash(false);
            var rb = combat.Avatar != null ? combat.Avatar.Body : null;
            if (rb != null) rb.linearVelocity *= 0.25f;
        }

        private void PullNearbyArrowsAt(Vector2 center)
        {
            scratch.Clear();
            foreach (var a in combat.Bodies)
            {
                if (a == null || !a.IsOnField) continue;
                if (a == targetArrow || Vector2.Distance(a.transform.position, center) <= AreaPullRadius)
                    scratch.Add(a);
            }

            bool pulledFromEnemy = false;
            if (scratch.Count > 0)
            {
                var pulling = new List<ArrowBody>(scratch);
                foreach (var a in pulling)
                {
                    if (a.State == ArrowState.Stuck && a.StuckEnemy != null && a.StuckEnemy.IsAlive)
                    {
                        pulledFromEnemy = true;
                        HitResolver.Resolve(combat, a, a.StuckEnemy, null, a.transform.position, HitSource.Pull);
                        RetriggerTotal++;
                    }
                }
                foreach (var a in pulling)
                {
                    if (combat.ShouldConsumeNow(a)) { combat.ConsumeNow(a); continue; }
                    if (combat.TryRecover(a, "아레스 뽑기")) PulledTotal++;
                }
                combat.Log($"아레스 뽑기: {pulling.Count}발 회수");
            }

            if (pulledFromEnemy)
            {
                Fx.AresPullSlashAndFlash(center);
                Sfx.Play("aresSlash", 0.85f, 1f);
            }
            else
            {
                Fx.Burst(center, new Color(1f, 0.35f, 0.28f, 0.85f), 6, 4.5f, 0.16f, 0.24f, 6f);
                Fx.WaveRing(center, 0.65f, 0.14f, new Color(1f, 0.35f, 0.25f, 0.55f));
                Sfx.Play("pick", 0.65f, 1.05f);
            }
            targetArrow = null;
        }

        public override string StatusText() => $"[우클릭] 멈춘 화살로 돌진해 주변 회수 (회수 {PulledTotal}, 재적중 {RetriggerTotal})";
    }

    /// <summary>데메테르 — 수확: R 클릭 시 마우스 방향 부채꼴에 낫, R 0.5초 차징 시 3초간 날아가는 낫 투척(쿨타임 3초).</summary>
    public class DemeterHarvest : RetrievalBehaviour
    {
        public const float ChargeDuration = 0.5f;
        public const float ThrowCooldownDuration = 3f;
        public const float ProjectileLifetime = 3f;

        private float cooldown;
        private float throwCooldown;
        private bool charging;
        private float chargeElapsed;
        private bool dashAttackUsed;

        public int Swings { get; private set; }
        public bool IsCharging => charging && throwCooldown <= 0f;
        public float ChargeProgress => IsCharging ? Mathf.Clamp01(chargeElapsed / ChargeDuration) : 0f;
        public float ThrowCooldownRemaining => throwCooldown;

        public DemeterHarvest(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Demeter;
        public override float CooldownRemaining => cooldown;
        public override bool UsesArrowDashAttack => false;
        public float SwingInterval => Cfg.apolloBaseInterval * Cfg.demeterIntervalFactor / combat.AttackSpeedMultiplier;
        public float SlashRadius => Cfg.demeterRadius * 1.35f;
        public float DashWhirlwindRadius => SlashRadius * 1.45f;

        public override void HandleDashAttack(ref CombatInput input, bool isDashing, bool inputEnabled)
        {
            if (!isDashing)
            {
                dashAttackUsed = false;
                return;
            }
            bool trigger = inputEnabled && !dashAttackUsed && input.fireDown;
            // 데메테르 대시 중에는 일반 화살 발사 대신 원형 낫 대시공격 수행
            input.fireDown = false;
            input.fireHeld = false;
            input.fireUp = false;
            if (trigger)
            {
                dashAttackUsed = true;
                PerformDashWhirlwind(input.aimWorld);
            }
        }

        public bool InSector(Vector2 origin, Vector2 dir, Vector2 point)
        {
            Vector2 d = point - origin;
            float dist = d.magnitude;
            if (dist > SlashRadius) return false;
            if (dist < 0.35f) return true;
            return Vector2.Angle(dir, d) <= Cfg.demeterAngle * 0.5f;
        }

        public override void Tick(CombatInput input, float dt)
        {
            base.Tick(input, dt);
            if (cooldown > 0f) cooldown = Mathf.Max(0f, cooldown - dt);
            if (throwCooldown > 0f) throwCooldown = Mathf.Max(0f, throwCooldown - dt);

            if (!charging && input.recallDown)
            {
                charging = true;
                chargeElapsed = 0f;
            }

            if (!charging) return;

            if (input.recallHeld && !input.recallUp)
            {
                if (throwCooldown <= 0f)
                {
                    chargeElapsed += dt;
                    if (chargeElapsed >= ChargeDuration)
                    {
                        charging = false;
                        chargeElapsed = 0f;
                        ThrowScythe(input.aimWorld);
                    }
                }
                return;
            }

            charging = false;
            chargeElapsed = 0f;
            if (cooldown <= 0f) SwingScythe(input.aimWorld);
        }

        private void SwingScythe(Vector2 aimWorld)
        {
            Vector2 origin = combat.PlayerCenter;
            Vector2 dir = combat.AimDirectionFrom(origin, aimWorld);
            cooldown = SwingInterval;
            Swings++;
            combat.PlayFireFeedback(dir);
            Sfx.Play("aresSlash", 0.85f, 1f);
            var fxGo = new GameObject("DemeterHarvestSlashFx");
            fxGo.AddComponent<DemeterWhirlwindSlashFx>().InitHarvestSlash(combat, SlashRadius * 2.0f, dir);
            Fx.Burst(origin + dir * (SlashRadius * 0.55f), new Color(0.35f, 1f, 0.5f), 10, 6.5f, 0.14f, 0.28f, 2f);
            float damage = combat.Attack * Cfg.demeterDamageMultiplier;
            if (combat.Room != null)
            {
                foreach (var e in new List<Enemy>(combat.Room.Enemies))
                {
                    if (e == null || !e.IsAlive) continue;
                    if (InSector(origin, dir, e.ClosestPoint(origin)) || InSector(origin, dir, e.Center)) e.TakeDamage(damage, "수확", new Color(1f, 0.9f, 0.4f), false, e.ClosestPoint(origin), true);
                }
            }
            scratch.Clear();
            foreach (var a in combat.Bodies) if (a.IsOnField && InSector(origin, dir, a.transform.position)) scratch.Add(a);
            int rec = 0;
            foreach (var a in scratch) if (combat.TryRecover(a, "수확")) rec++;
            int pulled = PullAllFieldArrows(26f, 1.5f, "수확");
            combat.Log($"수확: 피해 {damage:0.#}, 화살 {rec}발 회수 (추가 귀환 {pulled}발)");
        }

        private void ThrowScythe(Vector2 aimWorld)
        {
            Vector2 origin = combat.PlayerCenter;
            Vector2 dir = combat.AimDirectionFrom(origin, aimWorld);
            throwCooldown = ThrowCooldownDuration;
            Swings++;
            combat.PlayFireFeedback(dir);
            Sfx.Play("aresSlash", 0.85f, 0.9f);
            Fx.Burst(origin + dir * 0.6f, new Color(0.45f, 1f, 0.6f), 10, 6f, 0.16f, 0.3f);

            var go = new GameObject("DemeterThrownScythe");
            go.transform.position = new Vector3(origin.x, origin.y, -0.15f);
            var proj = go.AddComponent<DemeterScytheProjectile>();
            proj.Init(combat, dir, ProjectileLifetime, combat.Attack * Cfg.demeterDamageMultiplier);
            combat.Log("수확 투척: 날아가는 낫 발사 (쿨타임 3초)");
        }

        private void PerformDashWhirlwind(Vector2 aimWorld)
        {
            Vector2 origin = combat.PlayerCenter;
            Vector2 aimDir = combat.AimDirectionFrom(origin, aimWorld);
            float radius = DashWhirlwindRadius;
            float damage = combat.Attack * Cfg.demeterDamageMultiplier * 1.6f;
            Swings++;

            Sfx.Play("aresSlash", 0.85f, 1.15f);
            CameraRig.Shake(0.14f);
            Fx.Burst(origin, new Color(0.35f, 1f, 0.55f), 14, 7.5f, 0.14f, 0.28f, 2f);

            var fxGo = new GameObject("DemeterDashWhirlwindFx");
            fxGo.AddComponent<DemeterWhirlwindSlashFx>().Init(combat, radius * 2.0f, aimDir);

            bool hitstopTriggered = false;
            bool inArcheryTest = GameRoot.I != null && GameRoot.I.InArcheryTest;
            var hitTargets = new List<Enemy>();
            if (combat.Room != null)
            {
                foreach (var e in new List<Enemy>(combat.Room.Enemies))
                {
                    if (e == null || !e.IsAlive) continue;
                    if (e.DistanceFrom(origin) <= radius)
                    {
                        bool wasAlive = e.IsAlive;
                        e.TakeDamage(damage, "수확 회전 베기", new Color(0.45f, 1f, 0.65f), false, e.ClosestPoint(origin), true);
                        if ((wasAlive && !e.IsAlive) || inArcheryTest) hitstopTriggered = true;
                        Vector2 push = ((Vector2)e.Center - origin);
                        if (push.sqrMagnitude > 0.001f) e.Knockback(push.normalized * 6.5f);
                        if (e.IsAlive) hitTargets.Add(e);
                    }
                }
            }
            if (hitstopTriggered) Fx.Hitstop();

            scratch.Clear();
            foreach (var a in combat.Bodies)
            {
                if (a.IsOnField && Vector2.Distance(a.transform.position, origin) <= radius)
                    scratch.Add(a);
            }
            int rec = 0;
            foreach (var a in scratch) if (combat.TryRecover(a, "수확 대시")) rec++;
            int pulled = PullAllFieldArrows(26f, 1.5f, "수확 대시");
            int stuck = combat.StickAllQuiverArrowsToEnemies(hitTargets, origin);
            combat.Log($"수확 대시 베기: 피해 {damage:0.#}, 화살 {stuck}발 박힘, {rec}발 회수 (추가 귀환 {pulled}발)");
        }

        public override string StatusText()
        {
            if (throwCooldown > 0f) return $"R: 수확 · 투척 대기 {throwCooldown:0.0}초";
            return cooldown > 0f ? $"R: 수확 (대기 {cooldown:0.0}초)" : "R: 수확 / 0.5초 차징: 낫 투척";
        }
    }

    /// <summary>데메테르 대시공격 원형 슬래쉬 이펙트: 플레이어 중심에서 빠르게 자전하며 0.2초마다 다음 이미지로 전환한다.</summary>
    public class DemeterWhirlwindSlashFx : MonoBehaviour
    {
        private const float FrameDuration = 0.10f;
        private const float SpinSpeedDeg = -1440f;

        private static readonly string[] FramePaths =
        {
            "LaurelFx/demeter-circle-slash-0",
            "LaurelFx/demeter-circle-slash-2",
            "LaurelFx/demeter-circle-slash-3"
        };

        private const string HarvestSlashPath = "LaurelFx/demeter-r-slash";
        private static Sprite[] cachedFrames;
        private static Sprite cachedHarvestSlashSprite;
        private static ParticleSystem sharedSparkPs;
        private static Material sharedSparkMat;
        private static Texture2D sharedSparkTex;

        private PlayerCombat combat;
        private Transform spinVisual;
        private SpriteRenderer sr;
        private float elapsed;
        private float sparkEmitTimer;
        private float slashRadius;
        private float tiltRad;
        private Vector2 ellipseScale = new Vector2(1.50f, 0.94f);
        private float totalDuration = FrameDuration * 3f;
        private bool singleHarvestSlash;
        private int curFrame = -1;

        private static void EnsureSparkParticles()
        {
            if (sharedSparkPs != null) return;
            var go = new GameObject("DemeterWhirlwindSparks") { layer = PixelRenderEffect.FxOverlayRenderLayer };
            sharedSparkPs = go.AddComponent<ParticleSystem>();
            var main = sharedSparkPs.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = 0f;
            main.maxParticles = 160;

            var em = sharedSparkPs.emission;
            em.enabled = false;

            var col = sharedSparkPs.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(0.53f, 1f, 0.75f), 0.35f),
                    new GradientColorKey(new Color(0.14f, 0.79f, 0.47f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.85f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var sizeOverLife = sharedSparkPs.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (sharedSparkTex == null)
                {
                    // 양옆이 뾰족한 16x16 막대(스핀들) 픽셀 텍스처 (X축 방향)
                    sharedSparkTex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    var px = new Color32[16 * 16];
                    for (int x = 0; x < 16; x++)
                    {
                        if (x == 0 || x == 15)
                        {
                            px[7 * 16 + x] = new Color32(190, 255, 220, 220);
                        }
                        else if (x <= 2 || x >= 13)
                        {
                            px[7 * 16 + x] = new Color32(255, 255, 255, 255);
                        }
                        else if (x <= 4 || x >= 11)
                        {
                            px[7 * 16 + x] = new Color32(255, 255, 255, 255);
                            px[6 * 16 + x] = new Color32(136, 255, 190, 190);
                            px[8 * 16 + x] = new Color32(136, 255, 190, 190);
                        }
                        else
                        {
                            px[7 * 16 + x] = new Color32(255, 255, 255, 255);
                            px[6 * 16 + x] = new Color32(215, 255, 235, 240);
                            px[8 * 16 + x] = new Color32(215, 255, 235, 240);
                            if (x >= 6 && x <= 9)
                            {
                                px[5 * 16 + x] = new Color32(36, 201, 120, 120);
                                px[9 * 16 + x] = new Color32(36, 201, 120, 120);
                            }
                        }
                    }
                    sharedSparkTex.SetPixels32(px);
                    sharedSparkTex.Apply();
                }
                if (sharedSparkMat == null)
                    sharedSparkMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = sharedSparkTex };
                psr.sharedMaterial = sharedSparkMat;
                psr.sortingOrder = 23;
            }
        }

        private void EmitRingSparks(Vector2 center, int count)
        {
            if (count <= 0) return;
            EnsureSparkParticles();
            if (sharedSparkPs == null) return;

            float cosT = Mathf.Cos(tiltRad);
            float sinT = Mathf.Sin(tiltRad);
            for (int i = 0; i < count; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(slashRadius * 0.55f, slashRadius * 1.02f);
                Vector2 localOff = new Vector2(Mathf.Cos(ang) * ellipseScale.x, Mathf.Sin(ang) * ellipseScale.y);
                Vector2 localTan = new Vector2(Mathf.Sin(ang) * ellipseScale.x, -Mathf.Cos(ang) * ellipseScale.y).normalized; // 자전(시계) 방향 접선
                Vector2 ellipseOffset = new Vector2(localOff.x * cosT - localOff.y * sinT, localOff.x * sinT + localOff.y * cosT);
                Vector2 tangent = new Vector2(localTan.x * cosT - localTan.y * sinT, localTan.x * sinT + localTan.y * cosT);
                Vector2 dir = ellipseOffset.normalized;
                Vector2 vel = tangent * Random.Range(5.5f, 10.5f) + dir * Random.Range(1.4f, 3.6f);
                float rotDeg = -Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg;

                var emit = new ParticleSystem.EmitParams
                {
                    position = center + ellipseOffset * r,
                    velocity = vel,
                    rotation = rotDeg,
                    startSize = Random.Range(0.55f, 0.95f),
                    startLifetime = Random.Range(0.28f, 0.48f),
                    startColor = Color.Lerp(Color.white, new Color(0.45f, 1f, 0.68f), Random.value)
                };
                sharedSparkPs.Emit(emit, 1);
            }
        }

        private static void EnsureFrames()
        {
            if (cachedFrames != null) return;
            cachedFrames = new Sprite[FramePaths.Length];
            for (int i = 0; i < FramePaths.Length; i++)
            {
                var tex = Resources.Load<Texture2D>(FramePaths[i]);
                if (tex == null) continue;
                tex.filterMode = FilterMode.Point;
                cachedFrames[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width, 0, SpriteMeshType.FullRect);
            }
        }

        public void Init(PlayerCombat c, float worldDiameter, Vector2 aimDir)
        {
            Setup(c, worldDiameter, aimDir, new Vector2(1.50f, 0.94f), FrameDuration * FramePaths.Length, false);
        }

        public void InitHarvestSlash(PlayerCombat c, float worldDiameter, Vector2 aimDir)
        {
            Setup(c, worldDiameter, aimDir, new Vector2(2.25f, 0.72f), 0.20f, true);
        }

        private void Setup(PlayerCombat c, float worldDiameter, Vector2 aimDir, Vector2 scale, float duration, bool harvestSlash)
        {
            combat = c;
            slashRadius = Mathf.Max(1f, worldDiameter * 0.5f);
            ellipseScale = scale;
            totalDuration = duration;
            singleHarvestSlash = harvestSlash;
            EnsureFrames();

            // 마우스 방향에 맞춰 타원 기울기 회전 적용
            Vector2 d = aimDir.sqrMagnitude > 0.0001f ? aimDir.normalized : Vector2.right;
            tiltRad = Mathf.Atan2(d.y, d.x);
            transform.rotation = Quaternion.Euler(0f, 0f, tiltRad * Mathf.Rad2Deg);
            transform.localScale = new Vector3(ellipseScale.x, ellipseScale.y, 1f);

            var visGo = new GameObject("SpinVisual") { layer = PixelRenderEffect.FxOverlayRenderLayer };
            visGo.transform.SetParent(transform, false);
            visGo.transform.localScale = Vector3.one * Mathf.Max(2f, worldDiameter);
            if (singleHarvestSlash)
                visGo.transform.localRotation = Quaternion.Euler(0f, 0f, 95f);
            spinVisual = visGo.transform;

            sr = visGo.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 22;
            if (combat != null)
            {
                Vector2 p = combat.PlayerCenter;
                transform.position = new Vector3(p.x, p.y, -0.15f);
                EmitRingSparks(p, 36);
            }
            if (singleHarvestSlash)
            {
                if (cachedHarvestSlashSprite == null)
                {
                    var tex = Resources.Load<Texture2D>(HarvestSlashPath);
                    if (tex != null)
                    {
                        tex.filterMode = FilterMode.Point;
                        cachedHarvestSlashSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width, 0, SpriteMeshType.FullRect);
                    }
                }
                if (sr != null) sr.sprite = cachedHarvestSlashSprite;
            }
            else
            {
                ApplyFrame(0);
            }
        }

        private void ApplyFrame(int idx)
        {
            if (idx == curFrame || cachedFrames == null || idx < 0 || idx >= cachedFrames.Length) return;
            curFrame = idx;
            if (sr != null) sr.sprite = cachedFrames[idx];
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            if (elapsed >= totalDuration)
            {
                Destroy(gameObject);
                return;
            }
            if (!singleHarvestSlash)
            {
                int nextFrame = Mathf.FloorToInt(elapsed / FrameDuration);
                ApplyFrame(nextFrame);
            }

            if (combat != null)
            {
                Vector2 p = combat.PlayerCenter;
                transform.position = new Vector3(p.x, p.y, -0.15f);
                sparkEmitTimer -= dt;
                if (sparkEmitTimer <= 0f)
                {
                    sparkEmitTimer = 0.03f;
                    EmitRingSparks(p, 6);
                }
            }
            if (spinVisual != null)
                spinVisual.Rotate(0f, 0f, SpinSpeedDeg * dt);
        }
    }

    /// <summary>데메테르 0.5초 차징으로 날아가는 낫 투사체 (demeter-scythe 사용, 회전 비행, 중앙이 벽에 닿으면 플레이어에게 복귀)</summary>
    public class DemeterScytheProjectile : MonoBehaviour
    {
        public const string ResourcePath = "LaurelFx/demeter-scythe";
        private const float Speed = 28f;
        private const float SpinSpeed = 1080f;
        private const float HitRadius = 2.775f;
        private const float AfterimageInterval = 0.025f;

        private static Sprite cachedScytheSprite;
        private static readonly List<RaycastHit2D> wallHits = new List<RaycastHit2D>(8);

        private PlayerCombat combat;
        private Vector2 dir;
        private float life;
        private float damage;
        private float angleZ;
        private float afterimageTimer;
        private bool returning;
        private SpriteRenderer sr;
        private readonly HashSet<Enemy> hitEnemies = new HashSet<Enemy>();
        private readonly List<ArrowBody> arrowScratch = new List<ArrowBody>();

        private static Sprite LoadScytheSprite()
        {
            if (cachedScytheSprite != null) return cachedScytheSprite;
            var tex = Resources.Load<Texture2D>(ResourcePath);
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point;
                cachedScytheSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                return cachedScytheSprite;
            }
            return ScytheSlashFx.LoadSprite();
        }

        public void Init(PlayerCombat c, Vector2 direction, float duration, float dmg)
        {
            combat = c;
            dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right;
            life = duration;
            damage = dmg;
            angleZ = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

            gameObject.layer = PixelRenderEffect.FxOverlayRenderLayer;
            var sp = LoadScytheSprite();
            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = 36;
            sr.color = Color.white;
            float spriteWidthUnits = sp != null ? sp.rect.width / sp.pixelsPerUnit : 2.56f;
            float sc = 3.8f / Mathf.Max(0.1f, spriteWidthUnits);
            transform.localScale = new Vector3(sc, sc, 1f);
            transform.rotation = Quaternion.Euler(0f, 0f, angleZ);
        }

        private void SpawnAfterimage()
        {
            if (sr == null || sr.sprite == null) return;
            var ghost = new GameObject("DemeterScytheGhost") { layer = PixelRenderEffect.FxOverlayRenderLayer };
            ghost.transform.position = transform.position + new Vector3(0f, 0f, 0.01f);
            ghost.transform.rotation = transform.rotation;
            ghost.transform.localScale = transform.localScale;
            var gsr = ghost.AddComponent<SpriteRenderer>();
            gsr.sprite = sr.sprite;
            gsr.flipY = sr.flipY;
            gsr.sortingOrder = sr.sortingOrder - 1;
            gsr.color = new Color(0.28f, 0.95f, 0.45f, 0.55f);
            ghost.AddComponent<DemeterScytheAfterimage>().Init(gsr, 0.2f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            life -= dt;
            if (life <= 0f || combat == null || !combat.Active)
            {
                Destroy(gameObject);
                return;
            }

            Vector2 pos = transform.position;
            if (!returning)
            {
                Vector2 nextPos = pos + dir * (Speed * dt);
                var filter = new ContactFilter2D { useTriggers = false };
                filter.SetLayerMask(Layers.TerrainMask);
                wallHits.Clear();
                int hitCount = Physics2D.Linecast(pos, nextPos, filter, wallHits);
                bool hitWall = false;
                Vector2 hitPoint = nextPos;
                float bestDist = float.MaxValue;
                for (int i = 0; i < hitCount; i++)
                {
                    var h = wallHits[i];
                    if (h.collider == null || h.collider.isTrigger || h.collider.usedByEffector) continue;
                    if (h.distance < bestDist) { bestDist = h.distance; hitPoint = h.point; hitWall = true; }
                }
                if (hitWall)
                {
                    pos = hitPoint;
                    returning = true;
                    hitEnemies.Clear();
                    Fx.Burst(pos, new Color(0.35f, 1f, 0.55f), 8, 5f, 0.14f, 0.28f);
                    Sfx.Play("wall", 0.5f, 1.2f);
                }
                else
                {
                    pos = nextPos;
                }
            }
            else
            {
                Vector2 toPlayer = combat.PlayerCenter - pos;
                float dist = toPlayer.magnitude;
                float step = Speed * dt;
                if (dist <= Mathf.Max(0.8f, step))
                {
                    Destroy(gameObject);
                    return;
                }
                pos += (toPlayer / dist) * step;
            }

            transform.position = new Vector3(pos.x, pos.y, -0.15f);
            angleZ += (dir.x >= 0f ? -SpinSpeed : SpinSpeed) * dt;
            transform.rotation = Quaternion.Euler(0f, 0f, angleZ);

            afterimageTimer += dt;
            if (afterimageTimer >= AfterimageInterval)
            {
                afterimageTimer = 0f;
                SpawnAfterimage();
            }

            // 낫에 맞은 화살 회수
            arrowScratch.Clear();
            for (int i = 0; i < combat.Bodies.Count; i++)
            {
                var a = combat.Bodies[i];
                if (a != null && a.IsOnField && Vector2.Distance(a.transform.position, pos) <= HitRadius)
                    arrowScratch.Add(a);
            }
            for (int i = 0; i < arrowScratch.Count; i++)
                combat.TryRecover(arrowScratch[i], "수확");

            // 경로 상의 적 피해
            if (combat.Room != null)
            {
                foreach (var e in new List<Enemy>(combat.Room.Enemies))
                {
                    if (e == null || !e.IsAlive || hitEnemies.Contains(e)) continue;
                    if (e.DistanceFrom(pos) <= HitRadius)
                    {
                        hitEnemies.Add(e);
                        e.TakeDamage(damage, "수확", new Color(1f, 0.9f, 0.4f), false, e.ClosestPoint(pos), true);
                    }
                }
            }

            if (sr != null && life < 0.35f)
            {
                sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(life / 0.35f));
            }
        }
    }

    public class DemeterScytheAfterimage : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float life, maxLife;
        private Color baseCol;

        public void Init(SpriteRenderer r, float duration)
        {
            sr = r;
            maxLife = life = Mathf.Max(0.05f, duration);
            baseCol = r.color;
        }

        private void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f || sr == null) { Destroy(gameObject); return; }
            float t = life / maxLife;
            sr.color = new Color(baseCol.r, baseCol.g, baseCol.b, baseCol.a * t);
        }
    }

    /// <summary>하데스 — 부름: 땅에 떨어졌거나 적에게 박힌 화살이 입력 없이 5초에 걸쳐 돌아온다.</summary>
    public class HadesSummon : RetrievalBehaviour
    {
        public const string Source = "부름";
        public HadesSummon(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Hades;

        public override void Tick(CombatInput input, float dt)
        {
            base.Tick(input, dt);
            foreach (var a in combat.Bodies)
                if (a.IsOnField)
                    a.BeginReturn(combat.PlayerCenter, Cfg.hadesReturnDuration, Cfg.returnEaseExponent, Source);
        }

        public override string StatusText() => $"자동 귀환 중 {CountReturning(Source)}발";
    }

    /// <summary>제우스 — 뇌우: R로 커서 주변 원 안의 화살을 즉시 회수(6초). 화살 사이 적·박힌 적에게 공격력÷2 번개.</summary>
    public class ZeusStorm : RetrievalBehaviour
    {
        private float cooldown;
        private static readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(16);
        public int Casts { get; private set; }
        public ZeusStorm(PlayerCombat c) : base(c) { }
        public override RetrievalStyle Style => RetrievalStyle.Zeus;
        public override float CooldownRemaining => cooldown;

        public override void Tick(CombatInput input, float dt)
        {
            base.Tick(input, dt);
            if (cooldown > 0f) cooldown = Mathf.Max(0f, cooldown - dt);
            if (!input.recallDown || cooldown > 0f) return;
            Vector2 center = input.aimWorld;
            scratch.Clear();
            foreach (var a in combat.Bodies) if (a.IsOnField && Vector2.Distance(a.transform.position, center) <= Cfg.zeusRadius) scratch.Add(a);
            Fx.Circle(center, Cfg.zeusRadius, new Color(0.6f, 0.85f, 1f, 0.6f), 0.05f, 0.3f);
            if (scratch.Count == 0)
            {
                combat.Log("뇌우: 범위 안에 화살 없음 (대기시간 소모 안 함)");
                return;
            }

            var chain = new List<ArrowBody>();
            var remaining = new List<ArrowBody>(scratch);
            Vector2 cur = center;
            while (remaining.Count > 0)
            {
                int best = 0; float bd = float.MaxValue;
                for (int i = 0; i < remaining.Count; i++) { float d = Vector2.Distance(cur, remaining[i].transform.position); if (d < bd) { bd = d; best = i; } }
                chain.Add(remaining[best]);
                cur = remaining[best].transform.position;
                remaining.RemoveAt(best);
            }
            var damaged = new HashSet<Enemy>();
            float damage = combat.Attack * Cfg.zeusDamageFactor;
            for (int i = 0; i + 1 < chain.Count; i++)
            {
                Vector2 a = chain[i].transform.position, b = chain[i + 1].transform.position;
                bool struck = false;
                foreach (var e in EnemiesOnSegment(a, b))
                {
                    struck = true;
                    if (damaged.Add(e))
                    {
                        Vector2 ab = b - a;
                        float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot((Vector2)e.Center - a, ab) / ab.sqrMagnitude) : 0f;
                        e.TakeDamage(damage, "뇌우", new Color(1f, 0.95f, 0.4f), false, e.ClosestPoint(a + ab * t));
                    }
                }
                Fx.Lightning(a, b, struck ? new Color(1f, 0.95f, 0.4f) : new Color(0.5f, 0.75f, 1f, 0.7f), struck ? 0.12f : 0.05f, 0.45f);
            }
            foreach (var arrow in chain)
            {
                if (arrow.State != ArrowState.Stuck || arrow.StuckEnemy == null) continue;
                var e = arrow.StuckEnemy;
                Vector2 p = arrow.transform.position;
                Fx.Lightning(p + new Vector2(Random.Range(-0.6f, 0.6f), 4f), p, new Color(1f, 0.95f, 0.4f), 0.1f, 0.45f);
                if (damaged.Add(e)) e.TakeDamage(damage, "뇌우", new Color(1f, 0.95f, 0.4f), false, p);
            }
            int rec = 0;
            foreach (var a in chain) if (combat.TryRecover(a, "뇌우")) rec++;
            int pulled = PullAllFieldArrows(28f, 1.4f, "뇌우");
            cooldown = Cfg.zeusCooldown;
            Casts++;
            Sfx.Play("zap");
            combat.Log($"뇌우: {rec}발 즉시 회수, {pulled}발 귀환, 번개 적중 {damaged.Count}");
        }

        private List<Enemy> EnemiesOnSegment(Vector2 a, Vector2 b)
        {
            var result = new List<Enemy>();
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return result;
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(Layers.EnemyMask);
            hits.Clear();
            Physics2D.CircleCast(a, Cfg.zeusLineThickness * 0.5f, d / len, filter, hits, len);
            foreach (var h in hits)
            {
                var e = h.collider != null ? h.collider.GetComponentInParent<Enemy>() : null;
                if (e != null && e.IsAlive && !result.Contains(e)) result.Add(e);
            }
            return result;
        }

        public override string StatusText() => cooldown > 0f ? $"R: 뇌우 (대기 {cooldown:0.0}초)" : "R: 뇌우 준비 (커서 주변 화살)";
    }
}
