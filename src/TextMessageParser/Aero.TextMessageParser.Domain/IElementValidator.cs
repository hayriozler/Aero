namespace Aero.TextMessageParser.Domain;


public interface IElementValidator
{
    ElementValidationResult Validate(ElementDetail elementDetail);
}
