using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

[IntegrationEventName("UserRegistered")]
public sealed record UserRegistered(Guid UserId, string Email, string FullName) : IntegrationEvent;
