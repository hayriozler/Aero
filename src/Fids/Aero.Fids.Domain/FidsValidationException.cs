namespace Aero.Fids.Domain;

public sealed class FidsValidationException(string message) : Exception(message);
