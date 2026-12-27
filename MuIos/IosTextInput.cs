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
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                if (_activeTcs != null)
                {
                    tcs.TrySetResult(null);
                    return;
                }

                UIWindow window = FindActiveWindow();
                if (window == null)
                {
                    IosStartupDiagnostics.Log("IosTextInput.ShowAsync: no active UIWindow found.");
                    tcs.TrySetResult(null);
                    return;
                }

                _activeTcs = tcs;
                PresentOverlay(window, request, tcs);
            });

            return tcs.Task;
        }

        private static void PresentOverlay(UIWindow window, MobileKeyboardRequest request, TaskCompletionSource<string> tcs)
        {
            bool completed = false;
            CGRect? lastKeyboardFrame = null;

            UIView overlay = new UIView(window.Bounds)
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

            UITextField textField = new UITextField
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

            NSObject showObserver = null;
            NSObject changeObserver = null;
            NSObject hideObserver = null;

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

            void HandleKeyboardNotification(NSNotification notification, bool hiding)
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

                double duration = 0.2d;
                if (notification?.UserInfo?[UIKeyboard.AnimationDurationUserInfoKey] is NSNumber durationNumber)
                {
                    duration = durationNumber.DoubleValue;
                }

                UIView.Animate(duration, () => LayoutBar(lastKeyboardFrame));
            }

            void Complete(string result)
            {
                if (completed)
                    return;
                completed = true;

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

                try
                {
                    textField.ResignFirstResponder();
                }
                catch
                {
                    // Ignore UIKit responder cleanup errors.
                }

                overlay.RemoveFromSuperview();

                if (ReferenceEquals(_activeTcs, tcs))
                    _activeTcs = null;

                if (result != null && request.MaxLength > 0 && result.Length > request.MaxLength)
                    result = result.Substring(0, request.MaxLength);

                tcs.TrySetResult(result);
            }

            textField.ShouldReturn = tf =>
            {
                Complete(tf.Text ?? string.Empty);
                return true;
            };

            cancelButton.TouchUpInside += (_, _) => Complete(null);
            backdrop.TouchUpInside += (_, _) => Complete(null);
            okButton.TouchUpInside += (_, _) => Complete(textField.Text ?? string.Empty);

            showObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                UIKeyboard.WillShowNotification,
                n => HandleKeyboardNotification(n, hiding: false));
            changeObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                UIKeyboard.WillChangeFrameNotification,
                n => HandleKeyboardNotification(n, hiding: false));
            hideObserver = NSNotificationCenter.DefaultCenter.AddObserver(
                UIKeyboard.WillHideNotification,
                n => HandleKeyboardNotification(n, hiding: true));

            try
            {
                window.AddSubview(overlay);
                LayoutBar(lastKeyboardFrame);
                textField.BecomeFirstResponder();
                if (textField.EndOfDocument != null)
                {
                    textField.SelectedTextRange = textField.GetTextRange(textField.EndOfDocument, textField.EndOfDocument);
                }
            }
            catch (Exception ex)
            {
                IosStartupDiagnostics.LogException("IosTextInput.PresentOverlay", ex);
                Complete(null);
            }
        }

        private static UIWindow FindActiveWindow()
        {
            var game = Program.CurrentGame;
            if (game != null)
            {
                if (game.Services.GetService(typeof(UIWindow)) is UIWindow svcWindow)
                    return svcWindow;
                if (game.Services.GetService(typeof(UIViewController)) is UIViewController svcVc && svcVc.View?.Window != null)
                    return svcVc.View.Window;
            }

            foreach (var scene in UIApplication.SharedApplication.ConnectedScenes)
            {
                if (scene is UIWindowScene windowScene && scene.ActivationState == UISceneActivationState.ForegroundActive)
                {
                    foreach (var window in windowScene.Windows)
                    {
                        if (window != null && window.IsKeyWindow)
                            return window;
                    }
                    foreach (var window in windowScene.Windows)
                    {
                        if (window != null)
                            return window;
                    }
                }
            }

            return null;
        }
    }
}
