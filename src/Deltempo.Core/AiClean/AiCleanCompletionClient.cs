using System.Threading;
using System.Threading.Tasks;
using WinTempCleaner.Services;

namespace WinTempCleaner.Core.AiClean;

/// <summary>
/// Thin seam over the provider transport so AI Clean tests can supply deterministic
/// responses or failures without touching the network.
/// </summary>
public interface IAiCleanCompletionClient
{
    Task<string> CompleteAsync(AiChatRequest request, CancellationToken ct);
}

/// <summary>Production adapter over the single shared <see cref="AiProviderClient"/> transport.</summary>
public sealed class AiProviderCompletionClient : IAiCleanCompletionClient
{
    public Task<string> CompleteAsync(AiChatRequest request, CancellationToken ct) =>
        AiProviderClient.CompleteAsync(request, ct);
}
