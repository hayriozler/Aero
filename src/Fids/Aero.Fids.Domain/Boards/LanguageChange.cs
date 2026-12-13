namespace Aero.Fids.Domain.Boards;

// Sent to the screens that follow the airport's language when another one is due: only its code. A screen has the texts
// of every language already (LanguageTexts).
public sealed record LanguageChange(string Language);

// One language as a screen caches it: its writing direction and its complete set of texts.
public sealed record LanguageWording(bool RightToLeft, IReadOnlyDictionary<string, string> Texts);

// Every language of the airport by code. Sent to a screen when it connects and again when wording or languages change.
public sealed record LanguageTexts(IReadOnlyDictionary<string, LanguageWording> Languages);
