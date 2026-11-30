@e2e
Feature: Role administration
  The admin lists roles and their permissions through the gateway.

  @api @REQ-9
  Scenario: The admin lists roles with permissions
    Given I am signed in as the admin
    When I send a GET request to "/api/roles"
    Then the response status is 200
    And the response JSON has "0.id"
    And the response JSON has "0.name"
    And the response JSON has "0.permissions"
