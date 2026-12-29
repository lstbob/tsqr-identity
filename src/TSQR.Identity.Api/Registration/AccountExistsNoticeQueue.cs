using System.Collections.Concurrent;
using System.Threading.Channels;
using TSQR.Identity.Application.Abstractions;
using TSQR.Identity.Application.Commands.Registration;

namespace TSQR.Identity.Api.Registration;

public sealed class AccountExistsNoticeQueue(TimeProvider timeProvider) : IAccountExistsNotices
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromHours(1);
    private const int Capacity = 1000;

    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastNotices = new();
    private readonly Channel<SendAccountExistsNoticeCommand> _channel =
        Channel.CreateBounded<SendAccountExistsNoticeCommand>(Capacity);

    public void Enqueue(string holderId, string email)
    {
        var now = timeProvider.GetUtcNow();
        if (_lastNotices.TryGetValue(holderId, out var last))
        {
            if (now - last < MinimumInterval || !_lastNotices.TryUpdate(holderId, now, last))
                return;
        }
        else if (!_lastNotices.TryAdd(holderId, now))
        {
            return;
        }

        _channel.Writer.TryWrite(new SendAccountExistsNoticeCommand(holderId, email));
    }

    public IAsyncEnumerable<SendAccountExistsNoticeCommand> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}
