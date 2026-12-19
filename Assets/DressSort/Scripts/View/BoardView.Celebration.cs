using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    public partial class BoardView
    {
        // A finish has a short accent and a quiet loop. Only the accent delays
        // the finale or suppresses the unrelated hint on unsolved columns.
        const float SwayDuration = .76f;
        sealed class ColumnSway
        {
            public int column;
            public float elapsed;
            public HemShimmer shimmer;
            public bool active;
        }

        readonly List<ColumnSway> finishes = new List<ColumnSway>(8);
        float breezeTime;

        bool IsCelebrating
        {
            get
            {
                foreach (var state in finishes)
                    if (state.active && state.elapsed < SwayDuration) return true;
                return false;
            }
        }

        void Celebrate(int column)
        {
            combo = moveCount - lastClearMove <= 2 ? combo + 1 : 1;
            lastClearMove = moveCount;
            Sfx.Play(SfxId.BoardFinish1 + Mathf.Clamp(combo - 1, 0, 3));
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            BeginCelebration(column);
        }

        void SyncSolvedMotion(int column, bool solved)
        {
            if (!solved || pickMode)
            {
                if (column < finishes.Count) EndCelebration(finishes[column]);
                return;
            }
            // A restored board (undo, resume, layout change) already earned
            // its checkmarks. Resume the breeze without replaying the reward.
            if (column >= finishes.Count || !finishes[column].active)
                BeginCelebration(column, false);
        }

        ColumnSway BeginCelebration(int column, bool accent = true)
        {
            while (finishes.Count <= column)
                finishes.Add(new ColumnSway { column = finishes.Count });
            var state = finishes[column];
            EndCelebration(state);
            state.active = true;
            state.elapsed = accent ? 0f : SwayDuration + .3f;

            // Release the landing springs before the shared downbeat. The hand
            // and an incoming move keep their own normal simulation budget.
            var items = laneItems[column];
            foreach (var item in items)
            {
                StopSquish(item.rectTransform);
                if (item is DrapedDress dress && movingDresses.Remove(dress)) dress.Rest();
            }

            if (state.shimmer == null)
            {
                var rt = UiKit.Rect(root, "HemGlint", new Vector2(.5f, 1f), Vector2.zero, Vector2.one);
                state.shimmer = rt.gameObject.AddComponent<HemShimmer>();
                state.shimmer.raycastTarget = false;
                state.shimmer.sprite = Ui3DKits.GetSprite("hem_twinkle");
            }
            state.shimmer.Begin(SlotPosition(column, 0), items.Count, layout.Step, layout.Size);
            if (!accent) SampleBreeze(state);
            return state;
        }

        void TickCelebration()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || finishes.Count == 0 || (!Busy && AllowIdle != null && !AllowIdle())) return;
            float previous = breezeTime;
            breezeTime += dt;
            // Sample the slow fabric and glints together at most 30 times/s.
            bool sample = (int)(previous * 30f) != (int)(breezeTime * 30f);
            foreach (var state in finishes)
            {
                if (!state.active) continue;
                if (state.elapsed < SwayDuration && !board.IsColumnSolved(state.column))
                {
                    EndCelebration(state);
                    continue;
                }
                if (state.elapsed + dt < SwayDuration)
                    AdvanceCelebration(state, dt);
                else
                {
                    state.elapsed += dt;
                    if (sample) SampleBreeze(state);
                }
            }
        }

        void SampleBreeze(ColumnSway state)
        {
            int c = state.column;
            var items = laneItems[c];
            float fade = Mathf.SmoothStep(0, 1, (state.elapsed - SwayDuration) / .22f);
            float amplitude = Mathf.Min(.28f, 1.55f * (layout.Pitch / layout.Size - 1f)) * fade;
            // The same breeze passes down a column. Keep neighbouring columns
            // slightly out of phase so a full wardrobe doesn't rock as a block.
            float phase = breezeTime * (2.42f + (c % 3) * .16f) + c * 1.87f;
            for (int i = 0; i < items.Count; i++)
            {
                if (!(items[i] is DrapedDress dress) || !BoardDresses.Contains(dress.sprite)) continue;
                float angle = phase - i * .19f;
                float swing = Mathf.Sin(angle) + .14f * Mathf.Sin(2f * angle + .62f);
                float lift = .53f - .38f * Mathf.Cos(2f * angle - .5f);
                dress.Breeze(swing * amplitude, lift * amplitude);
            }
            state.shimmer.Sample(state.elapsed, breezeTime, c);
        }

        void AdvanceCelebration(ColumnSway state, float dt)
        {
            int c = state.column;
            var items = laneItems[c];
            // Push right, then left a little less. Below the waist the existing
            // hip / pleat / hem springs carry the motion back to rest. Narrow
            // the swing on dense racks so adjacent silhouettes stay separate.
            float amplitude = Mathf.Min(.80f, 4f * (layout.Pitch / layout.Size - 1f));
            while (dt > 0)
            {
                float step = Mathf.Min(dt, 1f / 30f);
                dt -= step;
                state.elapsed += step;
                float u = Mathf.Clamp01(state.elapsed / .45f);
                float swing = Mathf.Sin(2 * Mathf.PI * u) * (1f - .66f * u) * amplitude;
                float lift = Mathf.Abs(swing) * .55f;
                foreach (var item in items)
                {
                    if (!(item is DrapedDress dress) || !BoardDresses.Contains(dress.sprite)) continue;
                    dress.Pull(swing, lift, -.48f * swing);
                    dress.Step(step);
                }
            }

            state.shimmer.Sample(state.elapsed, breezeTime, c);
        }

        void EndCelebration(ColumnSway state)
        {
            if (!state.active) return;
            foreach (var item in laneItems[state.column])
                if (item is DrapedDress dress && dress) dress.Rest();
            if (state.shimmer) state.shimmer.gameObject.SetActive(false);
            state.active = false;
        }

        void ResetCelebration()
        {
            foreach (var state in finishes) EndCelebration(state);
        }

        public void DebugTriggerColumnClearFx(int column)
        {
            if (board == null || column < 0 || column >= laneItems.Count) return;
            AdvanceCelebration(BeginCelebration(column), .21f);
        }
    }
}
