namespace ModbusLab.Validation;

public sealed record ValidationIssue(string Field, string Message);

public sealed class ValidationResult<T>(T normalizedValue, IReadOnlyList<ValidationIssue> issues)
{
    public T NormalizedValue { get; } = normalizedValue;
    public IReadOnlyList<ValidationIssue> Issues { get; } = issues;
    public bool IsValid => Issues.Count == 0;
}

public sealed class DomainValidationException(IReadOnlyList<ValidationIssue> issues)
    : Exception(string.Join("; ", issues.Select(issue => $"{issue.Field}: {issue.Message}")))
{
    public IReadOnlyList<ValidationIssue> Issues { get; } = issues;
}
