@e2e
Feature: Avatar ids and file content
  The avatar endpoints accept only Guid user ids and real image files, keep one file per user and ask browsers not to sniff the content.

  @api @REQ-1
  Scenario: A wildcard in place of the user id is not found
    Given I am not signed in
    When I send a GET request to "/api/profile/avatar/*"
    Then the response status is 404

  @api @REQ-1
  Scenario: A user id that is not a Guid is not found
    Given I am not signed in
    When I send a GET request to "/api/profile/avatar/not-a-guid"
    Then the response status is 404

  @api @REQ-2
  Scenario: A text file renamed to png is rejected
    Given I am signed in as the admin
    When I upload the avatar "avatar.png" with text content "this is not an image"
    Then the response status is 400

  @api @REQ-3
  Scenario: A png image named with a gif extension is rejected
    Given I am signed in as the admin
    When I upload the avatar "avatar.gif" with a valid "png" image
    Then the response status is 400

  @api @REQ-6
  Scenario Outline: A valid image of each accepted type is stored
    Given I am signed in as the admin
    When I upload the avatar "avatar.<extension>" with a valid "<type>" image
    Then the response status is 200

    Examples:
      | extension | type |
      | jpg       | jpeg |
      | png       | png  |
      | gif       | gif  |
      | webp      | webp |

  @api @REQ-4
  Scenario: A new avatar of another type replaces the old one
    Given I am signed in as the admin
    When I upload the avatar "avatar.png" with a valid "png" image
    And I upload the avatar "avatar.gif" with a valid "gif" image
    And I send a GET request to "/api/profile/avatar/11111111-1111-1111-1111-111111111111"
    Then the response status is 200
    And the response header "Content-Type" is "image/gif"

  @api @REQ-5
  Scenario: A served avatar tells browsers not to sniff the content
    Given I am signed in as the admin
    When I upload the avatar "avatar.png" with a valid "png" image
    And I send a GET request to "/api/profile/avatar/11111111-1111-1111-1111-111111111111"
    Then the response status is 200
    And the response header "X-Content-Type-Options" is "nosniff"

  @unit @REQ-2
  Scenario: Content that is not an image has no detected type
    Given the bytes of a plain text file
    When the avatar image type is detected
    Then no image type is found

  @unit @REQ-3
  Scenario: The detected type of a png file is png
    Given the bytes of a png image
    When the avatar image type is detected
    Then the image type is "png"
