@e2e
Feature: User administration
  The admin lists and reads users through the gateway.

  @api @REQ-7
  Scenario: The admin lists users
    Given I am signed in as the admin
    When I send a GET request to "/api/users"
    Then the response status is 200
    And the response JSON has "0.id"

  @api @REQ-8
  Scenario: The admin reads a user that does not exist
    Given I am signed in as the admin
    When I send a GET request to "/api/users/00000000-0000-0000-0000-000000000099"
    Then the response status is 404

  @api @REQ-10
  Scenario Outline: A list request without sign-in is refused
    Given I am not signed in
    When I send a GET request to "<path>"
    Then the response status is 401

    Examples:
      | path       |
      | /api/users |
      | /api/roles |
