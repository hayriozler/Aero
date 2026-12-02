using Aero.Fids.Application.Persistence;
using Aero.Shared.Application.Persistence;

namespace Aero.Fids.Tests;

public class PersistenceContractTests
{
    [Fact]
    public void IFidsDbContext_extends_the_shared_data_store_context()
    {
        Assert.True(typeof(IDataStoreContext).IsAssignableFrom(typeof(IFidsDbContext)));
    }

    [Fact]
    public void Application_assembly_does_not_reference_the_Infrastructure_assembly()
    {
        var referenced = typeof(IFidsDbContext).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain("Aero.Fids.Infrastructure", referenced);
    }
}
