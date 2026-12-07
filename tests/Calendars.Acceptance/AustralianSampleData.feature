@calendar @samples
Feature: Australian sample data for developers
  To test the widget's data handling without entering records by hand, a developer
  loads Australia's public holidays from a developer-only command. Expected dates come
  from the Fair Work Ombudsman's 2026 and 2027 lists (retrieved 2026-12-06).

  @AC-22 @AC-23
  Scenario: Loading the Australian holidays twice creates them once
    Given a developer's empty calendar catalog
    When the developer loads the Australian holidays
    And the developer loads the Australian holidays again
    Then Australia has no time zone and its eight states and territories each name it as parent with their own zone
    And the Aussie calendar uses Australia's holidays, Australia/Sydney and Monday to Friday 9 to 17
    And the second load created nothing

  @AC-24 @AC-25 @AC-26
  Scenario Outline: The Aussie calendar shows when each state holds its holidays
    Given a developer has loaded the Australian holidays
    When the Aussie calendar shows 1 December 2026 to 30 December 2027
    Then <state> <held> a holiday on <date>

    Examples:
      | state | held         | date       | why                                                           |
      | NSW   | holds        | 2027-12-27 | additional day for Christmas on Saturday                      |
      | NSW   | holds        | 2027-12-28 | Boxing Day on Sunday gains Tuesday because Monday is taken    |
      | TAS   | does not hold | 2027-12-26 | Tasmania moves Boxing Day rather than adding a day           |
      | TAS   | holds        | 2027-12-28 | Tasmania's moved Boxing Day                                   |
      | NSW   | holds        | 2027-04-25 | Anzac Day on Sunday stays a holiday in NSW                    |
      | NSW   | holds        | 2027-04-26 | and NSW adds the Monday                                       |
      | QLD   | does not hold | 2027-04-25 | Queensland moves Anzac Day to Monday                         |
      | VIC   | does not hold | 2027-04-26 | Victoria adds no day for Anzac Day                           |
      | ACT   | holds        | 2027-05-31 | Reconciliation Day, the Monday on or after 27 May             |
      | SA    | holds        | 2026-12-26 | Proclamation Day                                              |
      | WA    | does not hold | 2027-03-27 | Western Australia has no Easter Saturday holiday             |

  @AC-25 @AC-26
  Scenario: The ACT holds Anzac Day on Monday and the Sunday as an additional holiday
    Given a developer has loaded the Australian holidays
    When the Aussie calendar shows 1 December 2026 to 30 December 2027
    Then ACT holds "Anzac Day" on 2027-04-26 with 2027-04-25 as its additional day

  @AC-24
  Scenario: State holidays are labelled but do not change the national calendar's working days
    Given a developer has loaded the Australian holidays
    When the Aussie calendar shows 1 December 2026 to 30 December 2027
    Then 2027-05-03 is a working day listing "May Day" for NT and "Labour Day" for QLD
    And 2027-12-28 is not a working day
