using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

[IntegrationEventName("UserEmailChangeRejected")]
public sealed record UserEmailChangeRejected(Guid UserId, string RejectedEmail, int EmailVersion) : IntegrationEvent;
