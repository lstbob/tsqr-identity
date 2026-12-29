# Requirements

- REQ-1 (event): When a user confirms a valid email change, the identity service shall store the new email on the user profile and increase its EmailVersion by one.
- REQ-2 (event): When a user confirms a valid email change, the identity service shall write one UserEmailChanged outbox message with UserId, NewEmail and the new EmailVersion in the same transaction as the profile change.
- REQ-3 (event): When a user confirms a valid email change, the identity service shall store the profile's email from before the change in the PreviousEmail of the pending email change.
- REQ-4 (complex): While autheo is unreachable, when a user confirms a valid email change, the identity service shall accept the change.
- REQ-5 (ubiquitous): The identity service shall contain no client for autheo's change-email endpoint and no Autheo configuration, including Autheo:ServiceCredential.
- REQ-6 (event): When an email change is committed for a profile that had an email, the identity service shall send the old address a message that says the email changed and what to do if the user did not change it.
- REQ-7 (unwanted): If the message to the old address cannot be sent, then the identity service shall still report the email change as successful.
- REQ-8 (unwanted): If the new email belongs to another user's profile at the confirmation, then the identity service shall reject the confirmation with a validation error without changing the profile or writing an outbox message.
- REQ-9 (unwanted): If the profile changes concurrently while an email change is confirmed, then the identity service shall return a conflict (HTTP 409) without writing an outbox message.
- REQ-10 (event): When the identity service receives a UserEmailChangeRejected whose RejectedEmail and EmailVersion are the profile's current email and EmailVersion, the identity service shall restore the previous email of that change and increase the EmailVersion by one.
- REQ-11 (unwanted): If a UserEmailChangeRejected does not match the profile's current email and EmailVersion, or the profile is missing or deleted, then the identity service shall ignore the event.
- REQ-12 (event): When the identity service restores an email after a UserEmailChangeRejected, the identity service shall send the user a message that the email change could not be completed.
- REQ-13 (ubiquitous): The identity service shall log only the UserId, and never an email or a name, while it confirms an email change or handles a UserEmailChangeRejected.
