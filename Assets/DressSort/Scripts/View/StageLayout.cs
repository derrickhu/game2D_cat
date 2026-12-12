using UnityEngine;

namespace DressSort
{
    // Width-first design coordinates, relative to the safe area. Row count is
    // an input, never a consequence of how many sprites happen to fit.
    public readonly struct StageLayout
    {
        public readonly float Pitch, Size, Step, HeldSize, RailY, HoldY, LaneWidth;
        public readonly int Columns;
        public const float PinHeight = 72f;
        public const float DockTop = 276f;

        public StageLayout(int columns, int rows, float availableHeight)
        {
            Columns = Mathf.Max(1, columns);
            rows = Mathf.Max(1, rows);
            Pitch = Mathf.Min(280f, 982f / Columns);
            HoldY = Mathf.Clamp(availableHeight * .242f, 435f, 542f);
            float ceiling = Mathf.Min(Columns == 3 ? 215f : Columns == 4 ? 202f : 175f, Pitch * .945f);
            float room = Mathf.Max(1f, availableHeight - HoldY - 150f - 226f - PinHeight);
            Size = Mathf.Min(ceiling, room / (1f + (rows - 1) * .89f));
            // Keep space between adjacent outlines before resorting to overlap.
            Step = Mathf.Min(Size * 1.06f, (room - Size) / Mathf.Max(1, rows - 1));
            HeldSize = Mathf.Clamp(Size * 1.34f, 179f, 236f);
            LaneWidth = Mathf.Min(Pitch - 5f, Size + 16f);
            float spare = room - Size - Step * (rows - 1);
            RailY = 226f + Mathf.Max(0f, spare) * .42f;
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
