using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Domain;

public record ElementResult(Element Element, ElementValidationResult? ValidationResult);
