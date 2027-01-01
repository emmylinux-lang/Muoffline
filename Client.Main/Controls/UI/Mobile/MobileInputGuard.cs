#nullable enable
using System.Collections.Generic;
using Client.Main.Scenes;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Centralized per-pointer and per-frame touch/mouse consumption guard for mobile UI.
    /// When a modal, popup, dropdown, keypad, or close button consumes or closes on a pointer,
    /// that pointer remains blocked until physically released so lower HUD controls, minimap,
    /// joystick, or the 3D world never receive the same tap or simulated click.
    /// </summary>
    public static class MobileInputGuard
    {
        private static readonly HashSet<int> s_blockedTouchIds = new();
        private static readonly List<int> s_pruneScratch = new(8);
        private static bool s_blockMouseUntilRelease;
        private static bool s_frameConsumed;
        private static int s_lastActiveTouchCount;

        /// <summary>
        /// True if any UI layer consumed pointer input during the current frame.
        /// </summary>
        public static bool IsFrameConsumed => s_frameConsumed;

        /// <summary>
        /// True if mouse fallback clicks should be ignored until the left button is released.
        /// </summary>
        public static bool IsMouseBlocked => s_frameConsumed || s_blockMouseUntilRelease;

        /// <summary>
        /// Call once at the start of each frame before UI controls update.
        /// Resets the per-frame flag and releases blocked touch IDs that are no longer down.
        /// </summary>
        public static void BeginFrame(TouchCollection touches, bool mouseLeftDown)
        {
            s_frameConsumed = false;
            s_lastActiveTouchCount = touches.Count;

            if (!mouseLeftDown)
            {
                s_blockMouseUntilRelease = false;
            }

            if (s_blockedTouchIds.Count == 0)
                return;

            if (touches.Count == 0)
            {
                s_blockedTouchIds.Clear();
                return;
            }

            s_pruneScratch.Clear();
            foreach (int id in s_blockedTouchIds)
            {
                bool stillDown = false;
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchLocation t = touches[i];
                    if (t.Id == id && (t.State == TouchLocationState.Pressed || t.State == TouchLocationState.Moved))
                    {
                        stillDown = true;
                        break;
                    }
                }

                if (!stillDown)
                {
                    s_pruneScratch.Add(id);
                }
            }

            for (int i = 0; i < s_pruneScratch.Count; i++)
            {
                s_blockedTouchIds.Remove(s_pruneScratch[i]);
            }
        }

        /// <summary>
        /// Returns true if the specified touch ID is blocked this frame or until finger release.
        /// </summary>
        public static bool IsTouchBlocked(int touchId)
            => s_frameConsumed || s_blockedTouchIds.Contains(touchId);

        /// <summary>
        /// Marks the current frame as consumed by UI so no lower control or world action runs.
        /// </summary>
        public static void ConsumeFrame(BaseScene? scene = null)
        {
            s_frameConsumed = true;
            scene?.SetMouseInputConsumed();
        }

        /// <summary>
        /// Blocks the given touch ID until released and consumes the current frame.
        /// </summary>
        public static void ConsumeTouchUntilRelease(int touchId, BaseScene? scene = null)
        {
            s_blockedTouchIds.Add(touchId);
            s_frameConsumed = true;
            scene?.SetMouseInputConsumed();
        }

        /// <summary>
        /// Blocks mouse fallback input until left button is released and consumes the current frame.
        /// </summary>
        public static void ConsumeMouseUntilRelease(BaseScene? scene = null)
        {
            s_blockMouseUntilRelease = true;
            s_frameConsumed = true;
            scene?.SetMouseInputConsumed();
        }

        /// <summary>
        /// Blocks all currently active touches and mouse fallback until released, and consumes the current frame.
        /// Ideal when closing any modal, popup, keypad, or dropdown via button release or dismissal.
        /// </summary>
        public static void ConsumeAllActivePointersUntilRelease(BaseScene? scene = null)
        {
            s_frameConsumed = true;
            s_blockMouseUntilRelease = true;
            scene?.SetMouseInputConsumed();

            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            for (int i = 0; i < touches.Count; i++)
            {
                s_blockedTouchIds.Add(touches[i].Id);
            }

            if (s_lastActiveTouchCount > 0 && MuGame.Instance != null)
            {
                TouchCollection raw = MuGame.Instance.RawTouch;
                for (int i = 0; i < raw.Count; i++)
                {
                    s_blockedTouchIds.Add(raw[i].Id);
                }
            }
        }

        /// <summary>
        /// Helper returning true when a touch is actively held down (Pressed or Moved).
        /// </summary>
        public static bool IsTouchDown(in TouchLocation touch)
            => touch.State == TouchLocationState.Pressed || touch.State == TouchLocationState.Moved;

        /// <summary>
        /// Helper returning true when a tracked touch ID is still active (Pressed or Moved) in the collection.
        /// </summary>
        public static bool TryFindActiveTouch(TouchCollection touches, int touchId, out TouchLocation found)
        {
            for (int i = 0; i < touches.Count; i++)
            {
                TouchLocation t = touches[i];
                if (t.Id == touchId && IsTouchDown(in t))
                {
                    found = t;
                    return true;
                }
            }

            found = default;
            return false;
        }
    }
}
