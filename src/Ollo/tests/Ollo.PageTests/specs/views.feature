Feature: The views
  The sidebar goes to Home, Meetings, Action items, Decisions, Ask and Settings. Home is what needs Ada now: the next
  event on her calendar (in the Mac app), summaries to review, her recent meetings and her open action items. Action
  items and Decisions each list every meeting's in one place, each with the meeting it came from. Settings has a
  section for each part of Ollo.

  Scenario: Home lists what needs Ada and her open action items
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens Ollo
    Then Home needs Ada to review "Pricing review"
    And Home's recent meetings include "Pricing review"
    And Ada's action items on Home include "Send the notes"
    When Ada reviews "Pricing review" from Home
    Then the review of "Pricing review" opens

  Scenario: Sync is beside Record at the top of the sidebar, on every view
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    Then Sync is beside Record at the top of the sidebar
    When Ada goes to Action items
    Then Sync is beside Record at the top of the sidebar

  Scenario: Ada puts a review off until later
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens Ollo
    And Ada puts off reviewing "Pricing review"
    Then Home doesn't need Ada to review "Pricing review"

  Scenario: Home shows the next event on the calendar, with Record
    Given Ada uses Ollo in the Mac app
    When Ada opens Ollo
    Then the Mac app is asked for the next calendar event
    When the Mac app answers that the next event is "Design review" in 4 minutes
    Then Home shows "Design review" next on the calendar, "in 4 minutes"
    When Ada records it from Home
    Then the live view shows "Recording"

  Scenario: Action items lists every meeting's, and a ticked one moves to Done
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    And Ada has a meeting "Quarter planning" with 3 action items
    When Ada opens Ollo
    And Ada goes to Action items
    Then the action items are "Task 1, Task 2, Task 3, Send the notes"
    And "Send the notes" is from "Pricing review"
    When Ada ticks off "Task 2"
    Then the action items are "Task 1, Task 3, Send the notes"
    When Ada shows the done action items
    Then the action items are "Task 2"
    When Ada shows everyone's action items
    And Ada opens where "Task 1" came from
    Then the meeting "Quarter planning" is open

  Scenario: Decisions lists every meeting's, with the meeting each came from
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    And Ada has a meeting "Monday sync"
    When Ada opens Ollo
    And Ada goes to Decisions
    Then the decisions include "Ship it" from "Pricing review"
    And the decisions include "Ship it" from "Monday sync"
    When Ada opens "Monday sync" from the decisions
    Then the meeting "Monday sync" is open

  Scenario: Settings has a section for each part of Ollo
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    And Ada opens Settings
    Then the settings sections are "General, Recording, Models, Live agenda, Calendar, Meeting types, Notes and sync, Connections, AI apps (MCP), Keys"
    When Ada opens the "Models" settings
    Then the models offered are "On this Mac or my network, Anthropic, OpenAI, Another provider"
    And "On this Mac or my network" is the models chosen
    When Ada opens the "Recording" settings
    Then the settings show "Word corrections"
    And the window itself doesn't scroll

  @cloud
  Scenario: Settings shows the cloud model chosen
    Given Ada uses Ollo in a browser
    And Ollo has checked its models
    When Ada opens Ollo
    And Ada opens the "Models" settings
    Then "Anthropic" is the models chosen
