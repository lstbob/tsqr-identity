# Requirements

- REQ-1 (event): When a caller posts a valid email and full name to POST /api/users/register and no profile holds that email, the identity service shall store a new user profile with a new UUID, the normalised email, the name and EmailVersion 0.
- REQ-2 (event): When the identity service stores a newly registered user, the identity service shall write one UserRegistered outbox message with UserId, Email and FullName in the same transaction as the profile.
- REQ-3 (ubiquitous): The identity service shall answer every valid registration request with HTTP 202 and an empty body, whether the email is new, held by an unconfirmed user or held by a confirmed user.
- REQ-4 (event): When a registration names an email that a profile already holds, the identity service shall store no new profile and write no UserRegistered message.
- REQ-5 (event): When a registration names the email of a user whose email is confirmed, the identity service shall send an account-exists notice that contains no token to that address.
- REQ-6 (unwanted): If the account-exists notice cannot be sent, then the identity service shall still answer the registration with HTTP 202.
- REQ-7 (unwanted): If a registration has a blank, malformed or too long email, or a full name without a valid name part, then the identity service shall answer HTTP 400 with a validation error and store nothing.
- REQ-8 (ubiquitous): The identity service shall not store, publish or log a password that a registration request contains.
- REQ-9 (unwanted): If one client IP sends more registration requests than RateLimiting:Register:PermitLimit (default 5) within RateLimiting:Register:WindowSeconds (default 3600), then the identity service shall answer the extra requests with HTTP 429.
- REQ-10 (unwanted): If a parallel registration stores the same email first, then the identity service shall answer HTTP 202 and keep exactly one profile with that email.
- REQ-11 (event): When the identity service receives AccountConfirmed for a user whose profile holds an email with EmailVersion 0, the identity service shall set the EmailVersion of that profile to 1.
- REQ-12 (unwanted): If an AccountConfirmed for an unconfirmed registered user has no valid email, or has an email that another profile holds, then the identity service shall keep the registered email on the confirmed profile.
- REQ-13 (event): When the expiry run finds an active profile with an email and EmailVersion 0 that was created more than 24 hours ago, the identity service shall soft-delete it with DeletedAt and DeletedBy and clear its email and name.
- REQ-14 (unwanted): If a profile has a confirmed email, has no email or was created less than 24 hours ago, then the identity service shall not delete it in the expiry run.
- REQ-15 (event): When an expired registration has been deleted, the identity service shall accept a new registration of the same email as a new user.
- REQ-16 (state): While the message broker or autheo is unavailable, the identity service shall accept registrations and keep their UserRegistered messages in the outbox.
- REQ-17 (ubiquitous): The identity service shall log only the UserId, and never an email or a name, while it registers a user, sends an account-exists notice or expires a registration.
