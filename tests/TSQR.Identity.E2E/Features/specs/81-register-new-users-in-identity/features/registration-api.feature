@e2e
Feature: Registration through the gateway
  Identity takes the registration (ADR 0002, stage 2).
  Until the gateway has an anonymous route for the registration (tsqr-gateway#89), the caller signs in first,
  so the request passes the gateway. The identity endpoint itself is anonymous and ignores the token.
  The mail catcher of the e2e stack shows the messages. The admin email is restored after the scenario.
  The register rate limit is 5 requests per hour for each client, so this feature sends 4 registrations in total.
  In tests, a password is a value that contains "dummy".

  @api @REQ-3 @REQ-8
  Scenario: A new address is accepted, and a password in the request is not refused
    Given I am signed in as the admin
    When I register a fresh unique address with the full name "Ada Lovelace" and the password "dummy-secret-1"
    Then the response status is 202
    And the response body is empty

  @api @REQ-3 @REQ-5
  Scenario: A known address gets the same answer as a new one and an account-exists message
    Given I am signed in as the admin
    And my email was changed and confirmed to a first unique address
    And I registered a fresh unique address with the full name "Grace Hopper"
    When I register the first unique address with the full name "Grace Hopper"
    Then the response status is 202
    And the answer has the same status and body as the answer for the fresh address
    And the first unique address receives a message that the account already exists
    And that message contains no token

  @api @REQ-7
  Scenario: An invalid email is refused
    Given I am signed in as the admin
    When I register the email "not-an-email" with the full name "Ada Lovelace"
    Then the response status is 400
