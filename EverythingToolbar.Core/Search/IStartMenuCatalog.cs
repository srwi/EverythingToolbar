using System.Collections.Generic;
using System.Threading.Tasks;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Core.Search
{
    public interface IStartMenuCatalog
    {
        Task<IReadOnlyList<ApplicationEntry>> GetApplicationsAsync();
    }

    public interface ISettingsPages
    {
        string ApplicationLabel { get; }
        string SettingLabel { get; }
        IEnumerable<SettingsEntry> Pages { get; }
    }
}
