using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Client.Main.Controls.UI
{
    public readonly struct MobileKeyboardRequest
    {
        public string Title { get; }
        public string Placeholder { get; }
        public string DefaultText { get; }
        public bool IsPassword { get; }
        public bool SubmitOnConfirm { get; }
        public int MaxLength { get; }

        public MobileKeyboardRequest(
            string title,
            string placeholder,
            string defaultText,
            bool isPassword,
            bool submitOnConfirm = false,
            int maxLength = 0)
        {
            Title = title ?? string.Empty;
            Placeholder = placeholder ?? string.Empty;
            DefaultText = defaultText ?? string.Empty;
            IsPassword = isPassword;
            SubmitOnConfirm = submitOnConfirm;
            MaxLength = maxLength;
        }
    }

    public partial class TextFieldControl
    {
        private static int _isMobileKeyboardOpen;
        private static bool _suppressTouchUntilRelease;

        public static Func<MobileKeyboardRequest, Task<string>> PlatformKeyboardHandler { get; set; }
        public static bool IsMobileKeyboardOpen => Volatile.Read(ref _isMobileKeyboardOpen) != 0;
        public static bool ShouldBlockGameTouch => IsMobileKeyboardOpen || Volatile.Read(ref _suppressTouchUntilRelease);

        public static void UpdateMobileTouchGuard(bool anyPointerDown)
        {
            if (!IsMobileKeyboardOpen && Volatile.Read(ref _suppressTouchUntilRelease) && !anyPointerDown)
                Volatile.Write(ref _suppressTouchUntilRelease, false);
        }

        public static void SetExternalMobileKeyboardOpen(bool open)
        {
            Volatile.Write(ref _suppressTouchUntilRelease, true);
            Volatile.Write(ref _isMobileKeyboardOpen, open ? 1 : 0);
        }

        public static async Task<string> ShowMobileKeyboardAsync(MobileKeyboardRequest request)
        {
            if (!OperatingSystem.IsIOS() && !OperatingSystem.IsAndroid())
                return null;

            var handler = PlatformKeyboardHandler;
            if (handler == null)
                return null;

            if (Interlocked.CompareExchange(ref _isMobileKeyboardOpen, 1, 0) != 0)
                return null;

            Volatile.Write(ref _suppressTouchUntilRelease, true);
            try
            {
                return await handler(request).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Mobile keyboard prompt failed.");
                MuGame.DiagnosticException?.Invoke("[ChatFlow] TextFieldControl.ShowMobileKeyboardAsync", ex);
                return null;
            }
            finally
            {
                Volatile.Write(ref _suppressTouchUntilRelease, true);
                Volatile.Write(ref _isMobileKeyboardOpen, 0);
            }
        }
    }
}
