namespace SWLOR.ContentInjection;

/// <summary>What the forward conversion did to one file.</summary>
/// <param name="Text">The new text; the original when nothing changed or anything was refused (a file converts whole or not at all).</param>
/// <param name="Refusals">What a person must do in this file.</param>
/// <param name="Edits">How many places changed.</param>
/// <param name="Untaken">
/// The content singletons (full names) that a caller in this file calls but cannot take, with the refusal at the call: the singleton
/// stays static until every caller can take it.
/// </param>
internal sealed record FileRewrite(string Text, IReadOnlyList<Refusal> Refusals, int Edits, IReadOnlyList<(string Singleton, Refusal Caller)> Untaken);
