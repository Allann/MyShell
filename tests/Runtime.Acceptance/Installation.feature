@runtime @installation
Feature: Install independent widgets from approved releases
  People can start, use and stop widgets independently without breaking the shell.
  Approval is established by publication in the administrator's install folder.

  @AC1 @RH01
  Scenario: The shell starts without widgets
    Given an empty approved install folder and no previous installations
    When the runtime starts
    Then the installed widget list is empty
    And the shell home and developer tools remain usable

  @AC2 @AC3 @AC4 @RH01
  Scenario: Complete publication activates a widget only after readiness
    Given a release named "calculator" declaring internal port 8080
    And its image has been copied into an arbitrary approved folder
    When the release declaration is published last
    Then detection is visible before the widget is ready
    And its image is verified before and after caching
    And no contributions are usable before a successful readiness response and matching manifest
    And the widget becomes ready within 60 seconds when the container service is available
    And its declared contributions become usable on its own origin

  @AC3 @AC8 @RH01
  Scenario Outline: Invalid publication cannot activate
    Given an approved release with <defect>
    When the runtime discovers the release
    Then no contribution from that release is usable
    And the release problem is diagnosable
    And no container remains running for that failed attempt
    Examples:
      | defect                              |
      | a missing image                     |
      | an incorrect image hash             |
      | an image changed during caching     |
      | an unsupported contract version     |
      | an invalid internal port            |
      | an invalid widget identity          |
      | a link in place of a release file   |
      | a served manifest unlike its release |

  @AC3 @RH01
  Scenario: An incomplete publication is ignored until its declaration arrives
    Given an image in an approved folder without a release declaration
    When two safety rescans have completed
    Then no installation or usable contribution is created for that folder

  @AC8 @RH01
  Scenario: Failed installation requires removal and republication
    Given an approved release has failed validation or activation
    When the release remains in place through two safety rescans and a runtime restart
    Then its failure remains visible
    And it is not automatically activated again
    When its folder is removed and a corrected complete release is published
    Then the new installation can become ready

  @AC3 @RH02 @regression
  Scenario: Folder names do not create phantom widget identities
    Given a complete release for "sample" in approved folder "arbitrary-release-folder"
    When the runtime discovers the release
    Then exactly one widget entry represents that release
    And that entry has identity "sample"
    And no widget has identity "arbitrary-release-folder"

  @RH02
  Scenario: A duplicate identity cannot replace or damage an installed widget
    Given a ready installation for "sample" from approved folder "first"
    When a second complete release for "sample" is published in approved folder "second"
    Then the second release is rejected with a diagnosable duplicate identity problem
    And exactly one installed widget has identity "sample"
    And its installation identity, origin, container and contributions are unchanged
    When approved folder "second" is deleted
    Then the first installation remains ready

  @RH02
  Scenario: Simultaneous duplicate publications create at most one installation
    Given two complete releases with identity "sample" in different approved folders
    When the runtime discovers both releases together
    Then exactly one release may own the installed identity "sample"
    And the other release is rejected as a duplicate without modifying the accepted release

  @AC5 @RH03
  Scenario: Removing the entire release uninstalls without leaving a shell placeholder
    Given a ready widget with an open view
    When its entire approved release folder is deleted
    Then its contributions are removed within 7 seconds while live notifications are connected
    And its open view returns to home
    And cleanup of its owned container, image tag and cached release is observable
    And no removal placeholder remains after cleanup
    And no unrelated resource is changed

  @AC5 @RH03
  Scenario Outline: Partial release deletion does not uninstall a running widget
    Given a ready widget with an approved release folder
    When <file> is removed but the folder remains
    Then an invalid release problem is visible
    And the installed container is retained
    And its healthy contributions remain usable
    Examples:
      | file                    |
      | the image               |
      | the release declaration |

  @AC7 @RH04
  Scenario: Readiness loss and recovery preserve the installation
    Given two ready widgets and an open view of the first widget
    When the first widget stops responding
    Then its entries remain visible and disabled
    And its open view shows unavailable
    And the other widget and shell remain usable
    When the same container responds successfully again
    Then the first widget becomes usable without reinstalling
    And its installation identity and origin are unchanged
