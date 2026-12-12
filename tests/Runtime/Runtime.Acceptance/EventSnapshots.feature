@runtime @events @snapshots
Feature: Relay a consumer's snapshot request to the route its source declared
  A consumer fills its copy from a source's snapshot before its first event. It asks the runtime over the broker,
  and the runtime calls the snapshot route the source's manifest declares, as it relays capability calls.
  (Event delivery: Bootstrap, AC-2.)

  @EV-AC2
  Scenario: A snapshot request is answered with what the source's declared route serves
    Given "calendars" publishing calendar events with a snapshot is ready
    When a consumer asks for the snapshot of "calendars"
    Then the reply is the snapshot "calendars" serves
    And the snapshot relay for "calendars" is diagnosable

  @EV-AC2 @paged
  Scenario: A request for a later page of a snapshot is relayed with that page
    Given "calendars" publishing calendar events with a snapshot is ready
    When a consumer asks for page 2 of the snapshot of "calendars"
    Then the reply is the snapshot "calendars" serves
    And "calendars" was asked for page 2 of its snapshot

  @EV-AC2
  Scenario: A snapshot request waits while the source is not installed
    Given the runtime is running with no widgets
    When a consumer asks for the snapshot of "calendars"
    Then the reply says to wait

  @EV-AC2
  Scenario: A snapshot request waits while the source cannot serve its snapshot
    Given "calendars" publishing calendar events with a snapshot is ready
    And "calendars" cannot serve its snapshot
    When a consumer asks for the snapshot of "calendars"
    Then the reply says to wait
