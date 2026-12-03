Feature: The page
  Ada reads her meetings in the page Ollo serves. These hold what the page did before sharing, meeting types and the
  calendar came, so a change that breaks it shows here first.

  Scenario: Ada opens the page signed in
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    Then Ada sees Home
    And Ada is not asked for her key

  Scenario: A summarized meeting shows its summary
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    Then the summary says "They talked."
    And the summary has the decision "Ship it"
    And the summary has the action item "Send the notes"

  Scenario: The list and the open meeting each scroll on their own
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Quarter review" with long notes
    And Ada has a meeting "Monday sync"
    And Ada has a meeting "Pricing review"
    And Ada has a meeting "Design crit"
    And Ada has a meeting "Hiring loop"
    And Ada has a meeting "Vendor call"
    And Ada has a meeting "Retro"
    And Ada has a meeting "Budget check"
    And Ada has a meeting "Roadmap"
    And Ada has a meeting "Customer call"
    And Ada has a meeting "Offsite plan"
    And Ada has a meeting "Security review"
    And Ada has a meeting "Launch prep"
    When Ada opens the meeting "Quarter review"
    Then the summary has the decision "Decision 30: we keep the long-standing plan for the quarter as written"
    And the window itself doesn't scroll
    And the open meeting scrolls on its own
    When Ada goes back
    Then the window itself doesn't scroll
    And the list scrolls on its own
