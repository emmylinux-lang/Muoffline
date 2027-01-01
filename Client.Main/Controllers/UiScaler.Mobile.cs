using System;
using Client.Main.Controllers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Client.Main.Controllers
{
    public static partial class UiScaler
    {
        public static Matrix GetNativeUiTransform(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed || ActualSize.X <= 0 || ActualSize.Y <= 0)
                return Matrix.Identity;

            var vp = gd.Viewport;
            if (vp.Width == ActualSize.X && vp.Height == ActualSize.Y)
                return Matrix.Identity;

            var gm = GraphicsManager.Instance;
            if (gm?.MainRenderTarget != null && !gm.MainRenderTarget.IsDisposed &&
                vp.Width == gm.MainRenderTarget.Width && vp.Height == gm.MainRenderTarget.Height)
            {
                float sx = (float)vp.Width / ActualSize.X;
                float sy = (float)vp.Height / ActualSize.Y;
                return Matrix.CreateScale(sx, sy, 1f);
            }

            return Matrix.Identity;
        }

        public static Rectangle ScaleToRenderTarget(Rectangle actualRect, GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed || ActualSize.X <= 0 || ActualSize.Y <= 0)
                return actualRect;

            var vp = gd.Viewport;
            if (vp.Width == ActualSize.X && vp.Height == ActualSize.Y)
                return actualRect;

            var gm = GraphicsManager.Instance;
            if (gm?.MainRenderTarget != null && !gm.MainRenderTarget.IsDisposed &&
                vp.Width == gm.MainRenderTarget.Width && vp.Height == gm.MainRenderTarget.Height)
            {
                float sx = (float)vp.Width / ActualSize.X;
                float sy = (float)vp.Height / ActualSize.Y;
                int x = (int)MathF.Floor(actualRect.X * sx);
                int y = (int)MathF.Floor(actualRect.Y * sy);
                int r = (int)MathF.Ceiling(actualRect.Right * sx);
                int b = (int)MathF.Ceiling(actualRect.Bottom * sy);
                return new Rectangle(x, y, Math.Max(0, r - x), Math.Max(0, b - y));
            }

            return actualRect;
        }
    }
}
