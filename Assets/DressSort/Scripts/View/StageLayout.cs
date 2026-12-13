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
            Pitch = Mathf.Min(Columns == 3 ? 250f : Columns == 4 ? 222f : Columns == 5 ? 186f : 280f, 982f / Columns);
            // Match the airy, delicate 19.5:9 8x8 proportion across all column/row counts
            // and always reserve generous breathing space above the held dress & temp hook.
            float heightScale = Mathf.Clamp(availableHeight / 2161f, 0.80f, 1.0f);
            float ratio = Mathf.Lerp(0.90f, 1.0f, (heightScale - 0.80f) / 0.20f);
            HoldY = Mathf.Clamp(availableHeight * .226f, 408f, 515f);
            float colCap = Columns <= 3 ? 152f
                : Columns == 4 ? 140f
                : Columns == 5 ? 128f
                : Columns == 6 ? 118f
                : Columns == 7 ? 112f
                : 108f;
            float ceiling = Mathf.Min(colCap * ratio, Pitch * .88f);
            float airGap = Mathf.Clamp(availableHeight * .086f, 142f, 178f);
            float room = Mathf.Max(1f, availableHeight - HoldY - (96f + airGap) - 226f - PinHeight);
            Size = Mathf.Min(ceiling, room / (1f + (rows - 1) * 1.04f));
            // Keep clean horizontal & vertical separation between adjacent outlines (zero overlap).
            Step = Mathf.Min(Size * 1.06f, (room - Size) / Mathf.Max(1, rows - 1));
            HeldSize = Mathf.Clamp(Size * 1.48f, 162f, 192f);
            LaneWidth = Mathf.Min(Pitch - 9f, Size + 14f);
            float spare = room - Size - Step * (rows - 1);
            RailY = 226f + Mathf.Max(0f, spare) * .45f;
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
