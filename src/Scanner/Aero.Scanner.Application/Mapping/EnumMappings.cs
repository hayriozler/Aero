using ContractEnums = Aero.Scanner.Contracts.Enums;
using DomainEnums = Aero.Scanner.Domain.Enums;

namespace Aero.Scanner.Application.Mapping;

// Contracts has its own copies of the enums it exposes, so it does not depend on Domain. Each pair has the same
// names and values (EnumMappingsTests checks that), so a conversion is a cast.
public static class EnumMappings
{
    public static ContractEnums.ArrivalBaggageStatus ToContract(this DomainEnums.ArrivalBaggageStatus value) => (ContractEnums.ArrivalBaggageStatus)value;
    public static ContractEnums.ArrivalFlightStatus ToContract(this DomainEnums.ArrivalFlightStatus value) => (ContractEnums.ArrivalFlightStatus)value;
    public static ContractEnums.BaggageClass ToContract(this DomainEnums.BaggageClass value) => (ContractEnums.BaggageClass)value;
    public static ContractEnums.DepartureBaggageStatus ToContract(this DomainEnums.DepartureBaggageStatus value) => (ContractEnums.DepartureBaggageStatus)value;
    public static ContractEnums.DepartureFlightStatus ToContract(this DomainEnums.DepartureFlightStatus value) => (ContractEnums.DepartureFlightStatus)value;
    public static ContractEnums.OffloadReason ToContract(this DomainEnums.OffloadReason value) => (ContractEnums.OffloadReason)value;
    public static ContractEnums.ReconciliationStatus ToContract(this DomainEnums.ReconciliationStatus value) => (ContractEnums.ReconciliationStatus)value;

    public static DomainEnums.BaggageClass ToDomain(this ContractEnums.BaggageClass value) => (DomainEnums.BaggageClass)value;
    public static DomainEnums.OffloadReason ToDomain(this ContractEnums.OffloadReason value) => (DomainEnums.OffloadReason)value;
}
