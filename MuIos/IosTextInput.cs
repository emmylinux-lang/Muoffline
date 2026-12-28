using System;
using System.Threading.Tasks;
using Client.Main.Controls.UI;
using CoreGraphics;
using Foundation;
using UIKit;

namespace MuIos
{
    /// <summary>
    /// Native UIKit UITextField input overlay for iOS.
    /// Avoids MonoGame's KeyboardInput.Show on iOS because MonoGame 3.8.x uses UIAlertView,
    /// which throws NSObjectNotAvailableException under UIScene-based apps (iOS 27+).
    /// </summary>
    [Preserve(AllMembers = true)]
    internal static class IosTextInput
    {
        private static TaskCompletionSource<string> _activeTcs;

        public static Task<string> ShowAsync(MobileKeyboardRequest request)
        {
            IosStartupDiagnostics.Log(
                $"[ChatFlow] IosTextInput.ShowAsync entered: title='{request.Title}', " +
                $"defaultLen={request.DefaultText?.Length ?? 0}, maxLen={request.MaxLength}, " +
                $"isPassword={request.IsPassword}, submitOnConfirm={request.SubmitOnConfirm}, " +
                $"hasActiveTcs={_activeTcs != null}");

            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    IosStartupDiagnostics.Log(
                        $"[ChatFlow] IosTextInput.ShowAsync on main thread: hasActiveTcs={_activeTcs != null}");

                    if (_activeTcs != null)
                    {
                        IosStartupDiagnostics.Log("[ChatFlow] IosTextInput.ShowAsync: ABORT _activeTcs already active.");
                        tcs.TrySetResult(null);
                        return;
                    }

                    UIWindow window = FindActiveWindow();
                    if (window == null)
                    {
                        IosStartupDiagnostics.Log("[ChatFlow] IosTextInput.ShowAsync: ABORT no active UIWindow found.");
                        tcs.TrySetResult(null);
                        return;
                    }

                    IosStartupDiagnostics.Log(
                        $"[ChatFlow] IosTextInput.ShowAsync: using window {DescribeWindow(window)}");

                    _activeTcs = tcs;
                    PresentOverlay(window, request, tcs);
                }
                catch (Exception ex)
                {
                    IosStartupDiagnostics.LogException("[ChatFlow] IosTextInput.ShowAsync(mainThread)", ex);
                    if (ReferenceEquals(_activeTcs, tcs))
                        _activeTcs = null;
                    tcs.TrySetResult(null);
                }
            });

            return tcs.Task;
        }

        private static void PresentOverlay(UIWindow window, MobileKeyboardRequest request, TaskCompletionSource<string> tcs)
        {
            bool completed = false;
            CGRect? lastKeyboardFrame = null;
            UIView overlay = null;
            UITextField textField = null;
            NSObject showObserver = null;
            NSObject changeObserver = null;
            NSObject hideObserver = null;

            void Complete(string result, string reason)
            {
                if (completed)
                    return;
                completed = true;

                IosStartupDiagnostics.Log(
                    $"[ChatFlow] IosTextInput.Complete: reason={reason}, " +
                    $"result={(result == null ? "null" : $"len={result.Length}")}");

                try
                {
                    if (showObserver != null)
                    {
                        NSNotificationCenter.DefaultCenter.RemoveObserver(showObserver);
                        showObserver.Dispose();
                        showObserver = null;
                    }
                    if (changeObserver != null)
                    {
                        NSNotificationCenter.DefaultCenter.RemoveObserver(changeObserver);
                        changeObserver.Dispose();
                        changeObserver = null;
                    }
                    if (hideObserver != null)
                    {
                        NSNotificationCenter.DefaultCenter.RemoveObserver(hideObserver);
                        hideObserver.Dispose();
                        hideObserver = null;
                    }
                }
                catch (Exception ex)
                {
                    IosStartupDiagnostics.LogException("[ChatFlow] IosTextInput.Complete(observers)", ex);
                }

                try
                {
                    textField?.ResignFirstResponder();
                }
                catch
                {
                    // Ignore UIKit responder cleanup errors.
                }

                try
                {
                    overlay?.RemoveFromSuperview();
                }
                catch
                {
                    // Ignore UIKit view cleanup errors.
                }

                if (ReferenceEquals(_activeTcs, tcs))
                    _activeTcs = null;

                if (result != null)
                {
                    result = result.Normalize(System.Text.NormalizationForm.FormC);
                    if (request.MaxLength > 0 && result.Length > request.MaxLength)
                        result = result.Substring(0, request.MaxLength);
                }

                tcs.TrySetResult(result);
            }

            try
            {
                if (!window.IsKeyWindow && !window.Hidden && window.WindowScene != null)
                {
                    IosStartupDiagnostics.Log("[ChatFlow] IosTextInput.PresentOverlay: window not key; calling MakeKeyAndVisible().");
                    window.MakeKeyAndVisible();
                }

                // Attach to RootViewController.View when available so landscape orientation,
                // safe-area insets, responder chain, and keyboard presentation work under UIScene.
                UIView hostView = window.RootViewController?.View ?? window;
                IosStartupDiagnostics.Log(
                    $"[ChatFlow] IosTextInput.PresentOverlay: hostView={hostView.GetType().Name} " +
                    $"(isRootVCView={window.RootViewController?.View != null && ReferenceEquals(hostView, window.RootViewController.View)}), " +
                    $"bounds={hostView.Bounds}, windowIsKey={window.IsKeyWindow}, windowHidden={window.Hidden}");

                overlay = new UIView(hostView.Bounds)
                {
                    AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
                    BackgroundColor = UIColor.Black.ColorWithAlpha(0.45f),
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };

                // Full-screen button behind the input bar so outside taps cancel cleanly and never leak to the game.
                UIButton backdrop = UIButton.FromType(UIButtonType.Custom);
                backdrop.Frame = overlay.Bounds;
                backdrop.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
                backdrop.BackgroundColor = UIColor.Clear;
                backdrop.ExclusiveTouch = true;
                overlay.AddSubview(backdrop);

                UIView bar = new UIView
                {
                    BackgroundColor = UIColor.FromRGB(24, 24, 30),
                    UserInteractionEnabled = true,
                    ExclusiveTouch = true
                };
                bar.Layer.BorderWidth = 1f;
                bar.Layer.BorderColor = UIColor.FromRGB(212, 175, 85).CGColor;
                overlay.AddSubview(bar);

                bool hasTitle = !string.IsNullOrWhiteSpace(request.Title);
                UILabel titleLabel = null;
                if (hasTitle)
                {
                    titleLabel = new UILabel
                    {
                        Text = request.Title,
                        Font = UIFont.BoldSystemFontOfSize(12f),
                        TextColor = UIColor.FromRGB(212, 175, 85),
                        BackgroundColor = UIColor.Clear
                    };
                    bar.AddSubview(titleLabel);
                }

                textField = new UITextField
                {
                    Text = request.DefaultText ?? string.Empty,
                    SecureTextEntry = request.IsPassword,
                    BorderStyle = UITextBorderStyle.RoundedRect,
                    BackgroundColor = UIColor.FromRGB(36, 36, 46),
                    TextColor = UIColor.White,
                    TintColor = UIColor.FromRGB(212, 175, 85),
                    Font = UIFont.SystemFontOfSize(15f),
                    AutocorrectionType = UITextAutocorrectionType.No,
                    AutocapitalizationType = UITextAutocapitalizationType.None,
                    SpellCheckingType = UITextSpellCheckingType.No,
                    ClearButtonMode = UITextFieldViewMode.WhileEditing,
                    ReturnKeyType = request.SubmitOnConfirm ? UIReturnKeyType.Send : UIReturnKeyType.Done,
                    EnablesReturnKeyAutomatically = false,
                    ExclusiveTouch = true
                };

                if (!string.IsNullOrEmpty(request.Placeholder))
                {
                    var placeholderAttrs = new UIStringAttributes
                    {
                        ForegroundColor = UIColor.FromRGB(160, 160, 170)
                    };
                    textField.AttributedPlaceholder = new NSAttributedString(
                        request.Placeholder,
                        placeholderAttrs.Dictionary);
                }

                if (request.MaxLength > 0)
                {
                    int maxLength = request.MaxLength;
                    textField.ShouldChangeCharacters = (tf, range, replacementString) =>
                    {
                        // Allow active IME composition (e.g. Vietnamese Telex/VNI) before enforcing MaxLength.
                        if (tf.MarkedTextRange != null)
                            return true;

                        string current = tf.Text ?? string.Empty;
                        int start = (int)Math.Clamp((long)range.Location, 0L, (long)current.Length);
                        int length = (int)Math.Clamp((long)range.Length, 0L, (long)(current.Length - start));
                        int newLength = current.Length - length + (replacementString?.Length ?? 0);
                        return newLength <= maxLength;
                    };

                    textField.EditingChanged += (sender, _) =>
                    {
                        if (sender is UITextField tf && tf.MarkedTextRange == null)
                        {
                            string current = (tf.Text ?? string.Empty).Normalize(System.Text.NormalizationForm.FormC);
                            if (current.Length > maxLength)
                            {
                                tf.Text = current.Substring(0, maxLength);
                            }
                        }
                    };
                }

                bar.AddSubview(textField);

                UIButton cancelButton = UIButton.FromType(UIButtonType.System);
                cancelButton.SetTitle("Cancel", UIControlState.Normal);
                cancelButton.SetTitleColor(UIColor.FromRGB(210, 210, 218), UIControlState.Normal);
                cancelButton.TitleLabel.Font = UIFont.SystemFontOfSize(15f);
                cancelButton.ExclusiveTouch = true;
                bar.AddSubview(cancelButton);

                UIButton okButton = UIButton.FromType(UIButtonType.System);
                okButton.SetTitle(request.SubmitOnConfirm ? "Send" : "OK", UIControlState.Normal);
                okButton.SetTitleColor(UIColor.FromRGB(212, 175, 85), UIControlState.Normal);
                okButton.TitleLabel.Font = UIFont.BoldSystemFontOfSize(15f);
                okButton.ExclusiveTouch = true;
                bar.AddSubview(okButton);

                void LayoutBar(CGRect? keyboardScreenFrame)
                {
                    var safe = overlay.SafeAreaInsets;
                    nfloat overlayW = overlay.Bounds.Width;
                    nfloat overlayH = overlay.Bounds.Height;
                    nfloat left = safe.Left;
                    nfloat contentW = overlayW - safe.Left - safe.Right;
                    if (contentW < (nfloat)120f)
                        contentW = overlayW;

                    nfloat bottomOffset = safe.Bottom;
                    if (keyboardScreenFrame.HasValue)
                    {
                        CGRect kbInWindow = window.ConvertRectFromWindow(keyboardScreenFrame.Value, null);
                        CGRect kbInOverlay = overlay.ConvertRectFromView(kbInWindow, window);
                        nfloat overlap = overlay.Bounds.Bottom - kbInOverlay.Top;
                        if (overlap > bottomOffset)
                            bottomOffset = overlap;
                    }

                    nfloat barHeight = (nfloat)(hasTitle ? 72f : 52f);
                    nfloat minY = safe.Top;
                    nfloat barY = overlayH - bottomOffset - barHeight;
                    if (barY < minY)
                        barY = minY;

                    bar.Frame = new CGRect(left, barY, contentW, barHeight);

                    nfloat hPad = (nfloat)10f;
                    nfloat cancelW = (nfloat)64f;
                    nfloat okW = (nfloat)60f;
                    nfloat gap = (nfloat)8f;
                    nfloat fieldY = (nfloat)(hasTitle ? 28f : 8f);
                    nfloat fieldH = (nfloat)36f;
                    nfloat fieldW = contentW - (hPad * (nfloat)2f + cancelW + okW + gap * (nfloat)2f);
                    if (fieldW < (nfloat)80f)
                        fieldW = (nfloat)80f;

                    if (titleLabel != null)
                    {
                        titleLabel.Frame = new CGRect(hPad, (nfloat)6f, contentW - hPad * (nfloat)2f, (nfloat)18f);
                    }

                    textField.Frame = new CGRect(hPad, fieldY, fieldW, fieldH);
                    cancelButton.Frame = new CGRect(textField.Frame.Right + gap, fieldY, cancelW, fieldH);
                    okButton.Frame = new CGRect(cancelButton.Frame.Right + gap, fieldY, okW, fieldH);
                }

                void HandleKeyboardNotification(NSNotification notification, bool hiding, string name)
                {
                    if (completed)
                        return;

                    if (hiding)
                    {
                        lastKeyboardFrame = null;
                    }
                    else if (notification?.UserInfo?[UIKeyboard.FrameEndUserInfoKey] is NSValue rectValue)
                    {
                        lastKeyboardFrame = rectValue.CGRectValue;
                    }

                    IosStartupDiagnostics.Log(
                        $"[ChatFlow] IosTextInput keyboard notification: {name}, frame={(lastKeyboardFrame.HasValue ? lastKeyboardFrame.Value.ToString() : "null")}");

                    double duration = 0.2d;
                    if (notification?.UserInfo?[UIKeyboard.AnimationDurationUserInfoKey] is NSNumber durationNumber)
                    {
                        duration = durationNumber.DoubleValue;
                    }

                    UIView.Animate(duration, () => LayoutBar(lastKeyboardFrame));
                }

                textField.ShouldReturn = tf =>
                {
                    Complete(tf.Text ?? string.Empty, "return");
                    return true;
                };

                cancelButton.TouchUpInside += (_, _) => Complete(null, "cancel");
                backdrop.TouchUpInside += (_, _) => Complete(null, "backdrop");
                okButton.TouchUpInside += (_, _) => Complete(textField.Text ?? string.Empty, "ok");

                showObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillShowNotification,
                    n => HandleKeyboardNotification(n, hiding: false, "WillShow"));
                changeObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillChangeFrameNotification,
                    n => HandleKeyboardNotification(n, hiding: false, "WillChangeFrame"));
                hideObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                    UIKeyboard.WillHideNotification,
                    n => HandleKeyboardNotification(n, hiding: true, "WillHide"));

                hostView.AddSubview(overlay);
                hostView.BringSubviewToFront(overlay);
                LayoutBar(lastKeyboardFrame);
                overlay.LayoutIfNeeded();

                bool canBecome = textField.CanBecomeFirstResponder;
                bool became = textField.BecomeFirstResponder();
                IosStartupDiagnostics.Log(
                    $"[ChatFlow] IosTextInput.PresentOverlay: added overlay, barFrame={bar.Frame}, tfFrame={textField.Frame}, " +
                    $"canBecome={canBecome}, becomeResult={became}, isFirstResponder={textField.IsFirstResponder}");

                if (textField.EndOfDocument != null)
                {
                    textField.SelectedTextRange = textField.GetTextRange(textField.EndOfDocument, textField.EndOfDocument);
                }

                if (!became)
                {
                    UITextField retryField = textField;
                    UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                    {
                        if (completed || retryField == null)
                            return;
                        bool retryResult = retryField.BecomeFirstResponder();
                        IosStartupDiagnostics.Log(
                            $"[ChatFlow] IosTextInput.PresentOverlay: retry BecomeFirstResponder()={retryResult}, " +
                            $"canBecome={retryField.CanBecomeFirstResponder}, isFirstResponder={retryField.IsFirstResponder}, " +
                            $"windowIsKey={window.IsKeyWindow}");
                    });
                }
            }
            catch (Exception ex)
            {
                IosStartupDiagnostics.LogException("[ChatFlow] IosTextInput.PresentOverlay", ex);
                Complete(null, "exception");
            }
        }

        private static int ScoreWindow(UIWindow w)
        {
            if (w == null)
                return -1;
            int score = 0;
            if (!w.Hidden)
                score += 1;
            if (w.WindowScene != null)
                score += 2;
            if (w.IsKeyWindow)
                score += 4;
            return score;
        }

        internal static string DescribeWindow(UIWindow w)
        {
            if (w == null)
                return "null";
            return $"type={w.GetType().Name}, key={w.IsKeyWindow}, hidden={w.Hidden}, alpha={w.Alpha}, " +
                   $"hasScene={w.WindowScene != null}, sceneState={w.WindowScene?.ActivationState}, " +
                   $"frame={w.Frame}, bounds={w.Bounds}, rootVC={w.RootViewController?.GetType().Name ?? "null"}";
        }

        internal static UIWindow FindActiveWindow()
        {
            UIWindow best = null;
            int bestScore = -1;

            void Consider(string source, UIWindow candidate)
            {
                if (candidate == null)
                {
                    IosStartupDiagnostics.Log($"[ChatFlow] FindActiveWindow candidate [{source}]: null");
                    return;
                }

                int score = ScoreWindow(candidate);
                IosStartupDiagnostics.Log($"[ChatFlow] FindActiveWindow candidate [{source}] score={score}: {DescribeWindow(candidate)}");
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            var game = Program.CurrentGame;
            if (game == null)
            {
                IosStartupDiagnostics.Log("[ChatFlow] FindActiveWindow: Program.CurrentGame is null.");
            }
            else
            {
                Consider("Services.UIWindow", game.Services.GetService(typeof(UIWindow)) as UIWindow);
                var svcVc = game.Services.GetService(typeof(UIViewController)) as UIViewController;
                Consider("Services.UIViewController.View.Window", svcVc?.View?.Window);
            }

            var scenes = UIApplication.SharedApplication.ConnectedScenes;
            IosStartupDiagnostics.Log($"[ChatFlow] FindActiveWindow: ConnectedScenes count={(scenes != null ? scenes.Count.ToString() : "null")}");
            if (scenes != null)
            {
                foreach (var scene in scenes)
                {
                    if (scene is UIWindowScene windowScene)
                    {
                        IosStartupDiagnostics.Log(
                            $"[ChatFlow] FindActiveWindow scene: state={windowScene.ActivationState}, " +
                            $"windows={windowScene.Windows?.Length ?? 0}, delegate={windowScene.Delegate?.GetType().Name ?? "null"}");

                        if (windowScene.Delegate is SceneDelegate sceneDelegate && sceneDelegate.Window != null)
                        {
                            Consider($"SceneDelegate.Window({windowScene.ActivationState})", sceneDelegate.Window);
                        }

                        if (windowScene.Windows != null)
                        {
                            foreach (var window in windowScene.Windows)
                            {
                                Consider($"WindowScene({windowScene.ActivationState})", window);
                            }
                        }
                    }
                }
            }

            if (best == null)
            {
#pragma warning disable CA1422, CS0618
                var legacyWindows = UIApplication.SharedApplication.Windows;
#pragma warning restore CA1422, CS0618
                IosStartupDiagnostics.Log($"[ChatFlow] FindActiveWindow: legacy Windows count={legacyWindows?.Length ?? 0}");
                if (legacyWindows != null)
                {
                    foreach (var window in legacyWindows)
                    {
                        Consider("Legacy.SharedApplication.Windows", window);
                    }
                }
            }

            return best;
        }
    }
}
