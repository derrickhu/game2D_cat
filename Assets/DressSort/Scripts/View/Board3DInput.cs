using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 局内全 3D 双模丝滑交互控制器（0 GC Update 循环）：
    /// 1. 单点极速模式：轻点任意有效列立刻触发 0.18s 抛物线翻转入列（0 门槛速通）；
    /// 2. 物理拖拽模式：按住底部 3D 手持裙或目标列拖动，裙身以二阶阻尼弹簧随手速左右轻摆 (±18°)，
    ///    掠过有效列时挂杆弹性下压 + 金色凹槽高亮 + 顶部半透落位虚影，松手磁吸丝滑入列；
    /// 3. 按屏宽 3.2% 自适应拖拽阈值（pixelDragThreshold），彻底杜绝 3x Retina 屏轻点误触；
    /// 4. 完整兼容「交换」选格点选（PickMode）与点击 3D 黄铜临时挂钩立架。
    /// </summary>
    public sealed class Board3DInput : MonoBehaviour
    {
        Board3DStage stage;

        bool pointerActive;
        int activePointerId = -1;
        bool dragging;
        bool startedOnPlinth;
        bool startedOnHook;
        int pressCol = -1;
        int pressRow = -1;
        Vector2 pressScreenPos;
        Vector2 lastScreenPos;

        // 二阶阻尼弹簧状态（水平手速驱动裙身 ±18° 柔和摆动）
        float swayDeg;
        float swayVel;

        static readonly List<RaycastResult> UiRayHits = new List<RaycastResult>(12);
        static PointerEventData cachedPed;

        public void Bind(Board3DStage owner)
        {
            stage = owner;
        }

        float DragThresholdPx => Mathf.Clamp(Screen.width * 0.032f, 12f, 48f);

        void Update()
        {
            if (!Application.isPlaying || stage == null || stage.BoardLogic == null) return;
            if (stage.Busy)
            {
                if (dragging) CancelDrag();
                return;
            }

            if (Input.touchCount > 0)
                ProcessTouch();
            else
                ProcessMouse();
        }

        void ProcessTouch()
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (!pointerActive && t.phase == TouchPhase.Began)
                {
                    if (IsBlockedByUiButton(t.position)) return;
                    activePointerId = t.fingerId;
                    OnPressStart(t.position);
                    return;
                }
                if (pointerActive && t.fingerId == activePointerId)
                {
                    if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                        OnPressMove(t.position, Mathf.Max(Time.deltaTime, 0.008f));
                    else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                        OnPressEnd(t.position, t.phase == TouchPhase.Canceled);
                    return;
                }
            }
        }

        void ProcessMouse()
        {
            if (!pointerActive && Input.GetMouseButtonDown(0))
            {
                Vector2 pos = Input.mousePosition;
                if (IsBlockedByUiButton(pos)) return;
                activePointerId = -1;
                OnPressStart(pos);
                return;
            }
            if (pointerActive)
            {
                Vector2 pos = Input.mousePosition;
                if (Input.GetMouseButton(0))
                    OnPressMove(pos, Mathf.Max(Time.deltaTime, 0.008f));
                else
                    OnPressEnd(pos, false);
            }
        }

        void OnPressStart(Vector2 screenPos)
        {
            Camera cam = ActiveCam();
            if (cam == null) return;

            pointerActive = true;
            dragging = false;
            pressScreenPos = screenPos;
            lastScreenPos = screenPos;
            swayDeg = 0f;
            swayVel = 0f;

            Ray ray = cam.ScreenPointToRay(screenPos);
            startedOnPlinth = stage.HitHeldPlinth(ray);
            startedOnHook = !startedOnPlinth && stage.HitTempHook(ray);
            if (!startedOnPlinth && !startedOnHook)
                stage.TryPickColumnOrCell(ray, out pressCol, out pressRow);
            else
            {
                pressCol = -1;
                pressRow = -1;
            }
        }

        void OnPressMove(Vector2 screenPos, float dt)
        {
            if (stage.PickMode || startedOnHook) return;
            SortBoard logic = stage.BoardLogic;
            if (logic == null || logic.Held == SortBoard.Empty) return;

            float movedPx = Vector2.Distance(screenPos, pressScreenPos);
            if (!dragging && movedPx >= DragThresholdPx && (startedOnPlinth || pressCol >= 0))
            {
                dragging = true;
                if (TryProjectToDragPlane(screenPos, out Vector3 startWorld))
                    stage.BeginDragHeld(startWorld);
            }

            if (!dragging) return;

            if (TryProjectToDragPlane(screenPos, out Vector3 dragWorld))
            {
                float vx = (screenPos.x - lastScreenPos.x) / dt;
                float targetSway = Mathf.Clamp(-vx * 0.011f, -18f, 18f);
                // 二阶阻尼弹簧（k=145, c=15）模拟丝滑柔韧的布料惯性摆动
                swayVel += ((targetSway - swayDeg) * 145f - swayVel * 15f) * dt;
                swayDeg = Mathf.Clamp(swayDeg + swayVel * dt, -18f, 18f);

                int hoverCol = stage.GetNearestValidColumn(dragWorld.x);
                if (hoverCol >= 0 && !logic.CanPlay(hoverCol))
                    hoverCol = -1;
                // 悬停高度需在衣柜有效响应区上方/内部
                float localY = dragWorld.y - CameraDirector3D.BoardWorldOrigin.y;
                if (localY < -0.55f)
                    hoverCol = -1;

                // 手指略微上抬偏置，避免拇指遮挡 3D 挂裙主体
                Vector3 lifted = dragWorld + new Vector3(0f, 0.55f, 0f);
                stage.UpdateDragHeld(lifted, swayDeg, hoverCol);
            }
            lastScreenPos = screenPos;
        }

        void OnPressEnd(Vector2 screenPos, bool canceled)
        {
            pointerActive = false;
            activePointerId = -1;

            if (dragging)
            {
                dragging = false;
                int commitCol = -1;
                if (!canceled && TryProjectToDragPlane(screenPos, out Vector3 endWorld))
                {
                    float localY = endWorld.y - CameraDirector3D.BoardWorldOrigin.y;
                    if (localY >= -0.55f)
                    {
                        int c = stage.GetNearestValidColumn(endWorld.x);
                        if (c >= 0 && stage.BoardLogic != null && stage.BoardLogic.CanPlay(c))
                            commitCol = c;
                    }
                }
                stage.EndDragHeld(commitCol);
                return;
            }

            if (canceled) return;

            // 单点极速模式
            if (startedOnHook)
            {
                stage.OnHookClicked?.Invoke();
                return;
            }

            Camera cam = ActiveCam();
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(screenPos);
            if (!stage.TryPickColumnOrCell(ray, out int col, out int row))
            {
                col = pressCol;
                row = pressRow;
            }
            if (col < 0) return;

            if (stage.PickMode)
                stage.OnItemClicked?.Invoke(col, row);
            else
                stage.OnColumnClicked?.Invoke(col);
        }

        void CancelDrag()
        {
            pointerActive = false;
            activePointerId = -1;
            if (dragging)
            {
                dragging = false;
                stage?.EndDragHeld(-1);
            }
        }

        bool TryProjectToDragPlane(Vector2 screenPos, out Vector3 worldPos)
        {
            worldPos = Vector3.zero;
            Camera cam = ActiveCam();
            if (cam == null || stage == null) return false;
            Ray ray = cam.ScreenPointToRay(screenPos);
            float z = stage.GetDragPlaneZ();
            if (Mathf.Abs(ray.direction.z) < 0.0001f) return false;
            float t = (z - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            worldPos = ray.origin + ray.direction * t;
            return true;
        }

        static Camera ActiveCam()
        {
            return CameraDirector3D.Instance != null && CameraDirector3D.Instance.Camera != null
                ? CameraDirector3D.Instance.Camera
                : Camera.main;
        }

        static bool IsBlockedByUiButton(Vector2 screenPos)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (cachedPed == null) cachedPed = new PointerEventData(es);
            cachedPed.position = screenPos;
            UiRayHits.Clear();
            es.RaycastAll(cachedPed, UiRayHits);
            for (int i = 0; i < UiRayHits.Count; i++)
            {
                GameObject hitGo = UiRayHits[i].gameObject;
                if (hitGo == null) continue;
                // 任意 UI 按钮（暂停/道具/加步广告/弹窗）或遮罩层（Pause/Fail）均阻止穿透到 3D 棋盘
                if (hitGo.GetComponentInParent<Selectable>() != null)
                    return true;
                string n = hitGo.name;
                if (n == "Pause" || n == "Fail" || n == "Board")
                    return true;
            }
            return false;
        }
    }
}
