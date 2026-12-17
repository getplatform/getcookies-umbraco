using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GetCookie.Umbraco.Services;

/// <summary>
/// Service for handling consent operations.
/// </summary>
public sealed class ConsentService : IConsentService
{
    private readonly IGetCookieClient _client;
    private readonly ILogger<ConsentService> _logger;

    private const string GpcHeaderName = "Sec-GPC";
    private const string DntHeaderName = "DNT";

    public ConsentService(
        IGetCookieClient client,
        ILogger<ConsentService> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ConsentResponse> LogConsentAsync(
        ConsentSubmission submission,
        CancellationToken cancellationToken = default)
    {
        return await _client.LogConsentAsync(submission, cancellationToken);
    }

    /// <inheritdoc />
    public bool DetectGpcSignal(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.Headers.TryGetValue(GpcHeaderName, out var gpcValue))
        {
            if (gpcValue.ToString() == "1")
            {
                _logger.LogDebug("GetCookie: GPC signal detected via Sec-GPC header");
                return true;
            }
        }

        if (context.Request.Headers.TryGetValue(DntHeaderName, out var dntValue))
        {
            if (dntValue.ToString() == "1")
            {
                _logger.LogDebug("GetCookie: DNT signal detected");
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Creates a consent submission from HTTP context.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="consentChoices">The consent choices.</param>
    /// <returns>A consent submission ready to be logged.</returns>
    public ConsentSubmission CreateSubmission(
        HttpContext context,
        Dictionary<string, bool> consentChoices)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(consentChoices);

        var ipAddress = GetClientIpAddress(context);
        var ipHash = HashIpAddress(ipAddress);
        var userAgent = context.Request.Headers.UserAgent.ToString();
        var gpcDetected = DetectGpcSignal(context);

        return new ConsentSubmission
        {
            VisitorIpHash = ipHash,
            ConsentChoices = consentChoices,
            UserAgent = userAgent,
            GpcDetected = gpcDetected
        };
    }

    private static string GetClientIpAddress(HttpContext context)
    {
        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            var ips = forwardedFor.Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (ips.Length > 0)
            {
                return ips[0].Trim();
            }
        }

        var realIp = context.Request.Headers["X-Real-IP"].FirstOrDefault();
        if (!string.IsNullOrEmpty(realIp))
        {
            return realIp;
        }

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private static string HashIpAddress(string ipAddress)
    {
        var bytes = Encoding.UTF8.GetBytes(ipAddress);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
