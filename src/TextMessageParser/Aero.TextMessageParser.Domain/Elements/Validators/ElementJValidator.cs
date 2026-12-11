using Aero.TextMessageParser.Domain.Extensions;

namespace Aero.TextMessageParser.Domain.Elements.Validators;

public class ElementJValidator : IElementValidator
{
    public ElementValidationResult Validate(ElementDetail elementDetail)
    {
        var validationResult = new ElementValidationResult(elementDetail);
        if (elementDetail.Length < 9 || elementDetail.Length > 55)
        {
            validationResult.AddError(ErrorCodes.ELEMENT_LENGTH_NOT_CORRECT, "ElementJ length wrong");
            return validationResult;
        }
        if (elementDetail.ParsedText.Length < 2)
        {
            validationResult.AddError(ErrorCodes.ELEMENT_FIELD_MISSING, "ElementJ secondary code missing");
            return validationResult;
        }
        if (!Consts.SECONDARY_CODE_ARRAY.ContainsSpan(elementDetail.ParsedText[1].Span))
        {
            validationResult.AddError(ErrorCodes.ELEMENT_VALUE_NOT_CORRECT, "ElementJ secondary code invalid");
            return validationResult;
        }
        if (elementDetail.ParsedText.Length > 2 && !elementDetail.ParsedText[2].IsEmpty)
        {
            var a = elementDetail.ParsedText[2];
            if (a.Length < 2 || a.Length > 9)
            {
                validationResult.AddError(ErrorCodes.ELEMENT_LENGTH_NOT_CORRECT, "ElementJ agent len wrong");
                return validationResult;
            }
        }
        if (elementDetail.ParsedText.Length > 3 && !elementDetail.ParsedText[3].IsEmpty)
        {
            var s = elementDetail.ParsedText[3];
            if (s.Length < 2 || s.Length > 8)
            {
                validationResult.AddError(ErrorCodes.ELEMENT_LENGTH_NOT_CORRECT, "ElementJ scanner len wrong");
                return validationResult;
            }
        }
        if (elementDetail.ParsedText.Length > 4 && !elementDetail.ParsedText[4].IsEmpty && !ValidationHelper.ValidateIataDate(elementDetail.ParsedText[4]))
        {
            validationResult.AddError(ErrorCodes.ELEMENT_FORMAT_NOT_CORRECT, "ElementJ date wrong");
            return validationResult;
        }
        if (elementDetail.ParsedText.Length > 5 && !elementDetail.ParsedText[5].IsEmpty)
        {
            var t = elementDetail.ParsedText[5];
            if (t.Length != 5 && t.Length != 7)
            {
                validationResult.AddError(ErrorCodes.ELEMENT_LENGTH_NOT_CORRECT, "ElementJ time len wrong");
                return validationResult;
            }
            if (!Consts.ValidTimeSuffixes.ContainsSpan(t.Span.Slice(t.Length - 1, 1)))
            {
                validationResult.AddError(ErrorCodes.ELEMENT_FORMAT_NOT_CORRECT, "ElementJ time suffix wrong");
                return validationResult;
            }
            for (int i = 0; i < t.Length - 1; i++)
                if (!char.IsDigit(t.Span[i]))
                {
                    validationResult.AddError(ErrorCodes.ELEMENT_FORMAT_NOT_CORRECT, "ElementJ time digits wrong");
                    return validationResult;
                }
        }
        if (elementDetail.ParsedText.Length > 6 && !elementDetail.ParsedText[6].IsEmpty)
        {
            var rl = elementDetail.ParsedText[6];
            if (rl.Length < 1 || rl.Length > 8 || !char.IsLetter(rl.Span[0]))
            {
                validationResult.AddError(ErrorCodes.ELEMENT_FORMAT_NOT_CORRECT, "ElementJ readLoc wrong");
                return validationResult;
            }
        }
        if (elementDetail.ParsedText.Length > 7 && !elementDetail.ParsedText[7].IsEmpty)
        {
            var sl = elementDetail.ParsedText[7];
            if (sl.Length < 1 || sl.Length > 8 || !char.IsLetter(sl.Span[0]))
            {
                validationResult.AddError(ErrorCodes.ELEMENT_FORMAT_NOT_CORRECT, "ElementJ sendLoc wrong");
                return validationResult;
            }
        }
        return validationResult;
    }
}
