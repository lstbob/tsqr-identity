using System.Collections.Concurrent;
using System.Threading.Channels;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Commands.Registration;

namespace TSQR.Identity.Api.Registration;

public sealed class RepeatedRegistrationQueue(TimeProvider timeProvider) : IRepeatedRegistrations
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromHours(1);
    private const int Capacity = 1000;

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastRequests = new();
    private readonly Channel<HandleRepeatedRegistrationCommand> _channel =
        Channel.CreateBounded<HandleRepeatedRegistrationCommand>(Capacity);

    public void Enqueue(string holderId, string email)
    {
        var now = timeProvider.GetUtcNow();
        if (_lastRequests.TryGetValue(holderId, out var last))
        {
            if (now - last < MinimumInterval || !_lastRequests.TryUpdate(holderId, now, last))
                return;
        }
        else if (!_lastRequests.TryAdd(holderId, now))
        {
            return;
        }

        _channel.Writer.TryWrite(new HandleRepeatedRegistrationCommand(holderId, email));
    }

    public IAsyncEnumerable<HandleRepeatedRegistrationCommand> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}
