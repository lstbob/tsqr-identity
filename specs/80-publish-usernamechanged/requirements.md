# Requirements

- REQ-1 (event): When a user updates their own profile and the full name changes, the identity service shall store the new names and increase the profile's NameVersion by one.
- REQ-2 (event): When a user updates their own profile and the full name changes, the identity service shall write one UserNameChanged outbox message with UserId, FullName and the new NameVersion in the same transaction as the profile update.
- REQ-3 (unwanted): If a profile update leaves the full name unchanged, then the identity service shall keep the NameVersion and write no UserNameChanged outbox message.
- REQ-4 (ubiquitous): The identity service shall build the FullName of a UserNameChanged from the first name and the last name with one space between them, and from the first name alone when there is no last name.
- REQ-5 (unwanted): If the profile has no full name after an update, then the identity service shall write no UserNameChanged outbox message.
- REQ-6 (event): When an administrator updates a user's names and the full name changes, the identity service shall increase the NameVersion by one and write one UserNameChanged outbox message in the same transaction.
- REQ-7 (unwanted): If the profile changes concurrently while a name change is saved, then the identity service shall return a conflict (HTTP 409) and write no UserNameChanged outbox message.
- REQ-8 (unwanted): If a profile update contains an invalid name, then the identity service shall reject it with a validation error without changing the profile or writing an outbox message.
- REQ-9 (event): When a user without a stored profile updates their profile with a name, the identity service shall create the profile with NameVersion 1 and write one UserNameChanged outbox message.
- REQ-10 (event): When the identity service copies the registration name from an AccountConfirmed event, the identity service shall keep the NameVersion and write no UserNameChanged outbox message.
- REQ-11 (ubiquitous): The identity service shall log only the UserId, and never an email or a name, while it handles a name change.
- REQ-12 (event): When a signed-in user updates their own names through PUT /api/profile, the identity service shall answer 200 and show the new names on the next GET /api/profile.
