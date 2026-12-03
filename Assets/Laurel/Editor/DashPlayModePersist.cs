using Procedural2D;
using UnityEditor;
using UnityEngine;

namespace Laurel.Editor
{
    /// <summary>
    /// 플레이 모드 중 인스펙터에서 수정한 대시·잔상·빛 알갱이 파티클 설정을
    /// 플레이 종료 시 ProceduralCharacter 프리팹에 자동 반영한다.
    /// </summary>
    [InitializeOnLoad]
    public static class DashPlayModePersist
    {
        private const string PrefabPath = "Assets/pjs/Prefabs/ProceduralCharacter.prefab";

        private struct DashSnapshot
        {
            public bool valid;
            public float dashSpeed;
            public float dashDuration;
            public float dashInvulnDuration;
            public float dashCooldown;
            public float dashLeanAngle;
            public float ghostInterval;
            public float ghostDuration;
            public Color ghostColor;
            public int dashSparkStartBurst;
            public int dashSparkTrailCount;
            public float dashSparkLifetimeMin;
            public float dashSparkLifetimeMax;
            public float dashSparkSizeMin;
            public float dashSparkSizeMax;
            public float dashSparkSpeedMin;
            public float dashSparkSpeedMax;
            public Color dashSparkColor;
            public int dashSparkSortingOrder;
        }

        private static DashSnapshot pending;

        static DashPlayModePersist()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                pending = default;
                var all = Object.FindObjectsByType<ProceduralCharacterController>(FindObjectsSortMode.None);
                foreach (var ctrl in all)
                {
                    if (ctrl == null || !ctrl.playModeInspectorEdited) continue;
                    pending = Capture(ctrl);
                    break;
                }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && pending.valid)
            {
                var snap = pending;
                pending = default;
                ApplyToPrefabAndScene(snap);
            }
        }

        private static DashSnapshot Capture(ProceduralCharacterController c)
        {
            return new DashSnapshot
            {
                valid = true,
                dashSpeed = c.dashSpeed,
                dashDuration = c.dashDuration,
                dashInvulnDuration = c.dashInvulnDuration,
                dashCooldown = c.dashCooldown,
                dashLeanAngle = c.dashLeanAngle,
                ghostInterval = c.ghostInterval,
                ghostDuration = c.ghostDuration,
                ghostColor = c.ghostColor,
                dashSparkStartBurst = c.dashSparkStartBurst,
                dashSparkTrailCount = c.dashSparkTrailCount,
                dashSparkLifetimeMin = c.dashSparkLifetimeMin,
                dashSparkLifetimeMax = c.dashSparkLifetimeMax,
                dashSparkSizeMin = c.dashSparkSizeMin,
                dashSparkSizeMax = c.dashSparkSizeMax,
                dashSparkSpeedMin = c.dashSparkSpeedMin,
                dashSparkSpeedMax = c.dashSparkSpeedMax,
                dashSparkColor = c.dashSparkColor,
                dashSparkSortingOrder = c.dashSparkSortingOrder,
            };
        }

        private static void Apply(ProceduralCharacterController c, in DashSnapshot s)
        {
            c.dashSpeed = s.dashSpeed;
            c.dashDuration = s.dashDuration;
            c.dashInvulnDuration = s.dashInvulnDuration;
            c.dashCooldown = s.dashCooldown;
            c.dashLeanAngle = s.dashLeanAngle;
            c.ghostInterval = s.ghostInterval;
            c.ghostDuration = s.ghostDuration;
            c.ghostColor = s.ghostColor;
            c.dashSparkStartBurst = s.dashSparkStartBurst;
            c.dashSparkTrailCount = s.dashSparkTrailCount;
            c.dashSparkLifetimeMin = s.dashSparkLifetimeMin;
            c.dashSparkLifetimeMax = s.dashSparkLifetimeMax;
            c.dashSparkSizeMin = s.dashSparkSizeMin;
            c.dashSparkSizeMax = s.dashSparkSizeMax;
            c.dashSparkSpeedMin = s.dashSparkSpeedMin;
            c.dashSparkSpeedMax = s.dashSparkSpeedMax;
            c.dashSparkColor = s.dashSparkColor;
            c.dashSparkSortingOrder = s.dashSparkSortingOrder;
        }

        private static void ApplyToPrefabAndScene(in DashSnapshot snap)
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (root != null)
            {
                var ctrl = root.GetComponent<ProceduralCharacterController>();
                if (ctrl != null)
                {
                    Apply(ctrl, snap);
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                }
                PrefabUtility.UnloadPrefabContents(root);
            }

            var sceneCtrls = Object.FindObjectsByType<ProceduralCharacterController>(FindObjectsSortMode.None);
            foreach (var sc in sceneCtrls)
            {
                if (sc == null) continue;
                Apply(sc, snap);
                EditorUtility.SetDirty(sc);
            }

            AssetDatabase.SaveAssets();
        }
    }
}
