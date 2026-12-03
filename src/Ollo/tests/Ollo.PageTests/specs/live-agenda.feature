Feature: Live agenda
  While Ada records, the page shows the live view: the agenda first, the transcript in a rail beside it. The server
  keeps the agenda: questions raised and whether they were
  answered, the Brief's open action items ticking off, what was said for the meeting type's sections, cards from earlier
  meetings, and a recap on request. What is said is put straight into the live session, as decoding would, and the
  stand-in decision model answers by what the lines say ("?" raises a question, "answer" answers it, "done" ticks a
  Brief item, "blocked" is a blocker, "last time" refers to an earlier meeting).

  Background:
    Given Ada uses Ollo in the Mac app

  Scenario: A question raised and then answered moves down
    Given the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And the call says "Before we start. What is the budget for the launch? We need it this week."
    Then the agenda's open questions include "What is the budget for the launch"
    And "What is the budget for the launch" is not discussed yet
    When Ada says "To answer that one. The budget is fifty thousand. That is final."
    Then the question "What is the budget for the launch" is answered
    And nothing is left not discussed yet

  Scenario: A Brief item ticks off
    Given Ada has a project "Platform"
    And Ada has a meeting "Platform sync" in "Platform"
    And the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And Ada picks the Brief for "Platform"
    And the call says "Hi all. Good to see you. Let us start."
    Then the Brief item "Send the notes" is open
    When Ada says "About the notes from last week. I sent them on Monday. That is done."
    Then the Brief item "Send the notes" is done

  Scenario: A Standup blocker collects under Blockers
    Given the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And Ada picks the meeting type "Standup"
    And the call says "Quick update from me. I am blocked on the database migration. I need access first."
    Then the agenda's "Blockers" section has "blocked on the database migration"

  Scenario: A recall card brings back an earlier decision
    Given Ada has a project "Platform"
    And Ada has a meeting "Platform sync" in "Platform"
    And the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And Ada picks the Brief for "Platform"
    And the call says "Like we said last time. We ship it on Friday. Nothing changed there."
    Then a card from "Platform sync" says "Ship it"

  Scenario: A dismissed item goes
    Given the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And the call says "One more thing. Who owns the press release? Someone has to."
    Then the agenda's open questions include "Who owns the press release"
    When Ada dismisses "Who owns the press release" with the keyboard
    Then the agenda no longer shows "Who owns the press release"

  Scenario: Recording shows the live view, the agenda first and the transcript beside it
    Given the decision model goes by what is said
    When Ada opens Ollo
    And Ada starts recording
    And the call says "Before we start. What is the budget for the launch? We need it this week."
    Then the agenda's open questions include "What is the budget for the launch"
    And the live transcript shows "What is the budget for the launch"
    And the live view shows the agenda first and the transcript beside it
    And the window itself doesn't scroll

  Scenario: Catch me up shows a recap
    Given the decision model goes by what is said
    And the model's recap is "They set the launch for Friday."
    When Ada opens Ollo
    And Ada starts recording
    And the call says "Let us set the date. Friday works for everyone. Good."
    And Ada asks to be caught up
    Then the catch-up says "They set the launch for Friday."
