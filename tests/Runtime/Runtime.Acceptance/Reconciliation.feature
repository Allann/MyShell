@runtime @reconciliation
Feature: Reconcile durable installations with owned containers
  Restart preserves installations while respecting administrator approval and resource ownership.

  @RH05
  Scenario: Restart reuses a known healthy owned container
    Given a ready approved installation with durable installation identity and origin
    When the runtime stops and starts with the same installation store and cache
    Then it retains the same runtime ownership identity
    And it reuses and probes the known owned container without starting a duplicate
    And the same installation identity and origin become ready
    And no widget user data is restored or managed by the installation store

  @RH05
  Scenario: Restart exposes an unresponsive existing container as unavailable
    Given an approved installed widget whose owned container is running but unresponsive
    When the runtime restarts
    Then that installation is visible as unavailable
    And the existing container is neither replaced nor restarted
    When the existing container responds successfully again
    Then that installation becomes ready without reinstalling

  @RH05
  Scenario: Restart preserves a deliberately stopped existing container
    Given an approved installed widget whose owned container has been stopped externally
    When the runtime restarts and two safety rescans complete
    Then that installation is visible as unavailable
    And the existing container remains stopped
    And no replacement container is created
    When the same container is started externally and becomes healthy
    Then the installation becomes ready without reinstalling

  @RH06
  Scenario: A missing container is recreated only from a validated approved cache
    Given an approved installed widget whose owned container is missing
    And its durable cached release is intact and matches the installation
    When the runtime restarts
    Then it verifies the cached release before recreating the container
    And it uses the release's declared internal port and a newly assigned free host port
    And it preserves the installation identity and allocated origin
    And the installation becomes ready only after readiness and manifest checks

  @RH06
  Scenario Outline: A missing container cannot be recreated from an unsafe cache
    Given an approved installed widget whose owned container is missing
    And its durable cached release is <condition>
    When the runtime restarts
    Then the installation is visible as failed with a cache problem
    And no replacement container is started
    And subsequent safety rescans do not retry activation
    Examples:
      | condition                             |
      | missing                               |
      | changed since its image was validated |
      | inconsistent with the installation    |

  @RH07
  Scenario Outline: Offline removal revokes installation approval
    Given an approved installed widget whose owned container is <condition>
    And the runtime is stopped
    When its entire approved release folder is deleted
    And the runtime starts again
    Then the installation is uninstalled rather than recreated from cache
    And its owned container, image tag and cached release are cleaned up if present
    And its contributions are absent
    Examples:
      | condition |
      | running   |
      | stopped   |
      | missing   |

  @RH05 @RH07
  Scenario: A missing release file after restart is not entire-folder removal
    Given an approved installed widget with a healthy owned container
    And the runtime is stopped
    When its release declaration is deleted but the approved folder remains
    And the runtime starts again
    Then the installation is retained and its container is probed
    And the partial release problem is diagnosable
    And its healthy contributions are usable

  @RH08
  Scenario: Startup removes only orphan containers owned by this runtime
    Given a container labelled with this runtime's ownership identity but no installation record
    And a container labelled with another runtime's ownership identity
    And an unlabelled container with a similar name
    When the runtime starts
    Then only the orphan labelled with this runtime's ownership identity is removed
    And the other runtime's container and the unlabelled container are untouched

  @RH08
  Scenario: A stored container reference does not grant ownership of an unrelated container
    Given an installation record referring to a container without this runtime's ownership label
    When the runtime reconciles its installations
    Then it neither adopts, stops nor removes that unrelated container
    And the ownership mismatch is visible as an installation failure
    And the widget has no usable contributions

  @RH05 @RH08
  Scenario: Restart reconciles an interrupted activation without duplicating resources
    Given an approved release with durable installation intent and validated cache
    And the runtime stopped after creating its owned container but before recording readiness
    When the runtime starts again
    Then it reconciles that attempt's owned container with the durable installation
    And it reuses and probes that container before exposing ready contributions
    And it never creates a second running container for that installation
    And unrelated resources remain untouched

  @RH09
  Scenario: Many widgets use independent origins and release-declared ports
    Given 24 approved releases with distinct widget identities
    And the releases declare internal ports 8080, 9090 and 3000 in equal groups
    When all releases are installed
    Then all 24 installations can become ready independently
    And each installation has a distinct opaque installation identity and allocated origin
    And each container has a distinct assigned host port
    And each widget responds through its own origin using its declared internal port
    And stopping one widget leaves every other widget usable

  @RH09
  Scenario: A widget's removal cannot release another installation's allocation
    Given two ready widgets with distinct origins and assigned host ports
    When the first widget is uninstalled
    Then the second widget keeps its installation identity, origin and assigned host port
    And its contributions remain usable
