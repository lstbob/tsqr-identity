@e2e
Feature: The identity image runs without root
  The runtime stage of the Dockerfile sets a non-root user.
  The image does not depend on the compose stack for this.

  @unit @REQ-1
  Scenario: The runtime stage switches to the app user before the entrypoint
    Given the Dockerfile of the identity service
    When I read the runtime stage
    Then the last USER instruction is "USER $APP_UID"
    And the USER instruction comes before the ENTRYPOINT instruction

  @unit @REQ-1
  Scenario: The build stage does not change the user
    Given the Dockerfile of the identity service
    When I read the build stage
    Then the build stage has no USER instruction

  @unit @REQ-4
  Scenario: The avatars folder belongs to the app user
    Given the Dockerfile of the identity service
    When I read the runtime stage
    Then a RUN instruction creates "/app/avatars" and runs "chown $APP_UID" on it
    And that RUN instruction comes before the USER instruction

  @unit @REQ-2
  Scenario: Packages are installed before the user switch
    Given the Dockerfile of the identity service
    When I read the runtime stage
    Then the apt-get instruction comes before the USER instruction

  @api @REQ-2
  Scenario: The service answers on its health endpoint when it runs without root
    When I send a GET request to "/api/health"
    Then the response status is 200

  @api @REQ-3
  Scenario: The avatar of an unknown user is not found when the service runs without root
    Given I am not signed in
    When I send a GET request to "/api/profile/avatar/00000000-0000-0000-0000-000000000099"
    Then the response status is 404
