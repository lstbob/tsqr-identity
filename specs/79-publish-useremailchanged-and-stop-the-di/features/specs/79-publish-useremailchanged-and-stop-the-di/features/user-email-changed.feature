Feature: Identity owns the email change
  Identity stores a confirmed email change itself and tells autheo through the outbox.
  autheo can refuse the new email; identity then restores the old one.

  Background:
    Given a user with the confirmed email "old@example.org" at email version 1
    And the user has a pending email change to "new@example.org" with a valid token

  @unit @REQ-1 @REQ-2 @REQ-3
  Scenario: Confirming an email change stores it and records the event in one transaction
    When the user confirms the email change with the token
    Then the confirmation succeeds
    And the user's email is "new@example.org" at email version 2
    And the pending email change records "old@example.org" as the previous email
    And exactly one UserEmailChanged event for the user with the new email "new@example.org" and email version 2 is in the outbox
    And the outbox event is written in the same transaction as the email

  @unit @REQ-4
  Scenario: An email change works while autheo is down
    Given autheo is unreachable
    When the user confirms the email change with the token
    Then the confirmation succeeds
    And the user's email is "new@example.org" at email version 2
    And a UserEmailChanged event waits in the outbox for delivery

  @unit @REQ-5
  Scenario: Identity no longer calls autheo to change an email
    When the identity service is configured
    Then no client for autheo's change-email endpoint is registered
    And no Autheo service credential is configured

  @unit @REQ-6
  Scenario: The old address is told about the change
    When the user confirms the email change with the token
    Then "old@example.org" receives a message that the sign-in email changed
    And the message says what to do if the user did not make the change
    And the message contains no confirmation token

  @unit @REQ-7
  Scenario: A failed message to the old address does not undo the change
    Given the message to the old address cannot be delivered
    When the user confirms the email change with the token
    Then the confirmation succeeds
    And the user's email is "new@example.org" at email version 2

  @unit @REQ-8
  Scenario: An email that another user holds is refused at the confirmation
    Given another user holds the email "new@example.org"
    When the user confirms the email change with the token
    Then the confirmation is refused as invalid
    And the user's email is "old@example.org" at email version 1
    And no UserEmailChanged event is in the outbox
    And the pending email change is still unconfirmed

  @unit @REQ-9
  Scenario: A concurrent profile change ends in a conflict
    Given the user's profile changes while the confirmation runs
    When the user confirms the email change with the token
    Then the confirmation ends in a conflict
    And no UserEmailChanged event is in the outbox

  @unit @REQ-10 @REQ-12
  Scenario: autheo refuses the current email and identity restores the old one
    Given the user confirmed the change to "new@example.org" at email version 2
    When autheo reports UserEmailChangeRejected for "new@example.org" at email version 2
    Then the user's email is "old@example.org" at email version 3
    And "old@example.org" receives a message that the email change could not be completed

  @unit @REQ-11
  Scenario Outline: A rejection that is not current is ignored
    Given the user confirmed the change to "new@example.org" at email version 2
    When autheo reports UserEmailChangeRejected for "<email>" at email version <version>
    Then the user's email is "new@example.org" at email version 2
    And no message is sent to the user

    Examples:
      | email             | version |
      | new@example.org   | 1       |
      | other@example.org | 2       |

  @unit @REQ-11
  Scenario: A rejection for a deleted user is ignored
    Given the user's profile is deleted
    When autheo reports UserEmailChangeRejected for "new@example.org" at email version 2
    Then no profile is changed
    And no message is sent

  @unit @REQ-13
  Scenario: Logs name the user by id only
    Given the message to the old address cannot be delivered
    When the user confirms the email change with the token
    And autheo reports UserEmailChangeRejected for "new@example.org" at email version 2
    Then every log message names the user by UserId
    And no log message contains "old@example.org" or "new@example.org"
