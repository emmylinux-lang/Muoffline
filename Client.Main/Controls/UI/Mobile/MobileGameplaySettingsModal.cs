#nullable enable
using System;
using System.Collections.Generic;
using Client.Main.Configuration;
using Client.Main.Controllers;
using Client.Main.Core.Client;
using Client.Main.Graphics;
using Client.Main.Helpers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Mobile "Lối chơi" Settings modal matching the mobile HUB theme.
    /// Provides 3 tabs (Giao diện, Âm thanh, Đồ họa), true clipped vertical scrolling
    /// with per-tab scroll memory, full Vietnamese localization, immediate live apply,
    /// and persistent configuration via <see cref="GameSettingsStore"/> and MU Helper hunt range.
    /// </summary>
    public sealed class MobileGameplaySettingsModal : GameControl
    {
        public event Action? Closed;

        public Func<int>? GetHuntRange { get; set; }
        public Action<int>? SetHuntRange { get; set; }

        private enum SettingsTab
        {
            Hud = 0,
            Audio = 1,
            Graphics = 2
        }

        private enum RowKind
        {
            Toggle,
            Stepper,
            Segmented,
            Caption
        }

        private enum HitKind
        {
            None,
            Tab,
            Toggle,
            StepDec,
            StepInc,
            Segment,
            Close,
            GmStudio
        }

        private readonly struct HitResult
        {
            public readonly HitKind Kind;
            public readonly int RowIndex;
            public readonly int OptionIndex;

            public HitResult(HitKind kind, int rowIndex = -1, int optionIndex = 0)
            {
                Kind = kind;
                RowIndex = rowIndex;
                OptionIndex = optionIndex;
            }

            public static HitResult None => new(HitKind.None);
        }

        private sealed class SettingsRow
        {
            public RowKind Kind;
            public string Label = string.Empty;
            public string? SubCaption;
            public bool ToggleValue;
            public string ValueText = string.Empty;
            public bool CanDec = true;
            public bool CanInc = true;
            public string[] Options = Array.Empty<string>();
            public bool[] OptionEnabled = Array.Empty<bool>();
            public int SelectedOption;
            public string Id = string.Empty;
            public Rectangle RowRect;
            public Rectangle ControlRect;
            public Rectangle DecRect;
            public Rectangle ValRect;
            public Rectangle IncRect;
            public Rectangle[] SegRects = Array.Empty<Rectangle>();
        }

        private static readonly RasterizerState ScissorRasterizer = new()
        {
            CullMode = CullMode.None,
            ScissorTestEnable = true
        };

        private static readonly Color ModalPanelBg = Color.FromNonPremultiplied(10, 9, 8, 234);
        private static readonly Color ModalOuterBorder = Color.FromNonPremultiplied(112, 92, 48, 210);
        private static readonly Color TabActiveBg = MobileHudTheme.PanelBgActive;
        private static readonly Color TabActiveBorder = MobileHudTheme.GoldText;
        private static readonly Color TabInactiveBg = Color.FromNonPremultiplied(20, 18, 16, 224);
        private static readonly Color TabInactiveBorder = Color.FromNonPremultiplied(68, 62, 50, 180);
        private static readonly Color RowBg = Color.FromNonPremultiplied(18, 16, 14, 215);
        private static readonly Color RowBorder = Color.FromNonPremultiplied(54, 48, 38, 190);
        private static readonly Color StepperBg = Color.FromNonPremultiplied(22, 20, 18, 238);
        private static readonly Color StepperBgPressed = Color.FromNonPremultiplied(48, 42, 30, 245);
        private static readonly Color StepperBorder = Color.FromNonPremultiplied(96, 82, 52, 200);
        private static readonly Color ToggleOnBg = Color.FromNonPremultiplied(16, 56, 28, 242);
        private static readonly Color ToggleOffBg = Color.FromNonPremultiplied(56, 18, 20, 242);
        private static readonly Color SegDisabledBg = Color.FromNonPremultiplied(24, 24, 26, 170);
        private static readonly Color SegDisabledBorder = Color.FromNonPremultiplied(56, 56, 62, 160);
        private static readonly Color FooterBtnBg = Color.FromNonPremultiplied(20, 18, 15, 240);
        private static readonly Color FooterBtnBgPressed = Color.FromNonPremultiplied(46, 38, 24, 248);
        private static readonly Color FooterBtnBorder = MobileHudTheme.GoldDim;
        private static readonly Color ScrollTrackBg = Color.FromNonPremultiplied(26, 24, 20, 160);
        private static readonly Color ScrollThumbBg = Color.FromNonPremultiplied(204, 170, 88, 215);

        private readonly List<SettingsRow> _rows = new(20);
        private readonly float[] _scrollOffsets = new float[3];
        private SettingsTab _activeTab = SettingsTab.Hud;

        private Rectangle _pPanel;
        private Rectangle _pTitleRect;
        private readonly Rectangle[] _pTabs = new Rectangle[3];
        private Rectangle _pBodyViewport;
        private Rectangle _pScrollTrack;
        private Rectangle _pScrollThumb;
        private Rectangle _pCloseBtn;
        private Rectangle _pGmStudioBtn;

        private float _contentHeight;
        private float _maxScroll;
        private float _scale = 1f;

        private bool _wasPointerDown;
        private int? _activeTouchId;
        private Point _pointerDownPt;
        private Point _lastPointerPt;
        private bool _isDraggingScroll;
        private bool _pointerStartedInBody;
        private float _dragStartScrollOffset;
        private HitResult _pressedHit = HitResult.None;
        private int _lastPrevWheelValue;
        private bool _wheelInitialized;

        public MobileGameplaySettingsModal()
        {
            Visible = false;
            Interactive = true;
        }

        public void Open()
        {
            Visible = true;
            _wasPointerDown = false;
            _activeTouchId = null;
            _isDraggingScroll = false;
            _pointerStartedInBody = false;
            _pressedHit = HitResult.None;
            _wheelInitialized = false;
            RebuildRows();
            BringToFront();
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
        }

        public void Close()
        {
            if (!Visible)
                return;

            Visible = false;
            _wasPointerDown = false;
            _activeTouchId = null;
            _isDraggingScroll = false;
            _pointerStartedInBody = false;
            _pressedHit = HitResult.None;

            GameSettingsStore.Save(GameSettingsStore.Current);
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            Closed?.Invoke();
        }

        public void Toggle()
        {
            if (Visible)
                Close();
            else
                Open();
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            base.Update(gameTime);

            ComputeLayout();
            HandleMouseWheel();
            ProcessPointerInput();

            MobileInputGuard.ConsumeFrame(Scene);
            Scene?.SetMouseInputConsumed();
        }

        private void ComputeLayout()
        {
            Vector2 actualSize = UiScaler.ActualSize.ToVector2();
            if (actualSize.X <= 0 || actualSize.Y <= 0)
                return;

            Vector2 vs = UiScaler.VirtualSize.ToVector2();
            MobileHudMetrics.SafeInsets safe = MobileHudMetrics.GetSafeInsets(vs);
            Rectangle safeActual = UiScaler.ToActual(new Rectangle(
                (int)MathF.Ceiling(safe.Left),
                (int)MathF.Ceiling(safe.Top),
                Math.Max(100, (int)MathF.Floor(vs.X - safe.Left - safe.Right)),
                Math.Max(100, (int)MathF.Floor(vs.Y - safe.Top - safe.Bottom))));

            float bottomStripVirt = global::Client.Main.Controls.UI.Game.Hud.ExperienceBarControl.GetBarHeight(vs) +
                                    MobileHudMetrics.RefY(vs, MobileHudMetrics.BottomInfoStripRefHeight);
            int bottomStripPx = Math.Max(0, UiScaler.ToActual(new Rectangle(0, 0, 10, (int)MathF.Ceiling(bottomStripVirt))).Height);

            int safeLeft = Math.Max(8, safeActual.X);
            int safeRight = Math.Min((int)actualSize.X - 8, safeActual.Right);
            int safeTop = Math.Max(8, safeActual.Y);
            int safeBottom = Math.Min((int)actualSize.Y - 6, Math.Min(safeActual.Bottom, (int)actualSize.Y - bottomStripPx - 4));

            float scale = Math.Clamp(actualSize.Y / 1080f, 0.55f, 1.85f);
            _scale = scale;

            int pad = Math.Max(10, (int)MathF.Round(16 * scale));
            int availW = Math.Max(300, safeRight - safeLeft - pad * 2);
            int availH = Math.Max(260, safeBottom - safeTop - pad * 2);

            int modalW = Math.Clamp((int)MathF.Round(MathF.Min(availW, 920 * scale)), 300, availW);
            int modalH = Math.Clamp((int)MathF.Round(MathF.Min(availH, 860 * scale)), 260, availH);

            int modalX = safeLeft + Math.Max(0, (safeRight - safeLeft - modalW) / 2);
            int modalY = safeTop + Math.Max(0, (safeBottom - safeTop - modalH) / 2);
            _pPanel = new Rectangle(modalX, modalY, modalW, modalH);

            int innerPad = Math.Max(14, (int)MathF.Round(22 * scale));
            int titleH = Math.Max(34, (int)MathF.Round(48 * scale));
            _pTitleRect = new Rectangle(_pPanel.X + innerPad, _pPanel.Y + Math.Max(10, (int)MathF.Round(14 * scale)), _pPanel.Width - innerPad * 2, titleH);

            int tabY = _pTitleRect.Bottom + Math.Max(8, (int)MathF.Round(10 * scale));
            int tabH = Math.Max(40, (int)MathF.Round(52 * scale));
            int tabGap = Math.Max(8, (int)MathF.Round(12 * scale));
            int tabsAreaW = _pPanel.Width - innerPad * 2;
            int tabW = Math.Max(80, (tabsAreaW - tabGap * 2) / 3);
            for (int i = 0; i < 3; i++)
            {
                int w = i == 2 ? (tabsAreaW - (tabW + tabGap) * 2) : tabW;
                _pTabs[i] = new Rectangle(_pPanel.X + innerPad + i * (tabW + tabGap), tabY, w, tabH);
            }

            int footerH = Math.Max(46, (int)MathF.Round(58 * scale));
            int footerBottomPad = Math.Max(12, (int)MathF.Round(16 * scale));
            int footerY = _pPanel.Bottom - footerBottomPad - footerH;
            bool showGmBtn = MuGame.PlatformGmStudioHandler != null;
            if (showGmBtn)
            {
                int gap = Math.Max(10, (int)MathF.Round(16 * scale));
                int btnW = Math.Clamp((int)MathF.Round(240 * scale), 130, (tabsAreaW - gap) / 2);
                int totalW = btnW * 2 + gap;
                int startX = _pPanel.X + (_pPanel.Width - totalW) / 2;
                _pGmStudioBtn = new Rectangle(startX, footerY, btnW, footerH);
                _pCloseBtn = new Rectangle(startX + btnW + gap, footerY, btnW, footerH);
            }
            else
            {
                _pGmStudioBtn = Rectangle.Empty;
                int closeW = Math.Clamp((int)MathF.Round(260 * scale), 150, tabsAreaW);
                _pCloseBtn = new Rectangle(
                    _pPanel.X + (_pPanel.Width - closeW) / 2,
                    footerY,
                    closeW,
                    footerH);
            }

            int bodyTop = tabY + tabH + Math.Max(10, (int)MathF.Round(14 * scale));
            int bodyBottom = _pCloseBtn.Y - Math.Max(10, (int)MathF.Round(14 * scale));
            int scrollW = Math.Max(6, (int)MathF.Round(8 * scale));
            int scrollGap = Math.Max(6, (int)MathF.Round(10 * scale));

            _pBodyViewport = new Rectangle(
                _pPanel.X + innerPad,
                bodyTop,
                Math.Max(120, tabsAreaW - scrollW - scrollGap),
                Math.Max(80, bodyBottom - bodyTop));

            _pScrollTrack = new Rectangle(
                _pBodyViewport.Right + scrollGap,
                _pBodyViewport.Y + 2,
                scrollW,
                Math.Max(20, _pBodyViewport.Height - 4));

            RebuildRows();
            LayoutScrollRows();
        }

        private void RebuildRows()
        {
            _rows.Clear();
            var gs = GameSettingsStore.Current;
            var device = GraphicsManager.Instance?.GraphicsDevice;

            if (_activeTab == SettingsTab.Hud)
            {
                AddToggle("HideMiniMap", "Ẩn bản đồ", gs.HideMiniMap);
                AddToggle("TapToMove", "Chạm để di chuyển", gs.TapToMove);
                AddToggle("NpcAssist", "Hỗ trợ NPC", gs.NpcAssist);
                AddToggle("HideGlobalAnnouncements", "Ẩn thông báo máy chủ", gs.HideGlobalAnnouncements);
                AddToggle("ShowLoginNotifications", "Thông báo đăng nhập", gs.ShowLoginNotifications);
                AddToggle("DisableGuildAlliancePk", "Tắt PK Bang/Liên minh", gs.DisableGuildAlliancePk);
                AddToggle("ConfirmJewelUpgrade", "Xác nhận ép ngọc", gs.ConfirmJewelUpgrade);
                AddToggle("BatterySaverWakeOnDeath", "Mở tiết kiệm pin khi chết", gs.BatterySaverWakeOnDeath);
                AddToggle("ShowMonsterInfo", "Hiển thị thông tin quái", gs.ShowMonsterInfo);
                AddToggle("ShowFps", "Hiển thị FPS", gs.ShowFps);

                AddStepper(
                    "SkillScale",
                    "Kích thước nút kỹ năng",
                    $"{gs.SkillButtonScalePercent}%",
                    gs.SkillButtonScalePercent > GameSettings.MinHudScalePercent,
                    gs.SkillButtonScalePercent < GameSettings.MaxHudScalePercent);

                AddStepper(
                    "JoystickScale",
                    "Cỡ joystick",
                    $"{gs.JoystickScalePercent}%",
                    gs.JoystickScalePercent > GameSettings.MinHudScalePercent,
                    gs.JoystickScalePercent < GameSettings.MaxHudScalePercent);

                AddStepper(
                    "QuickSlotScale",
                    "Kích thước ô thuốc",
                    $"{gs.QuickSlotScalePercent}%",
                    gs.QuickSlotScalePercent > GameSettings.MinHudScalePercent,
                    gs.QuickSlotScalePercent < GameSettings.MaxHudScalePercent);

                AddStepper(
                    "QuickSlotCount",
                    "Số lượng ô thuốc",
                    $"{gs.QuickSlotCount}",
                    gs.QuickSlotCount > GameSettings.MinQuickSlotCount,
                    gs.QuickSlotCount < GameSettings.MaxQuickSlotCount);

                AddStepper(
                    "ChatFontScale",
                    "Kích thước chữ chat",
                    $"{gs.ChatFontSizePercent}%",
                    gs.ChatFontSizePercent > GameSettings.MinChatFontPercent,
                    gs.ChatFontSizePercent < GameSettings.MaxChatFontPercent);

                AddStepper(
                    "HudFontScale",
                    "Cỡ chữ HUD",
                    $"{gs.HudFontSizePercent}%",
                    gs.HudFontSizePercent > GameSettings.MinHudFontPercent,
                    gs.HudFontSizePercent < GameSettings.MaxHudFontPercent);

                int huntRange = Math.Clamp(GetHuntRange?.Invoke() ?? 6, MobileHelperConfig.MinRange, MobileHelperConfig.MaxRange);
                AddStepper(
                    "HuntRange",
                    "Phạm vi tự tấn công",
                    $"{huntRange} ô",
                    huntRange > MobileHelperConfig.MinRange,
                    huntRange < MobileHelperConfig.MaxRange);

                AddToggle("SwapPotionChat", "Đổi chỗ Thuốc / Chat", gs.SwapPotionChat);
            }
            else if (_activeTab == SettingsTab.Audio)
            {
                AddToggle("SoundEffectsEnabled", "Âm thanh", gs.SoundEffectsEnabled);
                AddStepper(
                    "SoundEffectsVolume",
                    "Âm lượng hiệu ứng",
                    $"{gs.SoundEffectsVolumeLevel * 10}%",
                    gs.SoundEffectsVolumeLevel > GameSettings.MinSoundEffectsLevel,
                    gs.SoundEffectsVolumeLevel < GameSettings.MaxSoundEffectsLevel);
                AddToggle("BackgroundMusicEnabled", "Nhạc nền", gs.BackgroundMusicEnabled);
                AddStepper(
                    "BackgroundMusicVolume",
                    "Âm lượng nhạc nền",
                    $"{gs.BackgroundMusicVolumePercent}%",
                    gs.BackgroundMusicVolumePercent > GameSettings.MinMusicVolumePercent,
                    gs.BackgroundMusicVolumePercent < GameSettings.MaxMusicVolumePercent);
                AddToggle("WhisperAlertEnabled", "Âm báo khi có chat riêng", gs.WhisperAlertEnabled);
            }
            else
            {
                AddStepper(
                    "CameraZoom",
                    "Góc nhìn",
                    $"{gs.CameraZoomPercent}%",
                    gs.CameraZoomPercent > GameSettings.MinCameraZoomPercent,
                    gs.CameraZoomPercent < GameSettings.MaxCameraZoomPercent);

                int qualIdx = gs.QualityPreset switch
                {
                    GraphicsQualityPreset.VeryLow => 0,
                    GraphicsQualityPreset.Low => 1,
                    GraphicsQualityPreset.Medium => 2,
                    _ => 3
                };
                AddSegmented(
                    "QualityPreset",
                    "Chất lượng đồ họa",
                    new[] { "Rất thấp", "Thấp", "Trung bình", "Cao" },
                    new[] { true, true, true, true },
                    qualIdx,
                    $"Tỉ lệ render: {MathF.Round(Constants.RENDER_SCALE * 100f)}% | Đèn động: {(Constants.ENABLE_DYNAMIC_LIGHTS ? "Bật" : "Tắt")}");

                bool fxaaSupported = GraphicsManager.Instance?.FXAAEffect?.Parameters["WorldViewProjection"] != null;
                AddSegmented(
                    "Fxaa",
                    "Khử răng cưa (FXAA)",
                    new[] { "Tắt", "Bật" },
                    new[] { true, fxaaSupported },
                    fxaaSupported && gs.FxaaEnabled ? 1 : 0,
                    fxaaSupported
                        ? "Làm mượt viền mô hình và địa hình."
                        : "FXAA.xnb cũ thiếu WorldViewProjection — chạy lại workflow Build MGCB iOS để bật.");

                int renderScalePct = (int)MathF.Round(Constants.RENDER_SCALE * 100f);
                AddStepper("RenderScale", "Tỉ lệ render", $"{renderScalePct}%", renderScalePct > 50, renderScalePct < 150);

                AddToggle("WorldBloom", "Hào quang (Bloom)", Constants.ENABLE_WORLD_BLOOM);
                AddToggle("MapColorGrade", "Màu sắc bản đồ", Constants.ENABLE_MAP_COLOR_GRADE);
                AddToggle("MenuSceneEffects", "Hiệu ứng sảnh chọn nhân vật", Constants.ENABLE_MENU_SCENE_EFFECTS);
                AddToggle("HeightFog", "Sương mù tầm thấp", Constants.ENABLE_HEIGHT_FOG);
                AddToggle("DynamicLights", "Đèn động", Constants.ENABLE_DYNAMIC_LIGHTS);
                AddToggle("DynamicLightingShader", "Shader ánh sáng GPU", Constants.ENABLE_DYNAMIC_LIGHTING_SHADER);
                AddToggle("TerrainGpuLighting", "Ánh sáng mặt đất GPU", Constants.ENABLE_TERRAIN_GPU_LIGHTING);
                AddToggle("ItemMaterialShader", "Shader trang bị (+7..+15)", Constants.ENABLE_ITEM_MATERIAL_SHADER);
                AddToggle("MonsterMaterialShader", "Shader quái vật", Constants.ENABLE_MONSTER_MATERIAL_SHADER);
                AddToggle("HighQualityTextures", "Texture chất lượng cao", Constants.HIGH_QUALITY_TEXTURES);
                AddToggle("RemasteredTextures", "Texture nâng cấp (HD)", Constants.REMASTERED_TEXTURES);
                AddToggle("DrawGrass", "Cỏ địa hình", Constants.DRAW_GRASS);
                AddToggle("TerrainAntiTiling", "Chống lặp vân đất", Constants.TERRAIN_ANTI_TILING);
                AddToggle("WeaponTrails", "Vệt chém vũ khí", Constants.ENABLE_WEAPON_TRAIL);
                AddToggle("Ssao", "Đổ bóng góc (SSAO)", Constants.ENABLE_SSAO);

                int rimPct = (int)MathF.Round(Constants.RIM_LIGHT_STRENGTH * 100f);
                AddStepper("RimLightStrength", "Viền sáng nhân vật", $"{rimPct}%", rimPct > 0, rimPct < 100);

                bool hdrSupported = GraphicsQualityManager.ProbeHdrSupport(device, out string hdrReason);
                AddSegmented(
                    "Hdr",
                    "HDR",
                    new[] { "Tắt", "Bật" },
                    new[] { true, hdrSupported },
                    hdrSupported && gs.HdrEnabled ? 1 : 0,
                    hdrSupported ? "HDR đã bật trên thiết bị." : hdrReason);

                int maxHz = MuGame.Instance?.MaxSupportedFrameRate ?? 60;
                int effectiveFps = MuGame.Instance?.EffectiveTargetFrameRate ?? 60;
                bool supports120 = maxHz >= 90;
                int fpsIdx = gs.FrameRate switch
                {
                    FrameRateMode.Fps120 => 1,
                    FrameRateMode.Fps60 => 2,
                    FrameRateMode.Fps30 => 3,
                    _ => 0
                };
                string fpsNote = MuGame.Instance?.IsBatterySaverEnabled == true
                    ? $"Đang tiết kiệm pin (giới hạn 30 FPS) | Màn hình tối đa: {maxHz} Hz"
                    : !supports120 && gs.FrameRate == FrameRateMode.Fps120
                        ? $"Màn hình {maxHz} Hz không hỗ trợ 120Hz -> giới hạn {effectiveFps} FPS"
                        : $"Màn hình tối đa: {maxHz} Hz | Mục tiêu: {effectiveFps} FPS";

                AddSegmented(
                    "FrameRate",
                    "Tốc độ khung hình",
                    new[] { "Tự động", "120 FPS", "60 FPS", "30 FPS" },
                    new[] { true, true, true, true },
                    fpsIdx,
                    fpsNote);
            }
        }

        private void AddToggle(string id, string label, bool value)
        {
            _rows.Add(new SettingsRow
            {
                Id = id,
                Kind = RowKind.Toggle,
                Label = label,
                ToggleValue = value
            });
        }

        private void AddStepper(string id, string label, string valueText, bool canDec, bool canInc)
        {
            _rows.Add(new SettingsRow
            {
                Id = id,
                Kind = RowKind.Stepper,
                Label = label,
                ValueText = valueText,
                CanDec = canDec,
                CanInc = canInc
            });
        }

        private void AddSegmented(string id, string label, string[] options, bool[] enabled, int selected, string? caption = null)
        {
            _rows.Add(new SettingsRow
            {
                Id = id,
                Kind = RowKind.Segmented,
                Label = label,
                Options = options,
                OptionEnabled = enabled,
                SelectedOption = selected,
                SubCaption = caption
            });
        }

        private void LayoutScrollRows()
        {
            float scale = _scale;
            int rowGap = Math.Max(8, (int)MathF.Round(10 * scale));
            int padX = Math.Max(12, (int)MathF.Round(16 * scale));
            int toggleH = Math.Max(52, (int)MathF.Round(64 * scale));
            int segH = Math.Max(92, (int)MathF.Round(108 * scale));
            int captionExtraH = Math.Max(22, (int)MathF.Round(28 * scale));

            int tabIdx = (int)_activeTab;
            float totalH = 0f;
            for (int i = 0; i < _rows.Count; i++)
            {
                SettingsRow row = _rows[i];
                int h = row.Kind == RowKind.Segmented
                    ? segH + (string.IsNullOrEmpty(row.SubCaption) ? 0 : captionExtraH)
                    : toggleH;
                totalH += h + (i < _rows.Count - 1 ? rowGap : 0);
            }
            // Extra bottom clearance so the last line/row can never touch or clip behind footer
            totalH += Math.Max(16, (int)MathF.Round(24 * scale));

            _contentHeight = totalH;
            _maxScroll = MathF.Max(0f, _contentHeight - _pBodyViewport.Height);
            _scrollOffsets[tabIdx] = Math.Clamp(_scrollOffsets[tabIdx], 0f, _maxScroll);

            int scrollY = (int)MathF.Round(_scrollOffsets[tabIdx]);
            int curY = _pBodyViewport.Y - scrollY;

            for (int i = 0; i < _rows.Count; i++)
            {
                SettingsRow row = _rows[i];
                int h = row.Kind == RowKind.Segmented
                    ? segH + (string.IsNullOrEmpty(row.SubCaption) ? 0 : captionExtraH)
                    : toggleH;

                row.RowRect = new Rectangle(_pBodyViewport.X, curY, _pBodyViewport.Width, h);

                if (row.Kind == RowKind.Toggle)
                {
                    int btnW = Math.Clamp((int)MathF.Round(132 * scale), 92, (int)(row.RowRect.Width * 0.34f));
                    int btnH = Math.Max(36, (int)MathF.Round(44 * scale));
                    row.ControlRect = new Rectangle(
                        row.RowRect.Right - padX - btnW,
                        row.RowRect.Y + (row.RowRect.Height - btnH) / 2,
                        btnW,
                        btnH);
                }
                else if (row.Kind == RowKind.Stepper)
                {
                    int btnW = Math.Max(42, (int)MathF.Round(52 * scale));
                    int btnH = Math.Max(36, (int)MathF.Round(44 * scale));
                    int valW = Math.Clamp((int)MathF.Round(102 * scale), 72, 140);
                    int gap = Math.Max(6, (int)MathF.Round(8 * scale));
                    int totalControlW = btnW * 2 + valW + gap * 2;
                    int x0 = row.RowRect.Right - padX - totalControlW;
                    int y0 = row.RowRect.Y + (row.RowRect.Height - btnH) / 2;

                    row.DecRect = new Rectangle(x0, y0, btnW, btnH);
                    row.ValRect = new Rectangle(row.DecRect.Right + gap, y0, valW, btnH);
                    row.IncRect = new Rectangle(row.ValRect.Right + gap, y0, btnW, btnH);
                    row.ControlRect = new Rectangle(x0, y0, totalControlW, btnH);
                }
                else if (row.Kind == RowKind.Segmented)
                {
                    int titleBandH = Math.Max(32, (int)MathF.Round(38 * scale));
                    int segTop = row.RowRect.Y + titleBandH + Math.Max(4, (int)MathF.Round(6 * scale));
                    int segBtnH = Math.Max(38, (int)MathF.Round(44 * scale));
                    int count = Math.Max(1, row.Options.Length);
                    int segGap = Math.Max(6, (int)MathF.Round(8 * scale));
                    int totalSegW = Math.Max(100, row.RowRect.Width - padX * 2);
                    int segW = (totalSegW - segGap * (count - 1)) / count;
                    row.SegRects = new Rectangle[count];
                    for (int s = 0; s < count; s++)
                    {
                        int w = s == count - 1 ? (totalSegW - (segW + segGap) * (count - 1)) : segW;
                        row.SegRects[s] = new Rectangle(row.RowRect.X + padX + s * (segW + segGap), segTop, w, segBtnH);
                    }
                }

                curY += h + rowGap;
            }

            if (_maxScroll > 0f && _contentHeight > 0f)
            {
                float ratio = Math.Clamp(_pBodyViewport.Height / _contentHeight, 0.08f, 1f);
                int thumbH = Math.Max(26, (int)MathF.Round(_pScrollTrack.Height * ratio));
                float scrollRatio = _scrollOffsets[tabIdx] / _maxScroll;
                int thumbY = _pScrollTrack.Y + (int)MathF.Round((_pScrollTrack.Height - thumbH) * scrollRatio);
                _pScrollThumb = new Rectangle(_pScrollTrack.X, thumbY, _pScrollTrack.Width, thumbH);
            }
            else
            {
                _pScrollThumb = Rectangle.Empty;
            }
        }

        private void HandleMouseWheel()
        {
            MouseState mouse = MuGame.Instance?.UiMouseState ?? Mouse.GetState();
            if (!_wheelInitialized)
            {
                _lastPrevWheelValue = mouse.ScrollWheelValue;
                _wheelInitialized = true;
                return;
            }

            int delta = mouse.ScrollWheelValue - _lastPrevWheelValue;
            _lastPrevWheelValue = mouse.ScrollWheelValue;
            if (delta == 0 || _maxScroll <= 0f)
                return;

            Point pt = mouse.Position;
            if (!_pBodyViewport.Contains(pt) && !_pPanel.Contains(pt))
                return;

            int tabIdx = (int)_activeTab;
            _scrollOffsets[tabIdx] = Math.Clamp(_scrollOffsets[tabIdx] - (delta / 120f) * (54f * _scale), 0f, _maxScroll);
            LayoutScrollRows();
        }

        private void ProcessPointerInput()
        {
            TouchCollection touches = MuGame.Instance != null ? MuGame.Instance.RawTouch : default;
            MouseState mouse = MuGame.Instance != null ? MuGame.Instance.UiMouseState : Mouse.GetState();

            bool pointerDown = false;
            Point pointerPt = _lastPointerPt;

            if (touches.Count > 0)
            {
                TouchLocation? chosen = null;
                if (_activeTouchId.HasValue)
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        if (touches[i].Id == _activeTouchId.Value)
                        {
                            chosen = touches[i];
                            break;
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        if (touches[i].State == TouchLocationState.Pressed || touches[i].State == TouchLocationState.Moved)
                        {
                            chosen = touches[i];
                            _activeTouchId = touches[i].Id;
                            break;
                        }
                    }
                }

                if (chosen.HasValue && (chosen.Value.State == TouchLocationState.Pressed || chosen.Value.State == TouchLocationState.Moved))
                {
                    pointerDown = true;
                    Vector2 actual = UiScaler.ToActual(VirtualJoystickControl.ScreenToVirtual(chosen.Value.Position));
                    pointerPt = new Point((int)MathF.Round(actual.X), (int)MathF.Round(actual.Y));
                }
                else
                {
                    _activeTouchId = null;
                }
            }
            else if (mouse.LeftButton == ButtonState.Pressed)
            {
                pointerDown = true;
                pointerPt = mouse.Position;
            }
            else
            {
                _activeTouchId = null;
            }

            if (pointerDown && !_wasPointerDown)
            {
                _wasPointerDown = true;
                _pointerDownPt = pointerPt;
                _lastPointerPt = pointerPt;
                _isDraggingScroll = false;
                _pointerStartedInBody = _pBodyViewport.Contains(pointerPt);
                _dragStartScrollOffset = _scrollOffsets[(int)_activeTab];
                _pressedHit = HitTest(pointerPt);
            }
            else if (pointerDown && _wasPointerDown)
            {
                _lastPointerPt = pointerPt;
                if (_pointerStartedInBody && _maxScroll > 0f)
                {
                    float dragY = pointerPt.Y - _pointerDownPt.Y;
                    if (!_isDraggingScroll && MathF.Abs(dragY) >= Math.Max(8f, 10f * _scale))
                    {
                        _isDraggingScroll = true;
                        _pressedHit = HitResult.None;
                    }

                    if (_isDraggingScroll)
                    {
                        int tabIdx = (int)_activeTab;
                        _scrollOffsets[tabIdx] = Math.Clamp(_dragStartScrollOffset - dragY, 0f, _maxScroll);
                        LayoutScrollRows();
                    }
                }
            }
            else if (!pointerDown && _wasPointerDown)
            {
                _wasPointerDown = false;
                if (!_isDraggingScroll)
                {
                    HitResult released = HitTest(_lastPointerPt);
                    if (released.Kind != HitKind.None &&
                        released.Kind == _pressedHit.Kind &&
                        released.RowIndex == _pressedHit.RowIndex &&
                        released.OptionIndex == _pressedHit.OptionIndex)
                    {
                        ExecuteHit(released);
                    }
                    else if (!_pPanel.Contains(_pointerDownPt) && !_pPanel.Contains(_lastPointerPt))
                    {
                        Close();
                    }
                }
                _isDraggingScroll = false;
                _pointerStartedInBody = false;
                _pressedHit = HitResult.None;
            }
        }

        private HitResult HitTest(Point pt)
        {
            if (!_pGmStudioBtn.IsEmpty && _pGmStudioBtn.Contains(pt))
                return new HitResult(HitKind.GmStudio);

            if (_pCloseBtn.Contains(pt))
                return new HitResult(HitKind.Close);

            for (int i = 0; i < 3; i++)
            {
                if (_pTabs[i].Contains(pt))
                    return new HitResult(HitKind.Tab, optionIndex: i);
            }

            if (!_pBodyViewport.Contains(pt))
                return HitResult.None;

            for (int i = 0; i < _rows.Count; i++)
            {
                SettingsRow row = _rows[i];
                if (!row.RowRect.Intersects(_pBodyViewport))
                    continue;

                if (row.Kind == RowKind.Toggle && row.ControlRect.Contains(pt))
                    return new HitResult(HitKind.Toggle, i);

                if (row.Kind == RowKind.Stepper)
                {
                    if (row.DecRect.Contains(pt))
                        return new HitResult(HitKind.StepDec, i);
                    if (row.IncRect.Contains(pt))
                        return new HitResult(HitKind.StepInc, i);
                }

                if (row.Kind == RowKind.Segmented)
                {
                    for (int s = 0; s < row.SegRects.Length; s++)
                    {
                        if (row.SegRects[s].Contains(pt))
                            return new HitResult(HitKind.Segment, i, s);
                    }
                }
            }

            return HitResult.None;
        }

        private void ExecuteHit(HitResult hit)
        {
            if (hit.Kind == HitKind.GmStudio)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                MuGame.OpenGmStudio();
                return;
            }

            if (hit.Kind == HitKind.Close)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                return;
            }

            if (hit.Kind == HitKind.Tab)
            {
                var nextTab = (SettingsTab)Math.Clamp(hit.OptionIndex, 0, 2);
                if (nextTab != _activeTab)
                {
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    _activeTab = nextTab;
                    RebuildRows();
                    LayoutScrollRows();
                }
                return;
            }

            if ((uint)hit.RowIndex >= (uint)_rows.Count)
                return;

            SettingsRow row = _rows[hit.RowIndex];
            var gs = GameSettingsStore.Current;
            bool changedGameSettings = false;

            switch (row.Id)
            {
                case "UseModernHud":
                    gs.UseModernHud = !gs.UseModernHud;
                    if (gs.UseModernHud)
                        OrnateHudSkin.Preload();
                    changedGameSettings = true;
                    break;
                case "HideMiniMap":
                    gs.HideMiniMap = !gs.HideMiniMap;
                    changedGameSettings = true;
                    break;
                case "TapToMove":
                    gs.TapToMove = !gs.TapToMove;
                    changedGameSettings = true;
                    break;
                case "NpcAssist":
                    gs.NpcAssist = !gs.NpcAssist;
                    changedGameSettings = true;
                    break;
                case "HideGlobalAnnouncements":
                    gs.HideGlobalAnnouncements = !gs.HideGlobalAnnouncements;
                    changedGameSettings = true;
                    break;
                case "ShowLoginNotifications":
                    gs.ShowLoginNotifications = !gs.ShowLoginNotifications;
                    changedGameSettings = true;
                    break;
                case "DisableGuildAlliancePk":
                    gs.DisableGuildAlliancePk = !gs.DisableGuildAlliancePk;
                    changedGameSettings = true;
                    break;
                case "ConfirmJewelUpgrade":
                    gs.ConfirmJewelUpgrade = !gs.ConfirmJewelUpgrade;
                    changedGameSettings = true;
                    break;
                case "BatterySaverWakeOnDeath":
                    gs.BatterySaverWakeOnDeath = !gs.BatterySaverWakeOnDeath;
                    changedGameSettings = true;
                    break;
                case "ShowMonsterInfo":
                    gs.ShowMonsterInfo = !gs.ShowMonsterInfo;
                    changedGameSettings = true;
                    break;
                case "ShowFps":
                    gs.ShowFps = !gs.ShowFps;
                    changedGameSettings = true;
                    break;
                case "SwapPotionChat":
                    gs.SwapPotionChat = !gs.SwapPotionChat;
                    changedGameSettings = true;
                    break;
                case "SkillScale":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.HudScaleStepPercent : -GameSettings.HudScaleStepPercent;
                    int next = Math.Clamp(gs.SkillButtonScalePercent + step, GameSettings.MinHudScalePercent, GameSettings.MaxHudScalePercent);
                    if (next != gs.SkillButtonScalePercent)
                    {
                        gs.SkillButtonScalePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "JoystickScale":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.HudScaleStepPercent : -GameSettings.HudScaleStepPercent;
                    int next = Math.Clamp(gs.JoystickScalePercent + step, GameSettings.MinHudScalePercent, GameSettings.MaxHudScalePercent);
                    if (next != gs.JoystickScalePercent)
                    {
                        gs.JoystickScalePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "QuickSlotScale":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.HudScaleStepPercent : -GameSettings.HudScaleStepPercent;
                    int next = Math.Clamp(gs.QuickSlotScalePercent + step, GameSettings.MinHudScalePercent, GameSettings.MaxHudScalePercent);
                    if (next != gs.QuickSlotScalePercent)
                    {
                        gs.QuickSlotScalePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "QuickSlotCount":
                {
                    int step = hit.Kind == HitKind.StepInc ? 1 : -1;
                    int next = Math.Clamp(gs.QuickSlotCount + step, GameSettings.MinQuickSlotCount, GameSettings.MaxQuickSlotCount);
                    if (next != gs.QuickSlotCount)
                    {
                        gs.QuickSlotCount = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "ChatFontScale":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.ChatFontStepPercent : -GameSettings.ChatFontStepPercent;
                    int next = Math.Clamp(gs.ChatFontSizePercent + step, GameSettings.MinChatFontPercent, GameSettings.MaxChatFontPercent);
                    if (next != gs.ChatFontSizePercent)
                    {
                        gs.ChatFontSizePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "HudFontScale":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.HudFontStepPercent : -GameSettings.HudFontStepPercent;
                    int next = Math.Clamp(gs.HudFontSizePercent + step, GameSettings.MinHudFontPercent, GameSettings.MaxHudFontPercent);
                    if (next != gs.HudFontSizePercent)
                    {
                        gs.HudFontSizePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "HuntRange":
                {
                    int current = Math.Clamp(GetHuntRange?.Invoke() ?? 6, MobileHelperConfig.MinRange, MobileHelperConfig.MaxRange);
                    int next = Math.Clamp(current + (hit.Kind == HitKind.StepInc ? 1 : -1), MobileHelperConfig.MinRange, MobileHelperConfig.MaxRange);
                    if (next != current)
                    {
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        SetHuntRange?.Invoke(next);
                        RebuildRows();
                        LayoutScrollRows();
                    }
                    return;
                }
                case "SoundEffectsEnabled":
                    gs.SoundEffectsEnabled = !gs.SoundEffectsEnabled;
                    changedGameSettings = true;
                    break;
                case "SoundEffectsVolume":
                {
                    int next = Math.Clamp(gs.SoundEffectsVolumeLevel + (hit.Kind == HitKind.StepInc ? 1 : -1), GameSettings.MinSoundEffectsLevel, GameSettings.MaxSoundEffectsLevel);
                    if (next != gs.SoundEffectsVolumeLevel)
                    {
                        gs.SoundEffectsVolumeLevel = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "BackgroundMusicEnabled":
                    gs.BackgroundMusicEnabled = !gs.BackgroundMusicEnabled;
                    changedGameSettings = true;
                    break;
                case "BackgroundMusicVolume":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.MusicVolumeStepPercent : -GameSettings.MusicVolumeStepPercent;
                    int next = Math.Clamp(gs.BackgroundMusicVolumePercent + step, GameSettings.MinMusicVolumePercent, GameSettings.MaxMusicVolumePercent);
                    if (next != gs.BackgroundMusicVolumePercent)
                    {
                        gs.BackgroundMusicVolumePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "WhisperAlertEnabled":
                    gs.WhisperAlertEnabled = !gs.WhisperAlertEnabled;
                    changedGameSettings = true;
                    break;
                case "CameraZoom":
                {
                    int step = hit.Kind == HitKind.StepInc ? GameSettings.CameraZoomStepPercent : -GameSettings.CameraZoomStepPercent;
                    int next = Math.Clamp(gs.CameraZoomPercent + step, GameSettings.MinCameraZoomPercent, GameSettings.MaxCameraZoomPercent);
                    if (next != gs.CameraZoomPercent)
                    {
                        gs.CameraZoomPercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "QualityPreset":
                {
                    GraphicsQualityPreset next = hit.OptionIndex switch
                    {
                        0 => GraphicsQualityPreset.VeryLow,
                        1 => GraphicsQualityPreset.Low,
                        2 => GraphicsQualityPreset.Medium,
                        _ => GraphicsQualityPreset.High
                    };
                    if (next != gs.QualityPreset)
                    {
                        gs.QualityPreset = next;
                        gs.ClearGraphicsOverrides();
                        changedGameSettings = true;
                    }
                    break;
                }
                case "Fxaa":
                {
                    if ((uint)hit.OptionIndex < (uint)row.OptionEnabled.Length && !row.OptionEnabled[hit.OptionIndex])
                        return;
                    bool wantFxaa = hit.OptionIndex == 1;
                    if (wantFxaa != gs.FxaaEnabled)
                    {
                        gs.FxaaEnabled = wantFxaa;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "RenderScale":
                {
                    int cur = (int)MathF.Round(Constants.RENDER_SCALE * 100f);
                    int next = Math.Clamp(cur + (hit.Kind == HitKind.StepInc ? 5 : -5), 50, 150);
                    if (next != cur)
                    {
                        gs.RenderScalePercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "WorldBloom":
                    gs.WorldBloomEnabled = !Constants.ENABLE_WORLD_BLOOM;
                    changedGameSettings = true;
                    break;
                case "MapColorGrade":
                    gs.MapColorGradeEnabled = !Constants.ENABLE_MAP_COLOR_GRADE;
                    changedGameSettings = true;
                    break;
                case "MenuSceneEffects":
                    gs.MenuSceneEffectsEnabled = !Constants.ENABLE_MENU_SCENE_EFFECTS;
                    changedGameSettings = true;
                    break;
                case "HeightFog":
                    gs.HeightFogEnabled = !Constants.ENABLE_HEIGHT_FOG;
                    changedGameSettings = true;
                    break;
                case "DynamicLights":
                    gs.DynamicLightsEnabled = !Constants.ENABLE_DYNAMIC_LIGHTS;
                    changedGameSettings = true;
                    break;
                case "DynamicLightingShader":
                    gs.DynamicLightingShaderEnabled = !Constants.ENABLE_DYNAMIC_LIGHTING_SHADER;
                    changedGameSettings = true;
                    break;
                case "TerrainGpuLighting":
                {
                    bool nextTerrainGpu = !Constants.ENABLE_TERRAIN_GPU_LIGHTING;
                    gs.TerrainGpuLightingEnabled = nextTerrainGpu;
                    if (nextTerrainGpu && !Constants.ENABLE_DYNAMIC_LIGHTING_SHADER)
                        gs.DynamicLightingShaderEnabled = true;
                    changedGameSettings = true;
                    break;
                }
                case "ItemMaterialShader":
                    gs.ItemMaterialShaderEnabled = !Constants.ENABLE_ITEM_MATERIAL_SHADER;
                    changedGameSettings = true;
                    break;
                case "MonsterMaterialShader":
                    gs.MonsterMaterialShaderEnabled = !Constants.ENABLE_MONSTER_MATERIAL_SHADER;
                    changedGameSettings = true;
                    break;
                case "HighQualityTextures":
                    gs.HighQualityTexturesEnabled = !Constants.HIGH_QUALITY_TEXTURES;
                    changedGameSettings = true;
                    break;
                case "RemasteredTextures":
                    gs.RemasteredTexturesEnabled = !Constants.REMASTERED_TEXTURES;
                    changedGameSettings = true;
                    break;
                case "DrawGrass":
                    gs.DrawGrassEnabled = !Constants.DRAW_GRASS;
                    changedGameSettings = true;
                    break;
                case "TerrainAntiTiling":
                    gs.TerrainAntiTilingEnabled = !Constants.TERRAIN_ANTI_TILING;
                    changedGameSettings = true;
                    break;
                case "WeaponTrails":
                    gs.WeaponTrailsEnabled = !Constants.ENABLE_WEAPON_TRAIL;
                    changedGameSettings = true;
                    break;
                case "Ssao":
                    gs.SsaoEnabled = !Constants.ENABLE_SSAO;
                    changedGameSettings = true;
                    break;
                case "RimLightStrength":
                {
                    int cur = (int)MathF.Round(Constants.RIM_LIGHT_STRENGTH * 100f);
                    int next = Math.Clamp(cur + (hit.Kind == HitKind.StepInc ? 10 : -10), 0, 100);
                    if (next != cur)
                    {
                        gs.RimLightStrengthPercent = next;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "Hdr":
                {
                    if ((uint)hit.OptionIndex < (uint)row.OptionEnabled.Length && !row.OptionEnabled[hit.OptionIndex])
                        return;
                    bool wantHdr = hit.OptionIndex == 1;
                    if (wantHdr != gs.HdrEnabled)
                    {
                        gs.HdrEnabled = wantHdr;
                        changedGameSettings = true;
                    }
                    break;
                }
                case "FrameRate":
                {
                    FrameRateMode next = hit.OptionIndex switch
                    {
                        1 => FrameRateMode.Fps120,
                        2 => FrameRateMode.Fps60,
                        3 => FrameRateMode.Fps30,
                        _ => FrameRateMode.Auto
                    };
                    if (next != gs.FrameRate)
                    {
                        gs.FrameRate = next;
                        changedGameSettings = true;
                    }
                    break;
                }
            }

            if (changedGameSettings)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                MuGame.Instance?.ApplyGameSettings(gs, saveAfterApply: true);
                RebuildRows();
                LayoutScrollRows();
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            base.Draw(gameTime);

            GraphicsDevice gd = GraphicsManager.Instance?.GraphicsDevice!;
            SpriteBatch sb = GraphicsManager.Instance?.Sprite!;
            SpriteFont font = GraphicsManager.Instance?.Font!;
            Texture2D pixel = GraphicsManager.Instance?.Pixel!;
            if (gd == null || gd.IsDisposed || sb == null || font == null || pixel == null)
                return;

            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch)
                sb.End();

            Rectangle prevScissor = gd.ScissorRectangle;
            float scale = _scale;
            int borderT = Math.Max(1, (int)MathF.Round(1.5f * scale));
            int panelR = Math.Max(10, (int)MathF.Round(16 * scale));
            int btnR = Math.Max(6, (int)MathF.Round(8 * scale));

            try
            {
                Matrix uiTransform = UiScaler.GetNativeUiTransform(gd);
                sb.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.AlphaBlend,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone,
                    null,
                    uiTransform);

                Rectangle fullScreen = new(0, 0, Math.Max(1, UiScaler.ActualSize.X), Math.Max(1, UiScaler.ActualSize.Y));
                sb.Draw(pixel, fullScreen, MobileHudTheme.WindowBackdropDim);

                bool modern = OrnateHudSkin.IsModernEnabled;
                if (modern)
                    OrnateHudSkin.Preload();

                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pPanel, panelR, borderT, modern ? OrnateHudSkin.PanelTint : ModalPanelBg, modern ? OrnateHudSkin.GoldDim : ModalOuterBorder);

                float titleScale = Math.Clamp((28f * scale) / MathF.Max(font.LineSpacing, 1f), 0.45f, 1.35f);
                DrawFittedCenteredText(sb, font, "Lối chơi", _pTitleRect, titleScale, MobileHudTheme.GoldText);

                if (modern)
                {
                    OrnateHudSkin.DrawOrnateDivider(sb, _pPanel.X + Math.Max(14, (int)(18 * scale)), _pTitleRect.Bottom + Math.Max(2, (int)(3 * scale)), Math.Max(20, _pPanel.Width - Math.Max(28, (int)(36 * scale))));
                }

                string[] tabTitles = { "Giao diện", "Âm thanh", "Đồ họa" };
                float tabScale = Math.Clamp((21f * scale) / MathF.Max(font.LineSpacing, 1f), 0.38f, 1.10f);
                for (int i = 0; i < 3; i++)
                {
                    bool active = (int)_activeTab == i;
                    bool pressed = _pressedHit.Kind == HitKind.Tab && _pressedHit.OptionIndex == i;
                    Color textCol = active ? MobileHudTheme.GoldTextActive : MobileHudTheme.WhiteSoft;
                    if (modern)
                    {
                        OrnateHudSkin.DrawOrnateButton(sb, _pTabs[i], active || pressed, primary: active);
                    }
                    else
                    {
                        Color fill = active ? TabActiveBg : (pressed ? StepperBgPressed : TabInactiveBg);
                        Color border = active ? TabActiveBorder : TabInactiveBorder;
                        MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pTabs[i], btnR, borderT, fill, border);
                    }
                    DrawFittedCenteredText(sb, font, tabTitles[i], _pTabs[i], tabScale, textCol);
                }

                float closeScale = Math.Clamp((21f * scale) / MathF.Max(font.LineSpacing, 1f), 0.40f, 1.10f);
                if (!_pGmStudioBtn.IsEmpty)
                {
                    bool gmPressed = _pressedHit.Kind == HitKind.GmStudio;
                    Color gmFill = gmPressed ? new Color(110, 82, 26, 245) : new Color(68, 52, 18, 240);
                    Color gmBorder = new Color(212, 175, 85, 255);
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pGmStudioBtn, btnR, borderT, gmFill, gmBorder);
                    DrawFittedCenteredText(sb, font, "GM Studio", _pGmStudioBtn, closeScale, MobileHudTheme.GoldTextActive);
                }

                bool closePressed = _pressedHit.Kind == HitKind.Close;
                if (modern)
                {
                    OrnateHudSkin.DrawOrnateButton(sb, _pCloseBtn, closePressed);
                }
                else
                {
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pCloseBtn, btnR, borderT, closePressed ? FooterBtnBgPressed : FooterBtnBg, FooterBtnBorder);
                }
                DrawFittedCenteredText(sb, font, "Đóng", _pCloseBtn, closeScale, MobileHudTheme.White);

                if (modern)
                {
                    OrnateHudSkin.DrawOrnateFrameOverlay(sb, _pPanel, scale);
                }

                if (_maxScroll > 0f && _pScrollThumb.Height > 0)
                {
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pScrollTrack, Math.Max(3, _pScrollTrack.Width / 2), 0, ScrollTrackBg, Color.Transparent);
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pScrollThumb, Math.Max(3, _pScrollThumb.Width / 2), 0, ScrollThumbBg, Color.Transparent);
                }

                sb.End();

                Rectangle clipRect = Rectangle.Intersect(UiScaler.ScaleToRenderTarget(_pBodyViewport, gd), gd.Viewport.Bounds);
                if (clipRect.Width > 0 && clipRect.Height > 0)
                {
                    gd.ScissorRectangle = clipRect;
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        BlendState.AlphaBlend,
                        SamplerState.LinearClamp,
                        DepthStencilState.None,
                        ScissorRasterizer,
                        null,
                        uiTransform);

                    int padX = Math.Max(12, (int)MathF.Round(16 * scale));
                    int rowRadius = Math.Max(8, (int)MathF.Round(10 * scale));
                    float labelScale = Math.Clamp((20f * scale) / MathF.Max(font.LineSpacing, 1f), 0.36f, 1.05f);
                    float controlTextScale = Math.Clamp((18f * scale) / MathF.Max(font.LineSpacing, 1f), 0.35f, 1.00f);
                    float captionScale = Math.Clamp((15f * scale) / MathF.Max(font.LineSpacing, 1f), 0.30f, 0.85f);

                    for (int i = 0; i < _rows.Count; i++)
                    {
                        SettingsRow row = _rows[i];
                        if (row.RowRect.Bottom < _pBodyViewport.Y || row.RowRect.Y > _pBodyViewport.Bottom)
                            continue;

                        MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.RowRect, rowRadius, borderT, RowBg, RowBorder);

                        if (row.Kind == RowKind.Toggle)
                        {
                            var labelRect = new Rectangle(row.RowRect.X + padX, row.RowRect.Y, Math.Max(40, row.ControlRect.X - row.RowRect.X - padX * 2), row.RowRect.Height);
                            DrawFittedLeftText(sb, font, row.Label, labelRect, labelScale, MobileHudTheme.WhiteSoft);

                            bool pressed = _pressedHit.Kind == HitKind.Toggle && _pressedHit.RowIndex == i;
                            Color fill = pressed ? StepperBgPressed : (row.ToggleValue ? ToggleOnBg : ToggleOffBg);
                            Color border = row.ToggleValue ? MobileHudTheme.StatusGood : MobileHudTheme.StatusBad;
                            Color textCol = row.ToggleValue ? MobileHudTheme.StatusGood : MobileHudTheme.StatusBad;
                            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.ControlRect, btnR, borderT, fill, border);
                            DrawFittedCenteredText(sb, font, row.ToggleValue ? "BẬT" : "TẮT", row.ControlRect, controlTextScale, textCol);
                        }
                        else if (row.Kind == RowKind.Stepper)
                        {
                            var labelRect = new Rectangle(row.RowRect.X + padX, row.RowRect.Y, Math.Max(40, row.ControlRect.X - row.RowRect.X - padX * 2), row.RowRect.Height);
                            DrawFittedLeftText(sb, font, row.Label, labelRect, labelScale, MobileHudTheme.WhiteSoft);

                            bool decPressed = _pressedHit.Kind == HitKind.StepDec && _pressedHit.RowIndex == i;
                            bool incPressed = _pressedHit.Kind == HitKind.StepInc && _pressedHit.RowIndex == i;

                            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.DecRect, btnR, borderT,
                                row.CanDec ? (decPressed ? StepperBgPressed : StepperBg) : SegDisabledBg,
                                row.CanDec ? StepperBorder : SegDisabledBorder);
                            DrawFittedCenteredText(sb, font, "-", row.DecRect, controlTextScale,
                                row.CanDec ? MobileHudTheme.White : MobileHudTheme.MutedGray);

                            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.ValRect, btnR, borderT, MobileHudTheme.WindowSlotEmptyBg, RowBorder);
                            DrawFittedCenteredText(sb, font, row.ValueText, row.ValRect, controlTextScale, MobileHudTheme.GoldText);

                            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.IncRect, btnR, borderT,
                                row.CanInc ? (incPressed ? StepperBgPressed : StepperBg) : SegDisabledBg,
                                row.CanInc ? StepperBorder : SegDisabledBorder);
                            DrawFittedCenteredText(sb, font, "+", row.IncRect, controlTextScale,
                                row.CanInc ? MobileHudTheme.White : MobileHudTheme.MutedGray);
                        }
                        else if (row.Kind == RowKind.Segmented)
                        {
                            int titleBandH = Math.Max(32, (int)MathF.Round(38 * scale));
                            var labelRect = new Rectangle(row.RowRect.X + padX, row.RowRect.Y + 4, row.RowRect.Width - padX * 2, titleBandH);
                            DrawFittedLeftText(sb, font, row.Label, labelRect, labelScale, MobileHudTheme.WhiteSoft);

                            for (int s = 0; s < row.SegRects.Length; s++)
                            {
                                bool enabled = (uint)s >= (uint)row.OptionEnabled.Length || row.OptionEnabled[s];
                                bool selected = s == row.SelectedOption;
                                bool pressed = enabled && _pressedHit.Kind == HitKind.Segment && _pressedHit.RowIndex == i && _pressedHit.OptionIndex == s;

                                Color fill = !enabled
                                    ? SegDisabledBg
                                    : pressed
                                        ? StepperBgPressed
                                        : selected
                                            ? TabActiveBg
                                            : TabInactiveBg;
                                Color border = !enabled
                                    ? SegDisabledBorder
                                    : selected
                                        ? TabActiveBorder
                                        : TabInactiveBorder;
                                Color txt = !enabled
                                    ? MobileHudTheme.MutedGray
                                    : selected
                                        ? MobileHudTheme.GoldTextActive
                                        : MobileHudTheme.WhiteSoft;

                                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, row.SegRects[s], btnR, borderT, fill, border);
                                DrawFittedCenteredText(sb, font, row.Options[s], row.SegRects[s], controlTextScale, txt);
                            }

                            if (!string.IsNullOrEmpty(row.SubCaption) && row.SegRects.Length > 0)
                            {
                                int capY = row.SegRects[0].Bottom + Math.Max(3, (int)MathF.Round(4 * scale));
                                var capRect = new Rectangle(row.RowRect.X + padX, capY, row.RowRect.Width - padX * 2, Math.Max(16, row.RowRect.Bottom - capY - 2));
                                DrawFittedLeftText(sb, font, row.SubCaption, capRect, captionScale, MobileHudTheme.GoldText);
                            }
                        }
                    }

                    sb.End();
                }
            }
            finally
            {
                gd.ScissorRectangle = prevScissor;
                if (wasInBatch)
                {
                    sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, UiScaler.SpriteTransform);
                }
            }
        }

        private static void DrawFittedCenteredText(SpriteBatch sb, SpriteFont font, string text, Rectangle bounds, float desiredScale, Color color)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 4 || bounds.Height <= 4)
                return;

            Vector2 size = font.MeasureString(text);
            float maxW = bounds.Width - 10f;
            float maxH = bounds.Height - 4f;
            float scale = desiredScale;
            if (size.X > 0f && size.X * scale > maxW)
                scale = MathF.Min(scale, maxW / size.X);
            if (size.Y > 0f && size.Y * scale > maxH)
                scale = MathF.Min(scale, maxH / size.Y);

            Vector2 finalSize = size * scale;
            Vector2 pos = new(
                MathF.Round(bounds.X + (bounds.Width - finalSize.X) * 0.5f),
                MathF.Round(bounds.Y + (bounds.Height - finalSize.Y) * 0.5f));
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawFittedLeftText(SpriteBatch sb, SpriteFont font, string text, Rectangle bounds, float desiredScale, Color color)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 4 || bounds.Height <= 4)
                return;

            Vector2 size = font.MeasureString(text);
            float maxW = bounds.Width - 6f;
            float maxH = bounds.Height - 4f;
            float scale = desiredScale;
            if (size.X > 0f && size.X * scale > maxW)
                scale = MathF.Min(scale, maxW / size.X);
            if (size.Y > 0f && size.Y * scale > maxH)
                scale = MathF.Min(scale, maxH / size.Y);

            Vector2 finalSize = size * scale;
            Vector2 pos = new(
                bounds.X,
                MathF.Round(bounds.Y + (bounds.Height - finalSize.Y) * 0.5f));
            sb.DrawString(font, text, pos + Vector2.One, Color.Black * 0.85f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
