using TSQR.Common.Messaging;

namespace TSQR.Identity.Application.IntegrationEvents;

[IntegrationEventName("UserNameChanged")]
public sealed record UserNameChanged(Guid UserId, string FullName, int NameVersion) : IntegrationEvent;
