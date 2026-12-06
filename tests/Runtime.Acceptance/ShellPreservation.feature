@runtime @shell
Feature: Preserve shell inspection and narrow presentation commands
  Developers can inspect independent widgets while presentation actions reach only the intended view model.

  @AC10 @AC11 @RH16 @shell-suite
  Scenario: A declared shell action invokes the open presentation's view model
    Given two ready presentations with independent view model state
    And the first presentation declares the action "Clear calculator"
    When the shell invokes "Clear calculator" for the first open presentation
    Then only that presentation's matching view model action is invoked once
    And the shell accepts its correlated acknowledgement from the exact frame and origin
    And the other presentation's state is unchanged
    And the action is not interpreted as a backend capability call

  @AC10 @AC11 @RH16 @shell-suite
  Scenario Outline: A view action requires an open ready matching presentation
    Given a presentation action whose matching view is <condition>
    When the shell shows available commands
    Then that presentation action is disabled
    And attempting the action does not dispatch or queue it
    Examples:
      | condition   |
      | not open    |
      | unavailable |
      | removed     |

  @AC15 @RH16 @shell-suite
  Scenario Outline: A forged message cannot authorize a presentation action or result
    Given an open ready presentation with one pending shell action
    When a bridge message has <defect>
    Then the message is rejected without invoking another action or accepting an acknowledgement
    And no runtime credential is disclosed
    Examples:
      | defect                              |
      | a foreign sender window             |
      | a foreign origin                    |
      | an undeclared presentation action   |
      | an unrelated request identity       |
      | an unrelated command identity       |
      | an unsupported message version      |
      | a page-initiated request             |

  @AC10 @AC11 @RH16 @shell-suite
  Scenario: A missing presentation acknowledgement has unknown outcome
    Given a shell action has reached its exact open presentation
    When no matching acknowledgement arrives within 3 seconds
    Then the shell reports outcome unknown
    And it does not automatically retry the action
    And a delayed acknowledgement cannot complete a different pending action

  @AC12 @RH17
  Scenario: Developer tools explain installation and interaction history
    Given a widget has been detected, validated, imported, started and made ready
    When developer tools are opened
    Then they show widget identity, title, version, origin and lifecycle state
    And they show owned container and image identities, release path, manifest and contributions
    And timestamped interactions explain detection, hashing, import, start and readiness
    When an action fails and the widget is removed
    Then timestamped interactions explain the action outcome, removal, cleanup and errors

  @AC13 @RH17 @shell-suite
  Scenario: Developer tools preserve docking and browser session preference
    Given developer tools are open in the sidebar
    When the user pops them out
    Then one live separate tools window replaces the sidebar
    When the user docks the tools
    Then the separate window closes and the sidebar returns
    When the user closes and reopens the tools
    Then they reopen docked
    When the user refreshes the shell with tools open
    Then tools return docked without opening another window

  @AC14 @RH17 @shell-suite
  Scenario: Inspection markers remain accessible and permit normal widget use
    Given developer tools are open docked or detached
    When the user focuses or hovers an inspection marker for an entry, command or frame
    Then widget and contribution identity, kind, origin, version and state are shown
    And the overlay permits normal clicks through its surrounding area
    And closing developer tools removes the inspection markers

  @RH18
  Scenario: Container connection must be explicitly configured
    Given no container connection is configured
    When the runtime starts
    Then startup reports a configuration problem
    And no implicit spike connection is used
