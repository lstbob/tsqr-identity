@e2e
Feature: User avatar
  Anyone can read the avatar of a user. A user without an avatar has no image.

  @api @REQ-6
  Scenario: The avatar of an unknown user is not found
    Given I am not signed in
    When I send a GET request to "/api/profile/avatar/00000000-0000-0000-0000-000000000099"
    Then the response status is 404
