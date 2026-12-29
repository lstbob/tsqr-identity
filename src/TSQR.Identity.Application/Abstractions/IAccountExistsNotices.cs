namespace TSQR.Identity.Application.Abstractions;

/// <summary>Sends the account exists notice after the answer, so the response time does not show that an account exists.</summary>
public interface IAccountExistsNotices
{
    void Enqueue(string holderId, string email);
}
