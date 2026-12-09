@runtime
Feature: Observe changes and failures without sharing widget authority
  Notifications and bounded background work keep independent widgets usable.
  A lost reply must never turn into an automatic duplicate action.

  @AC4 @RH10
  Scenario: A missed folder notification is recovered by the safety rescan
    Given the runtime is observing an empty approved install folder
    When a complete release is published without a folder notification being delivered
    Then the next 5 second safety rescan detects that release
    And installation proceeds without manual intervention

  @AC6 @RH11 @shell-suite
  Scenario: A disconnected shell observes removal through its fallback
    Given a ready widget with an open view
    And the shell's live notification connection is disconnected
    When the widget's entire approved release folder is deleted
    Then the shell checks for changes every 5 seconds while disconnected
    And its contributions disappear and its open view returns home within 12 seconds
    When live notifications reconnect
    Then the shell observes the current registry without duplicate contributions

  @RH11
  Scenario: A slow notification subscriber does not block healthy subscribers
    Given one connected observer that is not reading notifications
    And another observer that is reading normally
    When 100 widget availability changes occur
    Then lifecycle work and delivery to the healthy observer continue
    And pending notification work remains within the configured capacity
    And the slow observer can obtain the current registry after reconnecting

  @RH11
  Scenario: An unchanged registry does not publish repeated change notifications
    Given a ready widget and a live observer of registry changes
    When two safety rescans complete with no registry change
    Then no additional registry change notification is published

  @AC21 @RH11
  Scenario: Disconnecting an observer releases its notification subscription
    Given a live registry observer
    When that observer disconnects and pending delivery is cancelled
    Then its subscription and pending delivery work are released
    And a newly connected observer receives the current registry
    And other observers continue receiving changes

  @AC21 @RH12
  Scenario: Slow activation cannot block discovery or removal of another widget
    Given one installation is waiting for readiness until its deadline
    And another widget is ready with a connected live observer
    When the ready widget's entire approved release folder is deleted
    And a third complete release is published
    Then the removed widget's contributions disappear within 7 seconds
    And the third release is detected without waiting for the slow installation's deadline

  @AC21 @RH12
  Scenario: Simultaneous activation work respects its configured bound
    Given 24 complete approved releases and an installation concurrency limit of 4
    And container activation replies are held pending
    When the runtime discovers all releases
    Then at most 4 container activations are in flight together
    When the held replies are released
    Then every valid release eventually reaches readiness checks

  @RH12
  Scenario: Health work has a fixed concurrency bound as widget count grows
    Given 24 installed widgets with health responses held pending
    And the health concurrency limit is 4
    When a health cycle begins
    Then at most 4 health probes are in flight together
    When the held responses are released
    Then every widget is eventually checked
    And healthy widgets remain independently usable

  @AC11 @AC16 @RH13
  Scenario: An unavailable capability rejects before dispatch
    Given an unavailable installed widget declaring a domain capability
    When an authorized caller invokes that capability
    Then the caller receives an unavailable problem
    And no request is dispatched to the widget
    When the widget becomes ready again
    Then the rejected invocation is never queued or retried

  @AC16 @RH13
  Scenario: Cancellation before dispatch has no delayed action
    Given a ready widget with an observable domain capability
    And the invocation is held before dispatch
    When the caller cancels the invocation
    And the held invocation is released
    Then cancellation reaches pending work
    And no request is dispatched, including after two safety rescans

  @AC11 @AC16 @RH13
  Scenario Outline: Losing an outcome after dispatch never repeats the action
    Given a ready widget with an observable domain capability
    And one invocation has reached the widget but its reply is held
    When <interruption> occurs
    Then the recorded invocation outcome is unknown rather than unavailable or successful
    And the runtime does not dispatch that invocation again
    And the action count remains one after its delayed completion and two safety rescans
    Examples:
      | interruption                    |
      | the caller cancels              |
      | the invocation deadline expires |

  @AC8 @AC16 @RH14
  Scenario Outline: Installation failure cleans up only its owned partial resources
    Given another widget is ready and an unrelated container exists
    When a new installation fails <stage>
    Then the failed installation has no usable contributions
    And its owned partial container, image tag and unvalidated temporary copy are cleaned up
    And the failure is diagnosable
    And the other widget and unrelated container are unchanged
    Examples:
      | stage                              |
      | during image import                |
      | after container creation           |
      | at the readiness deadline          |
      | during served manifest validation  |

  @AC5 @AC16 @RH14
  Scenario: Removing a release during activation cannot leave a late running container
    Given an approved release whose container start is held in progress
    When its entire approved release folder is deleted
    And the held container start completes
    Then installation cancellation is propagated
    And that attempt's owned resources are cleaned up
    And no ready contribution or owned running container appears afterward

  @AC12 @AC16 @RH14
  Scenario: Cleanup failure remains visible and is reconciled on restart
    Given a widget has been removed from its approved folder
    And removal of its owned container fails once
    When cleanup reports its failure
    Then its contributions remain absent
    And developer tools show the failed cleanup and resource identity
    When the runtime restarts after the removal fault is cleared
    Then remaining resources owned by that removed installation are cleaned up
    And unrelated resources remain untouched

  @AC15 @RH15
  Scenario Outline: Runtime authority is required for protected operations
    Given a ready widget and a protected runtime operation
    When the operation is requested with <credential>
    Then access is denied before any widget or container action
    Examples:
      | credential                            |
      | no session credential                 |
      | an incorrect session credential       |
      | a valid credential on a foreign host  |
      | a valid credential from a widget origin for a mutation |

  @AC15 @RH15
  Scenario: A widget origin cannot acquire shell authority
    Given a ready widget embedded on its allocated separate origin
    When that page attempts to read shell credentials or perform lifecycle operations
    Then the browser and runtime refuse the attempt
    And the shell and other widgets remain isolated
    And no container socket or arbitrary host command facility is exposed

  @AC15 @RH15
  Scenario: Ordinary trusted development TLS is preserved
    Given the existing trusted development certificate covers the shell and widget origins
    When the shell opens a ready widget in an ordinary browser
    Then both origins load without bypassing certificate validation
    And certificate trust is unchanged
