using System;
using System.Collections.Generic;
using UIPlus.Hangar;
using Box = UIPlus.Hangar.PylonLayout.Box;
using Slot = UIPlus.Hangar.PylonMarkers.Slot;

namespace DawnVisualPack
{
    internal static class HangarPylonPlacement
    {
        internal static PylonSide ResolveSide(float dx, float dy, float scale, PylonSide previous)
        {
            // Enter the middle band before using its vertical positions, and leave it
            // by a wider margin. Small changes beside the aircraft centre stay on one side.
            float enter = 16f * scale;
            if (previous == PylonSide.Left && dx < -enter) return previous;
            if (previous == PylonSide.Right && dx > enter) return previous;
            float exit = 45f * scale;
            if (dx < -exit) return PylonSide.Left;
            if (dx > exit) return PylonSide.Right;

            float vertical = 24f * scale;
            if (previous == PylonSide.Above && dy >= -vertical) return previous;
            if (previous == PylonSide.Below && dy <= vertical) return previous;
            return dy >= 0f ? PylonSide.Above : PylonSide.Below;
        }

        internal static bool UseLeftColumn(float x, float centre, float scale, Slot slot)
        {
            float offset = x - centre;
            float margin = 32f * scale;
            bool left = slot.ColumnSide == PylonSide.Left ? offset <= margin
                : slot.ColumnSide == PylonSide.Right ? offset < -margin : offset < 0f;
            slot.ColumnSide = left ? PylonSide.Left : PylonSide.Right;
            return left;
        }

        internal static bool PlaceNear(Box desired, Box onSide, Box safe, IReadOnlyList<Box> obstacles,
            IReadOnlyList<Box> placed, float gap, Slot slot)
        {
            if (desired.Width < 15f * gap) return false;

            float tolerance = 8f * gap;
            if (slot.NearPlaced && slot.NearLastSide == slot.Side &&
                Math.Abs(desired.X - slot.NearReference.X) <= tolerance &&
                Math.Abs(desired.Y - slot.NearReference.Y) <= tolerance &&
                Math.Abs(desired.Width - slot.NearReference.Width) <= gap &&
                Math.Abs(desired.Height - slot.NearReference.Height) <= gap &&
                PylonLayout.Fits(slot.NearBox, safe, obstacles, placed, gap))
                return true;

            if (!PylonLayout.TryNear(desired, onSide, obstacles, placed, gap, out var target) &&
                !PylonLayout.TryNear(desired, safe, obstacles, placed, gap, out target))
                return false;

            slot.NearBox = target;
            slot.NearLastSide = slot.Side;
            slot.NearReference = desired;
            return true;
        }
    }
}
