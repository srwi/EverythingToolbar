using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public sealed class SearchOptionsMenu : ContextMenu
    {
        private int _optionCount;

        public SearchOptionsMenu()
        {
            SetResourceReference(StyleProperty, typeof(ContextMenu));
        }

        protected override void OnOpened(RoutedEventArgs e)
        {
            var options = Ioc.Default.GetRequiredService<SearchOptionsViewModel>();
            while (_optionCount > 0)
            {
                Items.RemoveAt(0);
                _optionCount--;
            }

            foreach (var group in options.Groups)
            {
                if (_optionCount > 0)
                    Items.Insert(_optionCount++, new Separator());

                foreach (var option in group)
                {
                    var item = new MenuItem
                    {
                        Header = option.Label,
                        IsCheckable = true,
                        DataContext = option,
                    };
                    item.SetBinding(
                        MenuItem.IsCheckedProperty,
                        new Binding(nameof(option.IsChecked)) { Mode = BindingMode.TwoWay }
                    );
                    item.SetBinding(IsEnabledProperty, new Binding(nameof(option.IsEnabled)));
                    Items.Insert(_optionCount++, item);
                }
            }

            if (_optionCount > 0 && Items.Count > _optionCount && Items[_optionCount] is not Separator)
                Items.Insert(_optionCount++, new Separator());
            base.OnOpened(e);
        }
    }
}
