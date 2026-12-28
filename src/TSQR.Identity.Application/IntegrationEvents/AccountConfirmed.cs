using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

[IntegrationEventName("AccountConfirmed")]
public sealed record AccountConfirmed(Guid UserId, string? Email, string? FullName) : IntegrationEvent;
