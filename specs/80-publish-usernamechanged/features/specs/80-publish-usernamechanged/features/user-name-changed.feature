Feature: Identity publishes UserNameChanged
  When the full name of a profile really changes, identity stores the new names, increases the NameVersion
  and writes a UserNameChanged message to the outbox in the same transaction, so autheo can show the new name.

  Background:
    Given a profile with the first name "Ada" and the last name "Lovelace" at name version 0

  @unit @REQ-1 @REQ-2 @REQ-4
  Scenario: A changed name is stored and recorded in one transaction
    When the user updates the first name to "Augusta"
    Then the update succeeds
    And the profile has the first name "Augusta" and the last name "Lovelace" at name version 1
    And exactly one UserNameChanged event for the user with the full name "Augusta Lovelace" and name version 1 is in the outbox
    And the outbox event is written in the same transaction as the profile update

  @unit @REQ-4
  Scenario: A profile with a first name only publishes the first name alone
    Given a profile with the first name "Plato" and no last name at name version 0
    When the user updates the first name to "Aristotle"
    Then exactly one UserNameChanged event for the user with the full name "Aristotle" and name version 1 is in the outbox

  @unit @REQ-3
  Scenario: The same names change nothing
    When the user updates the first name to "Ada" and the last name to "Lovelace"
    Then the update succeeds
    And the profile is at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-3
  Scenario: A bio-only update keeps the name version
    When the user updates only the bio to "Mathematician"
    Then the update succeeds
    And the profile is at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-3
  Scenario: A different split of the same full name changes nothing
    Given a profile with the first name "Ann Marie" and the last name "Lee" at name version 3
    When the user updates the first name to "Ann" and the last name to "Marie Lee"
    Then the profile is at name version 3
    And the outbox holds no UserNameChanged event

  @unit @REQ-5
  Scenario: A profile without any name publishes nothing
    Given a profile with no first name and no last name at name version 0
    When the user updates only the bio to "Hello"
    Then the profile is at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-6
  Scenario: An administrator's name change is published too
    When an administrator updates the last name of the user to "King"
    Then the update succeeds
    And the profile has the first name "Ada" and the last name "King" at name version 1
    And exactly one UserNameChanged event for the user with the full name "Ada King" and name version 1 is in the outbox
    And the outbox event is written in the same transaction as the profile update

  @unit @REQ-6
  Scenario: An administrator's update without a name change publishes nothing
    When an administrator updates the first name of the user to "Ada"
    Then the profile is at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-7
  Scenario: A concurrent change leads to a conflict and no message
    Given the profile changes while the user updates the name
    When the user updates the first name to "Augusta"
    Then the update is a conflict
    And the outbox holds no UserNameChanged event

  @unit @REQ-8
  Scenario: An invalid name is rejected without a message
    When the user updates the first name to an empty text
    Then the update is rejected with a validation error
    And the profile keeps the first name "Ada" at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-9
  Scenario: The first name of a user without a stored profile is published
    Given no profile is stored for the user
    When the user updates the first name to "Grace" and the last name to "Hopper"
    Then the profile is created with the first name "Grace" and the last name "Hopper" at name version 1
    And exactly one UserNameChanged event for the user with the full name "Grace Hopper" and name version 1 is in the outbox

  @unit @REQ-10
  Scenario: The registration name from AccountConfirmed does not bump the version
    Given a profile without a name at name version 0
    When identity handles an AccountConfirmed event with the full name "Grace Hopper"
    Then the profile has the first name "Grace" and the last name "Hopper" at name version 0
    And the outbox holds no UserNameChanged event

  @unit @REQ-11
  Scenario: Logs name the user by UserId only
    When the user updates the first name to "Augusta"
    Then every log message names the user by UserId
    And no log message contains a name or an email
