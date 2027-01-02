using System;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NLog;
using Windows.UI.ViewManagement;

namespace EverythingToolbar.Services
{
    public sealed class TextScaleService : ObservableObject, IDisposable
    {
        private static readonly ILogger Logger = ToolbarLogger.GetLogger<TextScaleService>();
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly UISettings? _uiSettings;
        private double _factor = 1.0;

        public double Factor
        {
            get => _factor;
            private set => SetProperty(ref _factor, value);
        }

        public TextScaleService()
        {
            try
            {
                _uiSettings = new UISettings();
                _uiSettings.TextScaleFactorChanged += OnTextScaleFactorChanged;
                ReadFactor();
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Could not initialize Windows text scaling.");
            }
        }

        private void OnTextScaleFactorChanged(UISettings sender, object args) =>
            _dispatcher.BeginInvoke(DispatcherPriority.Background, ReadFactor);

        private void ReadFactor()
        {
            try
            {
                double factor = _uiSettings?.TextScaleFactor ?? 1.0;
                Factor = double.IsFinite(factor) && factor >= 1.0 ? factor : 1.0;
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Could not read the Windows text scale factor.");
            }
        }

        public void Dispose()
        {
            if (_uiSettings != null)
                _uiSettings.TextScaleFactorChanged -= OnTextScaleFactorChanged;
        }
    }
}
