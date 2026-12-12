namespace Aero.Fids.Domain.Boards;

// Sent to the screens that follow the airport's language when it changes: they redraw with these texts and keep their data.
public sealed record LanguageChange(string Language, bool RightToLeft, IReadOnlyDictionary<string, string> Texts);
