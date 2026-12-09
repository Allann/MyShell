@calendar
Feature: Standalone calendars and holiday calculations
  People manage calendars and holiday knowledge in an independent widget.
  The same date rules serve previews, calendars and other widget consumers.
  Examples are configured test data, not authoritative legal holiday advice.

  @AC-3 @AC-4 @AC-10 @AC-11
  Scenario Outline: Management lists support bounded queries
    Given more saved "<records>" than fit on one page
    When I filter by a matching name and active state
    And I request consecutive pages in name order
    Then each matching record appears once across the pages
    And nonmatching records are absent
    And reading a listed record returns its complete editable details
    Examples:
      | records             |
      | jurisdictions       |
      | holiday definitions |
      | calendars           |
      | calendar holidays   |

  @AC-4
  Scenario: Manage a jurisdiction observation rule
    Given a saved definition and jurisdiction
    When I create an observation rule with a local name, reference notes and effective dates
    Then its saved details can be read and edited
    When I change its substitution, local name, reference notes and effective dates
    Then later previews use the updated rule
    When I delete the rule using its current version
    Then that explicit rule is absent
    And inherited observation applies where available

  @AC-9
  Scenario: Filter generated holiday knowledge
    Given an active jurisdiction hierarchy with national and local definitions
    And an inactive definition and an explicitly unobserved definition
    When I generate for the local jurisdiction and Gregorian year 2027
    Then inherited and local definitions appear once each
    And inactive and unobserved definitions are absent
    When I generate for 2027 selecting one definition
    Then only that selected applicable definition's occurrences are returned
    And another jurisdiction's unrelated definitions are absent

  @AC-12 @AC-13
  Scenario: Date-range presentation agrees with month and year views
    Given a calendar with public and calendar-specific holidays and working patterns
    When I view December 2027 as a date range, month and part of the year
    Then all three views agree on dates, holidays and working patterns
    And opening a calendar detail exposes its saved working days, hours and time zone

  @AC-13
  Scenario: Editors show recoverable loading and failure states
    Given a Calendar management presentation
    When its list is loading
    Then a loading state is visible
    When the successful result is empty
    Then an empty state and a creation action are visible
    When loading fails and I retry successfully
    Then the error is shown before the recovered list
    When saving an invalid or stale edit fails
    Then the editor retains my input and explains validation or conflict

  @AC-15
  Scenario: Presentation commands accept only the shell parent
    Given a ready Calendar presentation with its bundled widget SDK
    When the real shell parent sends a valid command from its exact allowed origin
    Then it receives the correlated acknowledgement
    When a different window or origin sends the same command
    Then the command is ignored and no calendar state changes

  @AC-17
  Scenario: Expected errors and cancellation do not partially save records
    Given a caller using Calendar's public capability boundary
    When a referenced record is missing or validation fails
    Then a typed expected failure is returned with useful problem details
    When a catalog change is cancelled before committing
    Then cancellation completes without a partial saved change

  @AC-1 @AC-16 @AC-18 @AC-20
  Scenario: Release views are inspectable and removing the active view returns home
    Given a validated Calendar release built from the documented scenario
    When I install it alongside calculator in the real shell
    Then calendars, jurisdictions, holiday-definitions and calendar-holidays views are declared
    And developer tools show Calendar's views and commands
    When I open a Calendar view and remove Calendar
    Then the shell returns home
    And the calculator remains usable

  @AC-3
  Scenario: Manage a jurisdiction hierarchy
    Given a national jurisdiction "TEST" in time zone "Australia/Brisbane"
    When I create state jurisdiction "STATE" beneath "TEST"
    And I create local jurisdiction "LOCAL" beneath "STATE"
    Then the hierarchy lists "TEST", "STATE", "LOCAL" in parent order
    When I rename "LOCAL" to "Local area" and set its time zone to "Australia/Sydney"
    Then reading "LOCAL" returns "Local area" and "Australia/Sydney"
    When I delete the unused jurisdiction "LOCAL"
    Then "LOCAL" is absent and "STATE" still exists

  @AC-3 @validation
  Scenario Outline: Reject an invalid jurisdiction change without changing saved data
    Given the jurisdiction hierarchy "TEST > STATE > LOCAL"
    When I attempt the jurisdiction change "<change>"
    Then the change is rejected with reason "<reason>"
    And the saved hierarchy is unchanged
    Examples:
      | change                        | reason                 |
      | parent TEST beneath LOCAL     | hierarchy cycle        |
      | parent STATE beneath STATE    | hierarchy cycle        |
      | parent LOCAL beneath MISSING  | parent not found       |
      | duplicate STATE under TEST    | duplicate sibling code |
      | set LOCAL time zone to Invalid| unknown time zone      |
      | clear LOCAL name              | name required          |

  @AC-4
  Scenario: Manage holiday definitions through their complete lifecycle
    Given jurisdiction "TEST" exists
    When I create active definition "Fixture day" for December 25
    Then reading and searching definitions returns its name, fixed-date rule and active state
    When I rename it to "Fixture closure" and change its date to December 26
    Then its 2027 preview calculates "2027-12-26"
    When I deactivate the definition
    Then new holiday generation excludes it
    When I delete the unused definition
    Then it no longer appears in definition searches

  @AC-5
  Scenario Outline: Calculate fixed, relative-weekday and Gregorian Easter rules
    Given the holiday rule "<rule>"
    When I preview the rule for year <year>
    Then its calculated date is "<date>"
    Examples:
      | rule                       | year | date       |
      | December 25                | 2026 | 2026-12-25 |
      | February 29                | 2028 | 2028-02-29 |
      | first Monday of October    | 2026 | 2026-10-05 |
      | second Sunday of May       | 2027 | 2027-05-09 |
      | last Monday of May         | 2026 | 2026-05-25 |
      | fifth Monday of March      | 2027 | 2027-03-29 |
      | Gregorian Easter minus 2   | 2026 | 2026-04-03 |
      | Gregorian Easter           | 2027 | 2027-03-28 |
      | Gregorian Easter plus 1    | 2028 | 2028-04-17 |

  @AC-5 @validation
  Scenario Outline: Explain uncalculable dates rather than inventing dates
    Given the holiday rule "<rule>"
    When I preview the rule for year <year>
    Then the preview reports "<reason>" for that year
    And it does not report a successful substitute date
    Examples:
      | rule                       | year | reason                    |
      | February 29                | 2027 | date does not exist       |
      | fifth Monday of February   | 2026 | occurrence does not exist |
      | April 31                   | 2026 | date does not exist       |

  @AC-6
  Scenario Outline: Calculate each lunar family with explicit parameters
    Given a lunar rule using "<family>" month <month> day <day>
    And its conversion profile and supported range are declared
    When I preview the rule for Gregorian year <year>
    Then its calculated dates in that Gregorian year are "<dates>"
    And the result identifies the exact conversion profile
    Examples:
      | family  | month | day | year | dates      |
      | Chinese | 1     | 1   | 2026 | 2026-02-17 |
      | Chinese | 1     | 1   | 2027 | 2027-02-06 |
      | Islamic | 1     | 1   | 2026 | 2026-06-16 |
      | Islamic | 1     | 1   | 2027 | 2027-06-05 |
      | Hebrew  | 1     | 1   | 2026 | 2026-09-12 |
      | Hebrew  | 1     | 1   | 2027 | 2027-10-02 |

  @AC-6
  Scenario: A Gregorian year can contain two Islamic lunar occurrences
    Given an Islamic month 1 day 1 rule with the zero-adjustment Hijri profile
    When I preview the rule for Gregorian year 2008
    Then its calculated dates in that Gregorian year are "2008-01-09, 2008-12-28"
    And neither is lost by selecting only the lunar year on January 1

  @AC-6
  Scenario: Chinese leap-month dates are distinct from ordinary month dates
    Given Chinese ordinary-month and leap-month rules for the same month and day
    When I preview a supported year containing that leap month
    Then each rule identifies its own distinct Gregorian occurrence
    When I preview a year without that leap month
    Then the leap-month rule reports no such lunar date rather than an ordinary-month occurrence

  @AC-12
  Scenario: Date ranges include observed holidays crossing year boundaries
    Given an observed January 1 holiday with Friday substitution
    When I view December 2021 through January 2022
    Then original date "2022-01-01" is visible observed on "2021-12-31"
    And it is included when I request only "2021-12-31"

  @AC-6 @validation
  Scenario Outline: Reject invalid lunar parameters explicitly
    Given a lunar rule with "<problem>"
    When I request its calculation
    Then the result reports a validation error
    And it does not silently return January 1
    Examples:
      | problem                              |
      | unknown lunar family                 |
      | missing lunar month                  |
      | missing lunar day                    |
      | nonexistent lunar date               |
      | year outside the conversion range    |

  @AC-7
  Scenario Outline: Evaluate supported custom formula forms
    Given a custom formula "<formula>"
    When I preview the rule for year <year>
    Then its calculated date is "<date>"
    Examples:
      | formula          | year | date       |
      | EASTER           | 2026 | 2026-04-05 |
      | EASTER - 2       | 2027 | 2027-03-26 |
      | EASTER + 1       | 2028 | 2028-04-17 |
      | FIRST_MONDAY(10) | 2026 | 2026-10-05 |
      | LAST_SUNDAY(5)   | 2026 | 2026-05-31 |
      | 12/25 + 1        | 2026 | 2026-12-26 |
      | 1/26 - 1         | 2027 | 2027-01-25 |

  @AC-7
  Scenario Outline: Evaluate conditional calculations
    Given a custom conditional rule whose first condition is "<condition>"
    And the matching formula is "1/1 + 1" and default formula is "1/1 + 2"
    When I preview the rule for year <year>
    Then its calculated date is "<date>"
    Examples:
      | condition       | year | date       |
      | LEAP            | 2028 | 2028-01-02 |
      | NOT LEAP        | 2027 | 2027-01-02 |
      | YEAR > 2026     | 2027 | 2027-01-02 |
      | YEAR < 2027     | 2026 | 2026-01-02 |
      | YEAR >= 2027    | 2027 | 2027-01-02 |
      | YEAR <= 2026    | 2027 | 2027-01-03 |
      | YEAR = 2027     | 2027 | 2027-01-02 |
      | YEAR == 2027    | 2026 | 2026-01-03 |
      | YEAR != 2027    | 2026 | 2026-01-02 |
      | YEAR % 4 == 0   | 2028 | 2028-01-02 |

  @AC-7
  Scenario: The first matching condition wins
    Given conditional branches in this order
      | condition    | formula |
      | YEAR >= 2026 | 1/1 + 1 |
      | YEAR >= 2027 | 1/1 + 2 |
    When I preview the rule for year 2027
    Then its calculated date is "2027-01-02"

  @AC-7
  Scenario Outline: Combine custom formulas
    Given a composite rule combining "1/1 + 1" and "1/1 + 3" using "<operation>"
    When I preview the rule for year 2026
    Then its calculated date is "<date>"
    Examples:
      | operation | date       |
      | FIRST     | 2026-01-02 |
      | LAST      | 2026-01-04 |
      | AVERAGE   | 2026-01-03 |

  @AC-7
  Scenario: Composite averages round down to a calendar date
    Given a composite rule combining "1/1 + 1" and "1/1 + 2" using "AVERAGE"
    When I preview the rule for year 2026
    Then its calculated date is "2026-01-02"
    And the calculation contains no local time or time-zone conversion

  @AC-7 @validation
  Scenario Outline: Invalid custom calculations are explicit failures
    Given the custom rule problem "<problem>"
    When I validate and preview the rule for year 2026
    Then an actionable calculation error is reported
    And saved definitions remain unchanged
    Examples:
      | problem                                |
      | empty formula                          |
      | unsupported formula                    |
      | malformed rule document                |
      | no matching condition and no default   |
      | modulo divisor zero                    |
      | composite with no subrules             |
      | unsupported composite operation        |
      | invalid month or weekday               |

  @AC-8
  Scenario Outline: Apply every supported observation substitution
    Given an observed holiday calculated on "<original>"
    When I apply substitution "<rule>"
    Then its observed date is "<observed>"
    And both its original and observed dates remain visible
    Examples:
      | original   | rule                 | observed   |
      | 2026-12-26 | no substitute        | 2026-12-26 |
      | 2026-12-26 | sacred date          | 2026-12-26 |
      | 2026-12-26 | move to Monday       | 2026-12-28 |
      | 2027-12-26 | move to Monday       | 2027-12-27 |
      | 2026-12-26 | move to Friday       | 2026-12-25 |
      | 2027-12-26 | move to Friday       | 2027-12-24 |
      | 2026-12-26 | nearest weekday      | 2026-12-25 |
      | 2027-12-26 | nearest weekday      | 2027-12-27 |
      | 2026-07-04 | custom substitution  | 2026-07-03 |
      | 2027-07-04 | custom substitution  | 2027-07-05 |
      | 2027-12-25 | custom substitution  | 2027-12-27 |
      | 2021-12-26 | custom substitution  | 2021-12-27 |
      | 2026-12-26 | custom substitution  | 2026-12-28 |
      | 2022-01-01 | custom substitution  | 2022-01-03 |
      | 2023-01-01 | custom substitution  | 2023-01-02 |
      | 2026-12-25 | move to Monday       | 2026-12-25 |

  @AC-8
  Scenario: Jurisdiction rules control observation independently
    Given a December 25 definition observed nationally with Monday substitution
    And jurisdiction "STATE" has an explicit rule not to observe that definition
    And sibling jurisdiction "OTHER" inherits the national rule
    When I generate holidays for each jurisdiction for 2027
    Then "STATE" has no occurrence of that definition
    And "OTHER" has original date "2027-12-25" observed on "2027-12-27"

  @AC-8
  Scenario: Effective local rules override inherited rules only during their period
    Given a national December 25 definition with Monday substitution
    And "LOCAL" inherits through "STATE" from the national jurisdiction
    And "LOCAL" has a sacred-date override named "Local fixture" effective from "2027-01-01" through "2027-12-31"
    When I preview "LOCAL" for 2026 through 2028
    Then the 2027 occurrence is named "Local fixture" and observed on "2027-12-25"
    And the 2028 occurrence uses the national name and Monday substitution
    And the 2026 occurrence uses the national name and Monday substitution

  @AC-10
  Scenario: Manage a standalone working calendar
    Given jurisdiction "STATE" exists
    When I create calendar "Workshop" in "Australia/Brisbane" for "STATE"
    And I set its working days to Monday, Tuesday, Wednesday, Thursday and Friday
    And I set working hours to 08:00 through 17:00
    Then reading and searching calendars returns "Workshop" and those settings
    And no organisation or site assignment is required
    When I rename it to "Weekend workshop" and set its working hours to 09:00 through 13:00
    And I set its working days to Saturday and Sunday
    And I set its time zone to "Australia/Sydney"
    Then reading it returns the updated settings without changing any other calendar

  @AC-10 @validation
  Scenario Outline: Invalid calendar edits preserve the last valid settings
    Given a saved standalone calendar
    When I attempt to save "<problem>"
    Then the edit is rejected with a clear validation reason
    And the saved calendar is unchanged
    Examples:
      | problem                           |
      | empty name                        |
      | unknown jurisdiction              |
      | unknown time zone                 |
      | no working days                   |
      | working end before working start  |
      | equal working start and end       |
      | working start outside 00 to 23     |
      | working end outside 01 to 24       |

  @AC-11
  Scenario: Manage calendar-specific holidays without organisations
    Given standalone calendars "Workshop" and "Other"
    When I create an active recurring calendar holiday "Shutdown" on "2026-12-24" for "Workshop"
    And I set its type to calendar closure and its notes to "Fixture closure"
    Then reading it returns its calendar, date, recurrence, type, notes and active state
    When I rename it to "Short shutdown" and move its date to "2026-12-23"
    Then "Workshop" displays "Short shutdown" on "2026-12-23"
    And "Other" does not display that holiday
    When I deactivate it
    Then active-only queries exclude it
    When I delete it
    Then reading it reports not found

  @AC-11
  Scenario: Inclusive date filters expand annual holidays for the selected year
    Given "Workshop" has these active calendar holidays
      | name        | date       | recurring | type             |
      | Annual      | 2026-12-24 | yes       | calendar closure |
      | One off     | 2026-12-25 | no        | optional holiday |
      | Boundary    | 2027-12-26 | no        | bank holiday     |
    When I request "Workshop" holidays from "2027-12-24" through "2027-12-26"
    Then results contain "Annual" on "2027-12-24" and "Boundary" on "2027-12-26"
    And results do not contain "One off"
    When I filter the results to bank holidays
    Then only "Boundary" remains
    When I search for "Annual" and sort dates descending
    Then only the matching annual occurrence remains

  @AC-11
  Scenario: A leap-day annual holiday occurs only in leap years
    Given an active recurring calendar holiday on "2024-02-29"
    When I request its calendar holidays for 2027
    Then that annual holiday has no occurrence
    When I request its calendar holidays for 2028
    Then that annual holiday occurs on "2028-02-29"

  @AC-12
  Scenario: Preview and generation agree without changing saved holidays
    Given an active standalone calendar with observed fixed, relative, Easter, lunar and custom definitions
    And it has an active calendar-specific holiday
    When I preview the month December 2027
    And I preview the year 2027
    Then December dates and holiday names agree in both previews
    And each occurrence identifies its definition or calendar-specific source
    And no saved holiday has been created by previewing
    When I generate the calendar holidays for 2027 twice
    Then each response contains each generated occurrence once
    And its date, observation and source agree with the preview
    And calendar-specific holidays are preserved
    And generation has not saved new calendar holidays

  @AC-12
  Scenario: Date collisions remain visible
    Given two observed holiday definitions calculate to the same date in a jurisdiction
    When I preview and generate that year
    Then both holidays are returned with a collision indication
    And neither holiday is silently removed, and the second takes the next free weekday

  @AC-12
  Scenario: Calendar dates stay local to the selected calendar
    Given calendars in "Australia/Brisbane" and "America/Los_Angeles"
    And each has a holiday on "2027-01-01"
    When either calendar is viewed from a browser in another time zone
    Then that holiday remains on "2027-01-01"
    And month boundaries and weekday positions match the selected year and month

  @AC-14
  Scenario: Durable calendar knowledge survives a service restart
    Given I saved jurisdictions, holiday definitions, observation rules, calendars and calendar holidays
    When the Calendar service stops and restarts with the same durable storage
    Then all saved records and their versions are available
    And a 2027 preview gives the same results
    And an unrelated new caller needs no server-side interaction session

  @AC-14
  Scenario Outline: Reject stale concurrent changes
    Given two editors read the same saved "<record>" version
    When the first editor saves a valid change
    And the second editor saves, or deletes or retires, using the old version
    Then the second change reports a conflict
    And the first editor's saved record remains unchanged
    Examples:
      | record             |
      | jurisdiction       |
      | holiday definition |
      | observation rule   |
      | calendar           |
      | calendar holiday   |

  @AC-14
  Scenario Outline: Reject deletion that would leave dangling references
    Given the relationship "<relationship>" exists
    When I delete "<parent>"
    Then deletion reports that the record is in use
    And both records remain available
    Examples:
      | relationship                              | parent             |
      | a jurisdiction has a child jurisdiction   | jurisdiction       |
      | a calendar uses a jurisdiction            | jurisdiction       |

  @AC-14
  Scenario: Calendars are retired, never deleted
    # Event delivery AC-8: consumers keep copies of calendars, so a calendar is retired, never deleted.
    Given a calendar has one custom holiday and no generated holidays
    When I delete the calendar
    Then deletion reports that calendars are retired instead
    When I retire the calendar using its displayed version
    Then the calendar is listed only when retired calendars are shown
    And the retired calendar keeps its holiday and date queries
    And the retired calendar can be neither changed nor retired again
    And other calendars and their holidays remain available

  @AC-15
  Scenario: Two presentations own independent interaction state
    Given two Calendar presentations share the same saved calendars
    When the first selects "Workshop", December 2027 and year view
    And the second selects "Other", March 2028 and month view
    And the first changes its search filter and opens an unsaved edit
    Then the second presentation keeps its selection, view, filter and editor state
    And another caller can calculate holidays without knowing either presentation's state

  @AC-15
  Scenario: Shell commands use the supported widget bridge
    Given Calendar is installed with its bundled widget SDK
    And a Calendar presentation is ready in the shell
    When the shell invokes each declared Calendar presentation command
    Then the targeted presentation performs the declared action and acknowledges the command
    And unrelated Calendar presentations keep their interaction state
    And an unknown command fails safely without changing saved calendar knowledge

  @AC-16
  Scenario: Calendar cooperates with the existing calculator
    Given the calculator is installed and working in the shell
    When I install the Calendar release and open its presentation
    Then Calendar is independently ready and its manifest is valid
    And Calendar and calculator have separate origins
    And the calculator still calculates correctly
    When Calendar becomes unavailable
    Then Calendar's unavailable state is visible
    And the calculator remains usable
    When I remove Calendar
    Then Calendar's views and commands disappear
    And the calculator remains installed and usable

  @AC-17
  Scenario: Explicit year calculations do not depend on today's date
    Given identical definitions, rules and requested years 2026 through 2028
    When I preview and generate with the current date set to "2026-01-01"
    And I repeat with the current date set to "2040-12-31"
    Then calculated dates, observed dates and occurrence identities are identical
    And no current-year default changes the explicit request

  @AC-5 @AC-6 @AC-7 @AC-8
  Scenario: Critical calculation boundaries retain their public contracts
    Then validated rule boundaries accept only supported shapes
    And custom comparison boundaries and actionable failures are preserved
    And lunar occurrences match an independent Gregorian day scan
    And ordinary weekends do not receive sacred-date substitutions

  @AC-7 @AC-12
  Scenario: Calendar date ranges preserve signed custom offsets
    Then signed custom offset bounds preserve nominal year candidates

  @AC-7 @AC-12
  Scenario Outline: Date views include custom occurrences beyond adjacent nominal years
    Given an observed custom formula "<formula>" on a standalone calendar
    When I request the calendar date "<date>"
    Then the date contains the custom occurrence from nominal year <year>
    Examples:
      | formula     | date       | year |
      | 1/1 +800    | 2027-03-12 | 2025 |
      | 12/31 -800  | 2027-10-23 | 2029 |
