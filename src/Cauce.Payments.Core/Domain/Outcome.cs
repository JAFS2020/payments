namespace Cauce.Payments.Domain;

public enum ProblemKind
{
    Invalid,
    Forged,
    Forbidden,
    NotFound,
    Conflict,
}

/// <summary>An expected failure. The message is written for the person at the counter.</summary>
public sealed record Problem(ProblemKind Kind, string Message)
{
    public static Problem Invalid(string message) => new(ProblemKind.Invalid, message);

    public static Problem Forged(string message) => new(ProblemKind.Forged, message);

    public static Problem Forbidden(string message) => new(ProblemKind.Forbidden, message);

    public static Problem NotFound(string message) => new(ProblemKind.NotFound, message);

    public static Problem Conflict(string message) => new(ProblemKind.Conflict, message);
}

/// <summary>Either a value or the reason why there is none.</summary>
public sealed record Outcome<T>(T? Value, Problem? Problem)
    where T : class
{
    public static implicit operator Outcome<T>(T value) => new(value, null);

    public static implicit operator Outcome<T>(Problem problem) => new(null, problem);
}
