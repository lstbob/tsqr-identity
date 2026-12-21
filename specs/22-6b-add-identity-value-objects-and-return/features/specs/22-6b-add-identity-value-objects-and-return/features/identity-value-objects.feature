Feature: Identity value objects and Result-based pending email change
  The identity domain reports invalid input as values, never as exceptions.

  @unit @REQ-1
  Scenario: A valid email is trimmed and lowercased
    When an email is created from "  New@Example.COM "
    Then the email creation succeeds
    And the email value is "new@example.com"

  @unit @REQ-2
  Scenario Outline: An invalid email is rejected as a value
    When an email is created from "<input>"
    Then the email creation fails with a validation error

    Examples:
      | input        |
      |              |
      | not-an-email |

  @unit @REQ-2
  Scenario: An email longer than 200 characters is rejected
    When an email is created from an address of 201 characters
    Then the email creation fails with a validation error

  @unit @REQ-3
  Scenario: A valid person name is accepted
    When a person name is created from "Ada"
    Then the person name creation succeeds

  @unit @REQ-3
  Scenario: A blank person name is rejected
    When a person name is created from " "
    Then the person name creation fails with a validation error

  @unit @REQ-3
  Scenario: A person name longer than 100 characters is rejected
    When a person name is created from 101 characters
    Then the person name creation fails with a validation error

  @unit @REQ-4
  Scenario: A blank avatar url is rejected
    When an avatar url is created from " "
    Then the avatar url creation fails with a validation error

  @unit @REQ-4
  Scenario: A valid avatar url is accepted
    When an avatar url is created from "/avatars/user-1.png"
    Then the avatar url creation succeeds

  @unit @REQ-5
  Scenario: A bio of 500 characters is accepted and 501 is rejected
    When a bio is created from 500 characters
    Then the bio creation succeeds
    When a bio is created from 501 characters
    Then the bio creation fails with a validation error

  @unit @REQ-6
  Scenario Outline: Creating a pending email change with invalid input fails
    When a pending email change is created with <problem>
    Then the pending email change creation fails with a validation error

    Examples:
      | problem               |
      | a blank user id       |
      | a blank token hash    |
      | an invalid email      |
      | an expiry in the past |

  @unit @REQ-7
  Scenario: Creating a pending email change with valid input succeeds
    When a pending email change is created for "user-1" to " New@Example.COM " expiring in 24 hours
    Then the pending email change creation succeeds
    And the pending email change targets "new@example.com"
    And the pending email change is not confirmed

  @unit @REQ-8
  Scenario: Confirming twice fails on the second attempt
    Given a pending email change that is active
    When the pending email change is confirmed
    Then the confirmation succeeds
    When the pending email change is confirmed again
    Then the confirmation fails

  @unit @REQ-9
  Scenario: The domain contains no throw statements
    When the source of the identity domain is scanned
    Then no file contains "throw new"

  @unit @REQ-10
  Scenario Outline: A profile with an invalid field is rejected with the field name
    When a profile is created with an invalid <field>
    Then the profile creation fails with a validation error coded "<field>"

    Examples:
      | field     |
      | FirstName |
      | LastName  |
      | AvatarUrl |

  @unit @REQ-11
  Scenario: Requesting an email change with an invalid address returns the same validation error
    When an email change is requested for "user-1" to "not-an-email"
    Then the request fails with a validation error coded "NewEmail"
    And no confirmation email is sent

  @unit @REQ-11
  Scenario: Confirming an already confirmed email change is rejected
    Given a confirmed pending email change with a known token
    When the email change is confirmed with that token
    Then the confirmation request fails
    And the identity provider is not called
