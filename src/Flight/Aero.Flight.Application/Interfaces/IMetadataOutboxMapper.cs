namespace Aero.Flight.Application.Interfaces;

public interface IMetadataOutboxMapper
{
    Type EntityType { get; }
    string EntityName { get; }
    string GetCode(object entity);
    object ToResponse(object entity);
}
