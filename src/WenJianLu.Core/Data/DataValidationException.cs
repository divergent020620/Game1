namespace WenJianLu.Core.Data;

public sealed class DataValidationException : Exception
{
    public DataValidationException(string location, string reason)
        : base($"Data validation failed at '{location}': {reason}")
    {
        Location = location;
        Reason = reason;
    }

    public DataValidationException(string location, string reason, Exception innerException)
        : base($"Data validation failed at '{location}': {reason}", innerException)
    {
        Location = location;
        Reason = reason;
    }

    public string Location { get; }

    public string Reason { get; }
}
