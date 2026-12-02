namespace Aero.Fids.Application.Persistence;

public interface IFidsDbContextFactory
{
    IFidsDbContext Create(string connectionString);
}
