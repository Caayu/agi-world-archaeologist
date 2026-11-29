namespace WorldArchaeologist.Core;

public enum EpistemicCategory
{
    Observed,
    Derived,
    Estimated,
    Inferred,
    Hypothesis,
    Unavailable
}

public enum VerificationVerdict
{
    Confirmada,
    Corrigida,
    Refinada,
    Refutada,
    MantidaComoHipotese,
    Indisponivel
}

public sealed record MetricObservation(
    string RunId,
    string MetricId,
    string MetricName,
    string Domain,
    string Scope,
    string Definition,
    string Unit,
    string Source,
    string Method,
    string? Formula,
    long ObservationCount,
    string Exclusions,
    string Limitations,
    EpistemicCategory EpistemicCategory,
    double? NumericValue,
    string? TextValue = null,
    string? DistributionJson = null,
    DateTimeOffset RecordedAt = default
);
