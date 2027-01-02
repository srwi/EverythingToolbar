using CommunityToolkit.Mvvm.Messaging;

namespace EverythingToolbar.ViewModels
{
    public sealed class ToolbarControlViewModel
    {
        private readonly SearchWindowController _controller;

        public ToolbarControlViewModel(SearchWindowController controller)
        {
            _controller = controller;
        }

        public void SetIconMode(bool iconOnly) => _controller.SetIconMode(iconOnly);

        public void ToggleSearchWindow() => _controller.Toggle();

        public void ShowSearchWindow() => _controller.Show();

        // The genuinely cross-assembly deskband focus signal (the one surviving message).
        public void NotifyToolbarFocusChanged(bool isFocused) =>
            WeakReferenceMessenger.Default.Send(new ToolbarFocusChanged(isFocused));
    }
}
