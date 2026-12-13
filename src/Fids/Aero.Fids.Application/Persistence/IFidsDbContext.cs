using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.ScreenDesigns;
using Aero.Fids.Domain.Settings;
using Aero.Fids.Domain.Signages;
using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Fids.Application.Persistence;

public interface IFidsDbContext : IDataStoreContext, IDisposable, IAsyncDisposable
{
    DbSet<DisplayClient> DisplayClientSet { get; }
    DbSet<FidsSetting> FidsSettingSet { get; }
    DbSet<ScreenLanguage> ScreenLanguageSet { get; }
    DbSet<ScreenTranslation> ScreenTranslationSet { get; }
    DbSet<FieldMapping> FieldMappingSet { get; }
    DbSet<StatusMapping> StatusMappingSet { get; }
    DbSet<SignageImage> SignageImageSet { get; }
    DbSet<ScreenDesign> ScreenDesignSet { get; }
    DbSet<ScreenDesignVersion> ScreenDesignVersionSet { get; }
    DbSet<ScreenDesignFile> ScreenDesignFileSet { get; }
}
