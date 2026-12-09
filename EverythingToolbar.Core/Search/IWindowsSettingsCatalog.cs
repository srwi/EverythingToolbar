using System.Collections.Generic;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Core.Search
{
    public interface IWindowsSettingsCatalog
    {
        Task<IReadOnlyList<WindowsSettingsPage>> GetPagesAsync();
    }
}
