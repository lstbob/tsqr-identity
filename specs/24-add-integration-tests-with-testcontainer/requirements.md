# Requirements

- REQ-1 (ubiquitous): The identity integration test suite shall name every test with a fully qualified name that contains `Integration`.
- REQ-2 (event): When the first integration test starts, the identity integration test suite shall start one PostgreSQL 16 container and apply the identity init scripts from `tsqr-deploy/infra` to the database `tsqr_identity`.
- REQ-3 (unwanted): If the identity init scripts are not found in the configured folder or the sibling `tsqr-deploy/infra` folder, then the identity integration test suite shall fail with an error that names the folders it searched.
- REQ-4 (ubiquitous): The identity integration test suite shall sign test tokens with RS256 using a test RSA key.
- REQ-5 (event): When a request has no bearer token, the identity integration test suite shall show that the WebApi returns HTTP 401.
- REQ-6 (event): When a signed token lacks the permission that an endpoint needs, the identity integration test suite shall show that the WebApi returns HTTP 403.
- REQ-7 (event): When an admin creates a role with permissions, the identity integration test suite shall show that the role and its permission rows exist in the database and that the role list returns them.
- REQ-8 (event): When an admin suspends and then deletes a user, the identity integration test suite shall show that the database holds the lockout fields and the soft-delete fields and that the user list no longer returns the user.
- REQ-9 (event): When a user updates their own profile, the identity integration test suite shall show that the profile query returns the stored values.
- REQ-10 (ubiquitous): The identity integration test suite shall not add a mocking library to the solution.
- REQ-11 (ubiquitous): The identity integration test suite shall configure the WebApi to trust only the public key that matches the test RSA key.
