using System;
using Client.Main.Controls.UI.Mobile;
using Microsoft.Xna.Framework;

namespace Client.Main.Controls.UI.Game
{
    public partial class NpcShopControl
    {
        private bool _mobileDockedMode;
        public bool MobileDockedMode => _mobileDockedMode;

        public void ConfigureMobileDockedMode()
        {
            _mobileDockedMode = true;
            Align = Models.ControlAlign.None;
            InventoryFrameArt.Preload();
        }

        public void ClearSelection()
        {
            // Selection clearing hook for docked Mobile inventory/shop pairing.
        }

        public static Rectangle ComputeMobileActualBounds(Point virtualSize)
        {
            Rectangle bag = MobileInventoryPanel.ComputeActualBounds(virtualSize);
            int gap = Math.Max(4, (int)MathF.Round(bag.Width * 0.016f));
            int x = Math.Max(6, bag.X - bag.Width - gap);
            return new Rectangle(x, bag.Y, bag.Width, bag.Height);
        }
    }
}
