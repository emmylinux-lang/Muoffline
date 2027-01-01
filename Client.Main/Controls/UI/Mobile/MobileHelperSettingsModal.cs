#nullable enable
using System;
using System.Collections.Generic;
using Client.Data.BMD;
using Client.Main.Controllers;
using Client.Main.Controls.UI.Game.Hud;
using Client.Main.Controls.UI.Game.Skills;
using Client.Main.Core.Client;
using Client.Main.Core.Utilities;
using Client.Main.Helpers;
using Client.Main.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace Client.Main.Controls.UI.Mobile
{
    /// <summary>
    /// Three-tab MU Helper settings modal (Hunting / Recovery / Loot) opened by the wrench icon
    /// beside the Helper button on the mobile top bar.
    /// Styled strictly with <see cref="MobileHudTheme"/> tokens and rendered in native pixel space
    /// for razor-sharp typography and safe-area compliance on iPhone.
    /// </summary>
    public sealed class MobileHelperSettingsModal : GameControl
    {
        public enum HelperTab
        {
            Hunting = 0,
            Recovery = 1,
            Loot = 2
        }

        private enum SubOverlay
        {
            None = 0,
            SkillPicker = 1,
            NameListEditor = 2
        }

        private enum RowKind
        {
            SectionHeader,
            Stepper,
            Toggle,
            SkillSlot,
            LootChips,
            NameFilterRow,
            BuffRow,
            InfoNote
        }

        private enum ActionId
        {
            None = 0,
            HuntRangeDec,
            HuntRangeInc,
            AutoAttackToggle,
            RetaliateToggle,
            PrimarySkillPick,
            SecondarySkill2Pick,
            SecondarySkill3Pick,
            AutoPotionToggle,
            HpThresholdDec,
            HpThresholdInc,
            MpThresholdDec,
            MpThresholdInc,
            AutoHealToggle,
            HealThresholdDec,
            HealThresholdInc,
            ReturnToOriginToggle,
            ReturnAfterDec,
            ReturnAfterInc,
            PartyModeToggle,
            PartyHealToggle,
            PartyBuffToggle,
            LootRangeDec,
            LootRangeInc,
            LootAllToggle,
            LootZenToggle,
            LootJewelsToggle,
            LootExcellentToggle,
            LootAncientToggle,
            LootByNameToggle,
            EditNameList,
            AutoRepairToggle,
            BuffToggle
        }

        private sealed class SettingRow
        {
            public RowKind Kind;
            public string Label = string.Empty;
            public string ValueText = string.Empty;
            public bool ToggleValue;
            public ushort SkillId;
            public ActionId ActionA;
            public ActionId ActionB;
            public float HeightRef;
            public bool IsDimmed;
        }

        private struct HitButton
        {
            public Rectangle Rect;
            public ActionId Action;
            public ushort Param;
            public int Index;
        }

        private static readonly RasterizerState ScissorRasterizer = new() { CullMode = CullMode.None, ScissorTestEnable = true };

        // Theme colors aligned directly with MobileHudTheme + reference screenshots (photo-1..3)
        private static readonly Color ModalPanelBg = Color.FromNonPremultiplied(10, 9, 8, 232);
        private static readonly Color ModalOuterBorder = Color.FromNonPremultiplied(112, 92, 48, 210);
        private static readonly Color TabActiveBg = MobileHudTheme.PanelBgActive;
        private static readonly Color TabActiveBorder = MobileHudTheme.GoldDim;
        private static readonly Color TabInactiveBg = Color.FromNonPremultiplied(18, 16, 14, 224);
        private static readonly Color TabInactiveBorder = MobileHudTheme.WindowPanelBorder;
        private static readonly Color StepperBg = Color.FromNonPremultiplied(22, 20, 18, 238);
        private static readonly Color StepperBgPressed = Color.FromNonPremultiplied(48, 42, 30, 245);
        private static readonly Color StepperBorder = MobileHudTheme.WindowPanelBorder;
        private static readonly Color ToggleOnBg = Color.FromNonPremultiplied(16, 48, 24, 238);
        private static readonly Color ToggleOnBorder = Color.FromNonPremultiplied(62, 168, 86, 225);
        private static readonly Color ToggleOnText = Color.FromNonPremultiplied(116, 238, 136, 255);
        private static readonly Color ToggleOffBg = Color.FromNonPremultiplied(48, 16, 18, 238);
        private static readonly Color ToggleOffBorder = Color.FromNonPremultiplied(168, 58, 64, 225);
        private static readonly Color ToggleOffText = Color.FromNonPremultiplied(244, 118, 118, 255);
        private static readonly Color ChipActiveBg = Color.FromNonPremultiplied(54, 46, 30, 240);
        private static readonly Color ChipActiveBorder = MobileHudTheme.GoldDim;
        private static readonly Color ChipInactiveBg = Color.FromNonPremultiplied(18, 16, 14, 228);
        private static readonly Color ChipInactiveBorder = MobileHudTheme.WindowPanelBorder;
        private static readonly Color FooterBtnBg = Color.FromNonPremultiplied(20, 18, 15, 240);
        private static readonly Color FooterBtnBgPressed = Color.FromNonPremultiplied(46, 38, 24, 248);
        private static readonly Color FooterBtnBorder = Color.FromNonPremultiplied(92, 78, 46, 200);
        private static readonly Color OverlayBackdrop = Color.FromNonPremultiplied(0, 0, 0, 180);
        private static readonly Color OverlayPanelBg = Color.FromNonPremultiplied(14, 13, 11, 248);
        private static readonly Color ScrollTrackColor = Color.FromNonPremultiplied(255, 255, 255, 24);
        private static readonly Color ScrollThumbColor = Color.FromNonPremultiplied(235, 194, 93, 155);

        private const string WindowTitle = "Realm of Legends Helper — Cài đặt";
        private static readonly string[] TabLabels = { "Hunting", "Recovery", "Loot" };

        private readonly MobileHelperConfig _draft = new();
        private readonly List<SettingRow> _rows = new(24);
        private readonly List<HitButton> _contentHits = new(64);
        private readonly List<HitButton> _overlayHits = new(64);
        private readonly List<SkillEntryState> _pickerSkills = new(32);
        private readonly List<SkillEntryState> _buffSkills = new(16);
        private readonly Dictionary<string, Vector2> _measureCache = new(64);
        private SpriteFont? _measureCacheFont;

        private HelperTab _activeTab = HelperTab.Hunting;
        private SubOverlay _subOverlay = SubOverlay.None;
        private ActionId _pickerTargetSlot = ActionId.None;
        private string _overlayNotice = string.Empty;
        private bool _isPromptingKeyboard;

        // Per-tab scroll positions preserved across tab switches
        private readonly float[] _tabScrollY = new float[3];
        private float _tabMaxScrollY;
        private float _overlayScrollY;
        private float _overlayMaxScrollY;

        // Pointer/touch interaction tracking
        private int? _activeTouchId;
        private bool _touchStartedInside;
        private bool _isDragging;
        private float _dragStartY;
        private float _dragLastY;
        private bool _prevMouseLeftDown;
        private int _prevScrollWheel;
        private Rectangle _pressedRect;
        private ActionId _pressedAction;
        private int _pressedIndex = -1;
        private ushort _pressedParam;

        // Cached layout rectangles in actual pixel space (updated each Draw / pointer hit test)
        private Rectangle _pPanel;
        private Rectangle _pCloseBtn;
        private readonly Rectangle[] _pTabs = new Rectangle[3];
        private Rectangle _pContent;
        private Rectangle _pSaveBtn;
        private Rectangle _pCancelBtn;
        private Rectangle _pOverlayPanel;
        private Rectangle _pOverlayCloseBtn;
        private Rectangle _pOverlayList;
        private Rectangle _pOverlayAddBtn;

        public event Action<MobileHelperConfig>? SaveRequested;
        public event Action? Closed;

        public HelperTab ActiveTab => _activeTab;

        public MobileHelperSettingsModal()
        {
            Interactive = true;
            Visible = false;
            Align = ControlAlign.None;
            AutoViewSize = false;
        }

        public void Open(MobileHelperConfig currentConfig, HelperTab initialTab = HelperTab.Hunting)
        {
            _draft.CopyFrom(currentConfig ?? new MobileHelperConfig());
            _activeTab = initialTab;
            _subOverlay = SubOverlay.None;
            _overlayNotice = string.Empty;
            _tabScrollY[0] = 0f;
            _tabScrollY[1] = 0f;
            _tabScrollY[2] = 0f;
            _overlayScrollY = 0f;
            _activeTouchId = null;
            _touchStartedInside = false;
            _isDragging = false;
            _pressedAction = ActionId.None;
            _pressedRect = Rectangle.Empty;
            _prevMouseLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            _prevScrollWheel = MuGame.Instance?.UiMouseState.ScrollWheelValue ?? 0;

            RefreshLearnedBuffSkills();
            RebuildRows();
            Visible = true;
            BringToFront();
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
        }

        public void Close(bool notifyClosed = true)
        {
            if (!Visible)
                return;

            Visible = false;
            _subOverlay = SubOverlay.None;
            _overlayNotice = string.Empty;
            _activeTouchId = null;
            _touchStartedInside = false;
            _isDragging = false;
            _pressedAction = ActionId.None;
            _pressedRect = Rectangle.Empty;
            MobileInputGuard.ConsumeAllActivePointersUntilRelease(Scene);
            if (notifyClosed)
                Closed?.Invoke();
        }

        public void Toggle(MobileHelperConfig currentConfig)
        {
            if (Visible)
                Close();
            else
                Open(currentConfig);
        }

        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (!Visible)
                return false;

            ComputeActualLayout(out var panel, out _, out _, out _, out _, out _);
            return panel.Contains((int)MathF.Round(screenPoint.X), (int)MathF.Round(screenPoint.Y));
        }

        private void RefreshLearnedBuffSkills()
        {
            _buffSkills.Clear();
            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            foreach (var skill in charState.GetSkills())
            {
                if (skill != null && MobileHelperConfig.IsBuffSkill(skill.SkillId))
                {
                    _buffSkills.Add(skill);
                }
            }
        }

        private void RefreshPickerSkills()
        {
            _pickerSkills.Clear();
            var charState = MuGame.Network?.GetCharacterState();
            if (charState == null)
                return;

            foreach (var skill in charState.GetSkills())
            {
                if (skill == null || skill.SkillId == 6) // Exclude Teleport (requires ground tile target)
                    continue;

                if (SkillDatabase.GetSkillType(skill.SkillId) == SkillType.Self && MobileHelperConfig.IsBuffSkill(skill.SkillId))
                    continue;

                _pickerSkills.Add(skill);
            }
        }

        private void RebuildRows()
        {
            _rows.Clear();
            var charState = MuGame.Network?.GetCharacterState();

            switch (_activeTab)
            {
                case HelperTab.Hunting:
                {
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Phạm vi săn",
                        ValueText = $"{_draft.HuntRange} ô",
                        ActionA = ActionId.HuntRangeDec,
                        ActionB = ActionId.HuntRangeInc,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Tấn công quái vật",
                        ToggleValue = _draft.AutoAttack,
                        ActionA = ActionId.AutoAttackToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Chế độ trả đũa",
                        ToggleValue = _draft.RetaliateMode,
                        ActionA = ActionId.RetaliateToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SkillSlot,
                        Label = "Kỹ năng chính",
                        SkillId = _draft.PrimarySkillId,
                        ValueText = _draft.PrimarySkillId == 0 ? "Đánh thường" : SkillDatabase.GetSkillName(_draft.PrimarySkillId),
                        ActionA = ActionId.PrimarySkillPick,
                        HeightRef = 96f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SectionHeader,
                        Label = "Kỹ năng phụ",
                        HeightRef = 44f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SkillSlot,
                        Label = "Kỹ năng 2",
                        SkillId = _draft.SecondarySkill2Id,
                        ValueText = _draft.SecondarySkill2Id == 0 ? "Không" : SkillDatabase.GetSkillName(_draft.SecondarySkill2Id),
                        ActionA = ActionId.SecondarySkill2Pick,
                        HeightRef = 96f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SkillSlot,
                        Label = "Kỹ năng 3",
                        SkillId = _draft.SecondarySkill3Id,
                        ValueText = _draft.SecondarySkill3Id == 0 ? "Không" : SkillDatabase.GetSkillName(_draft.SecondarySkill3Id),
                        ActionA = ActionId.SecondarySkill3Pick,
                        HeightRef = 96f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SectionHeader,
                        Label = "Buff bản thân",
                        HeightRef = 44f
                    });

                    if (_buffSkills.Count == 0)
                    {
                        _rows.Add(new SettingRow
                        {
                            Kind = RowKind.InfoNote,
                            Label = "Nhân vật chưa học kỹ năng buff nào.",
                            HeightRef = 54f,
                            IsDimmed = true
                        });
                    }
                    else
                    {
                        for (int i = 0; i < _buffSkills.Count; i++)
                        {
                            var b = _buffSkills[i];
                            _rows.Add(new SettingRow
                            {
                                Kind = RowKind.BuffRow,
                                Label = SkillDatabase.GetSkillName(b.SkillId),
                                SkillId = b.SkillId,
                                ToggleValue = _draft.IsBuffEnabled(b.SkillId),
                                ActionA = ActionId.BuffToggle,
                                HeightRef = 82f
                            });
                        }
                    }
                    break;
                }

                case HelperTab.Recovery:
                {
                    bool hasHealSkill = HasAnyHealSkill(charState);
                    bool hasParty = MuGame.Network?.GetPartyManager()?.IsPartyActive() == true;
                    bool hasPartyBuff = HasAnyPartyBuffSkill(charState);

                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Tự uống thuốc",
                        ToggleValue = _draft.AutoPotion,
                        ActionA = ActionId.AutoPotionToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Uống HP dưới",
                        ValueText = $"{_draft.HpThresholdPercent}%",
                        ActionA = ActionId.HpThresholdDec,
                        ActionB = ActionId.HpThresholdInc,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Uống MP dưới",
                        ValueText = $"{_draft.MpThresholdPercent}%",
                        ActionA = ActionId.MpThresholdDec,
                        ActionB = ActionId.MpThresholdInc,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = hasHealSkill ? "Tự hồi máu" : "Tự hồi máu (cần kỹ năng)",
                        ToggleValue = _draft.AutoHeal,
                        ActionA = ActionId.AutoHealToggle,
                        HeightRef = 80f,
                        IsDimmed = !hasHealSkill
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Hồi máu dưới",
                        ValueText = $"{_draft.HealThresholdPercent}%",
                        ActionA = ActionId.HealThresholdDec,
                        ActionB = ActionId.HealThresholdInc,
                        HeightRef = 82f,
                        IsDimmed = !hasHealSkill
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SectionHeader,
                        Label = "Di chuyển",
                        HeightRef = 44f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Quay về điểm xuất phát",
                        ToggleValue = _draft.ReturnToOrigin,
                        ActionA = ActionId.ReturnToOriginToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Quay về sau",
                        ValueText = $"{_draft.ReturnAfterSeconds} giây",
                        ActionA = ActionId.ReturnAfterDec,
                        ActionB = ActionId.ReturnAfterInc,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.SectionHeader,
                        Label = "Nhóm",
                        HeightRef = 44f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Chế độ nhóm",
                        ToggleValue = _draft.PartyMode,
                        ActionA = ActionId.PartyModeToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Hồi máu nhóm",
                        ToggleValue = _draft.PartyHeal,
                        ActionA = ActionId.PartyHealToggle,
                        HeightRef = 80f,
                        IsDimmed = !hasHealSkill
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Hỗ trợ buff nhóm",
                        ToggleValue = _draft.PartyBuff,
                        ActionA = ActionId.PartyBuffToggle,
                        HeightRef = 80f,
                        IsDimmed = !hasPartyBuff
                    });
                    if (!hasParty && _draft.PartyMode)
                    {
                        _rows.Add(new SettingRow
                        {
                            Kind = RowKind.InfoNote,
                            Label = "Hiện chưa tham gia nhóm nào (chờ party từ server).",
                            HeightRef = 46f,
                            IsDimmed = true
                        });
                    }
                    break;
                }

                case HelperTab.Loot:
                {
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Stepper,
                        Label = "Phạm vi nhặt đồ",
                        ValueText = $"{_draft.LootRange} ô",
                        ActionA = ActionId.LootRangeDec,
                        ActionB = ActionId.LootRangeInc,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Nhặt tất cả",
                        ToggleValue = _draft.LootAll,
                        ActionA = ActionId.LootAllToggle,
                        HeightRef = 80f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.LootChips,
                        HeightRef = 76f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.NameFilterRow,
                        Label = "Vật phẩm theo tên",
                        ToggleValue = _draft.LootByName,
                        ValueText = $"Edit List ({_draft.ItemNameFilters.Count})",
                        ActionA = ActionId.LootByNameToggle,
                        ActionB = ActionId.EditNameList,
                        HeightRef = 82f
                    });
                    _rows.Add(new SettingRow
                    {
                        Kind = RowKind.Toggle,
                        Label = "Tự sửa chữa (Máy chủ)",
                        ToggleValue = _draft.AutoRepair,
                        ActionA = ActionId.AutoRepairToggle,
                        HeightRef = 80f
                    });

                    if (charState != null && charState.Level < 50 && _draft.AutoRepair)
                    {
                        _rows.Add(new SettingRow
                        {
                            Kind = RowKind.InfoNote,
                            Label = $"Cần đạt Lv 50 để tự sửa đồ (hiện tại Lv {charState.Level}).",
                            HeightRef = 46f,
                            IsDimmed = true
                        });
                    }
                    break;
                }
            }
        }

        private static bool HasAnyHealSkill(CharacterState? state)
        {
            if (state == null)
                return false;
            foreach (var s in state.GetSkills())
            {
                if (s != null && MobileHelperConfig.IsHealSkill(s.SkillId))
                    return true;
            }
            return false;
        }

        private static bool HasAnyPartyBuffSkill(CharacterState? state)
        {
            if (state == null)
                return false;
            foreach (var s in state.GetSkills())
            {
                if (s != null && MobileHelperConfig.IsPartyBuffSkill(s.SkillId))
                    return true;
            }
            return false;
        }

        private void ComputeActualLayout(
            out Rectangle pPanel,
            out Rectangle pCloseBtn,
            out Rectangle pContent,
            out Rectangle pSaveBtn,
            out Rectangle pCancelBtn,
            out float sRef)
        {
            var gd = GraphicsManager.Instance?.GraphicsDevice;
            int vpW = gd != null && !gd.IsDisposed ? gd.Viewport.Width : UiScaler.ActualSize.X;
            int vpH = gd != null && !gd.IsDisposed ? gd.Viewport.Height : UiScaler.ActualSize.Y;
            if (vpW <= 0) vpW = 1280;
            if (vpH <= 0) vpH = 720;

            Vector2 vs = UiScaler.VirtualSize.ToVector2();
            var safe = MobileHudMetrics.GetSafeInsets(vs);
            Rectangle safeActualTopLeft = UiScaler.ToActual(new Rectangle(
                (int)MathF.Ceiling(safe.Left),
                (int)MathF.Ceiling(safe.Top),
                Math.Max(100, (int)MathF.Floor(vs.X - safe.Left - safe.Right)),
                Math.Max(100, (int)MathF.Floor(vs.Y - safe.Top - safe.Bottom))));

            // Reserve bottom EXP + info strip height so the modal never collides with bottom status strip.
            float bottomStripVirt = ExperienceBarControl.GetBarHeight(vs) + MobileHudMetrics.RefY(vs, MobileHudMetrics.BottomInfoStripRefHeight);
            int bottomStripPx = Math.Max(0, UiScaler.ToActual(new Rectangle(0, 0, 10, (int)MathF.Ceiling(bottomStripVirt))).Height);
            int safeTop = Math.Max(8, safeActualTopLeft.Y);
            int safeBottom = Math.Min(vpH - 6, Math.Min(safeActualTopLeft.Bottom, vpH - bottomStripPx - 4));
            int safeLeft = Math.Max(8, safeActualTopLeft.X);
            int safeRight = Math.Min(vpW - 8, safeActualTopLeft.Right);
            int availW = Math.Max(260, safeRight - safeLeft);
            int availH = Math.Max(220, safeBottom - safeTop);

            // Scale reference based on 2778x1284 (matching the 3 reference screenshots).
            sRef = MathF.Min(vpW / MobileHudMetrics.HudReferenceWidth, vpH / MobileHudMetrics.HudReferenceHeight);
            sRef = Math.Max(0.28f, sRef);

            int panelW = Math.Clamp((int)MathF.Round(930f * sRef), Math.Min(availW, 300), availW);
            int panelH = Math.Clamp((int)MathF.Round(1160f * sRef), Math.Min(availH, 260), availH);
            int panelX = safeLeft + (availW - panelW) / 2;
            int panelY = safeTop + Math.Max(0, (availH - panelH) / 2);
            pPanel = new Rectangle(panelX, panelY, panelW, panelH);

            int padX = Math.Max(10, (int)MathF.Round(24f * sRef));
            int titleH = Math.Max(28, (int)MathF.Round(72f * sRef));
            int tabH = Math.Max(28, (int)MathF.Round(66f * sRef));
            int tabGap = Math.Max(3, (int)MathF.Round(6f * sRef));
            int footerH = Math.Max(34, (int)MathF.Round(76f * sRef));
            int footerPadBot = Math.Max(8, (int)MathF.Round(20f * sRef));
            int sectionGap = Math.Max(6, (int)MathF.Round(14f * sRef));

            int closeSize = Math.Max(24, (int)MathF.Round(48f * sRef));
            pCloseBtn = new Rectangle(pPanel.Right - padX - closeSize, pPanel.Y + (titleH - closeSize) / 2, closeSize, closeSize);

            int tabY = pPanel.Y + titleH + Math.Max(2, (int)MathF.Round(4f * sRef));
            int tabsTotalW = pPanel.Width - padX * 2;
            int tabW = (tabsTotalW - tabGap * 2) / 3;
            for (int i = 0; i < 3; i++)
            {
                int w = i == 2 ? (tabsTotalW - (tabW + tabGap) * 2) : tabW;
                _pTabs[i] = new Rectangle(pPanel.X + padX + i * (tabW + tabGap), tabY, Math.Max(20, w), tabH);
            }

            int contentY = tabY + tabH + sectionGap;
            int footerY = pPanel.Bottom - footerPadBot - footerH;
            int contentH = Math.Max(40, footerY - sectionGap - contentY);
            pContent = new Rectangle(pPanel.X + padX, contentY, pPanel.Width - padX * 2, contentH);

            int footerGap = Math.Max(6, (int)MathF.Round(14f * sRef));
            int footerTotalW = Math.Min(pContent.Width, Math.Max(180, (int)MathF.Round(600f * sRef)));
            int footerStartX = pPanel.X + (pPanel.Width - footerTotalW) / 2;
            int footerBtnW = (footerTotalW - footerGap) / 2;
            pSaveBtn = new Rectangle(footerStartX, footerY, footerBtnW, footerH);
            pCancelBtn = new Rectangle(footerStartX + footerBtnW + footerGap, footerY, footerTotalW - footerBtnW - footerGap, footerH);
        }

        private void ComputeOverlayLayout(Rectangle pPanel, float sRef)
        {
            int inset = Math.Max(8, (int)MathF.Round(16f * sRef));
            _pOverlayPanel = new Rectangle(
                pPanel.X + inset,
                pPanel.Y + inset,
                Math.Max(180, pPanel.Width - inset * 2),
                Math.Max(180, pPanel.Height - inset * 2));

            int padX = Math.Max(10, (int)MathF.Round(20f * sRef));
            int headerH = Math.Max(32, (int)MathF.Round(70f * sRef));
            int closeW = Math.Max(58, (int)MathF.Round(110f * sRef));
            int closeH = Math.Max(26, (int)MathF.Round(48f * sRef));
            _pOverlayCloseBtn = new Rectangle(
                _pOverlayPanel.Right - padX - closeW,
                _pOverlayPanel.Y + (headerH - closeH) / 2,
                closeW,
                closeH);

            int addBarH = _subOverlay == SubOverlay.NameListEditor
                ? Math.Max(36, (int)MathF.Round(70f * sRef))
                : 0;
            int botPad = Math.Max(10, (int)MathF.Round(18f * sRef));

            int listTop = _pOverlayPanel.Y + headerH + Math.Max(6, (int)MathF.Round(10f * sRef));
            int listBottom = _pOverlayPanel.Bottom - botPad - (addBarH > 0 ? addBarH + Math.Max(8, (int)MathF.Round(14f * sRef)) : 0);
            _pOverlayList = new Rectangle(
                _pOverlayPanel.X + padX,
                listTop,
                Math.Max(40, _pOverlayPanel.Width - padX * 2),
                Math.Max(40, listBottom - listTop));

            _pOverlayAddBtn = addBarH > 0
                ? new Rectangle(
                    _pOverlayPanel.X + padX,
                    _pOverlayPanel.Bottom - botPad - addBarH,
                    Math.Max(60, _pOverlayPanel.Width - padX * 2),
                    addBarH)
                : Rectangle.Empty;
        }

        public override void Update(GameTime gameTime)
        {
            if (!Visible)
                return;

            base.Update(gameTime);

            ComputeActualLayout(out _pPanel, out _pCloseBtn, out _pContent, out _pSaveBtn, out _pCancelBtn, out float sRef);
            if (_subOverlay != SubOverlay.None)
                ComputeOverlayLayout(_pPanel, sRef);

            if (TextFieldControl.IsMobileKeyboardOpen)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                return;
            }

            if (_isPromptingKeyboard)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                return;
            }

            var touches = MuGame.Instance != null ? MuGame.Instance.Touch : default;
            var mouse = MuGame.Instance != null ? MuGame.Instance.UiMouseState : Mouse.GetState();
            bool mouseLeftDown = mouse.LeftButton == ButtonState.Pressed;
            float dragThreshold = MathF.Max(8f, 18f * sRef);

            // Handle active touch tracking
            if (touches.Count > 0)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                HandleTouchInput(touches, dragThreshold);
                _prevMouseLeftDown = mouseLeftDown;
                _prevScrollWheel = mouse.ScrollWheelValue;
                return;
            }

            if (_activeTouchId.HasValue)
            {
                // Finger lifted outside touches list
                _activeTouchId = null;
                _touchStartedInside = false;
                _isDragging = false;
                _pressedAction = ActionId.None;
                _pressedRect = Rectangle.Empty;
            }

            // Mouse wheel scrolling
            int scrollDelta = mouse.ScrollWheelValue - _prevScrollWheel;
            _prevScrollWheel = mouse.ScrollWheelValue;
            if (scrollDelta != 0 && _pPanel.Contains(mouse.Position))
            {
                float step = -scrollDelta * 0.45f;
                ApplyScrollDelta(step);
            }

            // Desktop / simulator mouse fallback
            bool freshPress = mouseLeftDown && !_prevMouseLeftDown;
            bool released = !mouseLeftDown && _prevMouseLeftDown;
            _prevMouseLeftDown = mouseLeftDown;

            if (freshPress)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                HandlePointerDown(mouse.X, mouse.Y);
            }
            else if (mouseLeftDown && _touchStartedInside)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                HandlePointerMove(mouse.Y, dragThreshold);
            }
            else if (released && _touchStartedInside)
            {
                MobileInputGuard.ConsumeFrame(Scene);
                HandlePointerUp(mouse.X, mouse.Y);
            }
            else if (_pPanel.Contains(mouse.Position))
            {
                // Always block world hover/clicks over the modal
                Scene?.SetMouseInputConsumed();
            }
        }

        private void HandleTouchInput(TouchCollection touches, float dragThreshold)
        {
            if (!_activeTouchId.HasValue)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.State != TouchLocationState.Pressed)
                        continue;

                    int px = (int)MathF.Round(t.Position.X);
                    int py = (int)MathF.Round(t.Position.Y);
                    _activeTouchId = t.Id;
                    HandlePointerDown(px, py);
                    MobileInputGuard.ConsumeTouchUntilRelease(t.Id, Scene);
                    break;
                }
                return;
            }

            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.Id != _activeTouchId.Value)
                    continue;

                int px = (int)MathF.Round(t.Position.X);
                int py = (int)MathF.Round(t.Position.Y);

                if (t.State == TouchLocationState.Moved)
                {
                    HandlePointerMove(py, dragThreshold);
                }
                else if (t.State == TouchLocationState.Released || t.State == TouchLocationState.Invalid)
                {
                    HandlePointerUp(px, py);
                    _activeTouchId = null;
                }
                return;
            }

            _activeTouchId = null;
            _touchStartedInside = false;
            _isDragging = false;
            _pressedAction = ActionId.None;
            _pressedRect = Rectangle.Empty;
        }

        private void HandlePointerDown(int px, int py)
        {
            Rectangle activePanel = _subOverlay != SubOverlay.None ? _pOverlayPanel : _pPanel;
            _touchStartedInside = activePanel.Contains(px, py);
            _isDragging = false;
            _dragStartY = py;
            _dragLastY = py;
            _pressedAction = ActionId.None;
            _pressedRect = Rectangle.Empty;
            _pressedIndex = -1;
            _pressedParam = 0;

            if (!_touchStartedInside)
            {
                // Close sub-overlay or modal when tapping outside
                if (_subOverlay != SubOverlay.None)
                {
                    if (_pPanel.Contains(px, py))
                    {
                        _subOverlay = SubOverlay.None;
                        _overlayNotice = string.Empty;
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    }
                    else
                    {
                        Close();
                        SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    }
                }
                else
                {
                    Close();
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                }
                return;
            }

            if (_subOverlay != SubOverlay.None)
            {
                if (_pOverlayCloseBtn.Contains(px, py))
                {
                    _pressedRect = _pOverlayCloseBtn;
                    return;
                }
                if (_subOverlay == SubOverlay.NameListEditor && _pOverlayAddBtn.Contains(px, py))
                {
                    _pressedRect = _pOverlayAddBtn;
                    return;
                }
                if (_pOverlayList.Contains(px, py))
                {
                    for (int i = 0; i < _overlayHits.Count; i++)
                    {
                        if (_overlayHits[i].Rect.Contains(px, py))
                        {
                            _pressedAction = _overlayHits[i].Action;
                            _pressedParam = _overlayHits[i].Param;
                            _pressedIndex = _overlayHits[i].Index;
                            _pressedRect = _overlayHits[i].Rect;
                            break;
                        }
                    }
                }
                return;
            }

            if (_pCloseBtn.Contains(px, py)) { _pressedRect = _pCloseBtn; return; }
            if (_pSaveBtn.Contains(px, py)) { _pressedRect = _pSaveBtn; return; }
            if (_pCancelBtn.Contains(px, py)) { _pressedRect = _pCancelBtn; return; }
            for (int i = 0; i < 3; i++)
            {
                if (_pTabs[i].Contains(px, py))
                {
                    _pressedRect = _pTabs[i];
                    return;
                }
            }

            if (_pContent.Contains(px, py))
            {
                for (int i = 0; i < _contentHits.Count; i++)
                {
                    if (_contentHits[i].Rect.Contains(px, py))
                    {
                        _pressedAction = _contentHits[i].Action;
                        _pressedParam = _contentHits[i].Param;
                        _pressedIndex = _contentHits[i].Index;
                        _pressedRect = _contentHits[i].Rect;
                        break;
                    }
                }
            }
        }

        private void HandlePointerMove(int py, float dragThreshold)
        {
            if (!_touchStartedInside)
                return;

            float totalDy = MathF.Abs(py - _dragStartY);
            if (!_isDragging && totalDy >= dragThreshold)
            {
                Rectangle scrollArea = _subOverlay != SubOverlay.None ? _pOverlayList : _pContent;
                if (scrollArea.Contains(scrollArea.Center.X, (int)MathF.Round(_dragStartY)))
                {
                    _isDragging = true;
                    _pressedAction = ActionId.None;
                    _pressedRect = Rectangle.Empty;
                }
            }

            if (_isDragging)
            {
                float dy = _dragLastY - py;
                ApplyScrollDelta(dy);
            }

            _dragLastY = py;
        }

        private void HandlePointerUp(int px, int py)
        {
            bool wasDragging = _isDragging;
            ActionId pressedAction = _pressedAction;
            ushort pressedParam = _pressedParam;
            int pressedIndex = _pressedIndex;
            Rectangle pressedRect = _pressedRect;

            _touchStartedInside = false;
            _isDragging = false;
            _pressedAction = ActionId.None;
            _pressedRect = Rectangle.Empty;
            _pressedIndex = -1;
            _pressedParam = 0;

            if (wasDragging)
                return;

            if (_subOverlay != SubOverlay.None)
            {
                if (_pOverlayCloseBtn.Contains(px, py) && pressedRect == _pOverlayCloseBtn)
                {
                    _subOverlay = SubOverlay.None;
                    _overlayNotice = string.Empty;
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    return;
                }

                if (_subOverlay == SubOverlay.NameListEditor && _pOverlayAddBtn.Contains(px, py) && pressedRect == _pOverlayAddBtn)
                {
                    PromptAddItemName();
                    return;
                }

                if (_pOverlayList.Contains(px, py) && pressedRect.Contains(px, py))
                {
                    if (_subOverlay == SubOverlay.SkillPicker)
                    {
                        SelectPickerSkill(pressedParam);
                        return;
                    }
                    if (_subOverlay == SubOverlay.NameListEditor && pressedIndex >= 0 && pressedIndex < _draft.ItemNameFilters.Count)
                    {
                        if (pressedParam == 1) // Edit
                            PromptEditItemName(pressedIndex);
                        else if (pressedParam == 2) // Delete
                        {
                            _draft.ItemNameFilters.RemoveAt(pressedIndex);
                            _overlayNotice = string.Empty;
                            RebuildRows();
                            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                        }
                        return;
                    }
                }
                return;
            }

            if (_pCloseBtn.Contains(px, py) && pressedRect == _pCloseBtn)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                return;
            }

            if (_pCancelBtn.Contains(px, py) && pressedRect == _pCancelBtn)
            {
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                Close();
                return;
            }

            if (_pSaveBtn.Contains(px, py) && pressedRect == _pSaveBtn)
            {
                _draft.ValidateAndClamp();
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                SaveRequested?.Invoke(_draft.Clone());
                Close(notifyClosed: false);
                Closed?.Invoke();
                return;
            }

            for (int i = 0; i < 3; i++)
            {
                if (_pTabs[i].Contains(px, py) && pressedRect == _pTabs[i])
                {
                    var targetTab = (HelperTab)i;
                    if (_activeTab != targetTab)
                    {
                        _activeTab = targetTab;
                        RebuildRows();
                    }
                    SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
                    return;
                }
            }

            if (pressedAction != ActionId.None && _pContent.Contains(px, py) && pressedRect.Contains(px, py))
            {
                ExecuteAction(pressedAction, pressedParam);
                SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
            }
        }

        private void ApplyScrollDelta(float dy)
        {
            if (_subOverlay != SubOverlay.None)
            {
                _overlayScrollY = Math.Clamp(_overlayScrollY + dy, 0f, _overlayMaxScrollY);
                return;
            }

            int idx = (int)_activeTab;
            _tabScrollY[idx] = Math.Clamp(_tabScrollY[idx] + dy, 0f, _tabMaxScrollY);
        }

        private void ExecuteAction(ActionId action, ushort param)
        {
            switch (action)
            {
                case ActionId.HuntRangeDec: _draft.HuntRange = Math.Max(MobileHelperConfig.MinRange, _draft.HuntRange - 1); break;
                case ActionId.HuntRangeInc: _draft.HuntRange = Math.Min(MobileHelperConfig.MaxRange, _draft.HuntRange + 1); break;
                case ActionId.AutoAttackToggle: _draft.AutoAttack = !_draft.AutoAttack; break;
                case ActionId.RetaliateToggle: _draft.RetaliateMode = !_draft.RetaliateMode; break;
                case ActionId.PrimarySkillPick:
                case ActionId.SecondarySkill2Pick:
                case ActionId.SecondarySkill3Pick:
                    _pickerTargetSlot = action;
                    RefreshPickerSkills();
                    _overlayScrollY = 0f;
                    _subOverlay = SubOverlay.SkillPicker;
                    return;
                case ActionId.BuffToggle:
                    _draft.SetBuffEnabled(param, !_draft.IsBuffEnabled(param));
                    break;
                case ActionId.AutoPotionToggle: _draft.AutoPotion = !_draft.AutoPotion; break;
                case ActionId.HpThresholdDec: _draft.HpThresholdPercent = Math.Max(MobileHelperConfig.MinPercent, _draft.HpThresholdPercent - MobileHelperConfig.PercentStep); break;
                case ActionId.HpThresholdInc: _draft.HpThresholdPercent = Math.Min(MobileHelperConfig.MaxPercent, _draft.HpThresholdPercent + MobileHelperConfig.PercentStep); break;
                case ActionId.MpThresholdDec: _draft.MpThresholdPercent = Math.Max(MobileHelperConfig.MinPercent, _draft.MpThresholdPercent - MobileHelperConfig.PercentStep); break;
                case ActionId.MpThresholdInc: _draft.MpThresholdPercent = Math.Min(MobileHelperConfig.MaxPercent, _draft.MpThresholdPercent + MobileHelperConfig.PercentStep); break;
                case ActionId.AutoHealToggle: _draft.AutoHeal = !_draft.AutoHeal; break;
                case ActionId.HealThresholdDec: _draft.HealThresholdPercent = Math.Max(MobileHelperConfig.MinPercent, _draft.HealThresholdPercent - MobileHelperConfig.PercentStep); break;
                case ActionId.HealThresholdInc: _draft.HealThresholdPercent = Math.Min(MobileHelperConfig.MaxPercent, _draft.HealThresholdPercent + MobileHelperConfig.PercentStep); break;
                case ActionId.ReturnToOriginToggle: _draft.ReturnToOrigin = !_draft.ReturnToOrigin; break;
                case ActionId.ReturnAfterDec: _draft.ReturnAfterSeconds = Math.Max(MobileHelperConfig.MinReturnSeconds, _draft.ReturnAfterSeconds - 1); break;
                case ActionId.ReturnAfterInc: _draft.ReturnAfterSeconds = Math.Min(MobileHelperConfig.MaxReturnSeconds, _draft.ReturnAfterSeconds + 1); break;
                case ActionId.PartyModeToggle: _draft.PartyMode = !_draft.PartyMode; break;
                case ActionId.PartyHealToggle: _draft.PartyHeal = !_draft.PartyHeal; break;
                case ActionId.PartyBuffToggle: _draft.PartyBuff = !_draft.PartyBuff; break;
                case ActionId.LootRangeDec: _draft.LootRange = Math.Max(MobileHelperConfig.MinRange, _draft.LootRange - 1); break;
                case ActionId.LootRangeInc: _draft.LootRange = Math.Min(MobileHelperConfig.MaxRange, _draft.LootRange + 1); break;
                case ActionId.LootAllToggle: _draft.LootAll = !_draft.LootAll; break;
                case ActionId.LootZenToggle: _draft.LootZen = !_draft.LootZen; break;
                case ActionId.LootJewelsToggle: _draft.LootJewels = !_draft.LootJewels; break;
                case ActionId.LootExcellentToggle: _draft.LootExcellent = !_draft.LootExcellent; break;
                case ActionId.LootAncientToggle: _draft.LootAncient = !_draft.LootAncient; break;
                case ActionId.LootByNameToggle: _draft.LootByName = !_draft.LootByName; break;
                case ActionId.EditNameList:
                    _overlayScrollY = 0f;
                    _overlayNotice = string.Empty;
                    _subOverlay = SubOverlay.NameListEditor;
                    return;
                case ActionId.AutoRepairToggle: _draft.AutoRepair = !_draft.AutoRepair; break;
            }

            RebuildRows();
        }

        private void SelectPickerSkill(ushort skillId)
        {
            switch (_pickerTargetSlot)
            {
                case ActionId.PrimarySkillPick: _draft.PrimarySkillId = skillId; break;
                case ActionId.SecondarySkill2Pick: _draft.SecondarySkill2Id = skillId; break;
                case ActionId.SecondarySkill3Pick: _draft.SecondarySkill3Id = skillId; break;
            }

            _subOverlay = SubOverlay.None;
            RebuildRows();
            SoundController.Instance?.PlayBuffer("Sound/iButtonClick.wav");
        }

        private async void PromptAddItemName()
        {
            if (_draft.ItemNameFilters.Count >= MobileHelperConfig.MaxItemNameFilters)
            {
                _overlayNotice = $"Đã đạt tối đa {MobileHelperConfig.MaxItemNameFilters} mục.";
                return;
            }

            if (TextFieldControl.PlatformKeyboardHandler == null)
            {
                _overlayNotice = "Nền tảng hiện tại chưa hỗ trợ bàn phím nhập tên.";
                return;
            }

            _isPromptingKeyboard = true;
            try
            {
                var req = new MobileKeyboardRequest(
                    title: "Thêm tên vật phẩm",
                    placeholder: "Ví dụ: Bless, Chaos, Dragon...",
                    defaultText: string.Empty,
                    isPassword: false,
                    submitOnConfirm: false,
                    maxLength: MobileHelperConfig.MaxItemNameLength);
                string? result = await TextFieldControl.ShowMobileKeyboardAsync(req).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (result == null)
                        return;

                    string clean = MobileHelperConfig.NormalizeItemName(result);
                    if (clean.Length == 0)
                    {
                        _overlayNotice = "Tên vật phẩm không được để trống.";
                        return;
                    }

                    for (int i = 0; i < _draft.ItemNameFilters.Count; i++)
                    {
                        if (string.Equals(_draft.ItemNameFilters[i], clean, StringComparison.OrdinalIgnoreCase))
                        {
                            _overlayNotice = $"'{clean}' đã có trong danh sách.";
                            return;
                        }
                    }

                    _draft.ItemNameFilters.Add(clean);
                    _overlayNotice = string.Empty;
                    RebuildRows();
                });
            }
            finally
            {
                MuGame.ScheduleOnMainThread(() => _isPromptingKeyboard = false);
            }
        }

        private async void PromptEditItemName(int index)
        {
            if ((uint)index >= (uint)_draft.ItemNameFilters.Count)
                return;

            if (TextFieldControl.PlatformKeyboardHandler == null)
            {
                _overlayNotice = "Nền tảng hiện tại chưa hỗ trợ bàn phím nhập tên.";
                return;
            }

            string current = _draft.ItemNameFilters[index];
            _isPromptingKeyboard = true;
            try
            {
                var req = new MobileKeyboardRequest(
                    title: "Chỉnh sửa tên vật phẩm",
                    placeholder: "Ví dụ: Jewel of Bless",
                    defaultText: current,
                    isPassword: false,
                    submitOnConfirm: false,
                    maxLength: MobileHelperConfig.MaxItemNameLength);
                string? result = await TextFieldControl.ShowMobileKeyboardAsync(req).ConfigureAwait(false);
                MuGame.ScheduleOnMainThread(() =>
                {
                    if (result == null || (uint)index >= (uint)_draft.ItemNameFilters.Count)
                        return;

                    string clean = MobileHelperConfig.NormalizeItemName(result);
                    if (clean.Length == 0)
                    {
                        _overlayNotice = "Tên vật phẩm không được để trống.";
                        return;
                    }

                    for (int i = 0; i < _draft.ItemNameFilters.Count; i++)
                    {
                        if (i != index && string.Equals(_draft.ItemNameFilters[i], clean, StringComparison.OrdinalIgnoreCase))
                        {
                            _overlayNotice = $"'{clean}' đã có trong danh sách.";
                            return;
                        }
                    }

                    _draft.ItemNameFilters[index] = clean;
                    _overlayNotice = string.Empty;
                    RebuildRows();
                });
            }
            finally
            {
                MuGame.ScheduleOnMainThread(() => _isPromptingKeyboard = false);
            }
        }

        public override void Draw(GameTime gameTime)
        {
            if (!Visible)
                return;

            var gm = GraphicsManager.Instance;
            var sb = gm?.Sprite;
            var pixel = gm?.Pixel;
            var font = gm?.Font;
            var gd = gm?.GraphicsDevice;
            if (sb == null || pixel == null || gd == null || gd.IsDisposed)
                return;

            ComputeActualLayout(out _pPanel, out _pCloseBtn, out _pContent, out _pSaveBtn, out _pCancelBtn, out float sRef);
            if (_subOverlay != SubOverlay.None)
                ComputeOverlayLayout(_pPanel, sRef);

            bool wasInBatch = SpriteBatchScope.BatchIsBegun;
            if (wasInBatch)
                sb.End();

            Matrix uiTransform = UiScaler.GetNativeUiTransform(gd);
            Rectangle prevScissor = gd.ScissorRectangle;
            try
            {
                sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, uiTransform);

                int borderT = Math.Max(1, (int)MathF.Round(MathF.Min(sRef * 1.4f, 2f)));
                int panelR = Math.Clamp((int)MathF.Round(8f * sRef), 3, 8);
                int btnR = Math.Clamp((int)MathF.Round(4f * sRef), 2, 5);

                // Main panel frame matching reference screenshots
                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pPanel, panelR, borderT, OrnateHudSkin.IsModernEnabled ? OrnateHudSkin.PanelTint : ModalPanelBg, OrnateHudSkin.IsModernEnabled ? OrnateHudSkin.GoldDim : ModalOuterBorder);
                if (OrnateHudSkin.IsModernEnabled)
                {
                    OrnateHudSkin.Preload();
                    OrnateHudSkin.DrawOrnateFrameOverlay(sb, _pPanel, sRef);
                }

                // Title bar
                if (font != null)
                {
                    int titleTop = _pPanel.Y;
                    int titleH = _pTabs[0].Y - _pPanel.Y;
                    var titleArea = new Rectangle(_pPanel.X + 12, titleTop, Math.Max(40, _pPanel.Width - 24 - _pCloseBtn.Width), titleH);
                    DrawFittedTextCentered(sb, font, WindowTitle, titleArea, MobileHudTheme.GoldText, 0.72f * sRef, maxScale: 1.05f, bold: true);
                }

                // Subtle close 'X' button top-right
                DrawCloseGlyphButton(sb, gd, pixel, font, _pCloseBtn, btnR, borderT, _pressedRect == _pCloseBtn, sRef);

                // Three tabs: Hunting | Recovery | Loot
                for (int i = 0; i < 3; i++)
                {
                    bool active = (int)_activeTab == i;
                    Color fill = active ? TabActiveBg : TabInactiveBg;
                    Color border = active ? TabActiveBorder : TabInactiveBorder;
                    Color textCol = active ? MobileHudTheme.GoldTextActive : MobileHudTheme.WhiteSoft;
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pTabs[i], btnR, borderT, fill, border);
                    if (font != null)
                        DrawFittedTextCentered(sb, font, TabLabels[i], _pTabs[i], textCol, 0.62f * sRef, maxScale: 0.92f, bold: active);
                }

                // Fixed bottom footer: Lưu | Hủy
                DrawFooterButton(sb, gd, pixel, font, _pSaveBtn, "Lưu", MobileHudTheme.GoldText, btnR, borderT, _pressedRect == _pSaveBtn, sRef);
                DrawFooterButton(sb, gd, pixel, font, _pCancelBtn, "Hủy", MobileHudTheme.WhiteSoft, btnR, borderT, _pressedRect == _pCancelBtn, sRef);

                sb.End();

                // Clipped scrollable content rows
                DrawContentRows(sb, gd, pixel, font, sRef, btnR, borderT, prevScissor);

                // Inline sub-overlay (Skill Picker or Item Name Filter Editor)
                if (_subOverlay != SubOverlay.None)
                {
                    DrawSubOverlay(sb, gd, pixel, font, sRef, panelR, btnR, borderT, prevScissor);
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

        private void DrawContentRows(
            SpriteBatch sb,
            GraphicsDevice gd,
            Texture2D pixel,
            SpriteFont? font,
            float sRef,
            int btnR,
            int borderT,
            Rectangle prevScissor)
        {
            _contentHits.Clear();

            float rowGap = MathF.Max(4f, 12f * sRef);
            float totalH = 0f;
            for (int i = 0; i < _rows.Count; i++)
            {
                totalH += MathF.Max(22f, _rows[i].HeightRef * sRef);
                if (i < _rows.Count - 1) totalH += rowGap;
            }

            _tabMaxScrollY = MathF.Max(0f, totalH - _pContent.Height);
            int tabIdx = (int)_activeTab;
            _tabScrollY[tabIdx] = Math.Clamp(_tabScrollY[tabIdx], 0f, _tabMaxScrollY);
            float scrollY = _tabScrollY[tabIdx];

            Rectangle clipRect = Rectangle.Intersect(UiScaler.ScaleToRenderTarget(_pContent, gd), gd.Viewport.Bounds);
            if (clipRect.Width <= 0 || clipRect.Height <= 0)
                return;

            gd.ScissorRectangle = clipRect;
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer, null, UiScaler.GetNativeUiTransform(gd));

            float y = _pContent.Y - scrollY;
            int rightCtrlReserve = _tabMaxScrollY > 1f ? Math.Max(6, (int)MathF.Round(12f * sRef)) : 0;
            int rowX = _pContent.X;
            int rowW = Math.Max(60, _pContent.Width - rightCtrlReserve);

            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                int rowH = Math.Max(22, (int)MathF.Round(row.HeightRef * sRef));
                var rowRect = new Rectangle(rowX, (int)MathF.Round(y), rowW, rowH);
                y += rowH + rowGap;

                if (rowRect.Bottom < _pContent.Y - 4 || rowRect.Y > _pContent.Bottom + 4)
                    continue;

                switch (row.Kind)
                {
                    case RowKind.SectionHeader:
                        if (font != null)
                        {
                            DrawFittedTextLeft(sb, font, row.Label, rowRect, MobileHudTheme.GoldText, 0.56f * sRef, maxScale: 0.85f);
                        }
                        break;

                    case RowKind.InfoNote:
                        if (font != null)
                        {
                            DrawFittedTextLeft(sb, font, row.Label, rowRect, MobileHudTheme.MutedGray, 0.46f * sRef, maxScale: 0.72f);
                        }
                        break;

                    case RowKind.Stepper:
                        DrawStepperRow(sb, gd, pixel, font, rowRect, row, sRef, btnR, borderT);
                        break;

                    case RowKind.Toggle:
                        DrawToggleRow(sb, gd, pixel, font, rowRect, row, sRef, btnR, borderT);
                        break;

                    case RowKind.SkillSlot:
                        DrawSkillSlotRow(sb, gd, pixel, font, rowRect, row, sRef, btnR, borderT);
                        break;

                    case RowKind.BuffRow:
                        DrawBuffRow(sb, gd, pixel, font, rowRect, row, sRef, btnR, borderT);
                        break;

                    case RowKind.LootChips:
                        DrawLootChipsRow(sb, gd, pixel, font, rowRect, sRef, btnR, borderT);
                        break;

                    case RowKind.NameFilterRow:
                        DrawNameFilterRow(sb, gd, pixel, font, rowRect, row, sRef, btnR, borderT);
                        break;
                }
            }

            // Subtle scroll indicator when tab overflows
            if (_tabMaxScrollY > 1f)
            {
                int trackW = Math.Max(3, (int)MathF.Round(5f * sRef));
                var track = new Rectangle(_pContent.Right - trackW, _pContent.Y, trackW, _pContent.Height);
                sb.Draw(pixel, track, ScrollTrackColor);
                float ratio = _pContent.Height / MathF.Max(1f, totalH);
                int thumbH = Math.Max(18, (int)MathF.Round(_pContent.Height * ratio));
                float t = scrollY / MathF.Max(1f, _tabMaxScrollY);
                int thumbY = _pContent.Y + (int)MathF.Round((_pContent.Height - thumbH) * t);
                sb.Draw(pixel, new Rectangle(track.X, thumbY, trackW, thumbH), ScrollThumbColor);
            }

            sb.End();
            gd.ScissorRectangle = prevScissor;
        }

        private void DrawStepperRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, SettingRow row, float sRef, int btnR, int borderT)
        {
            int btnSize = Math.Clamp((int)MathF.Round(rowRect.Height * 0.86f), 26, Math.Max(26, (int)MathF.Round(104f * sRef)));
            int valueW = Math.Clamp((int)MathF.Round(154f * sRef), 58, Math.Max(60, rowRect.Width / 4));
            int ctrlX = rowRect.Right - (btnSize * 2 + valueW);

            var labelRect = new Rectangle(rowRect.X, rowRect.Y, Math.Max(40, ctrlX - rowRect.X - 8), rowRect.Height);
            if (font != null)
                DrawFittedTextLeft(sb, font, row.Label, labelRect, row.IsDimmed ? MobileHudTheme.MutedGray : MobileHudTheme.WhiteSoft, 0.56f * sRef, maxScale: 0.86f);

            int ctrlY = rowRect.Y + (rowRect.Height - btnSize) / 2;
            var decRect = new Rectangle(ctrlX, ctrlY, btnSize, btnSize);
            var valRect = new Rectangle(decRect.Right, ctrlY, valueW, btnSize);
            var incRect = new Rectangle(valRect.Right, ctrlY, btnSize, btnSize);

            bool decPressed = _pressedAction == row.ActionA && _pressedRect == decRect;
            bool incPressed = _pressedAction == row.ActionB && _pressedRect == incRect;

            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, decRect, btnR, borderT, decPressed ? StepperBgPressed : StepperBg, StepperBorder);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, incRect, btnR, borderT, incPressed ? StepperBgPressed : StepperBg, StepperBorder);

            if (font != null)
            {
                DrawFittedTextCentered(sb, font, "-", decRect, MobileHudTheme.WhiteSoft, 0.68f * sRef, maxScale: 1.0f, bold: true);
                DrawFittedTextCentered(sb, font, row.ValueText, valRect, MobileHudTheme.GoldTextActive, 0.56f * sRef, maxScale: 0.86f, bold: true);
                DrawFittedTextCentered(sb, font, "+", incRect, MobileHudTheme.WhiteSoft, 0.68f * sRef, maxScale: 1.0f, bold: true);
            }

            _contentHits.Add(new HitButton { Rect = decRect, Action = row.ActionA });
            _contentHits.Add(new HitButton { Rect = incRect, Action = row.ActionB });
        }

        private void DrawToggleRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, SettingRow row, float sRef, int btnR, int borderT)
        {
            int btnW = Math.Clamp((int)MathF.Round(218f * sRef), 68, Math.Max(70, rowRect.Width / 2));
            int btnH = Math.Clamp((int)MathF.Round(rowRect.Height * 0.84f), 26, rowRect.Height);
            var btnRect = new Rectangle(rowRect.Right - btnW, rowRect.Y + (rowRect.Height - btnH) / 2, btnW, btnH);

            var labelRect = new Rectangle(rowRect.X, rowRect.Y, Math.Max(40, btnRect.X - rowRect.X - 8), rowRect.Height);
            if (font != null)
                DrawFittedTextLeft(sb, font, row.Label, labelRect, row.IsDimmed ? MobileHudTheme.MutedGray : MobileHudTheme.WhiteSoft, 0.56f * sRef, maxScale: 0.86f);

            DrawToggleButton(sb, gd, pixel, font, btnRect, row.ToggleValue, btnR, borderT, sRef, _pressedAction == row.ActionA && _pressedRect == btnRect);
            _contentHits.Add(new HitButton { Rect = btnRect, Action = row.ActionA, Param = row.SkillId });
        }

        private void DrawSkillSlotRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, SettingRow row, float sRef, int btnR, int borderT)
        {
            int labelW = Math.Clamp((int)MathF.Round(250f * sRef), 84, Math.Max(90, rowRect.Width / 3));
            var labelRect = new Rectangle(rowRect.X, rowRect.Y, labelW, rowRect.Height);
            if (font != null)
                DrawFittedTextLeft(sb, font, row.Label, labelRect, MobileHudTheme.WhiteSoft, 0.56f * sRef, maxScale: 0.86f);

            int iconSize = Math.Clamp((int)MathF.Round(rowRect.Height * 0.86f), 32, Math.Max(32, (int)MathF.Round(90f * sRef)));
            var iconRect = new Rectangle(labelRect.Right + Math.Max(6, (int)MathF.Round(10f * sRef)), rowRect.Y + (rowRect.Height - iconSize) / 2, iconSize, iconSize);
            var hitRect = new Rectangle(iconRect.X, rowRect.Y, Math.Max(iconSize, rowRect.Right - iconRect.X), rowRect.Height);

            bool pressed = _pressedAction == row.ActionA && _pressedRect == hitRect;
            Color boxBg = pressed ? StepperBgPressed : MobileHudTheme.WindowSlotEmptyBg;
            Color boxBorder = row.SkillId != 0 ? MobileHudTheme.GoldDim : MobileHudTheme.WindowPanelBorder;
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, iconRect, btnR, borderT, boxBg, boxBorder);

            if (row.SkillId != 0)
            {
                var def = SkillDatabase.GetSkillDefinition(row.SkillId);
                var innerIcon = new Rectangle(iconRect.X + 2, iconRect.Y + 2, Math.Max(4, iconRect.Width - 4), Math.Max(4, iconRect.Height - 4));
                if (SkillSlotControl.TryGetSkillIconSprite(gd, row.SkillId, def?.MagicIcon ?? 0, usable: true, out var sprite, out _))
                {
                    var fit = SkillIconAtlas.ComputeAspectFitRect(innerIcon, sprite.SourceRect.Width, sprite.SourceRect.Height, 1f);
                    sb.Draw(sprite.Texture, fit, sprite.SourceRect, Color.White);
                }
            }

            if (font != null)
            {
                var nameRect = new Rectangle(iconRect.Right + Math.Max(8, (int)MathF.Round(14f * sRef)), rowRect.Y, Math.Max(40, rowRect.Right - iconRect.Right - 14), rowRect.Height);
                Color nameColor = row.SkillId != 0 ? MobileHudTheme.GoldTextActive : MobileHudTheme.MutedGray;
                DrawFittedTextLeft(sb, font, row.ValueText, nameRect, nameColor, 0.50f * sRef, maxScale: 0.78f);
            }

            _contentHits.Add(new HitButton { Rect = hitRect, Action = row.ActionA });
        }

        private void DrawBuffRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, SettingRow row, float sRef, int btnR, int borderT)
        {
            int iconSize = Math.Clamp((int)MathF.Round(rowRect.Height * 0.76f), 26, Math.Max(26, (int)MathF.Round(66f * sRef)));
            var iconRect = new Rectangle(rowRect.X, rowRect.Y + (rowRect.Height - iconSize) / 2, iconSize, iconSize);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, iconRect, btnR, borderT, MobileHudTheme.WindowSlotEmptyBg, row.ToggleValue ? MobileHudTheme.GoldDim : MobileHudTheme.WindowPanelBorder);

            var def = SkillDatabase.GetSkillDefinition(row.SkillId);
            var innerIcon = new Rectangle(iconRect.X + 2, iconRect.Y + 2, Math.Max(4, iconRect.Width - 4), Math.Max(4, iconRect.Height - 4));
            if (SkillSlotControl.TryGetSkillIconSprite(gd, row.SkillId, def?.MagicIcon ?? 0, usable: true, out var sprite, out _))
            {
                var fit = SkillIconAtlas.ComputeAspectFitRect(innerIcon, sprite.SourceRect.Width, sprite.SourceRect.Height, 1f);
                sb.Draw(sprite.Texture, fit, sprite.SourceRect, Color.White);
            }

            int btnW = Math.Clamp((int)MathF.Round(180f * sRef), 60, Math.Max(62, rowRect.Width / 3));
            int btnH = Math.Clamp((int)MathF.Round(rowRect.Height * 0.80f), 24, rowRect.Height);
            var btnRect = new Rectangle(rowRect.Right - btnW, rowRect.Y + (rowRect.Height - btnH) / 2, btnW, btnH);

            var labelRect = new Rectangle(iconRect.Right + 8, rowRect.Y, Math.Max(40, btnRect.X - iconRect.Right - 14), rowRect.Height);
            if (font != null)
                DrawFittedTextLeft(sb, font, row.Label, labelRect, MobileHudTheme.WhiteSoft, 0.50f * sRef, maxScale: 0.78f);

            DrawToggleButton(sb, gd, pixel, font, btnRect, row.ToggleValue, btnR, borderT, sRef, _pressedAction == row.ActionA && _pressedParam == row.SkillId);
            _contentHits.Add(new HitButton { Rect = btnRect, Action = row.ActionA, Param = row.SkillId });
        }

        private void DrawLootChipsRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, float sRef, int btnR, int borderT)
        {
            int gap = Math.Max(4, (int)MathF.Round(8f * sRef));
            int chipW = (rowRect.Width - gap * 3) / 4;
            int chipH = Math.Clamp((int)MathF.Round(rowRect.Height * 0.88f), 26, rowRect.Height);
            int chipY = rowRect.Y + (rowRect.Height - chipH) / 2;

            DrawChip(0, "Zen", _draft.LootZen, ActionId.LootZenToggle);
            DrawChip(1, "Ngọc", _draft.LootJewels, ActionId.LootJewelsToggle);
            DrawChip(2, "Excellent", _draft.LootExcellent, ActionId.LootExcellentToggle);
            DrawChip(3, "Ancient", _draft.LootAncient, ActionId.LootAncientToggle);

            void DrawChip(int idx, string text, bool active, ActionId action)
            {
                int w = idx == 3 ? (rowRect.Width - (chipW + gap) * 3) : chipW;
                var r = new Rectangle(rowRect.X + idx * (chipW + gap), chipY, Math.Max(20, w), chipH);
                Color fill = active ? ChipActiveBg : ChipInactiveBg;
                Color border = active ? ChipActiveBorder : ChipInactiveBorder;
                Color fg = active ? MobileHudTheme.GoldTextActive : MobileHudTheme.MutedGray;
                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, r, btnR, borderT, fill, border);
                if (font != null)
                    DrawFittedTextCentered(sb, font, text, r, fg, 0.50f * sRef, maxScale: 0.78f, bold: active);
                _contentHits.Add(new HitButton { Rect = r, Action = action });
            }
        }

        private void DrawNameFilterRow(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rowRect, SettingRow row, float sRef, int btnR, int borderT)
        {
            int gap = Math.Max(4, (int)MathF.Round(8f * sRef));
            int editW = Math.Clamp((int)MathF.Round(240f * sRef), 76, Math.Max(80, rowRect.Width / 3));
            int toggleW = Math.Clamp((int)MathF.Round(180f * sRef), 58, Math.Max(60, rowRect.Width / 4));
            int btnH = Math.Clamp((int)MathF.Round(rowRect.Height * 0.84f), 26, rowRect.Height);
            int btnY = rowRect.Y + (rowRect.Height - btnH) / 2;

            var editRect = new Rectangle(rowRect.Right - editW, btnY, editW, btnH);
            var toggleRect = new Rectangle(editRect.X - gap - toggleW, btnY, toggleW, btnH);
            var labelRect = new Rectangle(rowRect.X, rowRect.Y, Math.Max(40, toggleRect.X - rowRect.X - 8), rowRect.Height);

            if (font != null)
                DrawFittedTextLeft(sb, font, row.Label, labelRect, MobileHudTheme.WhiteSoft, 0.54f * sRef, maxScale: 0.82f);

            DrawToggleButton(sb, gd, pixel, font, toggleRect, row.ToggleValue, btnR, borderT, sRef, _pressedAction == row.ActionA && _pressedRect == toggleRect);

            bool editPressed = _pressedAction == row.ActionB && _pressedRect == editRect;
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, editRect, btnR, borderT, editPressed ? StepperBgPressed : FooterBtnBg, FooterBtnBorder);
            if (font != null)
                DrawFittedTextCentered(sb, font, row.ValueText, editRect, MobileHudTheme.GoldText, 0.50f * sRef, maxScale: 0.78f, bold: true);

            _contentHits.Add(new HitButton { Rect = toggleRect, Action = row.ActionA });
            _contentHits.Add(new HitButton { Rect = editRect, Action = row.ActionB });
        }

        private void DrawSubOverlay(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            float sRef, int panelR, int btnR, int borderT, Rectangle prevScissor)
        {
            _overlayHits.Clear();

            Matrix uiTransform = UiScaler.GetNativeUiTransform(gd);
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, uiTransform);
            sb.Draw(pixel, _pPanel, OverlayBackdrop);
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pOverlayPanel, panelR, borderT, OverlayPanelBg, ModalOuterBorder);

            string title = _subOverlay switch
            {
                SubOverlay.SkillPicker => _pickerTargetSlot switch
                {
                    ActionId.PrimarySkillPick => "Chọn kỹ năng chính",
                    ActionId.SecondarySkill2Pick => "Chọn kỹ năng phụ 2",
                    _ => "Chọn kỹ năng phụ 3"
                },
                SubOverlay.NameListEditor => $"Lọc theo tên ({_draft.ItemNameFilters.Count}/{MobileHelperConfig.MaxItemNameFilters})",
                _ => string.Empty
            };

            if (font != null)
            {
                int headerH = _pOverlayList.Y - _pOverlayPanel.Y;
                var titleRect = new Rectangle(_pOverlayPanel.X + 14, _pOverlayPanel.Y, Math.Max(40, _pOverlayCloseBtn.X - _pOverlayPanel.X - 20), headerH);
                DrawFittedTextLeft(sb, font, title, titleRect, MobileHudTheme.GoldText, 0.58f * sRef, maxScale: 0.88f);
            }

            DrawFooterButton(sb, gd, pixel, font, _pOverlayCloseBtn, "Xong", MobileHudTheme.GoldTextActive, btnR, borderT, _pressedRect == _pOverlayCloseBtn, sRef);

            if (_subOverlay == SubOverlay.NameListEditor && !_pOverlayAddBtn.IsEmpty)
            {
                bool addPressed = _pressedRect == _pOverlayAddBtn;
                MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, _pOverlayAddBtn, btnR, borderT, addPressed ? TabActiveBg : ToggleOnBg, ToggleOnBorder);
                if (font != null)
                    DrawFittedTextCentered(sb, font, "+ Thêm tên vật phẩm", _pOverlayAddBtn, ToggleOnText, 0.56f * sRef, maxScale: 0.86f, bold: true);
            }

            sb.End();

            // Clipped overlay list
            Rectangle clipRect = Rectangle.Intersect(UiScaler.ScaleToRenderTarget(_pOverlayList, gd), gd.Viewport.Bounds);
            if (clipRect.Width <= 0 || clipRect.Height <= 0)
                return;

            gd.ScissorRectangle = clipRect;
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, ScissorRasterizer, null, uiTransform);

            if (_subOverlay == SubOverlay.SkillPicker)
            {
                int itemH = Math.Max(34, (int)MathF.Round(86f * sRef));
                int gap = Math.Max(4, (int)MathF.Round(8f * sRef));
                int count = 1 + _pickerSkills.Count;
                float totalH = count * itemH + Math.Max(0, count - 1) * gap;
                _overlayMaxScrollY = MathF.Max(0f, totalH - _pOverlayList.Height);
                _overlayScrollY = Math.Clamp(_overlayScrollY, 0f, _overlayMaxScrollY);

                ushort selectedId = _pickerTargetSlot switch
                {
                    ActionId.PrimarySkillPick => _draft.PrimarySkillId,
                    ActionId.SecondarySkill2Pick => _draft.SecondarySkill2Id,
                    _ => _draft.SecondarySkill3Id
                };

                float y = _pOverlayList.Y - _overlayScrollY;
                int rowW = _pOverlayList.Width - (_overlayMaxScrollY > 1f ? Math.Max(6, (int)MathF.Round(10f * sRef)) : 0);

                // Row 0: None / Basic Attack
                string noneLabel = _pickerTargetSlot == ActionId.PrimarySkillPick ? "Đánh thường" : "Không dùng";
                DrawPickerRow(new Rectangle(_pOverlayList.X, (int)MathF.Round(y), rowW, itemH), 0, noneLabel, "Mặc định", selectedId == 0);
                y += itemH + gap;

                for (int i = 0; i < _pickerSkills.Count; i++)
                {
                    var s = _pickerSkills[i];
                    var r = new Rectangle(_pOverlayList.X, (int)MathF.Round(y), rowW, itemH);
                    y += itemH + gap;
                    if (r.Bottom < _pOverlayList.Y - 4 || r.Y > _pOverlayList.Bottom + 4)
                        continue;

                    string name = SkillDatabase.GetSkillName(s.SkillId);
                    var type = SkillDatabase.GetSkillType(s.SkillId);
                    ushort mp = SkillDatabase.GetSkillManaCost(s.SkillId);
                    string sub = type == SkillType.Area ? $"Khu vực · MP {mp}" : $"Mục tiêu · MP {mp}";
                    DrawPickerRow(r, s.SkillId, name, sub, selectedId == s.SkillId);
                }

                void DrawPickerRow(Rectangle r, ushort skillId, string name, string sub, bool isSelected)
                {
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, r, btnR, borderT, isSelected ? TabActiveBg : TabInactiveBg, isSelected ? TabActiveBorder : TabInactiveBorder);
                    int iconSize = Math.Max(22, r.Height - Math.Max(8, (int)MathF.Round(14f * sRef)));
                    var iconRect = new Rectangle(r.X + Math.Max(6, (int)MathF.Round(10f * sRef)), r.Y + (r.Height - iconSize) / 2, iconSize, iconSize);
                    MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, iconRect, btnR, borderT, MobileHudTheme.WindowSlotEmptyBg, MobileHudTheme.WindowPanelBorder);
                    if (skillId != 0)
                    {
                        var def = SkillDatabase.GetSkillDefinition(skillId);
                        var innerIcon = new Rectangle(iconRect.X + 2, iconRect.Y + 2, Math.Max(4, iconRect.Width - 4), Math.Max(4, iconRect.Height - 4));
                        if (SkillSlotControl.TryGetSkillIconSprite(gd, skillId, def?.MagicIcon ?? 0, usable: true, out var sprite, out _))
                        {
                            var fit = SkillIconAtlas.ComputeAspectFitRect(innerIcon, sprite.SourceRect.Width, sprite.SourceRect.Height, 1f);
                            sb.Draw(sprite.Texture, fit, sprite.SourceRect, Color.White);
                        }
                    }
                    if (font != null)
                    {
                        int textX = iconRect.Right + Math.Max(8, (int)MathF.Round(12f * sRef));
                        int textW = Math.Max(40, r.Right - textX - 10);
                        DrawFittedTextLeft(sb, font, name, new Rectangle(textX, r.Y + 4, textW, r.Height / 2), isSelected ? MobileHudTheme.GoldTextActive : MobileHudTheme.WhiteSoft, 0.50f * sRef, maxScale: 0.78f);
                        DrawFittedTextLeft(sb, font, sub, new Rectangle(textX, r.Y + r.Height / 2 - 2, textW, r.Height / 2), MobileHudTheme.MutedGray, 0.42f * sRef, maxScale: 0.66f);
                    }
                    _overlayHits.Add(new HitButton { Rect = r, Action = ActionId.None, Param = skillId });
                }

                DrawOverlayScrollbar(sb, pixel, sRef, totalH);
            }
            else if (_subOverlay == SubOverlay.NameListEditor)
            {
                int itemH = Math.Max(34, (int)MathF.Round(72f * sRef));
                int gap = Math.Max(4, (int)MathF.Round(8f * sRef));
                int noticeOffset = string.IsNullOrEmpty(_overlayNotice) ? 0 : Math.Max(24, (int)MathF.Round(42f * sRef));
                if (noticeOffset > 0 && font != null)
                {
                    DrawFittedTextLeft(sb, font, _overlayNotice, new Rectangle(_pOverlayList.X, _pOverlayList.Y, _pOverlayList.Width, noticeOffset), MobileHudTheme.StatusWarn, 0.44f * sRef, maxScale: 0.70f);
                }

                int listStartY = _pOverlayList.Y + noticeOffset;
                int count = _draft.ItemNameFilters.Count;
                float totalH = count * itemH + Math.Max(0, count - 1) * gap;
                _overlayMaxScrollY = MathF.Max(0f, totalH - Math.Max(20, _pOverlayList.Bottom - listStartY));
                _overlayScrollY = Math.Clamp(_overlayScrollY, 0f, _overlayMaxScrollY);

                if (count == 0 && font != null)
                {
                    DrawFittedTextCentered(
                        sb, font,
                        "Chưa có tên vật phẩm nào.\nNhấn '+ Thêm tên vật phẩm' để thêm.",
                        new Rectangle(_pOverlayList.X, listStartY, _pOverlayList.Width, Math.Max(40, _pOverlayList.Bottom - listStartY)),
                        MobileHudTheme.MutedGray, 0.48f * sRef, maxScale: 0.74f, bold: false);
                }
                else
                {
                    int rowW = _pOverlayList.Width - (_overlayMaxScrollY > 1f ? Math.Max(6, (int)MathF.Round(10f * sRef)) : 0);
                    int actW = Math.Clamp((int)MathF.Round(96f * sRef), 42, 86);
                    int actGap = Math.Max(4, (int)MathF.Round(8f * sRef));
                    float y = listStartY - _overlayScrollY;

                    for (int i = 0; i < count; i++)
                    {
                        var r = new Rectangle(_pOverlayList.X, (int)MathF.Round(y), rowW, itemH);
                        y += itemH + gap;
                        if (r.Bottom < _pOverlayList.Y - 4 || r.Y > _pOverlayList.Bottom + 4)
                            continue;

                        MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, r, btnR, borderT, TabInactiveBg, TabInactiveBorder);
                        var delRect = new Rectangle(r.Right - actW - 6, r.Y + 6, actW, r.Height - 12);
                        var editRect = new Rectangle(delRect.X - actGap - actW, r.Y + 6, actW, r.Height - 12);
                        var nameRect = new Rectangle(r.X + 10, r.Y, Math.Max(30, editRect.X - r.X - 16), r.Height);

                        if (font != null)
                            DrawFittedTextLeft(sb, font, _draft.ItemNameFilters[i], nameRect, MobileHudTheme.WhiteSoft, 0.50f * sRef, maxScale: 0.78f);

                        MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, editRect, btnR, borderT, StepperBg, StepperBorder);
                        MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, delRect, btnR, borderT, ToggleOffBg, ToggleOffBorder);
                        if (font != null)
                        {
                            DrawFittedTextCentered(sb, font, "Sửa", editRect, MobileHudTheme.GoldText, 0.44f * sRef, maxScale: 0.72f, bold: true);
                            DrawFittedTextCentered(sb, font, "Xóa", delRect, ToggleOffText, 0.44f * sRef, maxScale: 0.72f, bold: true);
                        }

                        _overlayHits.Add(new HitButton { Rect = editRect, Param = 1, Index = i });
                        _overlayHits.Add(new HitButton { Rect = delRect, Param = 2, Index = i });
                    }
                }

                DrawOverlayScrollbar(sb, pixel, sRef, totalH);
            }

            sb.End();
            gd.ScissorRectangle = prevScissor;
        }

        private void DrawOverlayScrollbar(SpriteBatch sb, Texture2D pixel, float sRef, float totalH)
        {
            if (_overlayMaxScrollY <= 1f)
                return;

            int trackW = Math.Max(3, (int)MathF.Round(5f * sRef));
            var track = new Rectangle(_pOverlayList.Right - trackW, _pOverlayList.Y, trackW, _pOverlayList.Height);
            sb.Draw(pixel, track, ScrollTrackColor);
            float ratio = _pOverlayList.Height / MathF.Max(1f, totalH);
            int thumbH = Math.Max(18, (int)MathF.Round(_pOverlayList.Height * ratio));
            float t = _overlayScrollY / MathF.Max(1f, _overlayMaxScrollY);
            int thumbY = _pOverlayList.Y + (int)MathF.Round((_pOverlayList.Height - thumbH) * t);
            sb.Draw(pixel, new Rectangle(track.X, thumbY, trackW, thumbH), ScrollThumbColor);
        }

        private static void DrawToggleButton(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rect, bool isOn, int radius, int borderT, float sRef, bool pressed)
        {
            Color fill = isOn ? ToggleOnBg : ToggleOffBg;
            if (pressed) fill = Color.Lerp(fill, Color.White, 0.14f);
            Color border = isOn ? ToggleOnBorder : ToggleOffBorder;
            Color textCol = isOn ? ToggleOnText : ToggleOffText;
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rect, radius, borderT, fill, border);
            if (font != null)
            {
                string label = isOn ? "BẬT" : "TẮT";
                Vector2 raw = font.MeasureString(label);
                float maxH = MathF.Max(8f, rect.Height * 0.62f);
                float maxW = MathF.Max(8f, rect.Width * 0.78f);
                float scale = Math.Clamp(MathF.Min(maxH / MathF.Max(raw.Y, 1f), maxW / MathF.Max(raw.X, 1f)), 0.18f, MathF.Max(0.2f, 0.88f * MathF.Max(sRef, 0.55f)));
                Vector2 sz = raw * scale;
                Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                sb.DrawString(font, label, pos, textCol, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private static void DrawFooterButton(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rect, string text, Color textColor, int radius, int borderT, bool pressed, float sRef)
        {
            MobileHudTheme.DrawRoundedPanel(sb, gd, pixel, rect, radius, borderT, pressed ? FooterBtnBgPressed : FooterBtnBg, FooterBtnBorder);
            if (font != null)
            {
                Vector2 raw = font.MeasureString(text);
                float maxH = MathF.Max(8f, rect.Height * 0.58f);
                float maxW = MathF.Max(8f, rect.Width * 0.82f);
                float scale = Math.Clamp(MathF.Min(maxH / MathF.Max(raw.Y, 1f), maxW / MathF.Max(raw.X, 1f)), 0.18f, MathF.Max(0.2f, 0.90f * MathF.Max(sRef, 0.55f)));
                Vector2 sz = raw * scale;
                Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                sb.DrawString(font, text, pos, textColor, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private static void DrawCloseGlyphButton(
            SpriteBatch sb, GraphicsDevice gd, Texture2D pixel, SpriteFont? font,
            Rectangle rect, int radius, int borderT, bool pressed, float sRef)
        {
            MobileHudTheme.DrawRoundedPanel(
                sb, gd, pixel, rect, radius, borderT,
                pressed ? MobileHudTheme.WindowCloseBgPressed : MobileHudTheme.WindowCloseBg,
                MobileHudTheme.WindowCloseBorder);
            if (font != null)
            {
                const string xText = "×";
                Vector2 raw = font.MeasureString(xText);
                float scale = Math.Clamp(MathF.Min(rect.Height * 0.72f / MathF.Max(raw.Y, 1f), rect.Width * 0.72f / MathF.Max(raw.X, 1f)), 0.2f, MathF.Max(0.24f, 1.0f * MathF.Max(sRef, 0.55f)));
                Vector2 sz = raw * scale;
                Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
                sb.DrawString(font, xText, pos, MobileHudTheme.MutedGray, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private Vector2 MeasureCached(SpriteFont font, string text)
        {
            if (!ReferenceEquals(_measureCacheFont, font))
            {
                _measureCache.Clear();
                _measureCacheFont = font;
            }
            if (!_measureCache.TryGetValue(text, out var sz))
            {
                sz = font.MeasureString(text);
                if (_measureCache.Count < 256)
                    _measureCache[text] = sz;
            }
            return sz;
        }

        private void DrawFittedTextCentered(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, Color color, float preferredScale, float maxScale, bool bold)
        {
            Vector2 raw = MeasureCached(font, text);
            float maxW = MathF.Max(8f, rect.Width - 10f);
            float maxH = MathF.Max(8f, rect.Height - 4f);
            float scale = MathF.Min(MathF.Max(0.18f, preferredScale), MathF.Min(maxW / MathF.Max(raw.X, 1f), maxH / MathF.Max(raw.Y, 1f)));
            scale = Math.Clamp(scale, 0.16f, maxScale);
            Vector2 sz = raw * scale;
            Vector2 pos = new(MathF.Round(rect.X + (rect.Width - sz.X) * 0.5f), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            if (bold)
                sb.DrawString(font, text, pos + new Vector2(0.75f, 0f), color * 0.55f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private void DrawFittedTextLeft(SpriteBatch sb, SpriteFont font, string text, Rectangle rect, Color color, float preferredScale, float maxScale)
        {
            Vector2 raw = MeasureCached(font, text);
            float maxW = MathF.Max(8f, rect.Width - 4f);
            float maxH = MathF.Max(8f, rect.Height - 4f);
            float scale = MathF.Min(MathF.Max(0.18f, preferredScale), MathF.Min(maxW / MathF.Max(raw.X, 1f), maxH / MathF.Max(raw.Y, 1f)));
            scale = Math.Clamp(scale, 0.16f, maxScale);
            Vector2 sz = raw * scale;
            Vector2 pos = new(MathF.Round(rect.X), MathF.Round(rect.Y + (rect.Height - sz.Y) * 0.5f));
            sb.DrawString(font, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
