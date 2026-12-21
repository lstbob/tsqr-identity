# Requirements

- REQ-1 (event): When a valid email address is supplied, the Email value object shall hold the trimmed, lowercased address.
- REQ-2 (unwanted): If an email address is blank, longer than 200 characters or malformed, then the Email value object shall return a ValidationError instead of throwing.
- REQ-3 (unwanted): If a person name is blank or longer than 100 characters, then the PersonName value object shall return a ValidationError instead of throwing.
- REQ-4 (unwanted): If an avatar url is blank or longer than 2048 characters, then the AvatarUrl value object shall return a ValidationError instead of throwing.
- REQ-5 (unwanted): If a bio is longer than 500 characters, then the Bio value object shall return a ValidationError instead of throwing.
- REQ-6 (unwanted): If the user id or token hash is blank, the email is invalid, or the expiry is not after the creation time, then the PendingEmailChange aggregate shall return a failed Result from Create instead of throwing.
- REQ-7 (event): When valid values are supplied, the PendingEmailChange aggregate shall return a successful Result from Create holding an unconfirmed change with the normalised email.
- REQ-8 (unwanted): If a pending email change that is already confirmed is confirmed again, then the PendingEmailChange aggregate shall return a failed Result instead of throwing.
- REQ-9 (ubiquitous): The identity domain shall contain no throw statements.
- REQ-10 (unwanted): If a profile is created or updated with an invalid first name, last name, avatar url or bio, then the UserProfile aggregate shall return a ValidationError whose code is the field name.
- REQ-11 (event): When an email change is requested or confirmed through the identity service, the identity service shall return the same results and error codes as before this change.
