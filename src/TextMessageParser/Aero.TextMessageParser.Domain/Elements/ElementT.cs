namespace Aero.TextMessageParser.Domain.Elements;

public class ElementT(IElementValidator validator) : Element(Consts.T)
{
    public string BagTagPrinterId { get; private set; } = string.Empty;
    public override ElementResult Parse(ElementDetail elementDetail)
    {
        var validationResult = validator.Validate(elementDetail);
        if (!validationResult.IsValid) return new(this, validationResult);
        var result = new ElementT(validator);
        var parsedText = elementDetail.ParsedText;
        result.BagTagPrinterId = parsedText.Length > 1 ? parsedText[1].ToString() : string.Empty;
        return new(result, validationResult);
    }
}
