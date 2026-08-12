namespace AutoMouse.Core;

/// <summary>Kind of incremental change the aggregator emits when one primitive completes.</summary>
public enum ChangeKind
{
    /// <summary>Append a newly captured step to the end of the list.</summary>
    Append,

    /// <summary>The previous step should be replaced — a click merged with the prior click into a
    /// double-click, so the last list element changes type in place.</summary>
    ReplaceLast,
}

/// <summary>An incremental step-list change produced by <see cref="EventAggregator.Process"/>.
/// Carries the kind plus the resulting <see cref="ActionStep"/> to append or substitute.</summary>
public readonly record struct StepChange(ChangeKind Kind, ActionStep Step);
