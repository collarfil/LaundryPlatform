using System.Net;

namespace Laundry.Mobile.Services;

/// <summary>An error returned by the backend, with its readable message and optional code (e.g. SUBSCRIPTION_INACTIVE).</summary>
public sealed class ApiException(HttpStatusCode statusCode, string message, string? code = null) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public string? Code { get; } = code;

    public bool IsSubscriptionProblem =>
        StatusCode == HttpStatusCode.PaymentRequired || Code is "SUBSCRIPTION_INACTIVE" or "TENANT_SUSPENDED";
}
