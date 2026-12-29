namespace TSQR.Identity.Application.Abstractions;

/// <summary>Handles a registration of a known address after the answer, so the response time does not show that it is known.</summary>
public interface IRepeatedRegistrations
{
    void Enqueue(string holderId, string email);
}
