@e2e
Feature: Email change notice through the gateway
  A signed-in user confirms an email change through the gateway, and the old address is told about it.
  The mail catcher of the e2e stack shows the messages. The admin email is restored after the scenario.

  @api @REQ-6
  Scenario: The old address gets a message when the email changes
    Given I am signed in as the admin
    And my email was changed and confirmed to a first unique address
    And I asked to change my email to a second unique address
    When I confirm the email change with the token from the confirmation mail
    Then the response status is 200
    And the first unique address receives a message that the sign-in email changed
    And that message contains no confirmation token
