using Temporalio.Api.Failure.V1;
using Temporalio.Converters;

namespace PrivacyPipe.Workflows;

/// <summary>Preserve retry/cancellation categories, never serialize exception text, stack paths or details.</summary>
public sealed class RedactedFailureConverter : IFailureConverter
{
    private readonly DefaultFailureConverter inner = new();

    public Failure ToFailure(Exception exception, IPayloadConverter payloadConverter)
    {
        var result = inner.ToFailure(exception, payloadConverter);
        for (Failure? part = result; part is not null; part = part.Cause)
        {
            part.Message = "Local workflow failure.";
            part.StackTrace = "";
            part.EncodedAttributes = null;
            if (part.ApplicationFailureInfo is { } application)
                application.Details = null;
            if (part.CanceledFailureInfo is { } canceled)
                canceled.Details = null;
            if (part.TimeoutFailureInfo is { } timeout)
                timeout.LastHeartbeatDetails = null;
        }
        return result;
    }

    public Exception ToException(Failure failure, IPayloadConverter payloadConverter) =>
        inner.ToException(failure, payloadConverter);
}
