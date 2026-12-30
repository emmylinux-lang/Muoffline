using System;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Common
{
    /// <summary>
    /// Tracks a vertical touch/mouse swipe starting inside a row-indexed list until release,
    /// even when the pointer leaves the list bounds.
    /// </summary>
    public sealed class RowDragScroll
    {
        private const int DefaultDragThresholdPixels = 8;

        private int _originY;
        private bool _tracking;
        private bool _dragged;

        /// <summary>
        /// Advances drag state. Returns true while dragging AND on the release frame of a drag
        /// so finishing a scroll gesture can never accidentally activate a list row.
        /// </summary>
        public bool Update(bool pressed, bool down, Point position, bool canStart, int rowHeight, out int rows, int dragThreshold = DefaultDragThresholdPixels)
        {
            rows = 0;
            if (rowHeight <= 0)
                return false;

            if (pressed)
            {
                _tracking = canStart;
                _dragged = false;
                _originY = position.Y;
            }

            if (!_tracking)
                return false;

            int delta = _originY - position.Y;
            if (Math.Abs(delta) >= Math.Max(1, dragThreshold))
                _dragged = true;

            if (_dragged)
            {
                rows = (int)MathF.Round(delta / (float)rowHeight);
                _originY -= rows * rowHeight;
            }

            if (!down)
                _tracking = false;

            return _dragged;
        }

        public void Reset()
        {
            _tracking = false;
            _dragged = false;
            _originY = 0;
        }

        public bool Update(in Client.Main.Controls.UI.Ornate.OrnatePointer pointer, bool canStart, int rowHeight, out int rows)
            => Update(pointer.Pressed, pointer.Down, pointer.Position, canStart, rowHeight, out rows);
    }
}
