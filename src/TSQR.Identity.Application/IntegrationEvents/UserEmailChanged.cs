using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

[IntegrationEventName("UserEmailChanged")]
public sealed record UserEmailChanged(Guid UserId, string NewEmail, int EmailVersion) : IntegrationEvent;
