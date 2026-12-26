using Aero.Flight.Contracts.Datasets;

namespace Aero.Flight.Application.Datasets;

public sealed class DatasetOptions
{
    public List<string> AllowedServices { get; set; } = [DatasetServices.Fids, DatasetServices.Scanner];
}
