Feature: Identity trusts only RS256 signing keys
  The symmetric key that was committed to identity is public.
  Identity keeps no secrets in its committed configuration and starts only with RS256 public keys.

  @unit @REQ-1
  Scenario: Committed configuration holds no symmetric JWT key
    Given the committed identity configuration files
    When they are inspected for JWT settings
    Then no symmetric JWT key is defined

  @unit @REQ-2
  Scenario: Committed configuration holds no database password
    Given the committed identity configuration files
    When their connection strings are inspected
    Then no connection string carries a password

  @unit @REQ-3
  Scenario: The burned key value is gone from the service source
    Given the identity service source tree
    When it is searched for the burned JWT key value
    Then the value is not found

  @unit @REQ-4
  Scenario: Identity refuses to start in Production without an RS256 public key
    Given identity is configured for Production with no RS256 public key
    When identity starts
    Then startup fails with an error that names the Jwt:PublicKey settings

  @unit @REQ-5
  Scenario: Identity refuses to start in Development without an RS256 public key
    Given identity is configured for Development with no RS256 public key
    When identity starts
    Then startup fails with an error that names the Jwt:PublicKey settings

  @unit @REQ-6
  Scenario: Identity starts with an RS256 public key
    Given identity is configured with an RS256 public key
    When an anonymous caller lists the users
    Then the response status is 401

  @unit @REQ-7
  Scenario: A token signed with the burned key is rejected
    Given identity is configured with an RS256 public key
    When a caller lists the users with a token signed by the burned symmetric key
    Then the response status is 401
