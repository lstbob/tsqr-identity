@e2e
Feature: User profile
  A signed-in user reads and updates their own profile through the gateway.

  @api @REQ-2
  Scenario: The admin reads the own profile
    Given I am signed in as the admin
    When I send a GET request to "/api/profile"
    Then the response status is 200
    And the response JSON "id" is "11111111-1111-1111-1111-111111111111"
    And the response JSON "roles.0" is "Admin"

  @api @REQ-3
  Scenario: The admin updates the own profile and reads the new values
    Given I am signed in as the admin
    When I send a PUT request to "/api/profile" with body:
      """
      {"firstName":"Platform","lastName":"Administrator","bio":"Profile written by the e2e suite"}
      """
    Then the response status is 200
    When I send a GET request to "/api/profile"
    Then the response status is 200
    And the response JSON "firstName" is "Platform"
    And the response JSON "lastName" is "Administrator"
    And the response JSON "bio" is "Profile written by the e2e suite"

  @api @REQ-4
  Scenario: A first name that is too long is rejected
    Given I am signed in as the admin
    When I send a PUT request to "/api/profile" with body:
      """
      {"firstName":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}
      """
    Then the response status is 400

  @api @REQ-5
  Scenario: A profile read without sign-in is refused
    Given I am not signed in
    When I send a GET request to "/api/profile"
    Then the response status is 401
