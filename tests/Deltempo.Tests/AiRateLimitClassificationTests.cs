using System.Net;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class AiRateLimitClassificationTests
{
    [Fact]
    public void OpenRouterFreeQuota_IsNotReportedAsGenericRateLimit()
    {
        const string body = "{\"error\":{\"message\":\"Rate limit exceeded: free-models-per-day. Free models rate limit of 50 requests per day exceeded.\",\"code\":429}}";

        var ex = AiProviderClient.ClassifyFailure(HttpStatusCode.TooManyRequests, body, "OpenRouter");

        Assert.Equal(AiFailureKind.FreeTierLimit, ex.Kind);
        Assert.False(ex.IsTransient);
        Assert.Contains("free", ex.UserMessage, System.StringComparison.OrdinalIgnoreCase);
        Assert.Contains("credit", ex.UserMessage, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OpenRouterInsufficientCredits_IsPaymentRequired()
    {
        const string body = "{\"error\":{\"message\":\"Insufficient credits. Add more credits to continue using this model.\",\"code\":402}}";

        var ex = AiProviderClient.ClassifyFailure(HttpStatusCode.TooManyRequests, body, "OpenRouter");

        Assert.Equal(AiFailureKind.PaymentRequired, ex.Kind);
    }

    [Fact]
    public void GenuineRateLimit_StaysTransient()
    {
        const string body = "{\"error\":{\"message\":\"Too many requests. Retry shortly.\",\"code\":429}}";

        var ex = AiProviderClient.ClassifyFailure(HttpStatusCode.TooManyRequests, body, "Groq");

        Assert.Equal(AiFailureKind.RateLimited, ex.Kind);
        Assert.True(ex.IsTransient);
    }
}
