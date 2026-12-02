Feature: Copying a meeting's summary
  Copy summary puts the notes on the clipboard twice over: as rich text, so a paste into a document or a chat keeps the
  headings and lists, and as Markdown for anything that takes plain text. A title is always text, never markup.

  Background:
    Given Ada uses Ollo in a browser

  Scenario: Copy summary puts rich text and Markdown on the clipboard
    Given Ada has a meeting "Team standup" summarized as a Standup
    When Ada opens the meeting "Team standup"
    And Ada copies the summary
    Then the summary says "Copied the summary"
    And the clipboard's rich text has "<h2>Team standup</h2>"
    And the clipboard's rich text has "<h3>Blockers</h3><ul><li>Blockers from the meeting</li></ul>"
    And the clipboard's rich text has "☐ <strong>You</strong>: Send the notes"
    And the clipboard's plain text has "## Team standup"
    And the clipboard's plain text has "### Blockers"
    And the clipboard's plain text has "- [ ] **You**: Send the notes"

  Scenario: A title with markup stays text
    Given Ada has a meeting "<script>alert(1)</script> & co"
    When Ada opens the meeting "<script>alert(1)</script> & co"
    And Ada copies the summary
    Then the clipboard's rich text has "<h2>&lt;script&gt;alert(1)&lt;/script&gt; &amp; co</h2>"
    And the clipboard's rich text does not have "<script>"
    And the clipboard's plain text has "## <script>alert(1)</script> & co"
