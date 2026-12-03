using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Procedural2D
{
    /// <summary>
    /// 캐릭터의 2D 이동, 2단 점프, 공중 360도 덤블링, 쉬프트(Shift) 초고속 대시(Flash Dash) 및 네온 잔상(Ghost Trail) 효과를 제어합니다.
    /// 구르지 않고 레이저처럼 초고속으로 전방 돌진합니다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class ProceduralCharacterController : MonoBehaviour
    {
        [Header("Movement Settings")]
        public float moveSpeed = 11.66f;
        [Tooltip("공격(사격/시위 당김) 중 이동속도 배율")]
        [Range(0.05f, 1f)] public float attackMoveSpeedMultiplier = 0.28f;

        [Header("Jump & Double Jump Settings (2단 점프)")]
        [Tooltip("1단 점프력")]
        public float firstJumpForce = 21.0f;
        [Tooltip("2단 점프력")]
        public float secondJumpForce = 17.0f;
        [Tooltip("최대 점프 가능 횟수")]
        public int maxJumps = 2;

        [Header("Jump Game Feel (맛있는 점프 6대 메커니즘)")]
        [Tooltip("코요테 타임: 발판 끝을 벗어난 뒤에도 점프를 허용하는 시간 (초, 권장 0.1~0.12)")]
        public float coyoteTime = 0.11f;
        [Tooltip("점프 버퍼링: 착지 직전 미리 누른 점프 입력을 기억하는 시간 (초, 권장 0.1)")]
        public float jumpBufferTime = 0.1f;
        [Tooltip("기본 중력 가속도 (유닛/초²) — 상승 시 적용")]
        public float baseGravity = 40f;
        [Tooltip("비대칭 중력: 하강 시 기본 중력에 곱할 배수 (권장 1.8~2.2)")]
        [Range(1f, 4f)] public float fallGravityMultiplier = 2.0f;
        [Tooltip("가변 점프 높이(Jump Cut): 상승 중 점프 키를 뗄 때 수직 속도에 곱할 감쇠 계수 (권장 0.35~0.5)")]
        [Range(0.1f, 0.8f)] public float jumpCutMultiplier = 0.45f;
        [Tooltip("정점 체공 보정: |vy|가 이 값 이하일 때 정점 구간으로 판정")]
        public float apexVelocityThreshold = 2.5f;
        [Tooltip("정점 구간 중력 배수 (약 0.5배로 체공감 부여)")]
        [Range(0.1f, 1f)] public float apexGravityMultiplier = 0.5f;
        [Tooltip("정점 구간 좌우 공중 제어 가속도 배수 (정밀 착지용)")]
        [Range(1f, 2.5f)] public float apexAirControlMultiplier = 1.4f;
        [Tooltip("지상 가속도 (유닛/초²)")]
        public float groundAcceleration = 95f;
        [Tooltip("공중 가속도 (유닛/초²)")]
        public float airAcceleration = 65f;
        [Tooltip("최대 낙하 속도 상한 (유닛/초, Terminal Velocity)")]
        public float maxFallSpeed = 24f;

        [Header("Wall Climb (벽타기) — 기본 꺼짐. 테스트 씬의 프리팹 Variant 에서만 켠다")]
        [Tooltip("켜면 벽에 닿은 상태에서 W(또는 ↑)를 누르고 있는 동안 벽을 타고 올라간다")]
        public bool wallClimbEnabled = false;
        [Tooltip("벽을 오르는 속도 (유닛/초)")]
        public float climbSpeed = 6f;
        [Tooltip("벽 꼭대기를 넘었을 때 위로 살짝 올려 주는 속도 (모서리에 걸리지 않고 윗면에 올라서도록). 0 이면 없음")]
        public float climbTopBoost = 5f;
        [Tooltip("벽 꼭대기를 넘었을 때 벽 쪽으로 밀어 주는 가로 속도 (윗면 위로 올라서게)")]
        public float climbTopPush = 4f;
        [Tooltip("벽 감지 거리 (콜라이더 옆면에서 바깥쪽, 유닛)")]
        public float wallCheckDistance = 0.08f;
        [Tooltip("벽으로 인정할 레이어 (트리거·한쪽 통과 발판·자기 자신은 제외)")]
        public LayerMask climbMask = ~0;

        [Header("Wall Cling (벽 매달리기) — 기본 꺼짐. wallClimbEnabled 와 함께 켠다 (튜토리얼 보스맵 Variant 전용)")]
        [Tooltip("켜면 W/↑ 벽타기 대신: 공중에서 벽에 닿으면 붙어서 멈추고, 벽 쪽 방향키로 오르고, 반대 방향키로 떨어지고, 반대 방향키+점프로 벽점프")]
        public bool wallCling = false;
        [Tooltip("벽점프 세로 속도")]
        public float wallJumpForce = 11f;
        [Tooltip("벽점프 가로 속도 (벽 반대쪽)")]
        public float wallJumpPush = 9f;
        [Tooltip("벽점프 직후 이 시간 동안은 벽 반대쪽으로 최소 wallJumpPush 만큼 날아간다 (키를 떼도 벽을 차고 나가 보이게)")]
        public float wallJumpLockTime = 0.15f;
        [Tooltip("반대 방향키로 떨어질 때 벽에서 살짝 떨어지는 가로 속도")]
        public float clingDetachPush = 3f;
        [Tooltip("반대 방향키로 떨어질 때 살짝 떨어지는 시간 (그동안 가로 속도 고정, 이후 일반 이동)")]
        public float clingDetachTime = 0.12f;
        [Tooltip("반대 방향키로 먼저 떨어진 뒤 이 시간 안에 점프를 눌러도 벽점프로 친다 (두 키를 동시에 누르기 어렵지 않게)")]
        public float wallJumpGrace = 0.12f;
        [Tooltip("붙어 있을 때 반대 방향키 없이 점프: 벽을 따라 위로 짧게 뛰었다가 다시 붙는 세로 속도. 0 이면 점프 무시")]
        public float clingHopForce = 8f;
        [Tooltip("벽에서 떨어진 뒤(반대 방향·벽점프) 같은 벽에 다시 붙지 않는 최소 시간 (초). 그 벽과의 접촉이 한 번 끊기거나 착지해야 다시 붙는다")]
        public float regrabDelay = 0.3f;

        [Header("Double Jump 360 Spin (공중 360도 덤블링 회전)")]
        [Tooltip("회전시킬 비주얼 트랜스폼 (콜라이더는 유지하고 비주얼만 덤블링)")]
        public Transform visualTransform;
        [Tooltip("360도 회전 완료 시간 (초)")]
        public float spinDuration = 0.42f;

        [Header("Flash Dash Settings (쉬프트 초고속 대시 & 잔상)")]
        [Tooltip("대시 돌진 속도 (구르지 않고 초고속 순간 돌진!)")]
        public float dashSpeed = 26f;
        [Tooltip("대시 지속 시간 (초)")]
        public float dashDuration = 0.24f;
        [Tooltip("대시 무적 지속 시간 (초, 대시 캔슬과 별개로 유지)")]
        public float dashInvulnDuration = 0.30f;
        [Tooltip("대시 재사용 쿨타임 (초)")]
        public float dashCooldown = 0.45f;
        [Tooltip("대시 돌진 시 공기역학적 전방 기울기 각도 (도 단위)")]
        public float dashLeanAngle = 12f;
        [Tooltip("돌진 잔상 생성 간격 (초 단위, 낮을수록 촘촘함)")]
        public float ghostInterval = 0.024f;
        [Tooltip("돌진 잔상 페이드 유지 시간 (초)")]
        public float ghostDuration = 0.14f;
        [Tooltip("돌진 잔상 색상 틴트 (연노랑)")]
        public Color ghostColor = new Color(1f, 0.96f, 0.58f, 0.68f);

        [Header("Dash Spark Particles (대시 빛 알갱이 파티클)")]
        [Tooltip("대시 시작 시 한 번에 방출할 파티클 수")]
        public int dashSparkStartBurst = 8;
        [Tooltip("대시 중 잔상 간격마다 방출할 파티클 수")]
        public int dashSparkTrailCount = 2;
        [Tooltip("파티클 최소/최대 지속시간 (초)")]
        public float dashSparkLifetimeMin = 0.38f;
        public float dashSparkLifetimeMax = 0.62f;
        [Tooltip("파티클 최소/최대 크기")]
        public float dashSparkSizeMin = 0.10f;
        public float dashSparkSizeMax = 0.19f;
        [Tooltip("대시 방향으로 날아가는 최소/최대 속도")]
        public float dashSparkSpeedMin = 2.4f;
        public float dashSparkSpeedMax = 5.2f;
        [Tooltip("파티클 기본 색상 (흰색~연노랑)")]
        public Color dashSparkColor = new Color(1f, 1f, 0.94f, 1f);
        [Tooltip("파티클 렌더러 Sorting Order")]
        public int dashSparkSortingOrder = 22;

        [Header("Body References")]
        public Transform bodyTransform;
        public Transform headTransform;
        public Transform legsTransform;

        [Header("4-Piece Legs Procedural Animation (4조각 다리 절차적 보행 애니메이션)")]
        [Tooltip("왼쪽 허벅지")]
        public Transform legUpperL;
        [Tooltip("왼쪽 종아리")]
        public Transform legLowerL;
        [Tooltip("오른쪽 허벅지")]
        public Transform legUpperR;
        [Tooltip("오른쪽 종아리")]
        public Transform legLowerR;

        [Tooltip("보행 시 허벅지 최대 스윙 각도 (도)")]
        public float legSwingAngle = 35f;
        [Tooltip("보행 시 무릎 굽힘 각도 (도)")]
        public float kneeBendAngle = 45f;

        [Header("Idle Breathing (대기 중 호흡 모션)")]
        public float breatheSpeed = 2.0f;
        public float breatheAmount = 0.025f;

        [Header("Walking / Hover Motion (이동 시 바운스 모션)")]
        public float walkCycleSpeed = 10f;
        public float walkBounceAmount = 0.035f;

        [Header("Gameplay Gates (게임 진행 상태에 따른 제어)")]
        [Tooltip("false이면 이동·점프·대시 입력을 받지 않습니다 (대화·메뉴 중)")]
        [HideInInspector] public bool inputEnabled = true;
        [Tooltip("false이면 대시(Shift)를 사용할 수 없습니다 (유니크 스킬 미보유)")]
        [HideInInspector] public bool dashUnlocked = true;

        /// <summary>값이 있으면 키보드 대신 이 입력을 사용합니다 (자동 검증용). x=좌우, y>0.5=점프 누름, z>0.5=대시 누름</summary>
        public System.Func<Vector3> InputOverride;
        /// <summary>값이 있으면 키보드 대신 이 값으로 벽타기(W/↑ 누르고 있음) 입력을 받습니다 (자동 검증용)</summary>
        public System.Func<bool> ClimbInputOverride;

        private Rigidbody2D rb;
        private Procedural2DAim aimCtrl;
        private Laurel.PlayerCombat combat;
        private bool isGrounded = true;
        private int remainingJumps = 2;
        private float walkCycleTimer;
        private Vector3 initialBodyLocalPos;

        // 공중 360도 회전 상태 변수
        private bool isSpinning = false;
        private float spinTimer = 0f;
        private float spinDirection = -1f;

        // 초고속 대시 상태 변수
        private bool isDashing = false;
        private float dashTimer = 0f;
        private float dashInvulnRemaining = 0f;
        private float dashDirection = 1f;
        private float nextDashAllowedTime = 0f;
        private float nextGhostSpawnTime = 0f;
        private float frenzyRemaining = 0f;

        /// <summary>닷지 성공 후 파란 불꽃 아우라가 유지되는 '폭주' 상태 여부</summary>
        public bool IsFrenzy => frenzyRemaining > 0f;

        // 벽타기 상태 변수
        private bool isClimbing = false;
        private int climbSide = 0;           // -1 왼쪽 벽, +1 오른쪽 벽
        private float topAssistTimer = 0f;   // 꼭대기를 넘은 직후 벽 쪽으로 올라서게 밀어 주는 시간
        private int topAssistSide = 0;
        private float baseGravityScale = 1f;
        private Collider2D bodyCollider;
        private readonly Collider2D[] wallHits = new Collider2D[8];
        private int regrabBlockedSide = 0;   // 자동 벽타기: 방금 떨어진 벽 쪽 (접촉이 끊기거나 착지하면 풀림)
        private float regrabBlockedUntil = 0f;
        private bool regrabContactLost = false;
        private float moveLockTimer = 0f;    // 벽에서 떨어질 때·벽점프 직후 가로 속도 고정 시간
        private float moveLockVx = 0f;
        private bool moveLockIsMinimum = false;
        private int detachSide = 0;          // 반대 방향키로 방금 떨어진 벽 (벽점프 유예용)
        private float detachTime = -1f;
        private bool hopRising = false;      // 붙은 채 위로 뛴 뒤 올라가는 동안은 다시 붙지 않음

        // 맛있는 점프(Game Feel) 상태 변수 — 입력(Update)과 물리(FixedUpdate) 분리
        private float coyoteTimer = 0f;
        private float jumpBufferTimer = 0f;
        private bool jumpCutQueued = false;
        private float cachedInputX = 0f;
        private bool prevJumpHeld = false;
        private Vector3 baseVisualScale = Vector3.one;
        private Vector2 squashScale = Vector2.one;
        private float jumpStretchTimer = 0f;
        private bool isDiving = false;
        private bool isExternalDash = false;
        private float externalDashStretchTimer = 0f;
        private float diveLandTimer = 0f;
        private float nextDiveGhostTime = 0f;
        private const float diveSpeed = 36f;
        private static readonly Color diveGhostColor = new Color(1f, 0.22f, 0.16f, 0.78f);

        /// <summary>
        /// 현재 공중제비(360도 점프 회전) 중인지 여부
        /// </summary>
        public bool IsSpinning => isSpinning;

        /// <summary>
        /// 현재 초고속 대시 돌진 중인지 여부
        /// </summary>
        public bool IsDashing => isDashing;
        public bool IsDashInvulnerable => dashInvulnRemaining > 0f;

        /// <summary>
        /// 하위 호환용 롤링 프로퍼티 (IsDashing 매핑)
        /// </summary>
        public bool IsRolling => isDashing;

        public bool IsGrounded => isGrounded;
        /// <summary>현재 벽을 타고 있는지 여부</summary>
        public bool IsClimbing => isClimbing;
        public float WalkCycleTimer => walkCycleTimer;
        public bool IsMoving => (Mathf.Abs(rb != null ? rb.linearVelocity.x : 0f) > 0.15f || Mathf.Abs(GetHorizontalInput()) > 0.05f) && isGrounded;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            aimCtrl = GetComponent<Procedural2DAim>();
            if (visualTransform == null) visualTransform = transform.Find("Visual");
            if (visualTransform != null)
            {
                Vector3 ls = visualTransform.localScale;
                baseVisualScale = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), ls.z);
            }
            if (bodyTransform != null) initialBodyLocalPos = bodyTransform.localPosition;
            remainingJumps = maxJumps;
            baseGravityScale = rb.gravityScale;
            rb.gravityScale = 0f; // 비대칭 중력/정점 보정/종단 속도를 FixedUpdate에서 직접 적분
            bodyCollider = GetComponent<Collider2D>();
        }

        private void Update()
        {
            if (frenzyRemaining > 0f) frenzyRemaining = Mathf.Max(0f, frenzyRemaining - Time.deltaTime);
            if (dashInvulnRemaining > 0f) dashInvulnRemaining = Mathf.Max(0f, dashInvulnRemaining - Time.deltaTime);
            UpdateDashOutline();
            float inputX = GetHorizontalInput();
            bool jumpPressed = GetJumpInput();
            bool jumpReleased = GetJumpReleasedInput();
            bool dashPressed = GetDashInput();
            if (InputOverride != null)
            {
                Vector3 o = InputOverride();
                inputX = o.x;
                bool jumpHeldOverride = o.y > 0.5f;
                jumpPressed = jumpHeldOverride && !prevJumpHeld;
                jumpReleased = !jumpHeldOverride && prevJumpHeld;
                prevJumpHeld = jumpHeldOverride;
                dashPressed = o.z > 0.5f;
            }
            if (!inputEnabled)
            {
                inputX = 0f;
                jumpPressed = false;
                jumpReleased = false;
                dashPressed = false;
            }
            if (!dashUnlocked) dashPressed = false;

            cachedInputX = inputX;

            // 0. X키 수직 하강 (공중일 때)
            if (inputEnabled && GetDiveInput() && !isDiving && !IsStandingOnGround())
            {
                StartDive();
            }
            if (isDiving && Time.time >= nextDiveGhostTime)
            {
                nextDiveGhostTime = Time.time + ghostInterval;
                SpawnGhostTrail(diveGhostColor);
            }

            // 1. 쉬프트 초고속 대시 트리거
            if (dashPressed && !isDashing && Time.time >= nextDashAllowedTime)
            {
                StartDash(inputX);
            }

            // 2. 대시 진행 중인 경우 (대시 중 점프 입력 시 대시를 취소하고 점프 허용)
            if (isDashing)
            {
                if (jumpPressed && (IsStandingOnGround() || coyoteTimer > 0f || remainingJumps > 0))
                {
                    if (IsStandingOnGround())
                    {
                        isGrounded = true;
                        coyoteTimer = coyoteTime;
                        remainingJumps = maxJumps;
                    }
                    CancelDash();
                }
                else
                {
                    UpdateDash();
                    return; // 대시 중에는 기본 이동/점프를 덮어씀
                }
            }

            // 2.5 벽타기: 벽에 닿아 있고 W/↑ 를 누르고 있는 동안만 위로 오른다
            if (wallClimbEnabled && UpdateWallClimb(inputX, ref jumpPressed))
            {
                jumpBufferTimer = 0f;
                jumpCutQueued = false;
                UpdateLegsAnimation(0f, false);
                walkCycleTimer = 0f;
                return;
            }

            // 3. 점프 입력 버퍼링 및 가변 점프 컷 큐잉 (Update에서 입력만 캡처, FixedUpdate에서 실행)
            if (jumpPressed)
            {
                jumpBufferTimer = jumpBufferTime;
                jumpCutQueued = false;
            }
            if (jumpReleased)
            {
                jumpCutQueued = true;
            }

            // 4. 공중 점프 360도 덤블링 애니메이션 & 다리 애니메이션
            UpdateSpinAnimation();
            bool isMovingNow = Mathf.Abs(inputX) > 0.05f && isGrounded;
            UpdateLegsAnimation(inputX, isMovingNow);

            if (!isSpinning && !isDashing)
            {
                if (isMovingNow) walkCycleTimer += Time.deltaTime * walkCycleSpeed;
                else walkCycleTimer = 0f;
            }
        }

        private void FixedUpdate()
        {
            if (rb == null || isDashing || isClimbing || isExternalDash) return;

            float dt = Time.fixedDeltaTime;
            Vector2 vel = rb.linearVelocity;

            // 1. 지면 판정 (BoxCast 기반 — 발판 끝 이탈·착지 즉시 감지)
            bool wasGrounded = isGrounded;
            bool groundNow = vel.y <= 0.05f && IsStandingOnGround();
            isGrounded = groundNow;

            if (isDiving)
            {
                if (isGrounded)
                {
                    isDiving = false;
                    diveLandTimer = 0.14f;
                    rb.linearVelocity = Vector2.zero;
                    SpawnDiveImpactFx();
                }
                else
                {
                    rb.linearVelocity = new Vector2(0f, -diveSpeed);
                    return;
                }
            }

            if (isGrounded)
            {
                coyoteTimer = coyoteTime;
                remainingJumps = maxJumps;
                jumpCutQueued = false;
                if (!wasGrounded && isSpinning)
                {
                    isSpinning = false;
                    if (visualTransform != null) visualTransform.localRotation = Quaternion.identity;
                }
            }
            else
            {
                coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
            }

            // 2. 점프 버퍼 타이머 감소 및 실행 (코요테 타임 + 2단 점프 통합)
            if (jumpBufferTimer > 0f)
            {
                jumpBufferTimer -= dt;
                if (coyoteTimer > 0f)
                {
                    vel.y = firstJumpForce;
                    isGrounded = false;
                    coyoteTimer = 0f;
                    jumpBufferTimer = 0f;
                    remainingJumps = maxJumps - 1;
                    jumpStretchTimer = 0.11f;
                }
                else if (remainingJumps > 0)
                {
                    vel.y = secondJumpForce;
                    jumpBufferTimer = 0f;
                    remainingJumps--;
                    jumpStretchTimer = 0.11f;
                    StartDoubleJumpSpin(cachedInputX);
                }
            }

            // 3. 가변 점프 높이 (Jump Cut): 상승 중 버튼을 떼면 수직 속도 즉시 감쇠
            if (jumpCutQueued)
            {
                if (vel.y > 0f) vel.y *= jumpCutMultiplier;
                jumpCutQueued = false;
            }

            // 4. 비대칭 중력 + 정점 체공 보정 + 최대 낙하 속도 제한
            bool isApex = !isGrounded && Mathf.Abs(vel.y) <= apexVelocityThreshold;
            if (!isGrounded)
            {
                float gravMult = isApex
                    ? apexGravityMultiplier
                    : (vel.y < 0f ? fallGravityMultiplier : 1f);
                vel.y -= baseGravity * gravMult * dt;
                if (vel.y < -maxFallSpeed) vel.y = -maxFallSpeed;
            }
            else if (vel.y < 0f)
            {
                vel.y = 0f;
            }

            // 5. 좌우 이동 (공격 중 이동속도 대폭 감소, 정점 부근에서는 공중 제어 가속도 상향)
            if (combat == null) combat = GetComponent<Laurel.PlayerCombat>();
            bool isAttacking = combat != null && combat.Active && combat.inputEnabled
                && (combat.CurrentInput.fireHeld || combat.CurrentInput.fireDown);
            float effectiveMoveSpeed = moveSpeed * (isAttacking ? attackMoveSpeedMultiplier : 1f);
            float targetVx = cachedInputX * effectiveMoveSpeed;
            float accel = isGrounded
                ? groundAcceleration
                : airAcceleration * (isApex ? apexAirControlMultiplier : 1f);
            float vx = Mathf.MoveTowards(vel.x, targetVx, accel * dt);

            if (moveLockTimer > 0f)
            {
                moveLockTimer -= dt;
                float dir = Mathf.Sign(moveLockVx);
                if (moveLockIsMinimum) vx = dir * Mathf.Max(Mathf.Abs(moveLockVx), cachedInputX * dir * moveSpeed);
                else vx = moveLockVx;
                if (isGrounded) moveLockTimer = 0f;
            }
            if (topAssistTimer > 0f)
            {
                topAssistTimer -= dt;
                if (cachedInputX * topAssistSide >= 0f && Mathf.Abs(vx) < climbTopPush) vx = topAssistSide * climbTopPush;
                if (isGrounded) topAssistTimer = 0f;
            }

            rb.linearVelocity = new Vector2(vx, vel.y);
        }

        /// <summary>
        /// 피격 시 넉백 속도를 적용하고 일정 시간 동안 수평 입력 덮어쓰기를 잠급니다.
        /// </summary>
        public void ApplyKnockback(Vector2 knockbackVelocity, float lockDuration = 0.26f)
        {
            if (isClimbing) StopClimb(false);
            if (isDashing) isDashing = false;
            isDiving = false;
            isGrounded = false;
            coyoteTimer = 0f;
            moveLockVx = knockbackVelocity.x;
            moveLockTimer = lockDuration;
            moveLockIsMinimum = false;
            if (rb != null) rb.linearVelocity = knockbackVelocity;
        }

        /// <summary>
        /// 방 이동·부활처럼 플레이어를 순간이동시킬 때 대시·공중제비·속도를 정리합니다.
        /// </summary>
        public void ResetMotionState()
        {
            if (isClimbing) StopClimb(false);
            topAssistTimer = 0f;
            regrabBlockedSide = 0;
            moveLockTimer = 0f;
            detachSide = 0;
            hopRising = false;
            coyoteTimer = 0f;
            jumpBufferTimer = 0f;
            jumpCutQueued = false;
            isDashing = false;
            dashInvulnRemaining = 0f;
            isSpinning = false;
            remainingJumps = maxJumps;
            if (visualTransform != null) visualTransform.localRotation = Quaternion.identity;
            if (rb != null) rb.linearVelocity = Vector2.zero;
        }

        #region 초고속 대시 & 잔상 시스템 (Flash Dash & Ghost Trail)

        public void CancelDash()
        {
            if (!isDashing) return;
            isDashing = false;
            dashTimer = 0f;
            if (visualTransform != null) visualTransform.localRotation = Quaternion.identity;
            if (rb != null) rb.linearVelocity = new Vector2(rb.linearVelocity.x * 0.3f, rb.linearVelocity.y);
        }

        private struct OutlineSlot
        {
            public SpriteRenderer source;
            public SpriteRenderer[] copies;
        }

        private readonly List<OutlineSlot> dashOutlineSlots = new List<OutlineSlot>();
        private static Material dashOutlineMat;
        private static readonly Vector3[] OutlineOffsets =
        {
            new Vector3(-0.055f, 0f, 0.005f),
            new Vector3( 0.055f, 0f, 0.005f),
            new Vector3(0f, -0.055f, 0.005f),
            new Vector3(0f,  0.055f, 0.005f)
        };

        private void EnsureDashOutlineSlots()
        {
            if (dashOutlineSlots.Count > 0 || visualTransform == null) return;
            if (dashOutlineMat == null)
            {
                var sh = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default");
                if (sh != null) dashOutlineMat = new Material(sh);
            }
            var sources = visualTransform.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                var src = sources[i];
                if (src == null || src.name.StartsWith("DashOutline_")) continue;
                var copies = new SpriteRenderer[OutlineOffsets.Length];
                for (int k = 0; k < OutlineOffsets.Length; k++)
                {
                    var go = new GameObject($"DashOutline_{k}");
                    go.transform.SetParent(src.transform, false);
                    go.transform.localPosition = OutlineOffsets[k];
                    var sr = go.AddComponent<SpriteRenderer>();
                    if (dashOutlineMat != null) sr.sharedMaterial = dashOutlineMat;
                    sr.color = Color.white;
                    sr.enabled = false;
                    copies[k] = sr;
                }
                dashOutlineSlots.Add(new OutlineSlot { source = src, copies = copies });
            }
        }

        private void UpdateDashOutline()
        {
            bool show = IsDashInvulnerable;
            if (show) EnsureDashOutlineSlots();
            for (int i = 0; i < dashOutlineSlots.Count; i++)
            {
                var slot = dashOutlineSlots[i];
                bool active = show && slot.source != null && slot.source.enabled && slot.source.gameObject.activeInHierarchy && slot.source.sprite != null;
                for (int k = 0; k < slot.copies.Length; k++)
                {
                    var copy = slot.copies[k];
                    if (copy == null) continue;
                    copy.enabled = active;
                    if (active)
                    {
                        copy.sprite = slot.source.sprite;
                        copy.flipX = slot.source.flipX;
                        copy.flipY = slot.source.flipY;
                        copy.sortingLayerID = slot.source.sortingLayerID;
                        copy.sortingOrder = slot.source.sortingOrder - 1;
                    }
                }
            }
        }

        /// <summary>닷지 성공 시 플레이어 주위에 일렁이는 파란 불꽃 아우라('폭주' 상태)를 duration초 동안 재생합니다.</summary>
        public void TriggerDodgeFlameAura(float duration = 2f)
        {
            frenzyRemaining = Mathf.Max(frenzyRemaining, duration);
            var existing = GetComponentInChildren<DodgeFlameAuraFx>();
            if (existing != null)
            {
                existing.Refresh(duration);
                return;
            }
            var go = new GameObject("DodgeFlameAura");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            go.AddComponent<DodgeFlameAuraFx>().Init(duration);
        }

        private void StartDash(float inputX)
        {
            if (isClimbing) StopClimb(false);
            isDashing = true;
            dashTimer = 0f;
            dashInvulnRemaining = Mathf.Max(0.01f, dashInvulnDuration);
            nextDashAllowedTime = Time.time + dashCooldown;
            nextGhostSpawnTime = 0f;

            // 이동 입력이 있으면 그 방향으로, 없으면 현재 바라보는 방향으로 대시
            if (Mathf.Abs(inputX) > 0.1f)
            {
                dashDirection = Mathf.Sign(inputX);
            }
            else
            {
                bool facingRight = (aimCtrl != null) ? aimCtrl.IsFacingRight : (visualTransform != null && visualTransform.localScale.x >= 0);
                dashDirection = facingRight ? 1f : -1f;
            }

            // 공중/지면 모두 레이저처럼 초고속 수평 돌진
            rb.linearVelocity = new Vector2(dashDirection * dashSpeed, 0f);

            // 점프 회전 중이었다면 똑바로 정렬
            isSpinning = false;
            if (visualTransform != null)
            {
                visualTransform.localRotation = Quaternion.identity;
            }

            // 첫 잔상 & 빛 알갱이 파티클 즉시 방출
            SpawnGhostTrail();
            EmitDashSparkParticles(dashSparkStartBurst);
        }

        private void UpdateDash()
        {
            dashTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(dashTimer / dashDuration);

            // 1. 초반 70%는 최고 속도 유지, 마지막 30%는 아주 조금 부드럽게 감속
            float tailT = Mathf.Clamp01((progress - 0.70f) / 0.30f);
            float ease = tailT * tailT;
            float endSpeed = Mathf.Lerp(dashSpeed, moveSpeed, 0.72f);
            float curSpeed = Mathf.Lerp(dashSpeed, endSpeed, ease);
            rb.linearVelocity = new Vector2(dashDirection * curSpeed, 0f);

            // 2. 구르지 않고, 속도감 있는 공기역학적 전방 기울기 적용 (끝부분에서 자연스럽게 복귀)
            if (visualTransform != null)
            {
                float lean = ((dashDirection > 0f) ? -dashLeanAngle : dashLeanAngle) * (1f - ease * 0.65f);
                visualTransform.localRotation = Quaternion.Euler(0f, 0f, lean);
            }

            // 3. 촘촘하고 선명한 잔상 & 빛 알갱이 생성
            if (Time.time >= nextGhostSpawnTime)
            {
                nextGhostSpawnTime = Time.time + ghostInterval;
                SpawnGhostTrail();
                EmitDashSparkParticles(dashSparkTrailCount);
            }

            // 4. 대시 완료 시 자세 복귀 및 부드러운 속도 인계
            if (progress >= 1f)
            {
                isDashing = false;
                if (visualTransform != null)
                {
                    visualTransform.localRotation = Quaternion.identity;
                }
                rb.linearVelocity = new Vector2(dashDirection * endSpeed, rb.linearVelocity.y);
            }
        }

        private void LateUpdate()
        {
            UpdateSquashStretch();
        }

        private void StartDive()
        {
            if (isDashing) CancelDash();
            if (isClimbing) StopClimb(false);
            isSpinning = false;
            if (visualTransform != null) visualTransform.localRotation = Quaternion.identity;
            isDiving = true;
            jumpStretchTimer = 0f;
            nextDiveGhostTime = Time.time + ghostInterval;
            if (rb != null) rb.linearVelocity = new Vector2(0f, -diveSpeed);
            SpawnGhostTrail(diveGhostColor);
            Laurel.Sfx.Play("dash", 0.45f, 1.35f);
        }

        private void SpawnDiveImpactFx()
        {
            Vector2 footPos = new Vector2(transform.position.x, bodyCollider != null ? bodyCollider.bounds.min.y : transform.position.y - 0.8f);
            // 흙 파편 (무겁게 튀어오르는 짙은 흙 조각)
            Laurel.Fx.Burst(footPos + Vector2.up * 0.1f, new Color(0.42f, 0.28f, 0.16f, 0.95f), 16, 8.5f, 0.16f, 0.48f, 22f);
            // 흙먼지 (낮고 넓게 퍼지는 먼지 구름)
            Laurel.Fx.Burst(footPos + Vector2.up * 0.15f, new Color(0.76f, 0.66f, 0.50f, 0.72f), 14, 5.2f, 0.28f, 0.55f, 2.5f);
            // 주변 충격파 이펙트 (이중 파동 링 + 카메라 흔들림)
            Laurel.Fx.WaveRing(footPos + Vector2.up * 0.08f, 1.2f, 0.28f, new Color(0.95f, 0.85f, 0.65f, 0.9f));
            Laurel.Fx.WaveRing(footPos + Vector2.up * 0.08f, 0.73f, 0.20f, new Color(1f, 0.68f, 0.32f, 0.85f));
            Laurel.CameraRig.Shake(0.16f);
            Laurel.Sfx.Play("hit", 0.65f, 0.65f);
        }

        private void UpdateSquashStretch()
        {
            if (visualTransform == null) return;
            float dt = Time.deltaTime;
            if (jumpStretchTimer > 0f) jumpStretchTimer = Mathf.Max(0f, jumpStretchTimer - dt);
            if (diveLandTimer > 0f) diveLandTimer = Mathf.Max(0f, diveLandTimer - dt);
            if (externalDashStretchTimer > 0f) externalDashStretchTimer = Mathf.Max(0f, externalDashStretchTimer - dt);

            Vector2 target = Vector2.one;
            float speed = 12f;
            if (isDiving)
            {
                target = new Vector2(0.74f, 1.32f);
                speed = 26f;
            }
            else if (diveLandTimer > 0f)
            {
                target = new Vector2(1.30f, 0.74f);
                speed = 28f;
            }
            else if (jumpStretchTimer > 0f)
            {
                target = new Vector2(0.86f, 1.18f);
                speed = 22f;
            }
            else if (isDashing || isExternalDash || externalDashStretchTimer > 0f)
            {
                target = new Vector2(1.36f, 0.72f);
                speed = 24f;
            }

            squashScale = Vector2.Lerp(squashScale, target, 1f - Mathf.Exp(-speed * dt));
            ApplyVisualScale();
        }

        private void ApplyVisualScale()
        {
            if (visualTransform == null) return;
            float sign = visualTransform.localScale.x < 0f ? -1f : 1f;
            visualTransform.localScale = new Vector3(
                sign * baseVisualScale.x * squashScale.x,
                baseVisualScale.y * squashScale.y,
                baseVisualScale.z
            );
        }

        private SpriteRenderer[] cachedGhostSourceRenderers;
        private int cachedGhostChildCount = -1;
        private ParticleSystem dashSparkParticles;
        private static Material sharedDashSparkMat;
        private static Texture2D sharedDashSparkTex;

#if UNITY_EDITOR
        [System.NonSerialized] public bool playModeInspectorEdited;

        private void OnValidate()
        {
            if (Application.isPlaying)
                playModeInspectorEdited = true;
        }
#endif

        private void EnsureDashSparkParticles()
        {
            if (dashSparkParticles != null) return;

            var go = new GameObject("DashSparkParticles");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.55f, 0f);

            dashSparkParticles = go.AddComponent<ParticleSystem>();
            var main = dashSparkParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(dashSparkLifetimeMin, dashSparkLifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0f);
            main.startSize = new ParticleSystem.MinMaxCurve(dashSparkSizeMin, dashSparkSizeMax);
            main.maxParticles = 128;

            var emission = dashSparkParticles.emission;
            emission.enabled = false;

            var col = dashSparkParticles.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 1f, 1f), 0f),
                    new GradientColorKey(new Color(1f, 0.99f, 0.88f), 0.55f),
                    new GradientColorKey(new Color(1f, 0.96f, 0.72f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.85f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var sizeOverLife = dashSparkParticles.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (sharedDashSparkTex == null)
                {
                    sharedDashSparkTex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    var px = new Color32[16];
                    for (int y = 0; y < 4; y++)
                    {
                        for (int x = 0; x < 4; x++)
                        {
                            bool core = (x == 1 || x == 2) && (y == 1 || y == 2);
                            bool edge = (x == 1 || x == 2 || y == 1 || y == 2);
                            px[y * 4 + x] = core
                                ? new Color32(255, 255, 255, 255)
                                : (edge ? new Color32(255, 255, 245, 215) : new Color32(255, 255, 235, 95));
                        }
                    }
                    sharedDashSparkTex.SetPixels32(px);
                    sharedDashSparkTex.Apply();
                }
                if (sharedDashSparkMat == null)
                {
                    var shader = Shader.Find("Sprites/Default");
                    sharedDashSparkMat = new Material(shader) { mainTexture = sharedDashSparkTex };
                }
                psr.sharedMaterial = sharedDashSparkMat;
                psr.sortingOrder = dashSparkSortingOrder;
            }
        }

        private void EmitDashSparkParticles(int count)
        {
            if (count <= 0) return;
            EnsureDashSparkParticles();
            if (dashSparkParticles == null) return;

            var psr = dashSparkParticles.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sortingOrder = dashSparkSortingOrder;

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, 0f);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, 0f);
            bool hasBounds = false;
            if (visualTransform != null)
            {
                int cc = visualTransform.childCount;
                if (cachedGhostSourceRenderers == null || cachedGhostChildCount != cc)
                {
                    cachedGhostSourceRenderers = visualTransform.GetComponentsInChildren<SpriteRenderer>();
                    cachedGhostChildCount = cc;
                }
                foreach (var sr in cachedGhostSourceRenderers)
                {
                    if (sr == null || !sr.enabled || sr.sprite == null) continue;
                    var sb = sr.bounds;
                    min.x = Mathf.Min(min.x, sb.min.x);
                    min.y = Mathf.Min(min.y, sb.min.y);
                    max.x = Mathf.Max(max.x, sb.max.x);
                    max.y = Mathf.Max(max.y, sb.max.y);
                    hasBounds = true;
                }
            }

            Vector3 fallbackBase = visualTransform != null ? visualTransform.position : transform.position;
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = hasBounds
                    ? new Vector3(Random.Range(min.x, max.x), Random.Range(min.y, max.y), 0f)
                    : fallbackBase + new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(0.05f, 1.35f), 0f);

                var emit = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = new Vector3(dashDirection * Random.Range(dashSparkSpeedMin, dashSparkSpeedMax), Random.Range(-0.18f, 0.18f), 0f),
                    startSize = Random.Range(dashSparkSizeMin, dashSparkSizeMax),
                    startLifetime = Random.Range(dashSparkLifetimeMin, dashSparkLifetimeMax),
                    startColor = dashSparkColor
                };
                dashSparkParticles.Emit(emit, 1);
            }
        }

        public void SetExternalDash(bool active)
        {
            isExternalDash = active;
            if (active)
            {
                externalDashStretchTimer = 0.08f;
                squashScale = new Vector2(1.36f, 0.72f);
                ApplyVisualScale();
            }
        }

        public void SpawnGhostTrail(Color? colorOverride = null, Quaternion? rotationOverride = null, float? facingSignOverride = null)
        {
            if (visualTransform == null) return;
            Color col = colorOverride ?? ghostColor;

            // 잔상 루트 컨테이너 생성
            GameObject ghostRoot = new GameObject("Ghost_Afterimage");
            ghostRoot.transform.position = visualTransform.position;
            ghostRoot.transform.rotation = rotationOverride ?? visualTransform.rotation;
            Vector3 ls = visualTransform.lossyScale;
            if (facingSignOverride.HasValue)
                ls.x = Mathf.Abs(ls.x) * (facingSignOverride.Value >= 0f ? 1f : -1f);
            ghostRoot.transform.localScale = ls;

            int cc = visualTransform.childCount;
            if (cachedGhostSourceRenderers == null || cachedGhostChildCount != cc)
            {
                cachedGhostSourceRenderers = visualTransform.GetComponentsInChildren<SpriteRenderer>();
                cachedGhostChildCount = cc;
            }
            List<SpriteRenderer> ghostRenderers = new List<SpriteRenderer>(cachedGhostSourceRenderers.Length);

            foreach (var sr in cachedGhostSourceRenderers)
            {
                if (sr == null || !sr.enabled || sr.sprite == null) continue;

                GameObject part = new GameObject(sr.gameObject.name + "_Ghost");
                part.transform.SetParent(ghostRoot.transform);
                part.transform.position = sr.transform.position;
                part.transform.rotation = sr.transform.rotation;
                part.transform.localScale = sr.transform.lossyScale;

                SpriteRenderer ghostSr = part.AddComponent<SpriteRenderer>();
                ghostSr.sprite = sr.sprite;
                ghostSr.color = col;
                ghostSr.sortingLayerID = sr.sortingLayerID;
                ghostSr.sortingOrder = sr.sortingOrder - 1;

                ghostRenderers.Add(ghostSr);
            }

            StartCoroutine(FadeAndDestroyGhost(ghostRoot, ghostRenderers, col, ghostDuration));
        }

        private IEnumerator FadeAndDestroyGhost(GameObject ghost, List<SpriteRenderer> renderers, Color startColor, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float alpha = Mathf.Lerp(startColor.a, 0f, elapsed / duration);
                Color c = new Color(startColor.r, startColor.g, startColor.b, alpha);

                foreach (var r in renderers)
                {
                    if (r != null) r.color = c;
                }
                yield return null;
            }

            if (ghost != null)
            {
                Destroy(ghost);
            }
        }

        #endregion

        #region 벽타기 (Wall Climb)

        /// <summary>
        /// 벽타기 상태를 갱신한다. 벽에 붙어 있으면 true (이번 프레임의 일반 이동·점프를 대신함).
        /// W/↑ 모드(기본): 벽에 닿은 채 W/↑ 를 누르고 있는 동안 오른다. 떼거나 반대 방향키·꼭대기에서 끝. 점프 무시
        /// 매달리기 모드(wallCling): UpdateWallCling 참고
        /// </summary>
        private bool UpdateWallClimb(float inputX, ref bool jumpPressed)
        {
            if (wallCling) return UpdateWallCling(inputX, ref jumpPressed);
            bool held = inputEnabled && GetClimbInput();
            int side = DetectWall();
            if (isClimbing)
            {
                bool away = climbSide != 0 && inputX * climbSide < -0.1f;
                if (!held || away) { StopClimb(false); return false; }
                if (side != climbSide) { StopClimb(true); return false; } // 벽이 끝남 = 꼭대기를 넘음
            }
            else
            {
                if (!held || side == 0 || inputX * side < -0.1f) return false;
                StartClimb(side);
            }
            // 벽 쪽으로 살짝 밀어 접촉을 유지하며 일정한 속도로 오른다 (중력 없음)
            rb.linearVelocity = new Vector2(climbSide * 0.5f, climbSpeed);
            return true;
        }

        /// <summary>
        /// 벽 매달리기:
        /// - 붙기: 공중에서 벽 옆면에 닿으면 붙어서 멈춘다(미끄러지지 않음). 땅에 서 있거나 반대 방향키를 누르고 있으면 붙지 않는다
        /// - 오르기: 벽 쪽 방향키를 누르고 있는 동안 climbSpeed 로 오른다. 꼭대기를 넘으면 윗면으로 올려 준다. 천장에 막히면 그 자리에 붙어 있다
        /// - 떨어지기: 반대 방향키 → 벽에서 살짝 떨어진 뒤(clingDetachPush × clingDetachTime) 바로 떨어진다
        /// - 벽점프: 반대 방향키 + 점프 (반대 방향키로 막 떨어진 직후 wallJumpGrace 안의 점프도 포함) → 벽 반대쪽 위로 뛴다. 공중 점프 1회가 다시 생긴다
        /// - 붙은 채 점프(반대 방향키 없이) → 벽을 따라 위로 짧게 뛰었다가 내려오기 시작하면 다시 붙는다
        /// - 떨어지거나 벽점프한 벽에는 그 벽과 접촉이 끊기거나 착지한 뒤 regrabDelay 가 지나야 다시 붙는다
        /// </summary>
        private bool UpdateWallCling(float inputX, ref bool jumpPressed)
        {
            int side = DetectWall();
            if (regrabBlockedSide != 0)
            {
                if (side != regrabBlockedSide || isGrounded) regrabContactLost = true;
                if (regrabContactLost && Time.time >= regrabBlockedUntil) regrabBlockedSide = 0;
            }
            if (hopRising && (rb.linearVelocity.y <= 0f || side == 0 || isGrounded)) hopRising = false;

            // 반대 방향키로 막 떨어진 직후의 점프 = 벽점프
            if (!isClimbing && jumpPressed && detachSide != 0 && Time.time - detachTime <= wallJumpGrace && !IsStandingOnGround())
            {
                WallJump(-detachSide);
                detachSide = 0;
                jumpPressed = false;
                return false;
            }

            if (isClimbing)
            {
                int s = climbSide;
                if (!inputEnabled) { StopClimb(false); return false; }
                bool away = inputX * s < -0.1f;
                bool toward = inputX * s > 0.1f;
                if (jumpPressed)
                {
                    jumpPressed = false;
                    if (away) { BlockRegrab(s); StopClimb(false); WallJump(-s); return false; }
                    if (clingHopForce > 0f)
                    {
                        StopClimb(false);
                        rb.linearVelocity = new Vector2(s * 0.5f, clingHopForce);
                        hopRising = true;
                        return false;
                    }
                }
                if (away)
                {
                    BlockRegrab(s);
                    StopClimb(false);
                    rb.linearVelocity = new Vector2(-s * clingDetachPush, 0f);
                    moveLockTimer = clingDetachTime; moveLockVx = -s * clingDetachPush; moveLockIsMinimum = false;
                    detachSide = s; detachTime = Time.time;
                    return false;
                }
                if (side != s) { StopClimb(toward); return false; } // 오르다 벽이 끝남 = 꼭대기
                float vy = toward && !HitsCeiling() ? climbSpeed : 0f;
                rb.linearVelocity = new Vector2(s * 0.5f, vy);
                return true;
            }

            if (!inputEnabled || side == 0 || hopRising) return false;
            if (inputX * side < -0.1f) return false;          // 벽 반대쪽으로 가는 중에는 붙지 않는다
            if (side == regrabBlockedSide) return false;
            if (IsStandingOnGround()) return false;            // 지상에서 벽 옆에 서 있기만 한 경우는 아님 (발밑 직접 검사)
            StartClimb(side);
            rb.linearVelocity = new Vector2(side * 0.5f, 0f);
            return true;
        }

        private void WallJump(int dir)
        {
            rb.gravityScale = baseGravityScale;
            rb.linearVelocity = new Vector2(dir * wallJumpPush, wallJumpForce);
            moveLockTimer = wallJumpLockTime; moveLockVx = dir * wallJumpPush; moveLockIsMinimum = true;
            jumpStretchTimer = 0.11f;
            isGrounded = false;
            remainingJumps = maxJumps - 1;
            topAssistTimer = 0f;
        }

        private void BlockRegrab(int side)
        {
            if (!wallCling || side == 0) return;
            regrabBlockedSide = side;
            regrabContactLost = false;
            regrabBlockedUntil = Time.time + regrabDelay;
        }

        /// <summary>발 바로 아래에 디딜 곳이 있는지 (벽 매달리기가 지상에서 시작되지 않게)</summary>
        private bool IsStandingOnGround()
        {
            if (bodyCollider == null) return false;
            var b = bodyCollider.bounds;
            return ProbeSolid(new Vector2(b.center.x, b.min.y - wallCheckDistance * 0.5f), new Vector2(b.size.x * 0.8f, wallCheckDistance));
        }

        /// <summary>머리 바로 위가 막혀 있는지 (천장)</summary>
        private bool HitsCeiling()
        {
            if (bodyCollider == null) return false;
            var b = bodyCollider.bounds;
            return ProbeSolid(new Vector2(b.center.x, b.max.y + wallCheckDistance * 0.5f), new Vector2(b.size.x * 0.6f, wallCheckDistance));
        }

        private bool ProbeSolid(Vector2 center, Vector2 size)
        {
            int n = Physics2D.OverlapBoxNonAlloc(center, size, 0f, wallHits, climbMask);
            for (int i = 0; i < n; i++)
            {
                var c = wallHits[i];
                if (c == null || c.isTrigger) continue;
                if (c.attachedRigidbody == rb || c.transform.IsChildOf(transform)) continue;
                return true;
            }
            return false;
        }

        private void StartClimb(int side)
        {
            isClimbing = true;
            climbSide = side;
            isGrounded = false;
            remainingJumps = Mathf.Min(remainingJumps, maxJumps - 1); // 땅에서 뛰어오른 것과 같게 (벽타기로 공중 점프 횟수가 늘지 않음)
            isSpinning = false;
            if (visualTransform != null) visualTransform.localRotation = Quaternion.identity;
            rb.gravityScale = 0f;
        }

        private void StopClimb(bool reachedTop)
        {
            isClimbing = false;
            rb.gravityScale = baseGravityScale;
            if (reachedTop && rb != null)
            {
                // 꼭대기: 모서리에 걸리지 않게 위·벽 쪽으로 살짝 올려 윗면에 올라서게 한다
                rb.linearVelocity = new Vector2(climbSide * climbTopPush, Mathf.Max(rb.linearVelocity.y, climbTopBoost));
                topAssistTimer = 0.25f;
                topAssistSide = climbSide;
            }
            climbSide = 0;
        }

        /// <summary>몸 옆에 벽이 닿아 있으면 그 방향(-1 왼쪽, +1 오른쪽), 없으면 0</summary>
        private int DetectWall()
        {
            if (bodyCollider == null) return 0;
            var b = bodyCollider.bounds;
            // 발끝·머리 끝은 빼고 몸통 높이만 본다 (바닥·천장 모서리를 벽으로 오인하지 않게)
            float h = b.size.y * 0.7f;
            var size = new Vector2(wallCheckDistance, h);
            float cy = b.center.y;
            for (int s = -1; s <= 1; s += 2)
            {
                if (climbSide != 0 && s != climbSide && isClimbing) continue;
                var center = new Vector2(s < 0 ? b.min.x - wallCheckDistance * 0.5f : b.max.x + wallCheckDistance * 0.5f, cy);
                int n = Physics2D.OverlapBoxNonAlloc(center, size, 0f, wallHits, climbMask);
                for (int i = 0; i < n; i++)
                {
                    var c = wallHits[i];
                    if (c == null || c.isTrigger || c.usedByEffector) continue;
                    if (c.attachedRigidbody == rb || c.transform.IsChildOf(transform)) continue;
                    return s;
                }
            }
            return 0;
        }

        private bool GetClimbInput()
        {
            if (ClimbInputOverride != null) return ClimbInputOverride();
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return k != null && (k.wKey.isPressed || k.upArrowKey.isPressed);
#else
            return Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
#endif
        }

        #endregion

        #region 점프 360도 덤블링 시스템

        private void StartDoubleJumpSpin(float inputX)
        {
            isSpinning = true;
            spinTimer = 0f;

            if (Mathf.Abs(inputX) > 0.1f)
            {
                spinDirection = (inputX > 0f) ? -1f : 1f;
            }
            else
            {
                bool facingRight = (aimCtrl != null) ? aimCtrl.IsFacingRight : (visualTransform != null && visualTransform.localScale.x >= 0);
                spinDirection = facingRight ? -1f : 1f;
            }
        }

        private void UpdateSpinAnimation()
        {
            if (!isSpinning) return;

            spinTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(spinTimer / spinDuration);

            float t = Mathf.SmoothStep(0f, 1f, progress);
            float currentZAngle = t * 360f * spinDirection;

            if (visualTransform != null)
            {
                visualTransform.localRotation = Quaternion.Euler(0f, 0f, currentZAngle);
            }

            if (progress >= 1f)
            {
                isSpinning = false;
                if (visualTransform != null)
                {
                    visualTransform.localRotation = Quaternion.identity;
                }
            }
        }

        #endregion

        private float GetHorizontalInput()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                float x = 0f;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) x += 1f;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) x -= 1f;
                return x;
            }
            return 0f;
#else
            return Input.GetAxisRaw("Horizontal");
#endif
        }

        private bool GetDiveInput()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            return k != null && k.xKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.X);
#endif
        }

        private bool GetJumpInput()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                return k.spaceKey.wasPressedThisFrame;
            }
            return false;
#else
            return Input.GetButtonDown("Jump");
#endif
        }

        private bool GetJumpReleasedInput()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                return k.spaceKey.wasReleasedThisFrame;
            }
            return false;
#else
            return Input.GetButtonUp("Jump");
#endif
        }

        private bool GetDashInput()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null)
            {
                return k.leftShiftKey.wasPressedThisFrame || k.rightShiftKey.wasPressedThisFrame;
            }
            return false;
#else
            return Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift);
#endif
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            foreach (ContactPoint2D contact in collision.contacts)
            {
                if (contact.normal.y > 0.5f)
                {
                    isGrounded = true;
                    remainingJumps = maxJumps;

                    // 착지 시 공중 덤블링 중이었다면 회전 정렬
                    if (isSpinning)
                    {
                        isSpinning = false;
                        if (visualTransform != null)
                        {
                            visualTransform.localRotation = Quaternion.identity;
                        }
                    }
                    break;
                }
            }
        }
        private void UpdateLegsAnimation(float inputX, bool isMoving)
        {
            if (legUpperL == null && legUpperR == null) return;

            if (isDashing)
            {
                // 대시 중: 역동적으로 다리가 뒤로 뻗어짐
                if (legUpperL != null) legUpperL.localRotation = Quaternion.Euler(0f, 0f, -25f);
                if (legLowerL != null) legLowerL.localRotation = Quaternion.Euler(0f, 0f, 30f);

                if (legUpperR != null) legUpperR.localRotation = Quaternion.Euler(0f, 0f, -40f);
                if (legLowerR != null) legLowerR.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            else if (!isGrounded)
            {
                // 공중/점프 중: 다리를 살짝 접어 올림
                if (legUpperL != null) legUpperL.localRotation = Quaternion.Euler(0f, 0f, 20f);
                if (legLowerL != null) legLowerL.localRotation = Quaternion.Euler(0f, 0f, -35f);

                if (legUpperR != null) legUpperR.localRotation = Quaternion.Euler(0f, 0f, 10f);
                if (legLowerR != null) legLowerR.localRotation = Quaternion.Euler(0f, 0f, -25f);
            }
            else if (isMoving)
            {
                // 지상 보행: 180도 위상차의 자연스러운 걷기 사이클
                float phaseL = Mathf.Sin(walkCycleTimer);
                float phaseR = Mathf.Sin(walkCycleTimer + Mathf.PI);

                // 왼쪽 다리
                if (legUpperL != null)
                {
                    float swingL = phaseL * legSwingAngle;
                    legUpperL.localRotation = Quaternion.Euler(0f, 0f, swingL);
                    if (legLowerL != null)
                    {
                        float bendL = (phaseL > 0f) ? Mathf.Sin(walkCycleTimer) * kneeBendAngle : 0f;
                        legLowerL.localRotation = Quaternion.Euler(0f, 0f, -bendL);
                    }
                }

                // 오른쪽 다리
                if (legUpperR != null)
                {
                    float swingR = phaseR * legSwingAngle;
                    legUpperR.localRotation = Quaternion.Euler(0f, 0f, swingR);
                    if (legLowerR != null)
                    {
                        float bendR = (phaseR > 0f) ? Mathf.Sin(walkCycleTimer + Mathf.PI) * kneeBendAngle : 0f;
                        legLowerR.localRotation = Quaternion.Euler(0f, 0f, -bendR);
                    }
                }
            }
            else
            {
                // 정지 (Idle): 자연스럽게 안정적인 스탠스
                if (legUpperL != null) legUpperL.localRotation = Quaternion.identity;
                if (legLowerL != null) legLowerL.localRotation = Quaternion.identity;
                if (legUpperR != null) legUpperR.localRotation = Quaternion.identity;
                if (legLowerR != null) legLowerR.localRotation = Quaternion.identity;
            }
        }
    }

    /// <summary>닷지 성공 시 플레이어 주위에 2초간 일렁이는 파란 불꽃 아우라 이펙트</summary>
    public class DodgeFlameAuraFx : MonoBehaviour
    {
        private float remaining;
        private float totalDuration = 2f;
        private float wispTimer;
        private SpriteRenderer outerGlow;
        private SpriteRenderer innerGlow;
        private float seed;

        public void Init(float duration)
        {
            totalDuration = Mathf.Max(0.1f, duration);
            remaining = totalDuration;
            seed = Random.Range(0f, 100f);

            outerGlow = Laurel.Art.Quad(transform, "OuterBlueFlame", Laurel.Art.Soft, new Color(0.15f, 0.55f, 1f, 0.55f), new Vector2(2.2f, 2.7f), 2);
            innerGlow = Laurel.Art.Quad(transform, "InnerCyanFlame", Laurel.Art.Soft, new Color(0.55f, 0.92f, 1f, 0.65f), new Vector2(1.4f, 1.85f), 3);
        }

        public void Refresh(float duration)
        {
            totalDuration = Mathf.Max(0.1f, duration);
            remaining = totalDuration;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            remaining -= dt;
            if (remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            float fade = remaining < 0.35f ? Mathf.Clamp01(remaining / 0.35f) : 1f;
            float n1 = Mathf.PerlinNoise(seed, Time.time * 9f);
            float n2 = Mathf.PerlinNoise(seed + 17.3f, Time.time * 13f);

            if (outerGlow != null)
            {
                outerGlow.transform.localScale = new Vector3(2.0f + n1 * 0.55f, 2.5f + n2 * 0.7f, 1f);
                outerGlow.transform.localPosition = new Vector3((n1 - 0.5f) * 0.14f, (n2 - 0.5f) * 0.16f + 0.1f, 0f);
                outerGlow.color = new Color(0.12f, 0.52f, 1f, (0.42f + n1 * 0.25f) * fade);
            }
            if (innerGlow != null)
            {
                innerGlow.transform.localScale = new Vector3(1.25f + n2 * 0.4f, 1.7f + n1 * 0.5f, 1f);
                innerGlow.transform.localPosition = new Vector3((n2 - 0.5f) * 0.1f, (n1 - 0.5f) * 0.12f, 0f);
                innerGlow.color = new Color(0.5f, 0.92f, 1f, (0.5f + n2 * 0.25f) * fade);
            }

            wispTimer -= dt;
            if (wispTimer <= 0f)
            {
                wispTimer = 0.04f;
                Vector2 spawnPos = (Vector2)transform.position + new Vector2(Random.Range(-0.45f, 0.45f), Random.Range(-0.45f, 0.55f));
                Color flameColor = Random.value < 0.5f ? new Color(0.22f, 0.68f, 1f, 0.9f * fade) : new Color(0.6f, 0.95f, 1f, 0.9f * fade);
                Laurel.Fx.Burst(spawnPos, flameColor, 2, 2.2f, Random.Range(0.14f, 0.24f), 0.38f, -7.5f);
            }
        }
    }
}

/*
 * ═══════════════════════════════════════════════════════════════════════════
 * [맛있는 점프(Game Feel) 인스펙터 튜닝 가이드]
 * ═══════════════════════════════════════════════════════════════════════════
 * 1. coyoteTime (기본 0.11s)
 *    - 높이면: 발판 끝을 지나친 뒤에도 점프가 잘 나가 낙사 스트레스가 줄어듭니다.
 *    - 낮추면: 낭떠러지 끝에서 엄격하게 점프해야 합니다. (0.10~0.12s 권장)
 *
 * 2. jumpBufferTime (기본 0.10s)
 *    - 높이면: 착지 직전 미리 연타해도 닿자마자 바로 튀어올라 반응성이 좋아집니다.
 *    - 너무 높으면(>0.18s): 의도치 않은 연속 점프가 나갈 수 있습니다.
 *
 * 3. baseGravity (기본 40) & fallGravityMultiplier (기본 2.0)
 *    - baseGravity↑: 전체 점프가 빠르고 찰지게 변합니다 (높이가 줄면 firstJumpForce도 같이↑).
 *    - fallGravityMultiplier↑ (1.8~2.2): 올라갈 땐 경쾌하고 내려올 땐 묵직하게 꽂힙니다.
 *
 * 4. jumpCutMultiplier (기본 0.45)
 *    - 낮출수록(0.25~0.4): 버튼을 짧게 톡 누를 때 낮고 예민한 소점프가 가능해집니다.
 *    - 높일수록(0.6~0.8): 짧게 눌러도 꽤 높이 올라가 조절 폭이 좁아집니다.
 *
 * 5. apexVelocityThreshold (기본 2.5), apexGravityMultiplier (0.5), apexAirControlMultiplier (1.4)
 *    - threshold↑ & gravityMultiplier↓: 정점에서 공중에 살짝 머무는 느낌(Hang Time)이 강해집니다.
 *    - apexAirControlMultiplier↑: 정점 부근에서 좌우 방향 전환이 날카로워져 정밀 착지가 쉬워집니다.
 *
 * 6. maxFallSpeed (기본 24)
 *    - 낮추면: 높은 곳에서 떨어질 때 시야 확보와 착지 제어가 쉬워집니다.
 *    - 높이면: 긴 낙하 구간에서 속도감이 살아납니다.
 * ═══════════════════════════════════════════════════════════════════════════
 */
