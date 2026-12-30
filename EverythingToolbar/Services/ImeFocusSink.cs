using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NLog;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.TextServices;

namespace EverythingToolbar.Services
{
    // WPF can report keyboard focus before the Text Services Framework focuses the thread.
    // That later focus change commits any IME composition started in between.
    [ComVisible(true)]
    internal sealed class ImeFocusSink : ITfThreadFocusSink
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<ImeFocusSink>();
        private readonly TaskCompletionSource _focused = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnSetThreadFocus() => _focused.TrySetResult();

        public void OnKillThreadFocus() { }

        public void Cancel() => _focused.TrySetCanceled();

        public async Task WaitForFocusAsync()
        {
            const CLSCTX context = CLSCTX.CLSCTX_INPROC_SERVER;
            ITfInputProcessorProfileMgr? profiles = null;
            ITfThreadMgr? manager = null;
            try
            {
                if (
                    PInvoke
                        .CoCreateInstance(PInvoke.CLSID_TF_InputProcessorProfiles, null, context, out profiles)
                        .Failed
                )
                    return;

                profiles.GetActiveProfile(PInvoke.GUID_TFCAT_TIP_KEYBOARD, out TF_INPUTPROCESSORPROFILE profile);
                if (profile.dwProfileType != PInvoke.TF_PROFILETYPE_INPUTPROCESSOR)
                    return;

                if (
                    PInvoke.CoCreateInstance(PInvoke.CLSID_TF_ThreadMgr, null, context, out manager).Failed
                    || manager is not ITfSource source
                )
                    return;

                // Subscribe first so we cannot miss the transition between checking and waiting.
                source.AdviseSink(typeof(ITfThreadFocusSink).GUID, this, out uint cookie);
                try
                {
                    manager.IsThreadFocus(out BOOL focused);
                    // Bound the time we keep intercepting keys if the notification never arrives.
                    if (!focused)
                        await Task.WhenAny(_focused.Task, Task.Delay(250));
                }
                finally
                {
                    source.UnadviseSink(cookie);
                }
            }
            catch (COMException ex)
            {
                Logger.Debug(ex, "Unable to query text services focus. Replaying without waiting.");
            }
            finally
            {
                if (manager != null)
                    Marshal.ReleaseComObject(manager);
                if (profiles != null)
                    Marshal.ReleaseComObject(profiles);
            }
        }
    }
}
