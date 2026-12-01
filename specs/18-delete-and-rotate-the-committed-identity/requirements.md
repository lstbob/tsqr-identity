# Requirements

- REQ-1 (ubiquitous): The identity service shall not define a symmetric JWT signing key (Jwt:Key) in any committed appsettings file under src/.
- REQ-2 (ubiquitous): The identity service shall not contain a database password in any connection string in a committed appsettings file under src/.
- REQ-3 (ubiquitous): The identity service shall not contain the burned JWT key value in any file under src/.
- REQ-4 (unwanted): If no RS256 public key is configured, then the identity service shall refuse to start with an error that names the Jwt:PublicKey settings.
- REQ-5 (complex): While running in the Development environment, if no RS256 public key is configured, then the identity service shall refuse to start.
- REQ-6 (event): When an RS256 public key is configured, the identity service shall start and answer an anonymous request to a protected endpoint with 401.
- REQ-7 (unwanted): If a request carries a token signed with HS256 using the burned identity key, then the identity service shall respond with 401.
