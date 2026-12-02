Feature: The calendar, in the Mac app
  With the calendar on, the Mac app tells the page which meeting is happening when Ada records: the page asks it, and it
  answers. The event names the untitled meeting, shows in the Brief with the people invited, offers their names in Name
  speakers, and picks the project of earlier meetings with the same title. These stand in for the Mac app's side of the
  bridge; the Mac app's own tests cover the calendar itself.

  Background:
    Given Ada uses Ollo in the Mac app

  Scenario: The event names the meeting and its people
    When Ada opens Ollo
    And Ada starts recording
    Then the Mac app is asked for the meeting happening now
    When the Mac app answers that the meeting now is "Design review" with
      | name         | email             |
      | Grace Hopper | grace@example.com |
      |              | alan@example.com  |
    Then the Brief says "From your calendar: Design review · with Grace Hopper, alan"
    When Ada stops recording
    Then the meeting "Design review" is on Ada's timeline
    When Ada opens the meeting "Design review"
    And Ada starts naming the speakers
    Then the names offered from the calendar are "Grace Hopper, alan"
    When Ada picks "Grace Hopper" from the calendar
    Then the first speaker is named "Grace Hopper"

  Scenario: The project comes from an earlier meeting with the same title
    Given Ada has a project "Platform"
    And Ada has a meeting "Platform sync" in "Platform"
    When Ada opens Ollo
    And Ada starts recording
    And the Mac app answers that the meeting now is "Platform sync" with no one else
    Then the Brief is for "Platform"
    And the Brief says "From your calendar: Platform sync"
