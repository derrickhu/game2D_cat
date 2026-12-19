using UnityEngine;

namespace DressSort
{
    // Width-first design coordinates, relative to the safe area. Row count is
    // an input, never a consequence of how many sprites happen to fit.
    public readonly struct StageLayout
    {
        public readonly float Pitch, Size, Step, HeldSize, RailY, HoldY, LaneWidth;
        public readonly int Columns;
        public const float PinHeight = 56f;
        public const float DockTop = 200f;

        public StageLayout(int columns, int rows, float availableHeight)
        {
            Columns = Mathf.Max(1, columns);
            rows = Mathf.Max(1, rows);
            Pitch = Mathf.Min(Columns == 3 ? 258f : Columns == 4 ? 222f : Columns == 5 ? 182f : 280f, 944f / Columns);
            // Keep the live character room and dock stable. Spend extra height
            // on larger garments up to the lane width, then on row spacing.
            float heightScale = Mathf.Clamp(availableHeight / 2161f, 0.80f, 1.0f);
            float ratio = Mathf.Lerp(0.92f, 1.0f, (heightScale - 0.80f) / 0.20f);
            HoldY = Mathf.Clamp(availableHeight * .168f, 300f, 368f);
            float topZone = Mathf.Clamp(availableHeight * .224f, 362f, 484f);
            float colCap = Columns <= 3 ? 177f
                : Columns == 4 ? 160f
                : Columns == 5 ? 146f
                : Columns == 6 ? 132f
                : Columns == 7 ? 120f
                : 109f;
            float ceiling = Mathf.Min(colCap * ratio, Pitch - 14.2f);
            float airGap = Mathf.Clamp(availableHeight * .076f, 142f, 168f);
            float room = Mathf.Max(1f, availableHeight - HoldY - (92f + airGap) - topZone - PinHeight);
            Size = Mathf.Min(ceiling, room / (1f + (rows - 1) * 1.03f));
            Step = Mathf.Min(Size * 1.09f, (room - Size) / Mathf.Max(1, rows - 1));
            HeldSize = Mathf.Clamp(Size * 1.44f, 152f, 184f);
            LaneWidth = Mathf.Min(Pitch - 10f, Size + 14f);
            RailY = topZone;
        }

        public float X(int column) => (column - (Columns - 1) * .5f) * Pitch;

        public int ColumnAt(float x)
        {
            int c = Mathf.FloorToInt(x / Pitch + Columns * .5f);
            return c >= 0 && c < Columns ? c : -1;
        }

        public int RowAt(float offsetFromFirstCentre, int count) =>
            Mathf.Clamp(Mathf.FloorToInt(offsetFromFirstCentre / Step + .5f), 0, count - 1);
    }
}
