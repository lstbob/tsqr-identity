@e2e
Feature: Profile name change through the gateway
  A signed-in user changes their own name through the gateway and reads it back.

  @api @REQ-12
  Scenario: The admin changes the own name and reads the new name
    Given I am signed in as the admin
    When I send a PUT request to "/api/profile" with body:
      """
      {"firstName":"Renamed","lastName":"Administrator"}
      """
    Then the response status is 200
    When I send a GET request to "/api/profile"
    Then the response status is 200
    And the response JSON "firstName" is "Renamed"
    And the response JSON "lastName" is "Administrator"

  @api @REQ-12
  Scenario: Sending the same name again is accepted
    Given I am signed in as the admin
    When I send a PUT request to "/api/profile" with body:
      """
      {"firstName":"Renamed","lastName":"Administrator"}
      """
    Then the response status is 200
    When I send a PUT request to "/api/profile" with body:
      """
      {"firstName":"Renamed","lastName":"Administrator"}
      """
    Then the response status is 200
