Feature: Meeting types
  A meeting's type adds sections to its summary. A project's type is its meetings' unless one has its own. A meeting
  summarized as one type and then given another offers to be summarized again. Ada's own types come from Settings.

  Background:
    Given Ada uses Ollo in a browser

  Scenario: A project's type is offered to its summarized meeting
    Given Ada has a project "Team"
    And Ada has a meeting "Monday sync" in "Team"
    When Ada opens Ollo
    And Ada makes "Team" a project of Standup meetings
    And Ada opens the meeting "Monday sync"
    Then the summary offers "Summarize again as Standup"
    When Ada summarizes it again as offered
    Then the summary has the section "Yesterday" with "Yesterday from the meeting"
    And the summary has the section "Blockers" with "Blockers from the meeting"
    And the summary no longer offers to summarize again

  Scenario: One meeting gets a type of its own
    Given Ada has a meeting "Candidate chat"
    When Ada opens the meeting "Candidate chat"
    And Ada gives the meeting the type "Interview"
    Then the summary offers "Summarize again as Interview"
    When Ada summarizes it again as offered
    Then the summary has the section "Strengths" with "Strengths from the meeting"
    And the summary has the section "Follow-up questions" with "Follow-up questions from the meeting"

  Scenario: A type made in Settings is one of the choices
    Given Ada has a meeting "Board meeting"
    When Ada opens Ollo
    And Ada opens the "Meeting types" settings
    And Ada makes the type "Board review" with the section "Votes" for "how each member voted"
    And Ada opens the meeting "Board meeting"
    Then the meeting's types include "Board review"
    When Ada gives the meeting the type "Board review"
    And Ada summarizes it again as offered
    Then the summary has the section "Votes" with "Votes from the meeting"

  Scenario: The sections go into the copied summary and the export
    Given Ada has a meeting "Sprint retro" summarized as a Retro
    When Ada opens the meeting "Sprint retro"
    And Ada copies the summary
    Then the clipboard's plain text has "### Went well"
    And the clipboard's rich text has "<h3>Ideas</h3>"
    When Ada exports it as "Markdown (.md)"
    Then the file has "### To improve"
    And the file has "- To improve from the meeting"
