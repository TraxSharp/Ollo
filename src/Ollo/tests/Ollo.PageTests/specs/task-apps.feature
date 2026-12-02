Feature: Sending action items to a task app
  Ada picks a task app in Settings; each open action item then gets a button that sends it there. Things, OmniFocus and
  Todoist open with the task filled in. Apple Reminders works only in the Mac app, which adds the reminders itself.

  Scenario Outline: An action item opens <app> with the task filled in
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens Ollo
    And Ada chooses <app> as her task app
    And Ada opens the meeting "Pricing review"
    And Ada sends the action item "Send the notes" to <app>
    Then the browser is asked to open a link starting "<link>"
    And the link carries "Owner: You"
    And the page says "Opened <app>: check the task there"

    Examples:
      | app       | link                                         |
      | Things    | things:///add?title=Send%20the%20notes       |
      | OmniFocus | omnifocus:///add?name=Send%20the%20notes     |
      | Todoist   | todoist://openquickadd?content=Send%20the%20notes |

  Scenario: Several open items go to Things in one link
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Quarter planning" with 3 action items
    When Ada opens Ollo
    And Ada chooses Things as her task app
    And Ada opens the meeting "Quarter planning"
    And Ada sends the open items to Things
    Then the browser is asked to open a link starting "things:///json?data="
    And the link carries the to-dos "Task 1, Task 2, Task 3"
    And the page says "Opened Things: check the tasks there"

  Scenario: Todoist takes one task at a time
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Quarter planning" with 3 action items
    When Ada opens Ollo
    And Ada chooses Todoist as her task app
    And Ada opens the meeting "Quarter planning"
    Then each action item can be sent to Todoist
    But the open items can't be sent to Todoist at once

  Scenario: Apple Reminders isn't offered in a browser
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    And Ada opens Settings
    Then the task apps offered are "None, Things, OmniFocus, Todoist"

  Scenario: In the Mac app, Reminders get the items in batches of at most 100
    Given Ada uses Ollo in the Mac app
    And Ada has a meeting "Quarter planning" with 150 action items
    When Ada opens the meeting "Quarter planning"
    And Ada sends the open items to Apple Reminders
    Then the Mac app is asked to add 100 reminders
    And the first reminder is "Task 1", owned by "You"
    When the Mac app has added 100 reminders
    Then the Mac app is asked to add 50 reminders
    When the Mac app has added 50 reminders
    Then the page says "Added 150 reminders"

  Scenario: The Mac app's error is shown
    Given Ada uses Ollo in the Mac app
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    And Ada sends the action item "Send the notes" to Apple Reminders
    Then the Mac app is asked to add 1 reminder
    When the Mac app answers that "Ollo isn't allowed to use Reminders."
    Then the page says "Reminders: Ollo isn't allowed to use Reminders."
