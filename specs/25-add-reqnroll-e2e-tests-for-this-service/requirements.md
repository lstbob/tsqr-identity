# Requirements

- REQ-1 (event): When a client requests the health path through the gateway, the identity service shall return HTTP 200.
- REQ-2 (event): When a signed-in user reads the profile, the identity service shall return HTTP 200 with the user id and the role names of the user.
- REQ-3 (event): When a signed-in user updates the profile with valid values, the identity service shall return the stored values on the next profile read.
- REQ-4 (unwanted): If a profile update has a first name longer than 100 characters, then the identity service shall return HTTP 400.
- REQ-5 (unwanted): If a profile request has no bearer token, then the identity service shall return HTTP 401.
- REQ-6 (event): When a client requests the avatar of a user that has no avatar, the identity service shall return HTTP 404.
- REQ-7 (event): When the admin lists users, the identity service shall return HTTP 200 with a list that has at least one user.
- REQ-8 (unwanted): If the admin reads a user that does not exist, then the identity service shall return HTTP 404.
- REQ-9 (event): When the admin lists roles, the identity service shall return HTTP 200 with each role and its permissions.
- REQ-10 (unwanted): If a request to list users or roles has no bearer token, then the identity service shall return HTTP 401.
