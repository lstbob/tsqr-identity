Feature: Register new users in identity
  Identity owns the person, so it takes the registration (ADR 0002, stage 2).
  A new user is stored unconfirmed (an email with EmailVersion 0) and UserRegistered goes to the outbox.
  AccountConfirmed from autheo confirms the user. An unconfirmed user expires after 24 hours.
  These scenarios are proved by unit tests and by in-process integration tests against PostgreSQL.
  In tests, a password is a value that contains "dummy".

  @unit @REQ-1 @REQ-2 @REQ-3
  Scenario: A new address is registered as an unconfirmed user
    Given no profile holds the address "new.person@example.org"
    When an anonymous visitor registers with the email " New.Person@Example.org " and the full name "Ada Lovelace"
    Then the answer is 202 with an empty body
    And a profile with the email "new.person@example.org", the first name "Ada", the last name "Lovelace" and email version 0 exists
    And the outbox holds one UserRegistered message with that user id, the email "new.person@example.org" and the full name "Ada Lovelace"

  @unit @REQ-3 @REQ-4 @REQ-5
  Scenario: A known confirmed address gets the same answer and an account-exists notice
    Given a user with the confirmed email "known@example.org"
    When an anonymous visitor registers with the email "known@example.org" and the full name "Grace Hopper"
    Then the answer is 202 with an empty body
    And no new profile is stored
    And no UserRegistered message is written
    And "known@example.org" receives an account-exists notice without a token

  @unit @REQ-3 @REQ-4
  Scenario: An address of an unconfirmed user gets the same answer and nothing else
    Given an unconfirmed user registered 1 hour ago with the email "pending@example.org"
    When an anonymous visitor registers with the email "pending@example.org" and the full name "Alan Turing"
    Then the answer is 202 with an empty body
    And no new profile is stored
    And no UserRegistered message is written
    And no notice is sent

  @unit @REQ-3
  Scenario: New, pending and known addresses cannot be told apart by the answer
    Given a user with the confirmed email "known@example.org"
    And an unconfirmed user registered 1 hour ago with the email "pending@example.org"
    When an anonymous visitor registers once with each of "fresh@example.org", "pending@example.org" and "known@example.org"
    Then the three answers have the same status code and the same body

  @unit @REQ-6 @REQ-17
  Scenario: A failing account-exists notice does not change the answer
    Given a user with the confirmed email "known@example.org"
    And email delivery fails
    When an anonymous visitor registers with the email "known@example.org" and the full name "Grace Hopper"
    Then the answer is 202 with an empty body
    And the warning names the user only by user id

  @unit @REQ-7
  Scenario Outline: Invalid registrations are rejected before any lookup
    When an anonymous visitor registers with the email "<email>" and the full name "<name>"
    Then the answer is 400 with a validation error
    And no profile is stored

    Examples:
      | email                | name         |
      |                      | Ada Lovelace |
      | not-an-email         | Ada Lovelace |
      | someone@example.org  |              |

  @unit @REQ-8
  Scenario: A password in the request is never taken
    When an anonymous visitor registers with the email "pw@example.org", the full name "Ada Lovelace" and the password "dummy-secret-1"
    Then the answer is 202 with an empty body
    And neither the stored profile nor the outbox message contains "dummy"
    And no log message contains "dummy"

  @unit @REQ-9
  Scenario: The register rate limit of autheo applies
    Given the register limit is 2 requests per hour for each client
    When one client sends 3 registrations within the hour
    Then the first 2 answers are 202
    And the third answer is 429

  @unit @REQ-10
  Scenario: Two registrations of one address at the same time keep one user
    Given no profile holds the address "race@example.org"
    When two anonymous visitors register "race@example.org" at the same time
    Then both answers are 202
    And exactly one profile holds "race@example.org"
    And the outbox holds exactly one UserRegistered message for "race@example.org"

  @unit @REQ-16
  Scenario: A registration works while autheo and the broker are down
    Given no message broker is configured and autheo cannot be reached
    When an anonymous visitor registers with the email "offline@example.org" and the full name "Ada Lovelace"
    Then the answer is 202 with an empty body
    And the UserRegistered message waits unprocessed in the outbox

  @unit @REQ-11
  Scenario: AccountConfirmed confirms a registered user
    Given an unconfirmed user registered 1 hour ago with the email "pending@example.org"
    When autheo reports AccountConfirmed for that user with the email "pending@example.org"
    Then the profile has the email "pending@example.org" and email version 1

  @unit @REQ-11 @REQ-12
  Scenario Outline: AccountConfirmed keeps the registered email when the event email cannot be used
    Given an unconfirmed user registered 1 hour ago with the email "pending@example.org"
    And another user holds the confirmed email "taken@example.org"
    When autheo reports AccountConfirmed for that user with the email "<event email>"
    Then the profile has the email "pending@example.org" and email version 1

    Examples:
      | event email       |
      |                   |
      | not-an-email      |
      | taken@example.org |

  @unit @REQ-13 @REQ-17
  Scenario: An unconfirmed user expires after 24 hours
    Given an unconfirmed user registered 25 hours ago with the email "late@example.org"
    When the registration expiry runs
    Then the profile is soft-deleted by "tsqr-identity"
    And the profile has no email and no name
    And the log names the user only by user id

  @unit @REQ-14
  Scenario Outline: The expiry keeps users that are not expired registrations
    Given <profile>
    When the registration expiry runs
    Then the profile is not deleted

    Examples:
      | profile                                                                         |
      | an unconfirmed user registered 23 hours ago with the email "young@example.org" |
      | a user created 25 hours ago with the confirmed email "old@example.org"         |
      | a user created 25 hours ago without an email                                   |

  @unit @REQ-15
  Scenario: An expired address can be registered again
    Given an unconfirmed user registered 25 hours ago with the email "again@example.org"
    And the registration expiry has run
    When an anonymous visitor registers with the email "again@example.org" and the full name "Ada Lovelace"
    Then the answer is 202 with an empty body
    And a new profile with a new user id holds "again@example.org" with email version 0

  @unit @REQ-17
  Scenario: Registration logs never show an email or a name
    When an anonymous visitor registers with the email "private@example.org" and the full name "Ada Lovelace"
    Then no log message contains "private@example.org", "Ada" or "Lovelace"
    And every log message names the user by user id
