using System;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed class DPT_ResponsiveRowLayout
    {
        internal readonly float width;
        internal float used;
        private float previousRightMargin;
        internal float Occupied => used + previousRightMargin;
        internal DPT_ResponsiveRowLayout(float width) => this.width = Math.Max(1f, width);

        internal readonly struct PaletteHeaderPlan
        {
            internal readonly bool buttonsBelow;
            internal readonly bool stackButtons;
            internal PaletteHeaderPlan(float availableWidth, float titleWidth, float addWidth, float folderWidth)
            {
                buttonsBelow = titleWidth + addWidth + folderWidth + 16f > availableWidth;
                stackButtons = addWidth + folderWidth + 6f > availableWidth;
            }
            internal int RowCount => 1 + (buttonsBelow ? 1 : 0) + (stackButtons ? 1 : 0);
        }

        internal bool Add(float requestedWidth, out float fittedWidth) => Add(requestedWidth, 0f, 0f, out fittedWidth);
        internal bool Add(float requestedWidth, float leftMargin, float rightMargin, out float fittedWidth)
        {
            leftMargin = Math.Max(0f, leftMargin);
            rightMargin = Math.Max(0f, rightMargin);
            fittedWidth = Math.Min(Math.Max(1f, width - leftMargin - rightMargin), Math.Max(1f, (float)Math.Ceiling(requestedWidth)));
            float gap = used > 0f ? Math.Max(previousRightMargin, leftMargin) : leftMargin;
            bool wrap = used > 0f && used + gap + fittedWidth + rightMargin > width;
            if (wrap) { used = 0f; gap = leftMargin; }
            used += gap + fittedWidth;
            previousRightMargin = rightMargin;
            return wrap;
        }
    }
}
