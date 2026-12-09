@runtime @events
Feature: Provision the event broker for widgets that declare events
  The runtime learns each widget's events from its release at install and forgets them at uninstall.
  Widgets without events are installed exactly as before. (Event delivery: Install and uninstall.)

  @EV-AC5 @EV-AC7 @EV-AC14
  Scenario: A widget declaring events is provisioned before it first starts
    Given an approved release "calendars" that publishes calendar events
    When the runtime discovers the release
    Then the broker holds a user and a stream for "calendars" before its container starts
    And the "calendars" container joins the broker network with its own broker credentials
    And "calendars" becomes ready
    And the runtime reports the broker as "provisioned"

  @EV-AC7
  Scenario: A widget without events is installed exactly as before
    Given an approved release "calculator" that declares no events
    When the runtime discovers the release
    Then "calculator" becomes ready
    And the broker was never started
    And the "calculator" container is started without broker access
    And the runtime reports the broker as "none"

  @EV-AC6
  Scenario: Uninstalling a consumer removes only its user and consumers
    Given "calendars" publishing calendar events and "organisation" consuming them are installed
    When the "organisation" approved release is removed
    Then the broker no longer holds a user or a consumer for "organisation"
    And the broker still holds the user and stream for "calendars"

  @EV-AC5
  Scenario: A restarted runtime applies the broker plan again with the same credentials
    Given "calendars" publishing calendar events is installed
    When the runtime restarts
    Then the broker plan is applied again with "calendars" and its original credentials

  @EV-AC4 @EV-AC14
  Scenario: An unavailable broker does not stop a widget installing, and provisioning is retried
    Given the broker cannot be reached
    And an approved release "calendars" that publishes calendar events
    When the runtime discovers the release
    Then "calendars" becomes ready
    And the broker problem is diagnosable
    And the runtime reports the broker as "pending"
    When the broker can be reached again and a safety rescan completes
    Then the broker holds a user and a stream for "calendars"
    And the runtime reports the broker as "provisioned"
