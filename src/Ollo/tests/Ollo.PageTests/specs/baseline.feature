Feature: The page
  Ada reads her meetings in the page Ollo serves. These hold what the page did before sharing, meeting types and the
  calendar came, so a change that breaks it shows here first.

  Scenario: Ada opens the page signed in
    Given Ada uses Ollo in a browser
    When Ada opens Ollo
    Then Ada sees her timeline
    And Ada is not asked for her key

  Scenario: A summarized meeting shows its summary
    Given Ada uses Ollo in a browser
    And Ada has a meeting "Pricing review"
    When Ada opens the meeting "Pricing review"
    Then the summary says "They talked."
    And the summary has the decision "Ship it"
    And the summary has the action item "Send the notes"
